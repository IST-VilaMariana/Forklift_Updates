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

        /// <summary>
        /// Construtor da janela principal
        /// Inicializa todos os componentes visuais e define o estado inicial
        /// </summary>
        public MainWindow()
        {
            InitializeComponent();
            
            // Estado inicial da interface
            StatusText.Text = "Aguardando início...";
            ProgressBar.Value = 0;
            ProgressPercentText.Text = "0%";
            LogTextBox.Text = "Sistema pronto. Clique em INICIAR para começar.\n";
            
            // Log inicial no console de debug
            LogToTextBox("=== FORKLIFT LAUNCHER INICIADO ===");
            LogToTextBox($"Data/Hora: {DateTime.Now:dd/MM/yyyy HH:mm:ss}");
            LogToTextBox("Aguardando comando do usuário...");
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
    }
}