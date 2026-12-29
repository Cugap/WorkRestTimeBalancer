using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;
using WorkRestTimeBalancer.App.Tests.Support;
using WorkRestTimeBalancer.App.ViewModels;
using WorkRestTimeBalancer.App.Views;

namespace WorkRestTimeBalancer.App.Tests.Support;

/// <summary>Окно с одним представлением и помощники для headless-проверок.</summary>
internal class UiHarness : IDisposable
{
    protected UiHarness(Control content, ManualTimerFactory? timers)
    {
        Timers = timers;
        Window = new Avalonia.Controls.Window
        {
            Width = 1000,
            Height = 3000,
            Content = content,
        };
        Window.Show();
        Dispatcher.UIThread.RunJobs();
        Window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    public Avalonia.Controls.Window Window { get; }

    public ManualTimerFactory? Timers { get; }

    public static async Task<UiHarness> OpenAsync(Control content, ManualTimerFactory? timers = null)
    {
        var harness = new UiHarness(content, timers);
        await harness.PumpAsync();
        return harness;
    }

    public async Task PumpAsync(TimeSpan? duration = null)
    {
        if (duration is not null)
        {
            Timers?.Advance(duration.Value);
        }

        await Task.Yield();
        Dispatcher.UIThread.RunJobs();
        Window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    public Control? FindKey(string key)
    {
        foreach (var control in VisibleControls())
        {
            if (AutomationProperties.GetAutomationId(control) == key)
            {
                return control;
            }
        }

        return null;
    }

    public bool IsVisible(string key) => FindKey(key) is not null;

    public ToggleSwitch Toggle(string key)
    {
        var control = FindKey(key);
        if (control is not ToggleSwitch toggle)
        {
            throw new InvalidOperationException($"toggle '{key}' not found");
        }

        return toggle;
    }

    public TextBox TextBox(string key)
    {
        var control = FindKey(key);
        if (control is not TextBox textBox)
        {
            throw new InvalidOperationException($"text box '{key}' not found");
        }

        return textBox;
    }

    public string ControlText(string key)
    {
        var control = FindKey(key);
        return control switch
        {
            TextBlock textBlock => textBlock.Text ?? string.Empty,
            TextBox textBox => textBox.Text ?? string.Empty,
            _ => throw new InvalidOperationException($"text control '{key}' not found"),
        };
    }

    public IReadOnlyList<string> ToggleKeysInOrder() =>
        VisibleControls()
            .OfType<ToggleSwitch>()
            .Select(toggle => AutomationProperties.GetAutomationId(toggle))
            .Where(key => !string.IsNullOrEmpty(key))
            .Select(key => key!)
            .ToArray();

    public bool HasText(string text) => VisibleTexts().Contains(text);

    public bool HasTextContaining(string text) =>
        VisibleTexts().Any(value => value.Contains(text, StringComparison.Ordinal));

    public IReadOnlyList<string> VisibleTexts() =>
        VisibleControls()
            .OfType<TextBlock>()
            .Select(block => block.Text)
            .Where(text => !string.IsNullOrEmpty(text))
            .Select(text => text!)
            .ToArray();

    public async Task TapAsync(string key)
    {
        var control = FindKey(key) ??
            throw new InvalidOperationException($"control '{key}' not found");
        if (control is ToggleSwitch toggle)
        {
            if (!toggle.IsEffectivelyEnabled)
            {
                await PumpAsync();
                return;
            }

            toggle.IsChecked = !(toggle.IsChecked == true);
        }
        else if (control is Button button)
        {
            if (!button.IsEffectivelyEnabled)
            {
                await PumpAsync();
                return;
            }

            var parameter = button.CommandParameter;
            if (button.Command is IAsyncRelayCommand asyncCommand)
            {
                await asyncCommand.ExecuteAsync(parameter);
            }
            else
            {
                button.Command?.Execute(parameter);
            }
        }

        await PumpAsync();
    }

    public async Task EnterTextAsync(string key, string text)
    {
        var box = TextBox(key);
        box.Text = text;
        await PumpAsync();
    }

    public void Dispose()
    {
        Window.Close();
    }

    private IEnumerable<Control> VisibleControls()
    {
        if (Window.Content is Control content)
        {
            foreach (var control in Descendants(content))
            {
                if (IsActuallyVisible(control))
                {
                    yield return control;
                }
            }
        }
    }

    private static IEnumerable<Control> Descendants(Visual visual)
    {
        foreach (var child in visual.GetVisualChildren())
        {
            if (child is Control control)
            {
                yield return control;
            }

            foreach (var nested in Descendants(child))
            {
                yield return nested;
            }
        }
    }

    private static bool IsActuallyVisible(Visual visual)
    {
        Visual? current = visual;
        while (current is not null)
        {
            if (!current.IsVisible)
            {
                return false;
            }

            current = current.GetVisualParent();
        }

        return true;
    }
}

internal sealed class ShellHarness : UiHarness
{
    private ShellHarness(ShellViewModel shell, ManualTimerFactory timers)
        : base(new MainView { DataContext = shell }, timers)
    {
        Shell = shell;
    }

    public ShellViewModel Shell { get; }

    public static async Task<ShellHarness> OpenAsync(ShellViewModel shell, ManualTimerFactory timers)
    {
        var harness = new ShellHarness(shell, timers);
        await harness.PumpAsync();
        return harness;
    }

    public async Task HideAppAsync()
    {
        await Shell.OnAppHiddenAsync();
        await Shell.OnAppPausedAsync();
        await PumpAsync();
    }

    public async Task ShowAppAsync()
    {
        await Shell.OnAppResumedAsync();
        await PumpAsync();
    }
}
