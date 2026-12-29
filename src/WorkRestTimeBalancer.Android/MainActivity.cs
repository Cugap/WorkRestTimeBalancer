using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Views;
using Avalonia.Android;

namespace WorkRestTimeBalancer.Android;

[Activity(
    Name = "com.cugap.work_rest_time_balancer.MainActivity",
    Label = "work_rest_time_balancer",
    Theme = "@style/MyTheme.NoActionBar",
    Icon = "@mipmap/ic_launcher",
    MainLauncher = true,
    Exported = true,
    LaunchMode = LaunchMode.SingleTop,
    ShowWhenLocked = true,
    TurnScreenOn = true,
    ConfigurationChanges = ConfigChanges.Orientation |
        ConfigChanges.ScreenSize |
        ConfigChanges.UiMode |
        ConfigChanges.ScreenLayout |
        ConfigChanges.SmallestScreenSize |
        ConfigChanges.Density |
        ConfigChanges.KeyboardHidden |
        ConfigChanges.Keyboard |
        ConfigChanges.Locale |
        ConfigChanges.LayoutDirection |
        ConfigChanges.FontScale)]
public class MainActivity : AvaloniaMainActivity
{
    public static MainActivity? Instance { get; private set; }

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        Instance = this;
        base.OnCreate(savedInstanceState);
        AndroidComposition.Initialize(this, Intent);
        AndroidKeepScreenOnPort.ApplyToWindow(this);
    }

    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        ShowOverLockScreen();
        AndroidKeepScreenOnPort.ApplyToWindow(this);
        AndroidComposition.HandleNotificationIntent(intent);
    }

    protected override void OnResume()
    {
        base.OnResume();
        ShowOverLockScreen();
        AndroidKeepScreenOnPort.ApplyToWindow(this);
        AndroidComposition.NotifyResumed();
    }

    protected override void OnPause()
    {
        AndroidComposition.NotifyPaused();
        base.OnPause();
    }

    protected override void OnStop()
    {
        AndroidComposition.NotifyHidden();
        base.OnStop();
    }

    public override void OnRequestPermissionsResult(
        int requestCode,
        string[] permissions,
        Permission[] grantResults)
    {
        base.OnRequestPermissionsResult(requestCode, permissions, grantResults);
        AndroidComposition.HandlePermissionResult(requestCode, grantResults);
    }

    protected override void OnDestroy()
    {
        if (ReferenceEquals(Instance, this))
        {
            Instance = null;
        }

        base.OnDestroy();
    }

    private void ShowOverLockScreen()
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(27))
        {
            SetShowWhenLocked(true);
            SetTurnScreenOn(true);
        }

        Window?.AddFlags(WindowManagerFlags.ShowWhenLocked | WindowManagerFlags.TurnScreenOn);
    }
}
