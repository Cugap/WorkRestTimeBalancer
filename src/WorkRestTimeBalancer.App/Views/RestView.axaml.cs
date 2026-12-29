using Avalonia.Controls;
using Avalonia.Input;
using WorkRestTimeBalancer.App.ViewModels;

namespace WorkRestTimeBalancer.App.Views;

public partial class RestView : UserControl
{
    public RestView()
    {
        InitializeComponent();
        KeyDown += OnKeyDown;
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && DataContext is RestViewModel viewModel)
        {
            viewModel.TrySystemBack();
            e.Handled = true;
        }
    }
}
