using Android.App;
using Android.Runtime;
using Avalonia;
using Avalonia.Android;
using WorkRestTimeBalancer.App.Desktop;
using WorkRestTimeBalancer.App.Views;

namespace WorkRestTimeBalancer.Android;

[global::Android.App.Application(
    Name = "com.cugap.work_rest_time_balancer.Application")]
public class Application : AvaloniaAndroidApplication<WorkRestTimeBalancer.App.SharedApp>
{
    protected Application(nint javaReference, JniHandleOwnership transfer)
        : base(javaReference, transfer)
    {
    }

    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder)
    {
        PlatformContext.Kind = PlatformKind.Android;
        WorkRestTimeBalancer.App.SharedApp.MainViewFactory = () =>
        {
            var view = new MainView();
            AndroidComposition.AttachMainView(view);
            return view;
        };
        return base.CustomizeAppBuilder(builder).WithInterFont();
    }
}
