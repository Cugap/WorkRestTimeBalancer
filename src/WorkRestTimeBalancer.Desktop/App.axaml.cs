using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace WorkRestTimeBalancer.Desktop;

public partial class App : Application
{
    /// <summary>Собранные в Program.cs зависимости (ручная сборка без контейнера).</summary>
    public static DesktopServices? Services { get; set; }

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktopLifetime &&
            Services is { } services)
        {
            Program.StartDesktop(services, desktopLifetime);
        }

        base.OnFrameworkInitializationCompleted();
    }
}
