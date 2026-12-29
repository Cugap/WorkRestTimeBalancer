using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Themes.Fluent2;
using Xunit;

[assembly: AvaloniaTestApplication(typeof(WorkRestTimeBalancer.App.Tests.TestAppBuilder))]
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace WorkRestTimeBalancer.App.Tests;

public partial class TestApp : Application
{
    public override void Initialize()
    {
        Styles.Add(new Fluent2Theme());
    }
}

public static class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<TestApp>()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions());
}
