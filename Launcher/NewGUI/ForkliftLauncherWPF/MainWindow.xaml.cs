using System;
using System.Threading.Tasks;
using System.Windows;

using LauncherCore;
using System.Collections.ObjectModel;

namespace ForkliftLauncherWPF
{
    public partial class MainWindow : Window, ILauncherProgress
    {
        private readonly ObservableCollection<string> _logLines = new();

        public MainWindow()
        {
            InitializeComponent();
            StatusText.Text = "Aguardando início...";
            ProgressBar.Value = 0;
        }

        public void ReportStatus(string message, int percent)
        {
            Dispatcher.Invoke(() => {
                StatusText.Text = message;
                ProgressBar.Value = percent;
            });
        }

        public void Log(string message)
        {
            // Aqui você pode adicionar logs a uma lista visual, se desejar
            _logLines.Add($"[{DateTime.Now:HH:mm:ss}] {message}");
        }

        private async void StartButton_Click(object sender, RoutedEventArgs e)
        {
            StartButton.IsEnabled = false;
            StatusText.Text = "Iniciando processo...";
            ProgressBar.Value = 0;

            var launcher = new LauncherService(this);
            int result = await launcher.RunLauncherFlowAsync();

            if (result == 0)
            {
                // Sucesso: fechar o launcher (aplicação)
                Application.Current.Shutdown();
            }
            else
            {
                // Em caso de erro, reabilita o botão para tentar novamente
                StartButton.IsEnabled = true;
            }
        }
    }
}