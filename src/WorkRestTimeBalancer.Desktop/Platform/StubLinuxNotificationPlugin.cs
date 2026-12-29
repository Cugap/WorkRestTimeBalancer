using WorkRestTimeBalancer.App.Notifications;

namespace WorkRestTimeBalancer.Desktop.Platform;

/// <summary>
/// Заглушка Linux-плагина уведомлений: планирование и таймеры работают, но
/// показ в D-Bus не отправляется (адаптер `org.freedesktop.Notifications`
/// подключается в тикете 04).
/// </summary>
public sealed class StubLinuxNotificationPlugin : ILinuxNotificationPlugin
{
    public Task<bool?> InitializeAsync(
        LinuxInitializationSettings settings,
        Action onDidReceiveNotificationResponse) => Task.FromResult<bool?>(true);

    public Task ShowAsync(
        int id,
        string? title,
        string? body,
        RestNotificationDetails? notificationDetails,
        string? payload) => Task.CompletedTask;

    public Task CancelAsync(int id) => Task.CompletedTask;

    public Task CancelAllAsync() => Task.CompletedTask;
}
