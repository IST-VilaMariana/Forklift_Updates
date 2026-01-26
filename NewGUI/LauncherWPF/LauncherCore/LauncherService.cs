/*
 * para buildar usar esse comando dotnet publish ForkliftLauncherWPF\ForkliftLauncherWPF.csproj -c Release -r win-x64 --self-contained true /p:PublishSingleFile=true /p:PublishTrimmed=false /p:EnableCompressionInSingleFile=true -o publish
 * FORKLIFT LAUNCHER SERVICE - NÚCLEO DA LÓGICA DE ATUALIZAÇÃO
 * 
 * Este arquivo contém toda a lógica de verificação, download e instalação
 * de atualizações tanto do launcher quanto do simulador.
 * 
 * Fluxo principal:
 * 1. Verifica versão remota no GitHub
 * 2. Compara com versão local
 * 3. Faz download se necessário
 * 4. Verifica integridade (SHA256)
 * 5. Extrai e instala os arquivos
 * 6. Atualiza arquivo de controle (local.json)
 * 7. Inicia o simulador
 */

using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.IO.Compression;
using System.Security.Cryptography;

namespace LauncherCore
{
    /// <summary>
    /// Interface que define os callbacks para reportar progresso ao UI
    /// </summary>
    public interface ILauncherProgress
    {
        /// <summary>
        /// Reporta o status atual e percentual de progresso
        /// </summary>
        void ReportStatus(string message, int percent);
        
        /// <summary>
        /// Adiciona uma mensagem ao log
        /// </summary>
        void Log(string message);
    }

    /// <summary>
    /// Serviço principal responsável por toda lógica de atualização
    /// </summary>
    public class LauncherService
    {
        // Callback para interface visual
        private readonly ILauncherProgress _progress;
        
        // Configuração do launcher
        private readonly LauncherConfig _config;
        
        /// <summary>
        /// Construtor que recebe o callback de progresso
        /// </summary>
        public LauncherService(ILauncherProgress progress)
        {
            _progress = progress;
            _config = LauncherConfig.Load();
        }


        // ============================================
        // CONFIGURAÇÃO DO REPOSITÓRIO GITHUB
        // ============================================
        // URL da API do GitHub para acessar o arquivo version.json (agora dinâmico)
        string VERSION_JSON_URL_API => $"https://api.github.com/repos/{_config.GitHubRepository.Owner}/{_config.GitHubRepository.RepoName}/contents/version.json?ref={_config.GitHubRepository.Branch}";

        // ============================================
        // CAMINHOS DE DIRETÓRIOS E ARQUIVOS
        // ============================================
        // Diretório base onde o launcher está instalado
        static readonly string BaseDir = AppDomain.CurrentDomain.BaseDirectory;
        
        // Diretório da aplicação (mesmo que BaseDir)
        static readonly string AppDir = BaseDir;
        
        // Diretório onde o simulador é instalado
        static readonly string BuildDir = Path.Combine(BaseDir, "build");
        
        // Diretório temporário para downloads e extrações
        static readonly string TempDir = Path.Combine(BaseDir, "temp");
        
        // Arquivo que armazena o estado local (versões instaladas)
        static readonly string LocalStatePath = Path.Combine(BaseDir, "local.json");
        
        // Diretório onde os logs são salvos
        static readonly string LogsDir = Path.Combine(BaseDir, "logs");
        
        // Arquivo de log principal
        static readonly string LogPath = Path.Combine(LogsDir, "launcher.log");
        
        // Nome do script batch que faz o auto-update do launcher
        static readonly string UpdaterBatName = "updater.bat";
        
        // Arquivo de configuração binária
        static readonly string ConfigPath = Path.Combine(BaseDir, "cfg.bin");
        
        // Arquivo de preferências do usuário
        static readonly string PreferencesPath = Path.Combine(BaseDir, "preferences.json");

        /// <summary>
        /// MÉTODO PRINCIPAL - Executa todo o fluxo do launcher
        /// Este é o ponto de entrada para todo o processo de atualização
        /// </summary>
        /// <returns>0 = sucesso, 1 = erro</returns>
        public async Task<int> RunLauncherFlowAsync()
        {
            try
            {
                // ========================================
                // FASE 1: INICIALIZAÇÃO
                // ========================================
                Log("╔════════════════════════════════════════╗");
                Log("║   FORKLIFT LAUNCHER - INICIANDO      ║");
                Log("╚════════════════════════════════════════╝");
                Log("");
                
                // Cria diretórios necessários se não existirem
                Log("[INIT] Criando estrutura de diretórios...");
                Directory.CreateDirectory(AppDir);
                Directory.CreateDirectory(TempDir);
                Directory.CreateDirectory(LogsDir);
                Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath)!);
                Log("[INIT] ✓ Diretórios criados/verificados");

                Log("");
                Log("[INIT] Informações do sistema:");
                Log($"[INIT] - BaseDir: {BaseDir}");
                Log($"[INIT] - BuildDir: {BuildDir}");
                Log($"[INIT] - TempDir: {TempDir}");
                Log($"[INIT] - LocalStatePath: {LocalStatePath}");
                Log("");
                
                // Testar permissões de escrita no diretório base
                Log("[INIT] Testando permissões de escrita...");
                try
                {
                    string testFile = Path.Combine(BaseDir, "write_test.tmp");
                    File.WriteAllText(testFile, "test");
                    File.Delete(testFile);
                    Log("[INIT] ✓ Permissões de escrita: OK");
                }
                catch (Exception ex)
                {
                    Log("[INIT] ✗ ERRO: Sem permissões de escrita no BaseDir!");
                    Log($"[INIT]   Detalhes: {ex.Message}");
                    Log("[INIT]   Solução: Execute como Administrador ou instale em outra pasta.");
                    return 1;
                }
                
                // ========================================
                // FASE 2: AUTENTICAÇÃO
                // ========================================
                Log("");
                Log("[AUTH] Verificando autenticação...");
                ReportStatus("Lendo token de acesso...", 5);
                
                var token = GetSavedToken();
                if (string.IsNullOrEmpty(token))
                {
                    Log("[AUTH] ⚠ ATENÇÃO: Nenhum token configurado!");
                    Log("[AUTH]   Coloque o token no arquivo 'key.txt' na pasta do launcher.");
                    Log("[AUTH]   Continuando sem autenticação (apenas repositórios públicos)...");
                }
                else
                {
                    Log($"[AUTH] ✓ Token encontrado (comprimento: {token.Length} caracteres)");
                }

                // ========================================
                // FASE 3: LEITURA DO ESTADO LOCAL
                // ========================================
                Log("");
                Log("[LOCAL] Lendo estado local (local.json)...");
                ReportStatus("Carregando estado local...", 10);
                
                var local = LoadLocalState();
                Log($"[LOCAL] Versão do Launcher instalada: {local.LauncherVersion}");
                Log($"[LOCAL] Versão do Simulador instalada: {local.SimulatorVersion}");
                Log($"[LOCAL] Total de acessos anteriores: {local.AccessCount}");
                Log($"[LOCAL] Último acesso: {local.LastAccess}");
                
                // Incrementar contador de acessos
                try
                {
                    local.AccessCount++;
                    local.LastAccess = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                    Log($"[LOCAL] Incrementando contador para: {local.AccessCount}");
                    SaveLocalState(local);
                    Log($"[LOCAL] ✓ Contador atualizado com sucesso");
                }
                catch (Exception exAccess)
                {
                    Log($"[LOCAL] ⚠ Erro ao atualizar contador: {exAccess.Message}");
                    Log($"[LOCAL]   (Continuando sem atualizar contador...)");
                }
                
                // ========================================
                // FASE 4: BUSCAR VERSÕES REMOTAS
                // ========================================
                Log("");
                Log("[REMOTE] Conectando ao GitHub...");
                ReportStatus("Buscando versões remotas...", 20);
                
                var remote = await FetchRemoteVersions(token);
                if (remote == null)
                {
                    Log("[REMOTE] ✗ ERRO: Não foi possível obter version.json do GitHub");
                    Log("[REMOTE]   Verifique sua conexão com a internet");
                    Log("[REMOTE]   Verifique se o token está válido");
                    
                    // ========================================
                    // MODO OFFLINE: Tentar usar versão local
                    // ========================================
                    Log("");
                    Log("[OFFLINE] ╔════════════════════════════════════════╗");
                    Log("[OFFLINE] ║    MODO OFFLINE ATIVADO              ║");
                    Log("[OFFLINE] ╚════════════════════════════════════════╝");
                    Log("[OFFLINE] Sem conexão com o GitHub");
                    Log("[OFFLINE] Verificando se existe versão local instalada...");
                    ReportStatus("Modo offline: Verificando versão local...", 30);
                    
                    // Verificar se existe uma versão local do simulador
                    if (Directory.Exists(BuildDir))
                    {
                        Log($"[OFFLINE] ✓ Pasta build encontrada: {BuildDir}");
                        
                        string? simExe = FindSimulatorExe(BuildDir);
                        
                        if (!string.IsNullOrEmpty(simExe))
                        {
                            Log($"[OFFLINE] ✓ Versão local encontrada!");
                            Log($"[OFFLINE] Executável: {simExe}");
                            Log($"[OFFLINE] Versão instalada: {local.SimulatorVersion}");
                            Log("");
                            Log("[OFFLINE] ╔════════════════════════════════════════╗");
                            Log("[OFFLINE] ║  INICIANDO VERSÃO LOCAL              ║");
                            Log("[OFFLINE] ╚════════════════════════════════════════╝");
                            
                            ReportStatus($"Iniciando versão local {local.SimulatorVersion}...", 90);
                            StartSimulator();
                            
                            Log("[OFFLINE] ✓ Simulador iniciado com sucesso em modo offline!");
                            ReportStatus("✓ Iniciado em modo offline", 100);
                            return 0;
                        }
                        else
                        {
                            Log($"[OFFLINE] ✗ Executável do simulador não encontrado na pasta build");
                        }
                    }
                    else
                    {
                        Log($"[OFFLINE] ✗ Pasta build não existe: {BuildDir}");
                    }
                    
                    Log("");
                    Log("[OFFLINE] ✗ ERRO: Nenhuma versão local disponível");
                    Log("[OFFLINE] É necessário conectar à internet pelo menos uma vez");
                    Log("[OFFLINE] para fazer o download inicial do simulador");
                    ReportStatus("✗ Sem internet e sem versão local", 20);
                    return 1;
                }
                
                Log("[REMOTE] ✓ Versões remotas obtidas com sucesso:");
                Log($"[REMOTE] - Launcher remoto: {remote.Launcher.Version}");
                Log($"[REMOTE] - Simulador remoto: {remote.Simulator.Version}");

                // ========================================
                // FASE 5: AUTO-UPDATE DO LAUNCHER
                // ========================================
                Log("");
                Log("[UPDATE-LAUNCHER] Verificando necessidade de atualização...");
                
                if (IsNewerVersion(remote.Launcher.Version, local.LauncherVersion))
                {
                    Log($"[UPDATE-LAUNCHER] ⚠ Launcher desatualizado!");
                    Log($"[UPDATE-LAUNCHER]   Local:  {local.LauncherVersion}");
                    Log($"[UPDATE-LAUNCHER]   Remoto: {remote.Launcher.Version}");
                    Log($"[UPDATE-LAUNCHER] Iniciando processo de auto-atualização...");
                    
                    ReportStatus($"Baixando Launcher {remote.Launcher.Version}...", 30);
                    
                    var newZip = Path.Combine(TempDir, $"Launcher-{remote.Launcher.Version}.zip");
                    Log($"[UPDATE-LAUNCHER] Fazendo download para: {newZip}");
                    
                    bool ok = await DownloadReleaseAsset(remote.Launcher, token, newZip);
                    
                    if (ok)
                    {
                        Log($"[UPDATE-LAUNCHER] ✓ Download concluído");
                        Log($"[UPDATE-LAUNCHER] Verificando integridade (SHA256)...");
                        
                        if (VerifySha256(newZip, remote.Launcher.Sha256))
                        {
                            Log($"[UPDATE-LAUNCHER] ✓ Integridade verificada - arquivo íntegro");
                            Log($"[UPDATE-LAUNCHER] Preparando instalação da atualização...");
                            
                            // Extrair o zip para pasta temporária
                            string extractDir = Path.Combine(TempDir, $"launcher_extract_{remote.Launcher.Version}");
                            if (Directory.Exists(extractDir))
                            {
                                Log($"[UPDATE-LAUNCHER] Limpando pasta de extração anterior...");
                                Directory.Delete(extractDir, true);
                            }
                            
                            Log($"[UPDATE-LAUNCHER] Extraindo ZIP para: {extractDir}");
                            ReportStatus("Extraindo atualização do launcher...", 40);
                            System.IO.Compression.ZipFile.ExtractToDirectory(newZip, extractDir);
                            Log($"[UPDATE-LAUNCHER] ✓ Extração completa");
                            
                            // Listar arquivos extraídos
                            Log($"[UPDATE-LAUNCHER] Arquivos extraídos:");
                            var allFiles = Directory.GetFiles(extractDir, "*.*", SearchOption.AllDirectories);
                            foreach (var file in allFiles)
                            {
                                Log($"[UPDATE-LAUNCHER]   - {file.Replace(extractDir, "").TrimStart('\\')}");
                            }
                            
                            // Encontrar o executável do launcher
                            string exeName = Path.GetFileName(Process.GetCurrentProcess().MainModule!.FileName!);
                            Log($"[UPDATE-LAUNCHER] Procurando executável: {exeName}");
                            
                            string? newExe = Directory.GetFiles(extractDir, exeName, SearchOption.AllDirectories).FirstOrDefault();
                            
                            if (string.IsNullOrEmpty(newExe))
                            {
                                Log($"[UPDATE-LAUNCHER] ⚠ Executável {exeName} não encontrado");
                                Log($"[UPDATE-LAUNCHER]   Procurando qualquer .exe...");
                                
                                var anyExe = Directory.GetFiles(extractDir, "*.exe", SearchOption.AllDirectories).ToArray();
                                if (anyExe.Length > 0)
                                {
                                    Log($"[UPDATE-LAUNCHER] Executáveis disponíveis:");
                                    foreach (var exe in anyExe)
                                    {
                                        Log($"[UPDATE-LAUNCHER]   - {Path.GetFileName(exe)}");
                                    }
                                    newExe = anyExe[0];
                                    exeName = Path.GetFileName(newExe);
                                    Log($"[UPDATE-LAUNCHER] ✓ Usando: {exeName}");
                                }
                                else
                                {
                                    Log($"[UPDATE-LAUNCHER] ✗ ERRO CRÍTICO: Nenhum executável no ZIP!");
                                    return 1;
                                }
                            }
                            else
                            {
                                Log($"[UPDATE-LAUNCHER] ✓ Executável encontrado: {newExe}");
                            }
                            
                            // Atualizar local.json ANTES de sair
                            Log($"[UPDATE-LAUNCHER] ╔══════════════════════════════════╗");
                            Log($"[UPDATE-LAUNCHER] ║  ATUALIZANDO CONTROLE DE VERSÃO  ║");
                            Log($"[UPDATE-LAUNCHER] ╚══════════════════════════════════╝");
                            Log($"[UPDATE-LAUNCHER] Versão ANTIGA: {local.LauncherVersion}");
                            Log($"[UPDATE-LAUNCHER] Versão NOVA:   {remote.Launcher.Version}");
                            
                            local.LauncherVersion = remote.Launcher.Version;
                            local.AccessCount++;
                            local.LastAccess = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                            
                            Log($"[UPDATE-LAUNCHER] Salvando local.json...");
                            SaveLocalState(local);
                            
                            // Aguardar e verificar
                            System.Threading.Thread.Sleep(500);
                            Log($"[UPDATE-LAUNCHER] Verificando se foi salvo corretamente...");
                            
                            try
                            {
                                if (File.Exists(LocalStatePath))
                                {
                                    var verifyJson = File.ReadAllText(LocalStatePath);
                                    var verifyState = JsonSerializer.Deserialize<LocalState>(verifyJson);
                                    
                                    if (verifyState?.LauncherVersion == remote.Launcher.Version)
                                    {
                                        Log($"[UPDATE-LAUNCHER] ✓ CONFIRMADO: local.json atualizado corretamente!");
                                    }
                                    else
                                    {
                                        Log($"[UPDATE-LAUNCHER] ✗ ERRO: Versão no arquivo não corresponde!");
                                        Log($"[UPDATE-LAUNCHER]   Esperado: {remote.Launcher.Version}");
                                        Log($"[UPDATE-LAUNCHER]   Arquivo:  {verifyState?.LauncherVersion}");
                                    }
                                }
                                else
                                {
                                    Log($"[UPDATE-LAUNCHER] ✗ ERRO CRÍTICO: local.json não existe!");
                                }
                            }
                                catch (Exception exVerify)
                            {
                                Log($"[UPDATE-LAUNCHER] ⚠ Erro ao verificar: {exVerify.Message}");
                            }
                            
                            // Preparar script de atualização
                            Log($"[UPDATE-LAUNCHER] Preparando script de atualização...");
                            string sourceDir = Path.GetDirectoryName(newExe)!;
                            Log($"[UPDATE-LAUNCHER] Pasta origem: {sourceDir}");
                            Log($"[UPDATE-LAUNCHER] Pasta destino: {AppDir}");
                            Log($"[UPDATE-LAUNCHER] Executável: {exeName}");
                            
                            string batPath = Path.Combine(TempDir, UpdaterBatName);
                            File.WriteAllText(batPath, MakeUpdaterBatContent());
                            Log($"[UPDATE-LAUNCHER] ✓ Script criado: {batPath}");
                            
                            // Preparar e iniciar o updater
                            ProcessStartInfo psi = new ProcessStartInfo
                            {
                                FileName = batPath,
                                Arguments = $"{Process.GetCurrentProcess().Id} \"{AppDir}\" \"{sourceDir}\" \"{exeName}\"",
                                CreateNoWindow = true,
                                UseShellExecute = false
                            };
                            
                            Log($"[UPDATE-LAUNCHER] Argumentos:");
                            Log($"[UPDATE-LAUNCHER]   PID: {Process.GetCurrentProcess().Id}");
                            Log($"[UPDATE-LAUNCHER]   TARGET: {AppDir}");
                            Log($"[UPDATE-LAUNCHER]   SOURCE: {sourceDir}");
                            Log($"[UPDATE-LAUNCHER]   EXE: {exeName}");
                            
                            Process.Start(psi);
                            Log($"[UPDATE-LAUNCHER] ✓ Updater iniciado");
                            Log($"[UPDATE-LAUNCHER] O launcher irá fechar para permitir a atualização");
                            Log($"[UPDATE-LAUNCHER] Após a atualização, o launcher será reiniciado automaticamente");
                            
                            ReportStatus("Atualizando launcher... Aguarde o reinício.", 50);
                            return 0;
                        }
                        else
                        {
                            Log($"[UPDATE-LAUNCHER] ✗ Falha na verificação SHA256");
                            Log($"[UPDATE-LAUNCHER] O arquivo pode estar corrompido");
                            Log($"[UPDATE-LAUNCHER] Abortando auto-update");
                        }
                    }
                    else
                    {
                        Log($"[UPDATE-LAUNCHER] ✗ Falha no download do launcher");
                        Log($"[UPDATE-LAUNCHER] Abortando auto-update");
                    }
                }
                else
                {
                    Log($"[UPDATE-LAUNCHER] ✓ Launcher já está na versão mais recente ({local.LauncherVersion})");
                }

                // ========================================
                // FASE 6: ATUALIZAÇÃO DO SIMULADOR
                // ========================================
                Log("");
                Log("[UPDATE-SIMULATOR] Verificando simulador...");
                ReportStatus("Verificando simulador...", 60);
                
                await UpdateSimulator(remote, local, token);

                // ========================================
                // FASE 6.5: VERIFICAÇÃO FINAL DO LOCAL.JSON
                // ========================================
                Log("");
                Log("[VERIFY] Verificando sincronização do local.json...");
                
                // Recarregar o estado local do disco para verificar se foi salvo corretamente
                var verifyLocal = LoadLocalState();
                
                bool needsUpdate = false;
                
                if (verifyLocal.SimulatorVersion != remote.Simulator.Version)
                {
                    Log($"[VERIFY] ⚠ DETECTADA INCONSISTÊNCIA na versão do Simulador!");
                    Log($"[VERIFY]   Esperado: {remote.Simulator.Version}");
                    Log($"[VERIFY]   No arquivo: {verifyLocal.SimulatorVersion}");
                    Log($"[VERIFY]   Corrigindo...");
                    verifyLocal.SimulatorVersion = remote.Simulator.Version;
                    needsUpdate = true;
                }
                
                if (verifyLocal.LauncherVersion != remote.Launcher.Version)
                {
                    Log($"[VERIFY] ⚠ DETECTADA INCONSISTÊNCIA na versão do Launcher!");
                    Log($"[VERIFY]   Esperado: {remote.Launcher.Version}");
                    Log($"[VERIFY]   No arquivo: {verifyLocal.LauncherVersion}");
                    Log($"[VERIFY]   Corrigindo...");
                    verifyLocal.LauncherVersion = remote.Launcher.Version;
                    needsUpdate = true;
                }
                
                if (needsUpdate)
                {
                    Log($"[VERIFY] Salvando correções no local.json...");
                    SaveLocalState(verifyLocal);
                    Log($"[VERIFY] ✓ Correções aplicadas com sucesso!");
                }
                else
                {
                    Log($"[VERIFY] ✓ local.json está sincronizado corretamente");
                }

                // ========================================
                // FASE 7: INICIAR SIMULADOR
                // ========================================
                Log("");
                Log("[START] Preparando para iniciar o simulador...");
                ReportStatus("Iniciando simulador...", 90);
                
                StartSimulator();
                
                Log("");
                Log("╔════════════════════════════════════════╗");
                Log("║   PROCESSO CONCLUÍDO COM SUCESSO!    ║");
                Log("╚════════════════════════════════════════╝");
                ReportStatus("✓ Processo concluído com sucesso!", 100);
                
                return 0;
            }
            catch (Exception ex)
            {
                // ========================================
                // TRATAMENTO DE ERROS CRÍTICOS
                // ========================================
                Log("╔════════════════════════════════════════╗");
                Log("║     ERRO CRÍTICO NO LAUNCHER         ║");
                Log("╚════════════════════════════════════════╝");
                Log("");
                Log($"[ERRO] Tipo da exceção: {ex.GetType().Name}");
                Log($"[ERRO] Mensagem: {ex.Message}");
                Log($"[ERRO] StackTrace:");
                Log(ex.StackTrace ?? "(StackTrace não disponível)");
                
                if (ex.InnerException != null)
                {
                    Log("");
                    Log($"[ERRO] InnerException: {ex.InnerException.Message}");
                    Log($"[ERRO] InnerException StackTrace:");
                    Log(ex.InnerException.StackTrace ?? "(StackTrace não disponível)");
                }
                
                Log("");
                Log("╚════════════════════════════════════════╝");
                
                ReportStatus("✗ Erro crítico. Verifique o log.", 0);
                return 1;
            }
        }

        #region Métodos Auxiliares

        /// <summary>
        /// Adiciona uma mensagem ao log (arquivo e UI)
        /// Thread-safe e com fallback para diretório temp
        /// </summary>
        void Log(string message)
        {
            string timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff");
            string logMessage = $"[{timestamp}] {message}";
            
            // Sempre tentar escrever em arquivo
            try
            {
                Directory.CreateDirectory(LogsDir);
                File.AppendAllText(LogPath, logMessage + Environment.NewLine);
            }
            catch (Exception ex)
            {
                // Se falhar, tentar em temp como fallback
                try
                {
                    string tempLog = Path.Combine(Path.GetTempPath(), "forklift_launcher.log");
                    File.AppendAllText(tempLog, $"[FALLBACK] {logMessage} | Erro original: {ex.Message}" + Environment.NewLine);
                }
                catch
                {
                    // Se falhar completamente, ignorar silenciosamente
                }
            }
            
            // Também reportar para a UI (se disponível)
            try
            {
                _progress?.Log(message);
            }
            catch
            {
                // Ignorar se _progress falhar
            }
        }
        
        /// <summary>
        /// Reporta status para a UI
        /// </summary>
        void ReportStatus(string message, int percent) => _progress.ReportStatus(message, percent);

        /// <summary>
        /// Classe que representa o estado local (versões instaladas)
        /// Serializada/desserializada de/para local.json
        /// </summary>
        class LocalState
        {
            public string LauncherVersion { get; set; } = "0.0.0";
            public string SimulatorVersion { get; set; } = "0.0.0";
            public int AccessCount { get; set; } = 0;
            public string LastAccess { get; set; } = "";
        }

        /// <summary>
        /// Classe que representa as versões remotas disponíveis
        /// Obtida do arquivo version.json no GitHub
        /// </summary>
        class RemoteVersions
        {
            public RemoteEntry Launcher { get; set; } = new();
            public RemoteEntry Simulator { get; set; } = new();
        }

        /// <summary>
        /// Classe que representa uma entrada (launcher ou simulator) no version.json
        /// </summary>
        class RemoteEntry
        {
            public string Version { get; set; } = "0.0.0";
            public string ReleaseTag { get; set; } = "";
            public string AssetName { get; set; } = "";
            public string Sha256 { get; set; } = "";
            public string Tag { get; set; } = "";
        }

        /// <summary>
        /// Carrega o estado local do arquivo local.json
        /// Cria um novo estado se o arquivo não existir
        /// </summary>
        LocalState LoadLocalState()
        {
            try
            {
                Log($"[LoadLocalState] Lendo arquivo: {LocalStatePath}");
                
                if (!File.Exists(LocalStatePath))
                {
                    Log("[LoadLocalState] ⚠ Arquivo não existe - criando novo");
                    var def = new LocalState();
                    SaveLocalState(def);
                    return def;
                }
                
                var json = File.ReadAllText(LocalStatePath);
                Log($"[LoadLocalState] Conteúdo: {json}");
                
                var state = JsonSerializer.Deserialize<LocalState>(json) ?? new LocalState();
                Log($"[LoadLocalState] ✓ LauncherVersion={state.LauncherVersion}, SimulatorVersion={state.SimulatorVersion}, AccessCount={state.AccessCount}");
                
                return state;
            }
            catch (Exception ex)
            {
                Log($"[LoadLocalState] ✗ Erro: {ex.Message}");
                Log($"[LoadLocalState] Retornando estado padrão (0.0.0)");
                return new LocalState();
            }
        }

        /// <summary>
        /// Salva o estado local no arquivo local.json
        /// Usa FileStream com flush explícito para garantir gravação
        /// </summary>
        void SaveLocalState(LocalState s)
        {
            try
            {
                Log($"[SaveLocalState] ═══ INÍCIO DA GRAVAÇÃO ═══");
                Log($"[SaveLocalState] Arquivo destino: {LocalStatePath}");
                Log($"[SaveLocalState] Dados:");
                Log($"[SaveLocalState]   LauncherVersion: {s.LauncherVersion}");
                Log($"[SaveLocalState]   SimulatorVersion: {s.SimulatorVersion}");
                Log($"[SaveLocalState]   AccessCount: {s.AccessCount}");
                Log($"[SaveLocalState]   LastAccess: {s.LastAccess}");
                
                // Garantir que o diretório existe
                Directory.CreateDirectory(Path.GetDirectoryName(LocalStatePath)!);
                
                // Serializar para JSON formatado
                var json = JsonSerializer.Serialize(s, new JsonSerializerOptions { WriteIndented = true });
                Log($"[SaveLocalState] JSON gerado: {json}");
                
                // Usar FileStream com flush explícito para garantir escrita no disco
                using (FileStream fs = new FileStream(LocalStatePath, FileMode.Create, FileAccess.Write, FileShare.None))
                using (StreamWriter sw = new StreamWriter(fs, Encoding.UTF8))
                {
                    sw.Write(json);
                    sw.Flush();
                    fs.Flush(true); // flush com commit físico no disco
                    Log($"[SaveLocalState] ✓ FileStream escrito e flush executado");
                }
                
                Log($"[SaveLocalState] ✓ Arquivo gravado com sucesso");
                
                // Verificação dupla
                if (File.Exists(LocalStatePath))
                {
                    var verify = File.ReadAllText(LocalStatePath);
                    Log($"[SaveLocalState] Verificação - conteúdo lido: {verify}");
                    
                    try
                    {
                        var verifyState = JsonSerializer.Deserialize<LocalState>(verify);
                        if (verifyState?.AccessCount == s.AccessCount && verifyState?.LauncherVersion == s.LauncherVersion)
                        {
                            Log($"[SaveLocalState] ✓ CONFIRMADO - Dados gravados corretamente!");
                        }
                        else
                        {
                            Log($"[SaveLocalState] ⚠ Dados não correspondem após gravação");
                        }
                    }
                    catch (Exception ex)
                    {
                        Log($"[SaveLocalState] ⚠ Erro na verificação: {ex.Message}");
                    }
                }
                else
                {
                    Log($"[SaveLocalState] ✗ ERRO CRÍTICO: Arquivo não existe após gravação!");
                }
            }
            catch (UnauthorizedAccessException ex)
            {
                // Sem permissão - tentar fallback em temp
                Log($"[SaveLocalState] ✗ UnauthorizedAccessException: {ex.Message}");
                string fallbackPath = Path.Combine(TempDir, "local.json");
                
                try
                {
                    Log($"[SaveLocalState] Tentando fallback em: {fallbackPath}");
                    var json = JsonSerializer.Serialize(s, new JsonSerializerOptions { WriteIndented = true });
                    File.WriteAllText(fallbackPath, json);
                    Log($"[SaveLocalState] ⚠ Salvo em fallback temporário: {fallbackPath}");
                    Log($"[SaveLocalState] ATENÇÃO: Próxima execução lerá de {LocalStatePath}!");
                }
                catch (Exception ex2)
                {
                    Log($"[SaveLocalState] ✗ Falha crítica no fallback: {ex2.Message}");
                }
            }
            catch (Exception ex)
            {
                Log($"[SaveLocalState] ✗ ERRO INESPERADO");
                Log($"[SaveLocalState] Tipo: {ex.GetType().Name}");
                Log($"[SaveLocalState] Mensagem: {ex.Message}");
                Log($"[SaveLocalState] StackTrace: {ex.StackTrace}");
            }
        }

        /// <summary>
        /// Compara duas versões e retorna true se a versão remota é mais nova
        /// Formato esperado: X.Y.Z (ex: 1.2.3)
        /// </summary>
        bool IsNewerVersion(string remote, string local)
        {
            try
            {
                Version rv = new Version(remote);
                Version lv = new Version(local);
                bool isNewer = rv > lv;
                Log($"[IsNewerVersion] Comparando: remoto={remote} vs local={local} → {(isNewer ? "ATUALIZAÇÃO NECESSÁRIA" : "já atualizado")}");
                return isNewer;
            }
            catch (Exception ex)
            {
                Log($"[IsNewerVersion] ⚠ Erro ao comparar versões: {ex.Message}");
                Log($"[IsNewerVersion] Usando comparação de string");
                return remote != local;
            }
        }

        /// <summary>
        /// Lê o token de autenticação do GitHub do arquivo key.txt
        /// Token é necessário para acessar repositórios privados
        /// </summary>
        string? GetSavedToken()
        {
            try
            {
                string keyPath = Path.Combine(BaseDir, "key.txt");
                Log($"[GetToken] Procurando token em: {keyPath}");
                
                if (!File.Exists(keyPath))
                {
                    Log($"[GetToken] ⚠ Arquivo key.txt não encontrado");
                    return null;
                }
                
                string token = File.ReadAllText(keyPath).Trim();
                Log($"[GetToken] ✓ Token encontrado (comprimento: {token.Length})");
                return token;
            }
            catch (Exception ex)
            {
                Log($"[GetToken] ✗ Erro ao ler token: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// Restaura o arquivo de preferências do usuário a partir de um backup
        /// Usado após atualização do simulador para preservar configurações
        /// </summary>
        void RestorePreferencesFromBackup(string prefsBackup)
        {
            try
            {
                if (File.Exists(prefsBackup))
                {
                    Log($"[RestorePrefs] Restaurando de: {prefsBackup}");
                    Directory.CreateDirectory(Path.GetDirectoryName(PreferencesPath)!);
                    File.Copy(prefsBackup, PreferencesPath, true);
                    Log($"[RestorePrefs] ✓ Preferências restauradas");
                }
                else
                {
                    Log($"[RestorePrefs] ℹ Backup não existe, pulando restauração");
                }
            }
            catch (Exception ex)
            {
                Log($"[RestorePrefs] ⚠ Erro ao restaurar: {ex.Message}");
            }
        }

        /// <summary>
        /// Busca o arquivo version.json do repositório GitHub
        /// Este arquivo contém informações sobre as versões mais recentes
        /// </summary>
        async Task<RemoteVersions?> FetchRemoteVersions(string? token)
        {
            try
            {
                Log($"[FetchRemote] Conectando à API do GitHub...");
                Log($"[FetchRemote] URL: {VERSION_JSON_URL_API}");
                
                using var http = new HttpClient();
                http.DefaultRequestHeaders.UserAgent.ParseAdd("ForkliftLauncher/1.0");
                
                if (!string.IsNullOrEmpty(token))
                {
                    http.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
                    Log($"[FetchRemote] Usando autenticação (token presente)");
                }
                else
                {
                    Log($"[FetchRemote] Sem autenticação (repositório deve ser público)");
                }
                
                Log($"[FetchRemote] Enviando requisição...");
                var resp = await http.GetAsync(VERSION_JSON_URL_API);
                
                if (!resp.IsSuccessStatusCode)
                {
                    Log($"[FetchRemote] ✗ Erro HTTP: {resp.StatusCode}");
                    Log($"[FetchRemote] Razão: {resp.ReasonPhrase}");
                    return null;
                }
                
                Log($"[FetchRemote] ✓ Resposta recebida (Status: {resp.StatusCode})");
                
                var body = await resp.Content.ReadAsStringAsync();
                Log($"[FetchRemote] Parseando resposta JSON...");
                
                using JsonDocument doc = JsonDocument.Parse(body);
                if (!doc.RootElement.TryGetProperty("content", out var contentElm))
                {
                    Log($"[FetchRemote] ✗ Resposta inesperada (campo 'content' não encontrado)");
                    return null;
                }
                
                // Conteúdo vem em Base64, precisa decodificar
                string base64 = contentElm.GetString()!.Replace("\n", "");
                Log($"[FetchRemote] Decodificando Base64...");
                string json = Encoding.UTF8.GetString(Convert.FromBase64String(base64));
                Log($"[FetchRemote] version.json decodificado");

                // Parsear o version.json
                var root = JsonSerializer.Deserialize<JsonElement>(json);
                var r = new RemoteVersions();
                
                // Extrair informações do Launcher
                if (root.TryGetProperty("launcher", out var l))
                {
                    r.Launcher.Version = l.GetProperty("version").GetString() ?? r.Launcher.Version;
                    if (l.TryGetProperty("asset", out var a)) r.Launcher.AssetName = a.GetString() ?? "";
                    if (l.TryGetProperty("sha256", out var s)) r.Launcher.Sha256 = s.GetString() ?? "";
                    if (l.TryGetProperty("tag", out var t)) r.Launcher.Tag = t.GetString() ?? "";
                    Log($"[FetchRemote] Launcher: v{r.Launcher.Version}, asset={r.Launcher.AssetName}, tag={r.Launcher.Tag}");
                }
                
                // Extrair informações do Simulador
                if (root.TryGetProperty("simulator", out var s2))
                {
                    r.Simulator.Version = s2.GetProperty("version").GetString() ?? r.Simulator.Version;
                    if (s2.TryGetProperty("asset", out var a2)) r.Simulator.AssetName = a2.GetString() ?? "";
                    if (s2.TryGetProperty("sha256", out var s3)) r.Simulator.Sha256 = s3.GetString() ?? "";
                    if (s2.TryGetProperty("tag", out var t2)) r.Simulator.Tag = t2.GetString() ?? "";
                    Log($"[FetchRemote] Simulator: v{r.Simulator.Version}, asset={r.Simulator.AssetName}, tag={r.Simulator.Tag}");
                }
                
                Log($"[FetchRemote] ✓ version.json processado com sucesso");
                return r;
            }
            catch (Exception ex)
            {
                Log($"[FetchRemote] ✗ Erro: {ex.Message}");
                Log($"[FetchRemote] StackTrace: {ex.StackTrace}");
                return null;
            }
        }

        /// <summary>
        /// Faz download de um asset de uma release do GitHub
        /// Mostra progresso em tempo real durante o download
        /// </summary>
        async Task<bool> DownloadReleaseAsset(RemoteEntry entry, string? token, string outPath)
        {
            try
            {
                Log($"[Download] Iniciando download de asset...");
                Log($"[Download] Asset: {entry.AssetName}");
                Log($"[Download] Tag: {entry.Tag}");
                Log($"[Download] Destino: {outPath}");
                
                using var http = new HttpClient();
                http.DefaultRequestHeaders.UserAgent.ParseAdd("ForkliftLauncher/1.0");
                
                if (!string.IsNullOrEmpty(token))
                {
                    http.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
                }

                // Primeiro, buscar informações da release
                string relUrl = $"https://api.github.com/repos/{_config.GitHubRepository.Owner}/{_config.GitHubRepository.RepoName}/releases/tags/{entry.Tag}";
                Log($"[Download] Buscando release: {relUrl}");
                
                var relResp = await http.GetAsync(relUrl);
                if (!relResp.IsSuccessStatusCode)
                {
                    Log($"[Download] ✗ Erro ao buscar release: {relResp.StatusCode}");
                    return false;
                }
                
                Log($"[Download] ✓ Release encontrada");

                var relBody = await relResp.Content.ReadAsStringAsync();
                using var relDoc = JsonDocument.Parse(relBody);
                var assets = relDoc.RootElement.GetProperty("assets");
                
                // Procurar o asset específico
                string? assetUrl = null;
                Log($"[Download] Procurando asset '{entry.AssetName}' na lista...");
                
                foreach (var a in assets.EnumerateArray())
                {
                    var name = a.GetProperty("name").GetString();
                    if (string.Equals(name, entry.AssetName, StringComparison.OrdinalIgnoreCase))
                    {
                        assetUrl = a.GetProperty("url").GetString();
                        Log($"[Download] ✓ Asset encontrado: {name}");
                        break;
                    }
                }
                
                if (assetUrl == null)
                {
                    Log($"[Download] ✗ Asset '{entry.AssetName}' não encontrado na release");
                    return false;
                }

                // Fazer download do asset
                Log($"[Download] Baixando de: {assetUrl}");
                var request = new HttpRequestMessage(HttpMethod.Get, assetUrl);
                request.Headers.Add("Accept", "application/octet-stream");
                if (!string.IsNullOrEmpty(token))
                {
                    request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
                }
                
                using var resp = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
                if (!resp.IsSuccessStatusCode)
                {
                    Log($"[Download] ✗ Erro ao baixar: {resp.StatusCode}");
                    return false;
                }

                var total = resp.Content.Headers.ContentLength ?? -1L;
                if (total > 0)
                {
                    Log($"[Download] Tamanho do arquivo: {total / 1024.0 / 1024.0:F2} MB");
                }
                else
                {
                    Log($"[Download] Tamanho desconhecido");
                }
                
                // Criar diretório destino se não existir
                Directory.CreateDirectory(Path.GetDirectoryName(outPath)!);
                
                // Download com progresso
                using var stream = await resp.Content.ReadAsStreamAsync();
                using var fs = new FileStream(outPath, FileMode.Create, FileAccess.Write, FileShare.None);
                
                var buffer = new byte[81920]; // 80KB buffer
                long totalRead = 0;
                int read;
                int lastReportedPercent = -1;
                
                Log($"[Download] Download iniciado...");
                
                while ((read = await stream.ReadAsync(buffer, 0, buffer.Length)) > 0)
                {
                    await fs.WriteAsync(buffer, 0, read);
                    totalRead += read;
                    
                    if (total > 0)
                    {
                        double percent = (double)totalRead / total * 100.0;
                        int currentPercent = (int)percent;
                        
                        // Reportar a cada 5% para não logar demais
                        if (currentPercent / 5 != lastReportedPercent / 5)
                        {
                            Log($"[Download] Progresso: {percent:F1}% ({totalRead / 1024.0 / 1024.0:F2} MB / {total / 1024.0 / 1024.0:F2} MB)");
                            ReportStatus($"Baixando {entry.AssetName}... {percent:F1}%", 30 + (int)(percent * 0.3)); // 30-60%
                            lastReportedPercent = currentPercent;
                        }
                    }
                }
                
                Log($"[Download] ✓ Download completo: {outPath}");
                Log($"[Download] Total baixado: {totalRead / 1024.0 / 1024.0:F2} MB");
                return true;
            }
            catch (Exception ex)
            {
                Log($"[Download] ✗ Erro: {ex.Message}");
                Log($"[Download] StackTrace: {ex.StackTrace}");
                Log($"[Download] StackTrace: {ex.StackTrace}");
                return false;
            }
        }

        /// <summary>
        /// Verifica a integridade de um arquivo usando hash SHA256
        /// Compara o hash calculado com o hash esperado
        /// </summary>
        bool VerifySha256(string filePath, string expectedHex)
        {
            try
            {
                if (string.IsNullOrEmpty(expectedHex))
                {
                    Log($"[SHA256] ⚠ SHA256 não fornecido - pulando verificação");
                    return true;
                }
                
                Log($"[SHA256] Verificando integridade do arquivo...");
                Log($"[SHA256] Arquivo: {filePath}");
                Log($"[SHA256] SHA256 esperado: {expectedHex}");
                
                using var sha = SHA256.Create();
                using var fs = File.OpenRead(filePath);
                
                var hash = sha.ComputeHash(fs);
                var got = BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
                
                Log($"[SHA256] SHA256 calculado: {got}");
                
                if (got == expectedHex.ToLowerInvariant())
                {
                    Log($"[SHA256] ✓ Integridade verificada - arquivo íntegro!");
                    return true;
                }
                else
                {
                    Log($"[SHA256] ✗ ERRO: Integridade comprometida!");
                    Log($"[SHA256] O arquivo pode estar corrompido ou foi modificado");
                    return false;
                }
            }
            catch (Exception ex)
            {
                Log($"[SHA256] ✗ Erro ao verificar: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// Gera o conteúdo do script batch usado para auto-atualização do launcher
        /// Este script aguarda o launcher fechar, copia os novos arquivos e reinicia
        /// </summary>
        string MakeUpdaterBatContent()
        {
            Log($"[MakeBat] Gerando script de atualização...");
            return "@echo off\r\nsetlocal\r\nset PID=%1\r\nset TARGETDIR=%2\r\nset SOURCEDIR=%3\r\nset EXENAME=%4\r\nset BACKUP1=%TEMP%\\local.json.bak\r\nset BACKUP2=%TEMP%\\preferences.json.bak\r\necho [UPDATER] Aguardando processo %PID% terminar...\r\n:WAITLOOP\r\ntasklist /FI \"PID eq %PID%\" | findstr /I %PID% >nul\r\nif %ERRORLEVEL%==0 (\r\n    timeout /t 1 >nul\r\n    goto WAITLOOP\r\n)\r\necho [UPDATER] Processo terminado. Fazendo backup de local.json...\r\nif exist \"%TARGETDIR%\\local.json\" (\r\n    copy /Y \"%TARGETDIR%\\local.json\" \"%BACKUP1%\"\r\n    echo [UPDATER] Backup de local.json criado\r\n) else (\r\n    echo [UPDATER] AVISO: local.json nao existe para backup\r\n)\r\nif exist \"%TARGETDIR%\\preferences.json\" (\r\n    copy /Y \"%TARGETDIR%\\preferences.json\" \"%BACKUP2%\"\r\n    echo [UPDATER] Backup de preferences.json criado\r\n)\r\necho [UPDATER] Copiando arquivos novos...\r\nxcopy /Y /E /H /R /C \"%SOURCEDIR%\\*\" \"%TARGETDIR%\\\"\r\necho [UPDATER] Restaurando local.json...\r\nif exist \"%BACKUP1%\" (\r\n    copy /Y \"%BACKUP1%\" \"%TARGETDIR%\\local.json\"\r\n    echo [UPDATER] local.json restaurado\r\n) else (\r\n    echo [UPDATER] ERRO: Backup de local.json nao encontrado!\r\n)\r\nif exist \"%BACKUP2%\" (\r\n    copy /Y \"%BACKUP2%\" \"%TARGETDIR%\\preferences.json\"\r\n    echo [UPDATER] preferences.json restaurado\r\n)\r\necho [UPDATER] Iniciando launcher...\r\nstart \"\" \"%TARGETDIR%\\%EXENAME%\"\r\necho [UPDATER] Limpando arquivo updater...\r\ndel \"%~f0\"";
        }

        /// <summary>
        /// Atualiza o simulador se houver versão mais recente disponível
        /// Faz backup das preferências, baixa, verifica e extrai a nova versão
        /// </summary>
        async Task UpdateSimulator(RemoteVersions remote, LocalState local, string? token)
        {
            Log($"[UPDATE-SIMULATOR] Verificando necessidade de atualização...");
            Log($"[UPDATE-SIMULATOR] Versão Local: {local.SimulatorVersion}");
            Log($"[UPDATE-SIMULATOR] Versão Remota: {remote.Simulator.Version}");
            
            if (IsNewerVersion(remote.Simulator.Version, local.SimulatorVersion))
            {
                Log($"[UPDATE-SIMULATOR] ⚠ Simulador desatualizado!");
                Log($"[UPDATE-SIMULATOR]   Local:  {local.SimulatorVersion}");
                Log($"[UPDATE-SIMULATOR]   Remoto: {remote.Simulator.Version}");
                Log($"[UPDATE-SIMULATOR] Iniciando processo de atualização...");
                
                string prefsBackup = Path.Combine(TempDir, "preferences.json.bak");

                try
                {
                    // Fazer backup das preferências do usuário
                    if (File.Exists(PreferencesPath))
                    {
                        Log($"[UPDATE-SIMULATOR] Fazendo backup de preferências...");
                        Directory.CreateDirectory(Path.GetDirectoryName(prefsBackup)!);
                        File.Copy(PreferencesPath, prefsBackup, true);
                        Log($"[UPDATE-SIMULATOR] ✓ Backup criado: {prefsBackup}");
                    }
                    else
                    {
                        Log($"[UPDATE-SIMULATOR] ℹ Sem preferências para backup");
                    }

                    // Download do simulador
                    var zipTemp = Path.Combine(TempDir, $"ForkliftSim-{remote.Simulator.Version}.zip");
                    Log($"[UPDATE-SIMULATOR] Baixando simulador v{remote.Simulator.Version}...");
                    ReportStatus($"Baixando Simulador {remote.Simulator.Version}...", 65);
                    
                    bool ok = await DownloadReleaseAsset(remote.Simulator, token, zipTemp);
                    
                    if (!ok)
                    {
                        Log($"[UPDATE-SIMULATOR] ✗ Falha no download");
                        RestorePreferencesFromBackup(prefsBackup);
                        return;
                    }
                    
                    Log($"[UPDATE-SIMULATOR] ✓ Download concluído");
                    Log($"[UPDATE-SIMULATOR] Verificando integridade...");
                    
                    if (!VerifySha256(zipTemp, remote.Simulator.Sha256))
                    {
                        Log($"[UPDATE-SIMULATOR] ✗ Falha na verificação de integridade");
                        RestorePreferencesFromBackup(prefsBackup);
                        return;
                    }

                    Log($"[UPDATE-SIMULATOR] ✓ Integridade verificada");
                    Log($"[UPDATE-SIMULATOR] Extraindo arquivos...");
                    ReportStatus("Extraindo simulador...", 80);
                    
                    string buildTmp = Path.Combine(TempDir, "build_tmp");
                    if (Directory.Exists(buildTmp))
                    {
                        Log($"[UPDATE-SIMULATOR] Limpando pasta temporária...");
                        Directory.Delete(buildTmp, true);
                    }
                    
                    Directory.CreateDirectory(buildTmp);
                    ZipFile.ExtractToDirectory(zipTemp, buildTmp);
                    Log($"[UPDATE-SIMULATOR] ✓ Extração completa");

                    // Fazer backup da versão anterior
                    Log($"[UPDATE-SIMULATOR] Fazendo backup da versão anterior...");
                    string buildBackup = BuildDir + "_backup_" + DateTime.Now.ToString("yyyyMMddHHmmss");
                    
                    if (Directory.Exists(BuildDir))
                    {
                        Directory.Move(BuildDir, buildBackup);
                        Log($"[UPDATE-SIMULATOR] ✓ Backup criado: {buildBackup}");
                    }
                    
                    // Mover nova versão para pasta build
                    Log($"[UPDATE-SIMULATOR] Instalando nova versão...");
                    Directory.Move(buildTmp, BuildDir);
                    Log($"[UPDATE-SIMULATOR] ✓ Nova versão instalada");

                    // Restaurar preferências
                    RestorePreferencesFromBackup(prefsBackup);

                    // Atualizar controle de versão
                    Log($"[UPDATE-SIMULATOR] ═════════════════════════════════════");
                    Log($"[UPDATE-SIMULATOR] ATUALIZANDO CONTROLE DE VERSÃO");
                    Log($"[UPDATE-SIMULATOR] ═════════════════════════════════════");
                    Log($"[UPDATE-SIMULATOR] Versão ANTIGA no local.json: {local.SimulatorVersion}");
                    Log($"[UPDATE-SIMULATOR] Versão NOVA a ser salva: {remote.Simulator.Version}");
                    
                    local.SimulatorVersion = remote.Simulator.Version;
                    local.LastAccess = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                    
                    Log($"[UPDATE-SIMULATOR] Salvando no arquivo: {LocalStatePath}");
                    SaveLocalState(local);
                    
                    // Aguardar e verificar se foi salvo corretamente
                    System.Threading.Thread.Sleep(500);
                    Log($"[UPDATE-SIMULATOR] Verificando se foi salvo corretamente...");
                    
                    try
                    {
                        if (File.Exists(LocalStatePath))
                        {
                            var verifyJson = File.ReadAllText(LocalStatePath);
                            var verifyState = JsonSerializer.Deserialize<LocalState>(verifyJson);
                            
                            if (verifyState?.SimulatorVersion == remote.Simulator.Version)
                            {
                                Log($"[UPDATE-SIMULATOR] ✓ CONFIRMADO: SimulatorVersion salvo corretamente no local.json!");
                                Log($"[UPDATE-SIMULATOR]   Versão confirmada: {verifyState.SimulatorVersion}");
                            }
                            else
                            {
                                Log($"[UPDATE-SIMULATOR] ✗ ERRO: Versão no arquivo não corresponde!");
                                Log($"[UPDATE-SIMULATOR]   Esperado: {remote.Simulator.Version}");
                                Log($"[UPDATE-SIMULATOR]   No arquivo: {verifyState?.SimulatorVersion}");
                                Log($"[UPDATE-SIMULATOR]   Tentando salvar novamente...");
                                
                                // Tentar salvar novamente
                                local.SimulatorVersion = remote.Simulator.Version;
                                SaveLocalState(local);
                                System.Threading.Thread.Sleep(200);
                                
                                // Verificar novamente
                                var reVerifyJson = File.ReadAllText(LocalStatePath);
                                var reVerifyState = JsonSerializer.Deserialize<LocalState>(reVerifyJson);
                                
                                if (reVerifyState?.SimulatorVersion == remote.Simulator.Version)
                                {
                                    Log($"[UPDATE-SIMULATOR] ✓ Segunda tentativa: Salvo com sucesso!");
                                }
                                else
                                {
                                    Log($"[UPDATE-SIMULATOR] ✗ FALHA CRÍTICA: Não foi possível salvar a versão!");
                                }
                            }
                        }
                        else
                        {
                            Log($"[UPDATE-SIMULATOR] ✗ ERRO CRÍTICO: local.json não existe após SaveLocalState!");
                        }
                    }
                    catch (Exception exVerify)
                    {
                        Log($"[UPDATE-SIMULATOR] ⚠ Erro ao verificar salvamento: {exVerify.Message}");
                    }
                    
                    Log($"[UPDATE-SIMULATOR] ✓ Atualização do simulador concluída com sucesso!");
                }
                catch (Exception ex)
                {
                    Log($"[UPDATE-SIMULATOR] ✗ ERRO durante atualização:");
                    Log($"[UPDATE-SIMULATOR] Tipo: {ex.GetType().Name}");
                    Log($"[UPDATE-SIMULATOR] Mensagem: {ex.Message}");
                    Log($"[UPDATE-SIMULATOR] StackTrace: {ex.StackTrace}");
                    Log($"[UPDATE-SIMULATOR] Restaurando preferências...");
                    RestorePreferencesFromBackup(prefsBackup);
                }
            }
            else
            {
                Log($"[UPDATE-SIMULATOR] ✓ Simulador já está na versão mais recente ({local.SimulatorVersion})");
                
                // Verificar se o arquivo realmente existe e está correto
                Log($"[UPDATE-SIMULATOR] Verificando se a versão no local.json está correta...");
                
                try
                {
                    if (File.Exists(LocalStatePath))
                    {
                        var verifyJson = File.ReadAllText(LocalStatePath);
                        var verifyState = JsonSerializer.Deserialize<LocalState>(verifyJson);
                        
                        if (verifyState?.SimulatorVersion != remote.Simulator.Version)
                        {
                            Log($"[UPDATE-SIMULATOR] ⚠ INCONSISTÊNCIA DETECTADA!");
                            Log($"[UPDATE-SIMULATOR]   Esperado no local.json: {remote.Simulator.Version}");
                            Log($"[UPDATE-SIMULATOR]   Encontrado no local.json: {verifyState?.SimulatorVersion}");
                            Log($"[UPDATE-SIMULATOR]   Corrigindo local.json...");
                            
                            local.SimulatorVersion = remote.Simulator.Version;
                            SaveLocalState(local);
                            
                            System.Threading.Thread.Sleep(200);
                            var reCheck = File.ReadAllText(LocalStatePath);
                            var reCheckState = JsonSerializer.Deserialize<LocalState>(reCheck);
                            
                            if (reCheckState?.SimulatorVersion == remote.Simulator.Version)
                            {
                                Log($"[UPDATE-SIMULATOR] ✓ Correção aplicada com sucesso!");
                            }
                            else
                            {
                                Log($"[UPDATE-SIMULATOR] ✗ Falha ao corrigir o local.json");
                            }
                        }
                        else
                        {
                            Log($"[UPDATE-SIMULATOR] ✓ Versão no local.json está correta");
                        }
                    }
                    else
                    {
                        Log($"[UPDATE-SIMULATOR] ⚠ local.json não existe! Criando...");
                        local.SimulatorVersion = remote.Simulator.Version;
                        SaveLocalState(local);
                    }
                }
                catch (Exception exCheck)
                {
                    Log($"[UPDATE-SIMULATOR] ⚠ Erro ao verificar local.json: {exCheck.Message}");
                }
            }
        }

        /// <summary>
        /// Inicia o executável do simulador
        /// Procura o executável na pasta build e o executa
        /// </summary>
        void StartSimulator()
        {
            try
            {
                Log($"[START] Procurando executável do simulador...");
                Log($"[START] Pasta de busca: {BuildDir}");
                
                string? simExe = FindSimulatorExe(BuildDir);
                
                if (string.IsNullOrEmpty(simExe))
                {
                    Log($"[START] ✗ Executável do simulador não encontrado em {BuildDir}");
                    Log($"[START] Verifique se a atualização foi concluída corretamente");
                    return;
                }

                Log($"[START] ✓ Executável encontrado: {simExe}");
                Log($"[START] Iniciando simulador...");
                
                Process.Start(new ProcessStartInfo
                {
                    FileName = simExe,
                    WorkingDirectory = Path.GetDirectoryName(simExe) ?? BaseDir
                });
                
                Log($"[START] ✓ Simulador iniciado com sucesso!");
            }
            catch (Exception ex)
            {
                Log($"[START] ✗ Erro ao iniciar simulador:");
                Log($"[START] Tipo: {ex.GetType().Name}");
                Log($"[START] Mensagem: {ex.Message}");
                Log($"[START] StackTrace: {ex.StackTrace}");
            }
        }

        /// <summary>
        /// Procura o executável do simulador na pasta build
        /// Se não encontrar, procura em backups anteriores
        /// </summary>
        /// <param name="root">Pasta raiz onde procurar</param>
        /// <returns>Caminho completo do executável ou null se não encontrado</returns>
        string? FindSimulatorExe(string root)
        {
            var exeName = "Forklift_Sim_5_1.exe";
            Log($"[FindExe] Procurando por: {exeName}");
            Log($"[FindExe] Raiz de busca: {root}");
            
            // Busca recursiva na pasta build
            var files = Directory.GetFiles(root, exeName, SearchOption.AllDirectories);
            if (files.Length > 0)
            {
                Log($"[FindExe] ✓ Encontrado em: {files[0]}");
                return files[0];
            }

            // Busca na raiz direta
            string rootExe = Path.Combine(root, exeName);
            if (File.Exists(rootExe))
            {
                Log($"[FindExe] ✓ Encontrado na raiz: {rootExe}");
                return rootExe;
            }

            // Se não encontrar, procurar em backups anteriores
            Log($"[FindExe] ⚠ Não encontrado em build, procurando em backups...");
            var parent = Path.GetDirectoryName(root)!;
            var backups = Directory.GetDirectories(parent, "build_backup_*");
            
            if (backups.Length > 0)
            {
                Log($"[FindExe] Encontrados {backups.Length} backups");
                Array.Sort(backups);
                Array.Reverse(backups); // Mais recente primeiro
                
                foreach (var backup in backups)
                {
                    Log($"[FindExe] Procurando em backup: {Path.GetFileName(backup)}");
                    var backupFiles = Directory.GetFiles(backup, exeName, SearchOption.AllDirectories);
                    
                    if (backupFiles.Length > 0)
                    {
                        Log($"[FindExe] ✓ Encontrado em backup: {backupFiles[0]}");
                        return backupFiles[0];
                    }
                }
            }

            Log($"[FindExe] ✗ Executável '{exeName}' não encontrado em build ou backups");
            return null;
        }

        #endregion
    }
}
