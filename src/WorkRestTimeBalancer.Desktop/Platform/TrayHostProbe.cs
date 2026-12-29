using System;
using System.Threading.Tasks;
using Tmds.DBus.Protocol;
using WorkRestTimeBalancer.App.Desktop;

namespace WorkRestTimeBalancer.Desktop.Platform;

/// <summary>
/// Проверка хоста StatusNotifierItem: D-Bus <c>NameHasOwner</c> для
/// <c>org.kde.StatusNotifierWatcher</c> с ограничением времени. Ошибки,
/// отсутствие шины и таймаут означают «трея нет».
/// </summary>
public sealed class TrayHostProbe : ITrayHostProbe
{
    public const string WatcherName = "org.kde.StatusNotifierWatcher";
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(2);

    private readonly Func<string?> _sessionAddress;
    private readonly TimeSpan _timeout;
    private readonly Action<string>? _log;

    public TrayHostProbe(
        Action<string>? log = null,
        Func<string?>? sessionAddress = null,
        TimeSpan? timeout = null)
    {
        _log = log;
        _sessionAddress = sessionAddress ?? (() => DBusAddress.Session);
        _timeout = timeout ?? DefaultTimeout;
    }

    public async Task<bool> ProbeAsync()
    {
        var address = _sessionAddress();
        if (string.IsNullOrEmpty(address))
        {
            _log?.Invoke("desktop: tray host check failed: session bus unavailable");
            return false;
        }

        try
        {
            return await WithTimeoutAsync(
                async () =>
                {
                    using var connection = new DBusConnection(address);
                    await connection.ConnectAsync().ConfigureAwait(false);
                    return await connection.CallMethodAsync(
                        CreateNameHasOwnerMessage(connection),
                        static (Message message, object? _) =>
                            message.GetBodyReader().ReadBool()).ConfigureAwait(false);
                },
                _timeout).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            _log?.Invoke($"desktop: tray host check failed: {error}");
            return false;
        }
    }

    private static Tmds.DBus.Protocol.MessageBuffer CreateNameHasOwnerMessage(
        Tmds.DBus.Protocol.DBusConnection connection)
    {
        using var writer = connection.GetMessageWriter();
        writer.WriteMethodCallHeader(
            destination: "org.freedesktop.DBus",
            path: "/org/freedesktop/DBus",
            @interface: "org.freedesktop.DBus",
            member: "NameHasOwner",
            signature: "s");
        writer.WriteString(WatcherName);
        return writer.CreateMessage();
    }

    /// <summary>Ограничить ожидание проверки: таймаут считается отсутствием хоста.</summary>
    public static async Task<bool> WithTimeoutAsync(Func<Task<bool>> probe, TimeSpan timeout)
    {
        try
        {
            return await probe().WaitAsync(timeout).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            return false;
        }
    }
}
