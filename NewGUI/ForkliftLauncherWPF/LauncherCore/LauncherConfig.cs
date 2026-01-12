using System;
using System.IO;
using System.Text.Json;

namespace LauncherCore
{
    /// <summary>
    /// Classe que representa a configuração do launcher
    /// Permite personalização para diferentes projetos
    /// </summary>
    public class LauncherConfig
    {
        public string ApplicationName { get; set; } = "APPLICATION";
        public string ApplicationSubtitle { get; set; } = "LAUNCHER SYSTEM";
        public string CompanyName { get; set; } = "Company Name";
        public string CompanyLogoPath { get; set; } = "company_logo.png";
        
        public GitHubRepoConfig GitHubRepository { get; set; } = new();
        public ThemeConfig Theme { get; set; } = new();
        public UIConfig UI { get; set; } = new();
        
        /// <summary>
        /// Carrega a configuração do arquivo launcher.config.json
        /// </summary>
        public static LauncherConfig Load()
        {
            try
            {
                string configPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "launcher.config.json");
                
                if (!File.Exists(configPath))
                {
                    // Retorna configuração padrão se não existe o arquivo
                    return new LauncherConfig();
                }
                
                string jsonContent = File.ReadAllText(configPath);
                var config = JsonSerializer.Deserialize<LauncherConfig>(jsonContent, new JsonSerializerOptions 
                { 
                    PropertyNameCaseInsensitive = true 
                });
                
                return config ?? new LauncherConfig();
            }
            catch (Exception)
            {
                // Em caso de erro, retorna configuração padrão
                return new LauncherConfig();
            }
        }
    }
    
    public class GitHubRepoConfig
    {
        public string Owner { get; set; } = "owner";
        public string RepoName { get; set; } = "repo";
        public string Branch { get; set; } = "main";
    }
    
    public class ThemeConfig
    {
        public string PrimaryColor { get; set; } = "#cc0000";
        public string SecondaryColor { get; set; } = "#ff0000";
        public string BackgroundColor { get; set; } = "#1a1a1a";
        public string DarkBackgroundColor { get; set; } = "#0d0d0d";
        public string TextColor { get; set; } = "#ffffff";
        public string LogColor { get; set; } = "#00ff00";
    }
    
    public class UIConfig
    {
        public string WindowTitle { get; set; } = "Launcher";
        public int WindowWidth { get; set; } = 800;
        public int WindowHeight { get; set; } = 600;
        public bool ShowLogoLeft { get; set; } = true;
        public bool LogsExpandedByDefault { get; set; } = false;
    }
}
