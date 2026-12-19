using System.Windows;
using AICAST.Desktop.ViewModels;

namespace AICAST.Desktop;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        DataContext = new MainWindowViewModel();
    }
}
