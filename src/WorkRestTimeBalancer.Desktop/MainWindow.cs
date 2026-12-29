using Avalonia.Controls;
using WorkRestTimeBalancer.App.ViewModels;
using WorkRestTimeBalancer.App.Views;

namespace WorkRestTimeBalancer.Desktop;

/// <summary>Главное окно: заголовок и корневое представление с навигацией.</summary>
public sealed class MainWindow : Window
{
    public MainWindow(ShellViewModel shell)
    {
        Title = ShellViewModel.WindowTitle;
        Width = 640;
        Height = 760;
        MinWidth = 480;
        MinHeight = 560;
        DataContext = shell;
        Content = new MainView { DataContext = shell };
    }
}
