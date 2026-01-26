/*
 * FORKLIFT LAUNCHER - CODE-BEHIND DA JANELA PRINCIPAL
 * 
 * Este arquivo contém a lógica de funcionamento da interface do launcher.
 * É responsável por:
 * - Inicializar a janela e seus componentes visuais
 * - Receber atualizações de progresso do LauncherService
 * - Exibir logs em tempo real na interface
 * - Gerenciar o estado do botão (Iniciar/Prosseguir)
 * - Atualizar a barra de progresso conforme o andamento das operações
 */

using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.IO;
using LauncherCore;
using System.Collections.ObjectModel;

namespace ForkliftLauncherWPF
{
    /// <summary>
    /// Janela principal do launcher que implementa ILauncherProgress
    /// para receber callbacks de progresso do LauncherService
    /// </summary>
    public partial class MainWindow : Window, ILauncherProgress
    {
        // Coleção observável para armazenar linhas de log
        // ObservableCollection permite atualização automática da UI quando itens são adicionados
        private readonly ObservableCollection<string> _logLines = new();
        
        // Indica se o processo já foi iniciado (para controlar texto do botão)
        private bool _processStarted = false;
        
        // Controla se o console de logs está expandido
        private bool _logsExpanded = false;
        
        // Tamanhos base da janela para cálculo de escala
        private const double BaseWidth = 850;
        private const double BaseHeight = 500;
        
        // Configuração do launcher
        private readonly LauncherConfig _config;

        /// <summary>
        /// Construtor da janela principal
        /// Inicializa todos os componentes visuais e define o estado inicial
        /// </summary>
        public MainWindow()
        {
            InitializeComponent();
            
            // Carrega configurações
            _config = LauncherConfig.Load();
            
            // Aplica configurações à interface
            ApplyConfiguration();
            
            // Define versão do launcher
            var version = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
            VersionText.Text = $"v{version?.Major}.{version?.Minor}.{version?.Build}";
            
            // Estado inicial da interface
            StatusText.Text = "Aguardando início...";
            ProgressBar.Value = 0;
            ProgressPercentText.Text = "0%";
            LogTextBox.Text = "Sistema pronto. Clique em INICIAR para começar.\n";
            
            // Define estado inicial dos logs
            _logsExpanded = _config.UI.LogsExpandedByDefault;
            if (_logsExpanded)
            {
                ExpandLogs();
            }
            
            // Log inicial no console de debug
            LogToTextBox($"=== {_config.ApplicationName} LAUNCHER INICIADO ===");
            LogToTextBox($"Data/Hora: {DateTime.Now:dd/MM/yyyy HH:mm:ss}");
            LogToTextBox($"Versão: {VersionText.Text}");
            LogToTextBox("Aguardando comando do usuário...");
            
            // Registra evento de redimensionamento para ajustar escala
            SizeChanged += MainWindow_SizeChanged;
        }
        
        /// <summary>
        /// Aplica as configurações carregadas à interface
        /// </summary>
        private void ApplyConfiguration()
        {
            // Configura título da janela
            Title = _config.UI.WindowTitle;
            Width = _config.UI.WindowWidth;
            Height = _config.UI.WindowHeight;
            
            // Configura textos
            AppNameText.Text = _config.ApplicationName;
            AppSubtitleText.Text = _config.ApplicationSubtitle;
            
            // Tenta carregar o logo
            try
            {
                string logoPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, _config.CompanyLogoPath);
                if (File.Exists(logoPath))
                {
                    CompanyLogo.Source = new BitmapImage(new Uri(logoPath, UriKind.Absolute));
                    CompanyLogo.Visibility = Visibility.Visible;
                }
            }
            catch
            {
                // Se falhar ao carregar o logo, apenas mantém invisível
                CompanyLogo.Visibility = Visibility.Collapsed;
            }
        }
        
        /// <summary>
        /// Handler para evento de redimensionamento da janela
        /// Ajusta elementos proporcionalmente ao tamanho da janela
        /// </summary>
        private void MainWindow_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            // Calcula fatores de escala baseados no tamanho atual vs. tamanho base
            double widthScale = ActualWidth / BaseWidth;
            double heightScale = ActualHeight / BaseHeight;
            
            // Usa o menor fator para manter proporções
            double scale = Math.Min(widthScale, heightScale);
            
            // Limita a escala entre 0.8 e 1.5 para evitar extremos
            scale = Math.Max(0.8, Math.Min(1.5, scale));
            
            // Ajusta tamanhos de fonte do título
            AppNameText.FontSize = 42 * scale;
            AppSubtitleText.FontSize = 14 * scale;
            
            // Ajusta altura da barra de progresso
            ProgressBar.Height = 30 * scale;
            
            // Ajusta tamanho do botão
            StartButton.Width = 200 * scale;
            StartButton.Height = 50 * scale;
            StartButton.FontSize = 16 * scale;
            
            // Ajusta altura da área de log quando expandida
            if (_logsExpanded && LogArea.Height > 0)
            {
                double logHeight = 180 * heightScale;
                LogArea.Height = Math.Max(150, Math.Min(300, logHeight));
            }
        }
        
        /// <summary>
        /// Handler do evento de clique no botão de expandir/colapsar logs
        /// </summary>
        private void ToggleLogsButton_Click(object sender, RoutedEventArgs e)
        {
            if (_logsExpanded)
            {
                CollapseLogs();
            }
            else
            {
                ExpandLogs();
            }
        }
        
        /// <summary>
        /// Expande a área de logs com animação
        /// </summary>
        private void ExpandLogs()
        {
            _logsExpanded = true;
            ToggleLogsIcon.Text = "▲";
            LogArea.Visibility = Visibility.Visible;
            
            // Ajusta borda e cantos do cabeçalho para conectar com a área de log
            LogHeader.BorderThickness = new Thickness(2, 2, 2, 0);
            LogHeader.CornerRadius = new CornerRadius(3, 3, 0, 0);
            
            // Ajusta altura mínima da janela para acomodar os logs expandidos
            MinHeight = 650;
            
            // Se a janela atual for menor que o mínimo, ajusta
            if (ActualHeight < MinHeight)
            {
                Height = MinHeight;
            }
            
            // Calcula altura da área de log baseada na escala atual
            double heightScale = ActualHeight / BaseHeight;
            double logHeight = 180 * heightScale;
            logHeight = Math.Max(150, Math.Min(300, logHeight));
            
            // Animação suave de expansão - altura ajustada para melhor visualização
            DoubleAnimation animation = new DoubleAnimation
            {
                From = 0,
                To = logHeight,
                Duration = TimeSpan.FromMilliseconds(300),
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            };
            LogArea.BeginAnimation(HeightProperty, animation);
        }
        
        /// <summary>
        /// Colapsa a área de logs com animação
        /// </summary>
        private void CollapseLogs()
        {
            _logsExpanded = false;
            ToggleLogsIcon.Text = "▼";
            
            // Restaura borda e cantos completos do cabeçalho quando colapsa
            LogHeader.BorderThickness = new Thickness(2);
            LogHeader.CornerRadius = new CornerRadius(3);
            
            // Restaura altura mínima da janela para o tamanho colapsado
            MinHeight = 450;
            
            // Ajusta a altura da janela se estiver muito grande para o conteúdo colapsado
            if (ActualHeight > 550)
            {
                Height = 500;
            }
            
            // Animação suave de colapso
            DoubleAnimation animation = new DoubleAnimation
            {
                From = LogArea.ActualHeight,
                To = 0,
                Duration = TimeSpan.FromMilliseconds(300),
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn }
            };
            animation.Completed += (s, _) => LogArea.Visibility = Visibility.Collapsed;
            LogArea.BeginAnimation(HeightProperty, animation);
        }

        /// <summary>
        /// Callback chamado pelo LauncherService para reportar status e progresso
        /// Este método é thread-safe e pode ser chamado de qualquer thread
        /// </summary>
        /// <param name="message">Mensagem de status atual</param>
        /// <param name="percent">Percentual de progresso (0-100)</param>
        public void ReportStatus(string message, int percent)
        {
            // Dispatcher.Invoke garante que a atualização da UI aconteça na thread principal
            // Isso é necessário porque o LauncherService pode chamar de outra thread
            Dispatcher.Invoke(() => {
                // Atualiza o texto de status na interface
                StatusText.Text = message;
                
                // Atualiza a barra de progresso
                ProgressBar.Value = percent;
                
                // Atualiza o texto com percentual numérico
                ProgressPercentText.Text = $"{percent}%";
                
                // Log da atualização de status
                LogToTextBox($"[STATUS {percent}%] {message}");
                
                // Se atingiu 100%, muda o botão para "PROSSEGUIR"
                if (percent >= 100 && _processStarted)
                {
                    StartButton.Content = "PROSSEGUIR";
                    StartButton.IsEnabled = true;
                }
            });
        }

        /// <summary>
        /// Callback chamado pelo LauncherService para adicionar mensagens ao log
        /// Este método é thread-safe e pode ser chamado de qualquer thread
        /// </summary>
        /// <param name="message">Mensagem a ser logada</param>
        public void Log(string message)
        {
            // Dispatcher.Invoke para atualizar UI na thread principal
            Dispatcher.Invoke(() => {
                // Adiciona timestamp e a mensagem à coleção de logs
                string timestampedMessage = $"[{DateTime.Now:HH:mm:ss.fff}] {message}";
                _logLines.Add(timestampedMessage);
                
                // Adiciona também ao TextBox de log
                LogToTextBox(message);
            });
        }

        /// <summary>
        /// Método auxiliar para adicionar texto ao TextBox de log
        /// Mantém o scroll sempre no final para mostrar mensagens mais recentes
        /// </summary>
        /// <param name="message">Mensagem a ser adicionada</param>
        private void LogToTextBox(string message)
        {
            // Adiciona timestamp se a mensagem não começar com '='
            string formattedMessage = message.StartsWith("===") 
                ? message 
                : $"[{DateTime.Now:HH:mm:ss}] {message}";
            
            // Adiciona ao TextBox com quebra de linha
            LogTextBox.AppendText(formattedMessage + "\n");
            
            // Scroll automático para o final do log
            LogTextBox.ScrollToEnd();
        }

        /// <summary>
        /// Handler do evento Click do botão principal
        /// Gerencia o ciclo de vida do launcher: Iniciar → Executar → Prosseguir/Finalizar
        /// </summary>
        private async void StartButton_Click(object sender, RoutedEventArgs e)
        {
            // Se o processo já terminou (botão = "PROSSEGUIR"), fecha a aplicação
            if (StartButton.Content.ToString() == "PROSSEGUIR")
            {
                LogToTextBox("=== FINALIZANDO LAUNCHER ===");
                LogToTextBox("Usuário clicou em PROSSEGUIR. Encerrando aplicação...");
                Application.Current.Shutdown();
                return;
            }
            
            // === INÍCIO DO PROCESSO DE LAUNCHER ===
            
            // Desabilita o botão para evitar cliques múltiplos
            StartButton.IsEnabled = false;
            StartButton.Content = "PROCESSANDO...";
            _processStarted = true;
            
            // Limpa logs anteriores
            LogTextBox.Clear();
            
            // Logs iniciais
            LogToTextBox("=== INICIANDO PROCESSO DE LAUNCHER ===");
            LogToTextBox($"Horário de início: {DateTime.Now:dd/MM/yyyy HH:mm:ss}");
            LogToTextBox("Preparando ambiente...");
            
            // Atualiza status e progresso inicial
            StatusText.Text = "Iniciando processo...";
            ProgressBar.Value = 0;
            ProgressPercentText.Text = "0%";

            // Cria instância do LauncherService passando 'this' como callback
            // O 'this' permite que o LauncherService chame ReportStatus() e Log()
            var launcher = new LauncherService(this);
            
            LogToTextBox("LauncherService criado com sucesso");
            LogToTextBox("Iniciando fluxo de atualização...");
            
            // Executa o fluxo completo do launcher de forma assíncrona
            // RunLauncherFlowAsync() retorna:
            //   0 = Sucesso
            //   1 = Erro
            int result = await launcher.RunLauncherFlowAsync();

            // === TRATAMENTO DO RESULTADO ===
            
            if (result == 0)
            {
                // Sucesso: processo completado sem erros
                LogToTextBox("=== PROCESSO CONCLUÍDO COM SUCESSO ===");
                LogToTextBox("Todas as operações foram completadas.");
                LogToTextBox("O simulador deve iniciar em breve...");
                LogToTextBox("Você pode clicar em PROSSEGUIR para fechar o launcher.");
                
                // Muda botão para permitir que usuário feche o launcher
                StartButton.Content = "PROSSEGUIR";
                StartButton.IsEnabled = true;
                
                // Atualiza status final
                StatusText.Text = "✓ Processo concluído com sucesso!";
                ProgressBar.Value = 100;
                ProgressPercentText.Text = "100%";
            }
            else
            {
                // Erro: algo deu errado durante o processo
                LogToTextBox("=== ERRO NO PROCESSO ===");
                LogToTextBox($"O processo retornou código de erro: {result}");
                LogToTextBox("Verifique o log acima para detalhes do erro.");
                LogToTextBox("Você pode tentar novamente clicando em INICIAR.");
                
                // Reabilita o botão para permitir nova tentativa
                StartButton.Content = "INICIAR";
                StartButton.IsEnabled = true;
                
                // Atualiza status com mensagem de erro
                StatusText.Text = "✗ Erro no processo. Verifique o log.";
                
                // Mantém a barra de progresso no estado atual (não reseta)
            }
        }

        /// <summary>
        /// Event handler para mover a janela arrastando a barra de título
        /// </summary>
        private void TitleBar_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                // Duplo clique maximiza/restaura
                MaximizeButton_Click(sender, e);
            }
            else
            {
                // Arrastar a janela
                DragMove();
            }
        }

        /// <summary>
        /// Event handler para o botão de minimizar
        /// </summary>
        private void MinimizeButton_Click(object sender, RoutedEventArgs e)
        {
            WindowState = WindowState.Minimized;
        }

        /// <summary>
        /// Event handler para o botão de maximizar/restaurar
        /// </summary>
        private void MaximizeButton_Click(object sender, RoutedEventArgs e)
        {
            if (WindowState == WindowState.Maximized)
            {
                WindowState = WindowState.Normal;
                MaximizeButton.Content = "\uE739"; // Ícone MDL2 para maximizar
            }
            else
            {
                WindowState = WindowState.Maximized;
                MaximizeButton.Content = "\uE73F"; // Ícone MDL2 para restaurar
            }
        }

        /// <summary>
        /// Event handler para o botão de fechar
        /// </summary>
        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}