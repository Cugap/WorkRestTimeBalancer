using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using WorkRestTimeBalancer.App.Views;

namespace WorkRestTimeBalancer.App;

/// <summary>
/// Общее Avalonia-приложение для desktop- и Android-голов: тема, ресурсы и
/// выбор представления по типу жизненного цикла. Сборка зависимостей остаётся
/// в головах через <see cref="DesktopLifetimeHandler"/> и
/// <see cref="MainViewFactory"/>.
/// </summary>
public partial class SharedApp : Application
{
    /// <summary>Запуск desktop-головы после инициализации Avalonia.</summary>
    public static Action<IClassicDesktopStyleApplicationLifetime>? DesktopLifetimeHandler { get; set; }

    /// <summary>Создание корневого представления для Android/одноэкранного хоста.</summary>
    public static Func<Control>? MainViewFactory { get; set; }

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktopLifetime)
        {
            DesktopLifetimeHandler?.Invoke(desktopLifetime);
        }
        else if (ApplicationLifetime is IActivityApplicationLifetime activityLifetime)
        {
            activityLifetime.MainViewFactory = CreateMainView;
        }
        else if (ApplicationLifetime is ISingleViewApplicationLifetime singleViewLifetime)
        {
            singleViewLifetime.MainView = CreateMainView();
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static Control CreateMainView() => MainViewFactory?.Invoke() ?? new MainView();
}
