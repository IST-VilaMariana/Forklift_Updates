using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;

namespace ForkliftLauncherGUI;

/// <summary>
/// Interaction logic for MainWindow.xaml
/// </summary>
public partial class MainWindow : Window
{
    public string? Token { get; private set; }

    public MainWindow()
    {
        InitializeComponent();
        Token = ReadTokenFromFile();
        if (!string.IsNullOrEmpty(Token))
        {
            MessageBox.Show($"Token carregado:\n{Token}", "Token");
            TokenBox.Text = Token;
        }
        else
        {
            MessageBox.Show("Arquivo key.txt não encontrado ou vazio.", "Token");
            TokenBox.Text = "Token não encontrado.";
        }
    }

    private string? ReadTokenFromFile()
    {
        string filePath = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "key.txt");
        if (System.IO.File.Exists(filePath))
        {
            return System.IO.File.ReadAllText(filePath).Trim();
        }
        return string.Empty;
    }
}