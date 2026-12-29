using Avalonia.Controls;
using Avalonia.Interactivity;
using WorkRestTimeBalancer.App.ViewModels;

namespace WorkRestTimeBalancer.App.Views;

public partial class SettingsView : UserControl
{
    public SettingsView()
    {
        InitializeComponent();
        NotificationsSwitch.IsCheckedChanged += OnNotificationsChanged;
        SoundSwitch.IsCheckedChanged += OnSoundChanged;
        StrictModeSwitch.IsCheckedChanged += OnStrictModeChanged;
        TraySwitch.IsCheckedChanged += OnTrayChanged;
        LaunchSwitch.IsCheckedChanged += OnLaunchChanged;
    }

    private void OnNotificationsChanged(object? sender, RoutedEventArgs e)
    {
        if (DataContext is SettingsViewModel viewModel &&
            sender is ToggleSwitch toggle)
        {
            var value = toggle.IsChecked == true;
            if (value != viewModel.NotificationsEnabled)
            {
                _ = viewModel.SetNotificationsEnabledAsync(value);
            }
        }
    }

    private void OnSoundChanged(object? sender, RoutedEventArgs e)
    {
        if (DataContext is SettingsViewModel viewModel &&
            sender is ToggleSwitch toggle)
        {
            var value = toggle.IsChecked == true;
            if (value != viewModel.SoundEnabled)
            {
                _ = viewModel.SetSoundEnabledAsync(value);
            }
        }
    }

    private void OnStrictModeChanged(object? sender, RoutedEventArgs e)
    {
        if (DataContext is SettingsViewModel viewModel &&
            sender is ToggleSwitch toggle)
        {
            var value = toggle.IsChecked == true;
            if (value != viewModel.StrictMode)
            {
                _ = viewModel.SetStrictModeAsync(value);
            }
        }
    }

    private void OnTrayChanged(object? sender, RoutedEventArgs e)
    {
        if (DataContext is SettingsViewModel viewModel &&
            sender is ToggleSwitch toggle)
        {
            var value = toggle.IsChecked == true;
            if (value != viewModel.MinimizeToTraySwitchValue)
            {
                _ = viewModel.SetMinimizeToTrayAsync(value);
            }
        }
    }

    private void OnLaunchChanged(object? sender, RoutedEventArgs e)
    {
        if (DataContext is SettingsViewModel viewModel &&
            sender is ToggleSwitch toggle)
        {
            var value = toggle.IsChecked == true;
            if (value != viewModel.LaunchAtStartup)
            {
                _ = viewModel.SetLaunchAtStartupAsync(value);
            }
        }
    }
}
