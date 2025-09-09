using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.IO.Compression;
using System.Security.Cryptography;

internal class Program
{
    // === CONFIGURAÇÃO ===
    const string OWNER = "IST-VilaMariana";
    const string REPO = "Forklift_Updates";
    const string VERSION_JSON_URL_API = $"https://api.github.com/repos/{OWNER}/{REPO}/contents/version.json?ref=main";

    // Paths locais
    static readonly string AppDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ForkliftSim", "Launcher");
    static readonly string BuildDir = Path.Combine(@"C:\ForkliftSim", "build");
    static readonly string TempDir = Path.Combine(Path.GetTempPath(), "ForkliftSimLauncher");
    static readonly string LocalStatePath = Path.Combine(AppDir, "local.json");
    static readonly string LogsDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ForkliftSim", "logs");
    static readonly string LogPath = Path.Combine(LogsDir, "launcher.log");
    static readonly string UpdaterBatName = "updater.bat";
    
    // Paths adicionais
    static readonly string ConfigPath = Path.Combine(AppDir, "cfg.bin");
    static readonly string PreferencesPath = Path.Combine(AppDir, "preferences.json");

    static async Task<int> Main(string[] args)
    {
        try
        {
            // Criar pastas essenciais
            Directory.CreateDirectory(AppDir);
            Directory.CreateDirectory(TempDir);
            Directory.CreateDirectory(LogsDir);
            Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath)!);

            Log("Launcher start");

            var token = GetSavedToken();
            if (string.IsNullOrEmpty(token))
            {
                token = Environment.GetEnvironmentVariable("FORKLIFT_GITHUB_TOKEN") ?? "";
                if (string.IsNullOrEmpty(token))
                {
                    Log("ATENÇÃO: Nenhum token configurado. Configure token no arquivo cfg.bin (veja instruções).");
                }
                else
                {
                    SaveToken(token);
                }
            }

            var local = LoadLocalState();
            var remote = await FetchRemoteVersions(token);
            if (remote == null)
            {
                Log("Não foi possível obter version.json remoto.");
                return 1;
            }

            // === 1) Auto-update do Launcher ===
            if (IsNewerVersion(remote.Launcher.Version, local.LauncherVersion))
            {
                Log($"Launcher desatualizado: local={local.LauncherVersion} remote={remote.Launcher.Version}");
                var newExe = Path.Combine(TempDir, $"Launcher-{remote.Launcher.Version}.exe");
                bool ok = await DownloadReleaseAsset(remote.Launcher, token, newExe);
                if (ok && VerifySha256(newExe, remote.Launcher.Sha256))
                {
                    Log("Launcher baixado e verificado. Preparando auto-update...");
                    // Atualiza local.json com a nova versão ANTES de sair
                    local.LauncherVersion = remote.Launcher.Version;
                    SaveLocalState(local);

                    // Preparando updater.bat dentro do TempDir
                    string batPath = Path.Combine(TempDir, UpdaterBatName);
                    File.WriteAllText(batPath, MakeUpdaterBatContent());

                    // Chamada do updater
                    ProcessStartInfo psi = new ProcessStartInfo
                    {
                        FileName = batPath,
                        Arguments = $"{Process.GetCurrentProcess().Id} \"{Process.GetCurrentProcess().MainModule!.FileName!}\" \"{newExe}\"",
                        CreateNoWindow = true,
                        UseShellExecute = false
                    };
                    Process.Start(psi);
                    Log("Chamei o updater e vou sair para permitir a troca do exe.");

                    // Sai do launcher atual para o updater substituir o exe
                    return 0;
                }
                else
                {
                    Log("Falha na verificação do novo launcher. Abortando auto-update.");
                }
            }

            // === 2) Atualização do Simulador ===
            await UpdateSimulator(remote, local, token);

            // === 3) Start Simulator ===
            StartSimulator();

            return 0;
        }
        catch (Exception ex)
        {
            Log("Erro crítico: " + ex);
            return 1;
        }
    }

    #region Helpers

    static void Log(string message)
    {
        string line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}";
        Console.WriteLine(line);
        try
        {
            File.AppendAllText(LogPath, line + Environment.NewLine);
        }
        catch { }
    }

    class LocalState
    {
        public string LauncherVersion { get; set; } = "0.0.0";
        public string SimulatorVersion { get; set; } = "0.0.0";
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

    static LocalState LoadLocalState()
    {
        try
        {
            if (!File.Exists(LocalStatePath))
            {
                var def = new LocalState();
                SaveLocalState(def);
                return def;
            }
            var json = File.ReadAllText(LocalStatePath);
            return JsonSerializer.Deserialize<LocalState>(json) ?? new LocalState();
        }
        catch (Exception ex)
        {
            Log("Erro ao ler local.json: " + ex.Message);
            return new LocalState();
        }
    }

    static void SaveLocalState(LocalState s)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LocalStatePath)!);
            File.WriteAllText(LocalStatePath, JsonSerializer.Serialize(s, new JsonSerializerOptions { WriteIndented = true }));
            Log("local.json atualizado com sucesso em: " + LocalStatePath);
        }
        catch (UnauthorizedAccessException)
        {
            // fallback para TempDir
            string fallbackPath = Path.Combine(TempDir, "local.json");
            try
            {
                File.WriteAllText(fallbackPath, JsonSerializer.Serialize(s, new JsonSerializerOptions { WriteIndented = true }));
                Log($"Permissão negada para salvar em AppDir. local.json salvo temporariamente em: {fallbackPath}");
            }
            catch (Exception ex2)
            {
                Log("Falha crítica ao salvar local.json: " + ex2.Message);
            }
        }
    }

    static bool IsNewerVersion(string remote, string local)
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

    static string? GetSavedToken()
    {
        try
        {
            if (!File.Exists(ConfigPath)) return null;
            var encrypted = File.ReadAllBytes(ConfigPath);
            var decrypted = ProtectedData.Unprotect(encrypted, null, DataProtectionScope.LocalMachine);
            return Encoding.UTF8.GetString(decrypted);
        }
        catch (Exception ex)
        {
            Log("Falha ao ler token (cfg.bin): " + ex.Message);
            return null;
        }
    }

    static void SaveToken(string token)
    {
        try
        {
            var bytes = Encoding.UTF8.GetBytes(token);
            var encrypted = ProtectedData.Protect(bytes, null, DataProtectionScope.LocalMachine);
            Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath)!);
            File.WriteAllBytes(ConfigPath, encrypted);
            Log("Token salvo com sucesso.");
        }
        catch (Exception ex)
        {
            Log("Falha ao salvar token: " + ex.Message);
        }
    }

    static void RestorePreferencesFromBackup(string prefsBackup)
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

    static async Task<RemoteVersions?> FetchRemoteVersions(string? token)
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

    static async Task<bool> DownloadReleaseAsset(RemoteEntry entry, string? token, string outPath)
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
                    Log($"Baixando... {p:F1}%");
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

    static bool VerifySha256(string filePath, string expectedHex)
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

    static string MakeUpdaterBatContent()
    {
        return @"@echo off
setlocal
set PID=%1
set TARGET=%2
set NEW=%3
:WAITLOOP
tasklist /FI ""PID eq %PID%"" | findstr /I %PID% >nul
if %ERRORLEVEL%==0 (
    timeout /t 1 >nul
    goto WAITLOOP
)
move /Y ""%NEW%"" ""%TARGET%""
start """" ""%TARGET%""
del ""%~f0""";
    }

    // ===================== FUNÇÕES ESPECÍFICAS =====================
    static async Task UpdateSimulator(RemoteVersions remote, LocalState local, string? token)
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

    static void StartSimulator()
    {
        try
        {
            string simExe = FindSimulatorExe(BuildDir);
            if (simExe == null)
            {
                Log($"Executável do simulador não encontrado em {BuildDir}");
                return;
            }

            Log($"Iniciando simulador: {simExe}");
            Process.Start(new ProcessStartInfo
            {
                FileName = simExe,
                WorkingDirectory = Path.GetDirectoryName(simExe)
            });
        }
        catch (Exception ex)
        {
            Log("Falha ao iniciar o simulador: " + ex);
        }
    }

    // Procura recursivamente pelo ForkliftSim.exe dentro de BuildDir
    static string? FindSimulatorExe(string root)
    {
        // Procura ForkliftSim.exe em qualquer subdiretório recursivamente na build principal
        var exeName = "Forklift_Sim_5_1.exe";
        var files = Directory.GetFiles(root, exeName, SearchOption.AllDirectories);
        if (files.Length > 0)
        {
            Log($"Executável encontrado em: {files[0]}");
            return files[0];
        }

        // fallback: checa BuildDir raiz
        string rootExe = Path.Combine(root, exeName);
        if (File.Exists(rootExe))
        {
            Log($"Executável encontrado em: {rootExe}");
            return rootExe;
        }

        // Procura nas pastas de backup (build_backup_*) pela mais recente
        var parent = Path.GetDirectoryName(root)!;
        var backups = Directory.GetDirectories(parent, "build_backup_*");
        Array.Sort(backups); // ordem crescente
        Array.Reverse(backups); // mais recente primeiro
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
