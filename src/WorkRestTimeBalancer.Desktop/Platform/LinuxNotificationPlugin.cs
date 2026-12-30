using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Tmds.DBus.Protocol;
using WorkRestTimeBalancer.App.Notifications;

namespace WorkRestTimeBalancer.Desktop.Platform;

/// <summary>Подсказки D-Bus для Linux-уведомления (чистая логика).</summary>
public static class LinuxNotificationHints
{
    public const string SuppressSound = "suppress-sound";

    public static IReadOnlyList<KeyValuePair<string, bool>> For(RestNotificationDetails? details)
    {
        var hints = new List<KeyValuePair<string, bool>>();
        if (details?.Linux?.SuppressSound == true)
        {
            hints.Add(new KeyValuePair<string, bool>(SuppressSound, true));
        }

        return hints;
    }
}

/// <summary>
/// Linux-уведомления через D-Bus <c>org.freedesktop.Notifications</c>:
/// показ <c>Notify</c>, нажатие <c>ActionInvoked</c> и закрытие
/// <c>CloseNotification</c>. Ошибки D-Bus только логируются и не роняют ритм.
/// </summary>
public sealed class LinuxNotificationPlugin : INotificationPlugin, IDisposable
{
    public const string AppName = "WorkRestTimeBalancer";

    private readonly Action<string>? _log;
    private readonly Func<string?> _sessionAddress;
    private readonly Action<Action> _dispatch;
    private readonly SemaphoreSlim _initGate = new(1, 1);
    private readonly object _gate = new();
    private readonly Dictionary<int, uint> _shownByOurId = new();
    private readonly Dictionary<uint, int> _shownByDbusId = new();

    private DBusConnection? _connection;
    private IDisposable? _subscription;
    private Action? _onResponse;
    private string _defaultActionName = "Открыть";

    public LinuxNotificationPlugin(
        Action<string>? log = null,
        Func<string?>? sessionAddress = null,
        Action<Action>? dispatch = null)
    {
        _log = log;
        _sessionAddress = sessionAddress ?? (() => DBusAddress.Session);
        _dispatch = dispatch ?? (action => action());
    }

    public async Task<bool?> InitializeAsync(
        NotificationInitializationSettings settings,
        Action onDidReceiveNotificationResponse)
    {
        _defaultActionName = string.IsNullOrWhiteSpace(settings.DefaultActionName)
            ? "Открыть"
            : settings.DefaultActionName;
        _onResponse = onDidReceiveNotificationResponse;

        await _initGate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_connection is not null)
            {
                return true;
            }

            var address = _sessionAddress();
            if (string.IsNullOrEmpty(address))
            {
                _log?.Invoke("rest reminders: initialize failed: session bus unavailable");
                return false;
            }

            var connection = new DBusConnection(address);
            try
            {
                await connection.ConnectAsync().ConfigureAwait(false);
                var subscription = await connection.WatchSignalAsync<(uint Id, string Action)>(
                    sender: "org.freedesktop.Notifications",
                    path: "/org/freedesktop/Notifications",
                    @interface: "org.freedesktop.Notifications",
                    signal: "ActionInvoked",
                    reader: static (Message message, object? _) =>
                    {
                        var reader = message.GetBodyReader();
                        return (reader.ReadUInt32(), reader.ReadString());
                    },
                    handler: notification =>
                    {
                        if (notification.IsCompletion)
                        {
                            return;
                        }

                        HandleActionInvoked(notification.Value.Id, notification.Value.Action);
                    },
                    flags: ObserverFlags.None).ConfigureAwait(false);

                _connection = connection;
                _subscription = subscription;
                return true;
            }
            catch (Exception error)
            {
                connection.Dispose();
                _log?.Invoke($"rest reminders: initialize failed: {error}");
                return false;
            }
        }
        finally
        {
            _initGate.Release();
        }
    }

    private void HandleActionInvoked(uint dbusId, string action)
    {
        lock (_gate)
        {
            if (_shownByDbusId.Remove(dbusId, out var ourId))
            {
                _shownByOurId.Remove(ourId);
            }
        }

        if (!string.Equals(action, "default", StringComparison.Ordinal))
        {
            return;
        }

        var callback = _onResponse;
        if (callback is null)
        {
            return;
        }

        _dispatch(callback);
    }

    public async Task ShowAsync(
        int id,
        string? title,
        string? body,
        RestNotificationDetails? notificationDetails,
        string? payload)
    {
        var connection = _connection;
        if (connection is null)
        {
            _log?.Invoke("rest reminders: show failed: platform is not initialized");
            return;
        }

        try
        {
            uint replacesId;
            lock (_gate)
            {
                replacesId = _shownByOurId.TryGetValue(id, out var previous) ? previous : 0u;
            }

            var message = CreateNotifyMessage(
                connection,
                replacesId,
                _defaultActionName,
                title ?? string.Empty,
                body ?? string.Empty,
                LinuxNotificationHints.For(notificationDetails));
            var dbusId = await connection.CallMethodAsync(
                message,
                static (Message response, object? _) => response.GetBodyReader().ReadUInt32())
                .ConfigureAwait(false);

            lock (_gate)
            {
                if (_shownByOurId.TryGetValue(id, out var previous) && previous != dbusId)
                {
                    _shownByDbusId.Remove(previous);
                }

                _shownByOurId[id] = dbusId;
                _shownByDbusId[dbusId] = id;
            }
        }
        catch (Exception error)
        {
            _log?.Invoke($"rest reminders: show failed: {error}");
        }
    }

    public async Task CancelAsync(int id)
    {
        uint? dbusId = null;
        lock (_gate)
        {
            if (_shownByOurId.Remove(id, out var tracked))
            {
                _shownByDbusId.Remove(tracked);
                dbusId = tracked;
            }
        }

        if (dbusId is not null)
        {
            await CloseNotificationAsync(dbusId.Value).ConfigureAwait(false);
        }
    }

    public async Task CancelAllAsync()
    {
        List<uint> dbusIds;
        lock (_gate)
        {
            dbusIds = new List<uint>(_shownByOurId.Values);
            _shownByOurId.Clear();
            _shownByDbusId.Clear();
        }

        foreach (var dbusId in dbusIds)
        {
            await CloseNotificationAsync(dbusId).ConfigureAwait(false);
        }
    }

    private async Task CloseNotificationAsync(uint dbusId)
    {
        var connection = _connection;
        if (connection is null)
        {
            return;
        }

        try
        {
            await connection.CallMethodAsync(CreateCloseMessage(connection, dbusId)).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            _log?.Invoke($"rest reminders: cancel failed: {error}");
        }
    }

    private static MessageBuffer CreateNotifyMessage(
        DBusConnection connection,
        uint replacesId,
        string actionName,
        string title,
        string body,
        IReadOnlyList<KeyValuePair<string, bool>> hints)
    {
        using var writer = connection.GetMessageWriter();
        writer.WriteMethodCallHeader(
            destination: "org.freedesktop.Notifications",
            path: "/org/freedesktop/Notifications",
            @interface: "org.freedesktop.Notifications",
            member: "Notify",
            signature: "susssasa{sv}i");
        writer.WriteString(AppName);
        writer.WriteUInt32(replacesId);
        writer.WriteString("dialog-information");
        writer.WriteString(title);
        writer.WriteString(body);
        writer.WriteArray(new[] { "default", actionName });
        var variantHints = new List<KeyValuePair<string, VariantValue>>(hints.Count);
        foreach (var hint in hints)
        {
            variantHints.Add(new KeyValuePair<string, VariantValue>(
                hint.Key,
                VariantValue.Bool(hint.Value)));
        }

        writer.WriteDictionary(variantHints);
        writer.WriteInt32(-1);
        return writer.CreateMessage();
    }

    private static MessageBuffer CreateCloseMessage(DBusConnection connection, uint dbusId)
    {
        using var writer = connection.GetMessageWriter();
        writer.WriteMethodCallHeader(
            destination: "org.freedesktop.Notifications",
            path: "/org/freedesktop/Notifications",
            @interface: "org.freedesktop.Notifications",
            member: "CloseNotification",
            signature: "u");
        writer.WriteUInt32(dbusId);
        return writer.CreateMessage();
    }

    public void Dispose()
    {
        _subscription?.Dispose();
        _connection?.Dispose();
        _connection = null;
        _subscription = null;
    }
}
