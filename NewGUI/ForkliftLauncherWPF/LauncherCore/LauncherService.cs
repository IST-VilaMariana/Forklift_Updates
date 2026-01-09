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
    public interface ILauncherProgress
    {
        void ReportStatus(string message, int percent);
        void Log(string message);
    }

    public class LauncherService
    {
        private readonly ILauncherProgress _progress;
        public LauncherService(ILauncherProgress progress)
        {
            _progress = progress;
        }

        // === CONFIGURAÇÃO ===
        const string OWNER = "IST-VilaMariana";
        const string REPO = "Forklift_Updates";
        const string VERSION_JSON_URL_API = $"https://api.github.com/repos/{OWNER}/{REPO}/contents/version.json?ref=main";

        static readonly string BaseDir = AppDomain.CurrentDomain.BaseDirectory;
        static readonly string AppDir = BaseDir;
        static readonly string BuildDir = Path.Combine(BaseDir, "build");
        static readonly string TempDir = Path.Combine(BaseDir, "temp");
        static readonly string LocalStatePath = Path.Combine(BaseDir, "local.json");
        static readonly string LogsDir = Path.Combine(BaseDir, "logs");
        static readonly string LogPath = Path.Combine(LogsDir, "launcher.log");
        static readonly string UpdaterBatName = "updater.bat";
        static readonly string ConfigPath = Path.Combine(BaseDir, "cfg.bin");
        static readonly string PreferencesPath = Path.Combine(BaseDir, "preferences.json");

        public async Task<int> RunLauncherFlowAsync()
        {
            try
            {
                Directory.CreateDirectory(AppDir);
                Directory.CreateDirectory(TempDir);
                Directory.CreateDirectory(LogsDir);
                Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath)!);

                Log("Launcher start");
                Log($"[Diagnóstico] BaseDir: {BaseDir}");
                Log($"[Diagnóstico] LocalStatePath: {LocalStatePath}");
                
                // Testar permissões de escrita no BaseDir
                try
                {
                    string testFile = Path.Combine(BaseDir, "write_test.tmp");
                    File.WriteAllText(testFile, "test");
                    File.Delete(testFile);
                    Log("[Diagnóstico] Permissões de escrita no BaseDir: OK");
                }
                catch (Exception ex)
                {
                    Log($"[Diagnóstico] ERRO: Sem permissões de escrita no BaseDir! {ex.Message}");
                    Log("[Diagnóstico] O launcher pode precisar ser executado como Administrador ou instalado em outra pasta.");
                }
                
                ReportStatus("Lendo token do key.txt...", 5);
                var token = GetSavedToken();
                if (string.IsNullOrEmpty(token))
                {
                    Log("ATENÇÃO: Nenhum token configurado. Coloque o token no arquivo key.txt na mesma pasta do Launcher.");
                }

                ReportStatus("Lendo local.json...", 10);
                var local = LoadLocalState();
                
                // Incrementar contador de acessos e salvar
                try
                {
                    local.AccessCount++;
                    local.LastAccess = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                    Log($"[Main] Incrementando AccessCount para {local.AccessCount}, LastAccess={local.LastAccess}");
                    SaveLocalState(local);
                    Log($"[Main] AccessCount salvo com sucesso");
                }
                catch (Exception exAccess)
                {
                    Log($"[Main] Erro ao incrementar/salvar AccessCount: {exAccess.Message}");
                    // Não bloquear execução por causa disso
                }
                
                ReportStatus("Buscando version.json remoto...", 20);
                var remote = await FetchRemoteVersions(token);
                if (remote == null)
                {
                    Log("Não foi possível obter version.json remoto.");
                    return 1;
                }

                // 1) Auto-update do Launcher (agora usando .zip)
                if (IsNewerVersion(remote.Launcher.Version, local.LauncherVersion))
                {
                    Log($"Launcher desatualizado: local={local.LauncherVersion} remote={remote.Launcher.Version}");
                    var newZip = Path.Combine(TempDir, $"Launcher-{remote.Launcher.Version}.zip");
                    bool ok = await DownloadReleaseAsset(remote.Launcher, token, newZip);
                    if (ok && VerifySha256(newZip, remote.Launcher.Sha256))
                    {
                        Log("Launcher zip baixado e verificado. Preparando auto-update...");
                        // Extrair o zip para uma pasta temporária
                        string extractDir = Path.Combine(TempDir, $"launcher_extract_{remote.Launcher.Version}");
                        if (Directory.Exists(extractDir)) Directory.Delete(extractDir, true);
                        Log($"[AutoUpdate] Extraindo zip para: {extractDir}");
                        System.IO.Compression.ZipFile.ExtractToDirectory(newZip, extractDir);
                        Log($"[AutoUpdate] Extração completa. Listando arquivos extraídos:");
                        
                        // Listar toda a estrutura extraída
                        var allFiles = Directory.GetFiles(extractDir, "*.*", SearchOption.AllDirectories);
                        foreach (var file in allFiles)
                        {
                            Log($"[AutoUpdate] Arquivo: {file.Replace(extractDir, "").TrimStart('\\')}");
                        }
                        
                        // Encontrar o novo exe dentro do zip extraído
                        string exeName = Path.GetFileName(Process.GetCurrentProcess().MainModule!.FileName!);
                        Log($"[AutoUpdate] Procurando por executável: {exeName}");
                        
                        string? newExe = Directory.GetFiles(extractDir, exeName, SearchOption.AllDirectories).FirstOrDefault();
                        if (string.IsNullOrEmpty(newExe))
                        {
                            Log($"[AutoUpdate] ERRO: Novo executável {exeName} não encontrado no zip extraído.");
                            Log($"[AutoUpdate] Tentando procurar por qualquer .exe...");
                            var anyExe = Directory.GetFiles(extractDir, "*.exe", SearchOption.AllDirectories).ToArray();
                            if (anyExe.Length > 0)
                            {
                                Log($"[AutoUpdate] Executáveis encontrados:");
                                foreach (var exe in anyExe)
                                {
                                    Log($"[AutoUpdate]   - {Path.GetFileName(exe)}");
                                }
                                // Usar o primeiro .exe encontrado
                                newExe = anyExe[0];
                                Log($"[AutoUpdate] Usando: {newExe}");
                                exeName = Path.GetFileName(newExe);
                            }
                            else
                            {
                                Log($"[AutoUpdate] ERRO CRÍTICO: Nenhum executável encontrado no zip!");
                                return 1;
                            }
                        }
                        else
                        {
                            Log($"[AutoUpdate] Executável encontrado: {newExe}");
                        }
                        // Atualiza local.json com a nova versão ANTES de sair
                        Log($"========================================");
                        Log($"[AutoUpdate] >>> INICIANDO ATUALIZAÇÃO DE LOCAL.JSON <<<");
                        Log($"[AutoUpdate] Versão ANTES: LauncherVersion={local.LauncherVersion}");
                        Log($"[AutoUpdate] Versão REMOTA: {remote.Launcher.Version}");
                        Log($"[AutoUpdate] Atualizando local.json...");
                        
                        local.LauncherVersion = remote.Launcher.Version;
                        local.AccessCount++; // Incrementar para registrar esta atualização
                        local.LastAccess = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                        
                        Log($"[AutoUpdate] Versão DEPOIS: LauncherVersion={local.LauncherVersion}");
                        Log($"[AutoUpdate] Chamando SaveLocalState...");
                        SaveLocalState(local);
                        Log($"[AutoUpdate] SaveLocalState retornou.");
                        
                        // Aguardar um pouco para garantir que o arquivo foi escrito no disco
                        System.Threading.Thread.Sleep(500);
                        Log($"[AutoUpdate] Sleep concluído. Verificando se arquivo foi salvo...");
                        
                        // Verificar se realmente foi salvo
                        try
                        {
                            if (File.Exists(LocalStatePath))
                            {
                                var verifyJson = File.ReadAllText(LocalStatePath);
                                var verifyState = JsonSerializer.Deserialize<LocalState>(verifyJson);
                                Log($"[AutoUpdate] Verificação FINAL: LauncherVersion no arquivo = {verifyState?.LauncherVersion}");
                                if (verifyState?.LauncherVersion == remote.Launcher.Version)
                                {
                                    Log($"[AutoUpdate] >>> CONFIRMAÇÃO: local.json FOI ATUALIZADO CORRETAMENTE! <<<");
                                }
                                else
                                {
                                    Log($"[AutoUpdate] >>> ERRO: local.json NÃO FOI ATUALIZADO! Valor esperado: {remote.Launcher.Version}, Valor no arquivo: {verifyState?.LauncherVersion} <<<");
                                }
                            }
                            else
                            {
                                Log($"[AutoUpdate] >>> ERRO CRÍTICO: local.json NÃO EXISTE! <<<");
                            }
                        }
                        catch (Exception exVerify)
                        {
                            Log($"[AutoUpdate] Erro ao verificar local.json: {exVerify.Message}");
                        }
                        
                        Log($"[AutoUpdate] local.json atualizado. Preparando para sair e executar updater.bat...");
                        Log($"========================================");
                        
                        // A pasta fonte deve ser onde o executável está (não o extractDir raiz)
                        string sourceDir = Path.GetDirectoryName(newExe)!;
                        Log($"[AutoUpdate] Pasta fonte dos arquivos: {sourceDir}");
                        Log($"[AutoUpdate] Executável: {exeName}");
                        Log($"[AutoUpdate] Destino: {AppDir}");
                        
                        string batPath = Path.Combine(TempDir, UpdaterBatName);
                        File.WriteAllText(batPath, MakeUpdaterBatContent());
                        Log($"[AutoUpdate] updater.bat criado em: {batPath}");
                        
                        ProcessStartInfo psi = new ProcessStartInfo
                        {
                            FileName = batPath,
                            Arguments = $"{Process.GetCurrentProcess().Id} \"{AppDir}\" \"{sourceDir}\" \"{exeName}\"",
                            CreateNoWindow = true,
                            UseShellExecute = false
                        };
                        Log($"[AutoUpdate] Argumentos do updater: PID={Process.GetCurrentProcess().Id} TARGET={AppDir} SOURCE={sourceDir} EXE={exeName}");
                        Process.Start(psi);
                        Log("Chamei o updater e vou sair para permitir a troca dos arquivos do launcher.");
                        return 0;
                    }
                    else
                    {
                        Log("Falha na verificação do novo launcher. Abortando auto-update.");
                    }
                }

                // 2) Atualização do Simulador
                ReportStatus("Verificando simulador...", 40);
                await UpdateSimulator(remote, local, token);

                // 3) Start Simulator
                ReportStatus("Iniciando simulador...", 90);
                StartSimulator();

                ReportStatus("Processo concluído.", 100);
                return 0;
            }
            catch (Exception ex)
            {
                Log("========================================");
                Log("ERRO CRÍTICO NO LAUNCHER");
                Log($"Tipo: {ex.GetType().Name}");
                Log($"Mensagem: {ex.Message}");
                Log($"StackTrace: {ex.StackTrace}");
                if (ex.InnerException != null)
                {
                    Log($"InnerException: {ex.InnerException.Message}");
                    Log($"InnerException StackTrace: {ex.InnerException.StackTrace}");
                }
                Log("========================================");
                ReportStatus("Erro crítico. Verifique o log.", 0);
                return 1;
            }
        }

        #region Helpers

        void Log(string message)
        {
            string timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff");
            string logMessage = $"[{timestamp}] {message}";
            
            // Sempre escrever em arquivo
            try
            {
                Directory.CreateDirectory(LogsDir);
                File.AppendAllText(LogPath, logMessage + Environment.NewLine);
            }
            catch (Exception ex)
            {
                // Se falhar, tentar em temp
                try
                {
                    string tempLog = Path.Combine(Path.GetTempPath(), "forklift_launcher.log");
                    File.AppendAllText(tempLog, $"[FALLBACK] {logMessage} | Erro original: {ex.Message}" + Environment.NewLine);
                }
                catch
                {
                    // Ignorar se falhar completamente
                }
            }
            
            // Também reportar para a UI
            try
            {
                _progress?.Log(message);
            }
            catch
            {
                // Ignorar se _progress falhar
            }
        }
        
        void ReportStatus(string message, int percent) => _progress.ReportStatus(message, percent);

        class LocalState
        {
            public string LauncherVersion { get; set; } = "0.0.0";
            public string SimulatorVersion { get; set; } = "0.0.0";
            public int AccessCount { get; set; } = 0;
            public string LastAccess { get; set; } = "";
        }

        class RemoteVersions
        {
            public RemoteEntry Launcher { get; set; } = new();
            public RemoteEntry Simulator { get; set; } = new();
        }

        class RemoteEntry
        {
            public string Version { get; set; } = "0.0.0";
            public string ReleaseTag { get; set; } = "";
            public string AssetName { get; set; } = "";
            public string Sha256 { get; set; } = "";
            public string Tag { get; set; } = "";
        }

        LocalState LoadLocalState()
        {
            try
            {
                Log($"[LoadLocalState] Tentando ler de: {LocalStatePath}");
                if (!File.Exists(LocalStatePath))
                {
                    Log("[LoadLocalState] Arquivo não existe. Criando novo com versões 0.0.0");
                    var def = new LocalState();
                    SaveLocalState(def);
                    return def;
                }
                var json = File.ReadAllText(LocalStatePath);
                Log($"[LoadLocalState] Conteúdo lido: {json}");
                var state = JsonSerializer.Deserialize<LocalState>(json) ?? new LocalState();
                Log($"[LoadLocalState] LauncherVersion={state.LauncherVersion}, SimulatorVersion={state.SimulatorVersion}, AccessCount={state.AccessCount}");
                return state;
            }
            catch (Exception ex)
            {
                Log("[LoadLocalState] Erro ao ler local.json: " + ex.Message);
                return new LocalState();
            }
        }

        void SaveLocalState(LocalState s)
        {
            try
            {
                Log($"[SaveLocalState] >>> INICIO DA OPERAÇÃO <<<");
                Log($"[SaveLocalState] Tentando salvar em: {LocalStatePath}");
                Log($"[SaveLocalState] LauncherVersion={s.LauncherVersion}, SimulatorVersion={s.SimulatorVersion}, AccessCount={s.AccessCount}, LastAccess={s.LastAccess}");
                Directory.CreateDirectory(Path.GetDirectoryName(LocalStatePath)!);
                var json = JsonSerializer.Serialize(s, new JsonSerializerOptions { WriteIndented = true });
                Log($"[SaveLocalState] JSON a ser escrito: {json}");
                
                // Usar FileStream com flush explícito
                using (FileStream fs = new FileStream(LocalStatePath, FileMode.Create, FileAccess.Write, FileShare.None))
                using (StreamWriter sw = new StreamWriter(fs, Encoding.UTF8))
                {
                    sw.Write(json);
                    sw.Flush();
                    fs.Flush(true); // flush com commit no disco
                    Log($"[SaveLocalState] FileStream escrito e flush executado");
                }
                
                Log($"[SaveLocalState] Arquivo escrito com sucesso em: {LocalStatePath}");
                // Verificar se foi realmente escrito
                if (File.Exists(LocalStatePath))
                {
                    var verify = File.ReadAllText(LocalStatePath);
                    Log($"[SaveLocalState] Verificação - arquivo existe e contém: {verify}");
                    
                    // Double-check: deserializar e comparar
                    try
                    {
                        var verifyState = JsonSerializer.Deserialize<LocalState>(verify);
                        if (verifyState?.AccessCount == s.AccessCount && verifyState?.LauncherVersion == s.LauncherVersion)
                        {
                            Log($"[SaveLocalState] >>> SUCESSO CONFIRMADO - Dados correspondem! <<<");
                        }
                        else
                        {
                            Log($"[SaveLocalState] AVISO: Dados não correspondem após escrita!");
                        }
                    }
                    catch (Exception ex)
                    {
                        Log($"[SaveLocalState] Erro ao verificar deserialização: {ex.Message}");
                    }
                }
                else
                {
                    Log($"[SaveLocalState] >>> ERRO CRITICO: Arquivo não encontrado após escrita! <<<");
                }
            }
            catch (UnauthorizedAccessException ex)
            {
                Log($"[SaveLocalState] UnauthorizedAccessException: {ex.Message}");
                string fallbackPath = Path.Combine(TempDir, "local.json");
                try
                {
                    Log($"[SaveLocalState] Tentando fallback em: {fallbackPath}");
                    var json = JsonSerializer.Serialize(s, new JsonSerializerOptions { WriteIndented = true });
                    File.WriteAllText(fallbackPath, json);
                    Log($"[SaveLocalState] Permissão negada para salvar em AppDir. local.json salvo temporariamente em: {fallbackPath}");
                    Log($"[SaveLocalState] ATENÇÃO: Próxima execução do launcher lerá de {LocalStatePath}, não do fallback!");
                }
                catch (Exception ex2)
                {
                    Log($"[SaveLocalState] Falha crítica ao salvar local.json no fallback: {ex2.Message}");
                }
            }
            catch (Exception ex)
            {
                Log($"[SaveLocalState] >>> ERRO INESPERADO <<<");
                Log($"[SaveLocalState] Tipo: {ex.GetType().Name}");
                Log($"[SaveLocalState] Mensagem: {ex.Message}");
                Log($"[SaveLocalState] StackTrace: {ex.StackTrace}");
            }
        }

        bool IsNewerVersion(string remote, string local)
        {
            try
            {
                Version rv = new Version(remote);
                Version lv = new Version(local);
                return rv > lv;
            }
            catch
            {
                return remote != local;
            }
        }

        string? GetSavedToken()
        {
            try
            {
                string keyPath = Path.Combine(BaseDir, "key.txt");
                if (!File.Exists(keyPath)) return null;
                return File.ReadAllText(keyPath).Trim();
            }
            catch (Exception ex)
            {
                Log("Falha ao ler token (key.txt): " + ex.Message);
                return null;
            }
        }

        void RestorePreferencesFromBackup(string prefsBackup)
        {
            try
            {
                if (File.Exists(prefsBackup))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(PreferencesPath)!);
                    File.Copy(prefsBackup, PreferencesPath, true);
                    Log("Preferences restaurado do backup.");
                }
            }
            catch (Exception ex)
            {
                Log("Erro ao restaurar preferences: " + ex.Message);
            }
        }

        async Task<RemoteVersions?> FetchRemoteVersions(string? token)
        {
            try
            {
                using var http = new HttpClient();
                http.DefaultRequestHeaders.UserAgent.ParseAdd("ForkliftLauncher/1.0");
                if (!string.IsNullOrEmpty(token))
                {
                    http.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
                }
                Log("Buscando version.json remoto via GitHub API...");
                var resp = await http.GetAsync(VERSION_JSON_URL_API);
                if (!resp.IsSuccessStatusCode)
                {
                    Log($"Falha ao buscar version.json: {resp.StatusCode}");
                    return null;
                }
                var body = await resp.Content.ReadAsStringAsync();
                using JsonDocument doc = JsonDocument.Parse(body);
                if (!doc.RootElement.TryGetProperty("content", out var contentElm))
                {
                    Log("Resposta inesperada da API do GitHub (conteúdo não encontrado).");
                    return null;
                }
                string base64 = contentElm.GetString()!.Replace("\n", "");
                string json = Encoding.UTF8.GetString(Convert.FromBase64String(base64));
                Log("version.json lido do repo.");

                var root = JsonSerializer.Deserialize<JsonElement>(json);
                var r = new RemoteVersions();
                if (root.TryGetProperty("launcher", out var l))
                {
                    r.Launcher.Version = l.GetProperty("version").GetString() ?? r.Launcher.Version;
                    if (l.TryGetProperty("asset", out var a)) r.Launcher.AssetName = a.GetString() ?? "";
                    if (l.TryGetProperty("sha256", out var s)) r.Launcher.Sha256 = s.GetString() ?? "";
                    if (l.TryGetProperty("tag", out var t)) r.Launcher.Tag = t.GetString() ?? "";
                }
                if (root.TryGetProperty("simulator", out var s2))
                {
                    r.Simulator.Version = s2.GetProperty("version").GetString() ?? r.Simulator.Version;
                    if (s2.TryGetProperty("asset", out var a2)) r.Simulator.AssetName = a2.GetString() ?? "";
                    if (s2.TryGetProperty("sha256", out var s3)) r.Simulator.Sha256 = s3.GetString() ?? "";
                    if (s2.TryGetProperty("tag", out var t2)) r.Simulator.Tag = t2.GetString() ?? "";
                }
                return r;
            }
            catch (Exception ex)
            {
                Log("Erro em FetchRemoteVersions: " + ex.Message);
                return null;
            }
        }

        async Task<bool> DownloadReleaseAsset(RemoteEntry entry, string? token, string outPath)
        {
            try
            {
                using var http = new HttpClient();
                http.DefaultRequestHeaders.UserAgent.ParseAdd("ForkliftLauncher/1.0");
                if (!string.IsNullOrEmpty(token))
                {
                    http.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
                }

                string relUrl = $"https://api.github.com/repos/{OWNER}/{REPO}/releases/tags/{entry.Tag}";
                Log($"Buscando release {entry.Tag} para encontrar o asset {entry.AssetName}...");
                var relResp = await http.GetAsync(relUrl);
                if (!relResp.IsSuccessStatusCode)
                {
                    Log($"Falha ao buscar release info: {relResp.StatusCode}");
                    return false;
                }

                var relBody = await relResp.Content.ReadAsStringAsync();
                using var relDoc = JsonDocument.Parse(relBody);
                var assets = relDoc.RootElement.GetProperty("assets");
                string? assetUrl = null;
                foreach (var a in assets.EnumerateArray())
                {
                    var name = a.GetProperty("name").GetString();
                    if (string.Equals(name, entry.AssetName, StringComparison.OrdinalIgnoreCase))
                    {
                        assetUrl = a.GetProperty("url").GetString();
                        break;
                    }
                }
                if (assetUrl == null)
                {
                    Log("Asset não encontrado na release.");
                    return false;
                }

                Log($"Baixando asset via API: {assetUrl}");
                var request = new HttpRequestMessage(HttpMethod.Get, assetUrl);
                request.Headers.Add("Accept", "application/octet-stream");
                if (!string.IsNullOrEmpty(token)) request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
                using var resp = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
                if (!resp.IsSuccessStatusCode)
                {
                    Log($"Falha ao baixar asset: {resp.StatusCode}");
                    return false;
                }

                using var stream = await resp.Content.ReadAsStreamAsync();
                using var fs = new FileStream(outPath, FileMode.Create, FileAccess.Write, FileShare.None);
                var buffer = new byte[81920];
                long totalRead = 0;
                var total = resp.Content.Headers.ContentLength ?? -1L;
                int read;
                while ((read = await stream.ReadAsync(buffer, 0, buffer.Length)) > 0)
                {
                    await fs.WriteAsync(buffer, 0, read);
                    totalRead += read;
                    if (total > 0)
                    {
                        double p = (double)totalRead / total * 100.0;
                        ReportStatus($"Baixando... {p:F1}%", 60);
                    }
                }
                Log($"Download completo: {outPath}");
                return true;
            }
            catch (Exception ex)
            {
                Log("Erro em DownloadReleaseAsset: " + ex.Message);
                return false;
            }
        }

        bool VerifySha256(string filePath, string expectedHex)
        {
            try
            {
                if (string.IsNullOrEmpty(expectedHex)) return true;
                using var sha = SHA256.Create();
                using var fs = File.OpenRead(filePath);
                var hash = sha.ComputeHash(fs);
                var got = BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
                if (got == expectedHex.ToLowerInvariant())
                {
                    Log("SHA256 OK.");
                    return true;
                }
                else
                {
                    Log($"SHA256 mismatch: expected={expectedHex} got={got}");
                    return false;
                }
            }
            catch (Exception ex)
            {
                Log("Erro ao verificar SHA256: " + ex.Message);
                return false;
            }
        }

        // Novo updater.bat: copia todos os arquivos da pasta extraída para a pasta do launcher
        string MakeUpdaterBatContent()
        {
            return "@echo off\r\nsetlocal\r\nset PID=%1\r\nset TARGETDIR=%2\r\nset SOURCEDIR=%3\r\nset EXENAME=%4\r\nset BACKUP1=%TEMP%\\local.json.bak\r\nset BACKUP2=%TEMP%\\preferences.json.bak\r\necho [UPDATER] Aguardando processo %PID% terminar...\r\n:WAITLOOP\r\ntasklist /FI \"PID eq %PID%\" | findstr /I %PID% >nul\r\nif %ERRORLEVEL%==0 (\r\n    timeout /t 1 >nul\r\n    goto WAITLOOP\r\n)\r\necho [UPDATER] Processo terminado. Fazendo backup de local.json...\r\nif exist \"%TARGETDIR%\\local.json\" (\r\n    copy /Y \"%TARGETDIR%\\local.json\" \"%BACKUP1%\"\r\n    echo [UPDATER] Backup de local.json criado\r\n) else (\r\n    echo [UPDATER] AVISO: local.json nao existe para backup\r\n)\r\nif exist \"%TARGETDIR%\\preferences.json\" (\r\n    copy /Y \"%TARGETDIR%\\preferences.json\" \"%BACKUP2%\"\r\n    echo [UPDATER] Backup de preferences.json criado\r\n)\r\necho [UPDATER] Copiando arquivos novos...\r\nxcopy /Y /E /H /R /C \"%SOURCEDIR%\\*\" \"%TARGETDIR%\\\"\r\necho [UPDATER] Restaurando local.json...\r\nif exist \"%BACKUP1%\" (\r\n    copy /Y \"%BACKUP1%\" \"%TARGETDIR%\\local.json\"\r\n    echo [UPDATER] local.json restaurado\r\n) else (\r\n    echo [UPDATER] ERRO: Backup de local.json nao encontrado!\r\n)\r\nif exist \"%BACKUP2%\" (\r\n    copy /Y \"%BACKUP2%\" \"%TARGETDIR%\\preferences.json\"\r\n    echo [UPDATER] preferences.json restaurado\r\n)\r\necho [UPDATER] Iniciando launcher...\r\nstart \"\" \"%TARGETDIR%\\%EXENAME%\"\r\necho [UPDATER] Limpando arquivo updater...\r\ndel \"%~f0\"";
        }

        async Task UpdateSimulator(RemoteVersions remote, LocalState local, string? token)
        {
            if (IsNewerVersion(remote.Simulator.Version, local.SimulatorVersion))
            {
                Log($"Simulador desatualizado: local={local.SimulatorVersion}, remoto={remote.Simulator.Version}");
                string prefsBackup = Path.Combine(TempDir, "preferences.json.bak");

                try
                {
                    if (File.Exists(PreferencesPath))
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(prefsBackup)!);
                        File.Copy(PreferencesPath, prefsBackup, true);
                        Log("Backup de preferences feito.");
                    }

                    var zipTemp = Path.Combine(TempDir, $"ForkliftSim-{remote.Simulator.Version}.zip");
                    bool ok = await DownloadReleaseAsset(remote.Simulator, token, zipTemp);
                    if (!ok || !VerifySha256(zipTemp, remote.Simulator.Sha256))
                    {
                        Log("Falha no download/verificação do simulador.");
                        RestorePreferencesFromBackup(prefsBackup);
                        return;
                    }

                    Log("Zip verificado. Extraindo...");
                    string buildTmp = Path.Combine(TempDir, "build_tmp");
                    if (Directory.Exists(buildTmp)) Directory.Delete(buildTmp, true);
                    Directory.CreateDirectory(buildTmp);
                    ZipFile.ExtractToDirectory(zipTemp, buildTmp);
                    Log("Extração completa.");

                    string buildBackup = BuildDir + "_backup_" + DateTime.Now.ToString("yyyyMMddHHmmss");
                    if (Directory.Exists(BuildDir)) Directory.Move(BuildDir, buildBackup);
                    Directory.Move(buildTmp, BuildDir);
                    Log("Swap feito com sucesso.");

                    RestorePreferencesFromBackup(prefsBackup);

                    local.SimulatorVersion = remote.Simulator.Version;
                    SaveLocalState(local);
                    Log("local.json atualizado com sucesso.");
                    Log("Atualização do simulador concluída.");
                }
                catch (Exception ex)
                {
                    Log("Erro durante atualização do simulador: " + ex);
                    RestorePreferencesFromBackup(prefsBackup);
                }
            }
            else
            {
                Log("Simulador já atualizado.");
            }
        }

        void StartSimulator()
        {
            try
            {
                string? simExe = FindSimulatorExe(BuildDir);
                if (string.IsNullOrEmpty(simExe))
                {
                    Log($"Executável do simulador não encontrado em {BuildDir}");
                    return;
                }

                Log($"Iniciando simulador: {simExe}");
                Process.Start(new ProcessStartInfo
                {
                    FileName = simExe,
                    WorkingDirectory = Path.GetDirectoryName(simExe) ?? BaseDir
                });
            }
            catch (Exception ex)
            {
                Log("Falha ao iniciar o simulador: " + ex);
            }
        }

        string? FindSimulatorExe(string root)
        {
            var exeName = "Forklift_Sim_5_1.exe";
            var files = Directory.GetFiles(root, exeName, SearchOption.AllDirectories);
            if (files.Length > 0)
            {
                Log($"Executável encontrado em: {files[0]}");
                return files[0];
            }

            string rootExe = Path.Combine(root, exeName);
            if (File.Exists(rootExe))
            {
                Log($"Executável encontrado em: {rootExe}");
                return rootExe;
            }

            var parent = Path.GetDirectoryName(root)!;
            var backups = Directory.GetDirectories(parent, "build_backup_*");
            Array.Sort(backups);
            Array.Reverse(backups);
            foreach (var backup in backups)
            {
                var backupFiles = Directory.GetFiles(backup, exeName, SearchOption.AllDirectories);
                if (backupFiles.Length > 0)
                {
                    Log($"Executável encontrado em backup: {backupFiles[0]}");
                    return backupFiles[0];
                }
            }

            Log($"Nenhum executável {exeName} encontrado em build ou backups.");
            return null;
        }

        #endregion
    }
}
