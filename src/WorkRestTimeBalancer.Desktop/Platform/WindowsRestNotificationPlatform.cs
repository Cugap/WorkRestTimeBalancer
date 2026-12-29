using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using WorkRestTimeBalancer.App.Notifications;
#if WINDOWS
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;
#endif

namespace WorkRestTimeBalancer.Desktop.Platform;

/// <summary>
/// Windows-напоминания через WinRT <c>Windows.UI.Notifications</c> и
/// AUMID-ярлык в меню «Пуск». Запланированные toast'ы живут в планировщике
/// Windows; после выхода приложения они снимаются очисткой истории.
/// </summary>
public sealed class WindowsRestNotificationPlatform : IRestNotificationPlatform
{
    public const string Aumid = WindowsNotificationConstants.Aumid;

    private static readonly ReminderStatus WindowsStatus = new(
        ExactAlarms: true,
        NotificationsAllowed: true);

    private readonly Func<DateTime> _now;
    private readonly Action<string>? _log;
    private readonly NotificationLaunchState _launchState;
    private readonly object _gate = new();
    private readonly Dictionary<int, DateTime> _scheduled = new();
    private bool _ready;

    public WindowsRestNotificationPlatform(
        Func<DateTime>? now = null,
        Action<string>? log = null,
        IReadOnlyList<string>? launchArgs = null)
    {
        _now = now ?? (() => DateTime.Now);
        _log = log;
        _launchState = NotificationLaunchArgs.Parse(launchArgs ?? Array.Empty<string>());
    }

    public bool IsReady => _ready;

    public IReadOnlyDictionary<int, DateTime> ScheduledReminders
    {
        get
        {
            lock (_gate)
            {
                return new Dictionary<int, DateTime>(_scheduled);
            }
        }
    }

    public bool SupportsNativeOffer => false;

    public Task InitializeAsync(Action onOpen)
    {
#if WINDOWS
        try
        {
            EnsureShortcut();
            _ready = true;
        }
        catch (Exception error)
        {
            _log?.Invoke($"rest reminders: initialize failed: {error}");
            _ready = false;
        }
#else
        _log?.Invoke("rest reminders: initialize failed: Windows notifications require Windows");
        _ready = false;
#endif
        if (!_ready)
        {
            _log?.Invoke("rest reminders: platform did not initialize");
        }

        return Task.CompletedTask;
    }

    public Task<int?> LaunchedReminderIdAsync() =>
        Task.FromResult(_launchState.LaunchedFromNotification ? _launchState.ReminderId : null);

    public Task<bool> LaunchedFromNotificationAsync() =>
        Task.FromResult(_launchState.LaunchedFromNotification);

    public Task<ReminderStatus> ReadStatusAsync() => Task.FromResult(WindowsStatus);

    public Task<ReminderStatus> RequestPermissionsAsync() => Task.FromResult(WindowsStatus);

    public Task<ReminderStatus> RequestExactAlarmsAsync() => Task.FromResult(WindowsStatus);

    public Task<ReminderStatus> RequestFullScreenIntentAsync() => Task.FromResult(WindowsStatus);

    public Task<bool> ShowOfferNotificationAsync(
        int id,
        string channelId,
        string title,
        string body,
        bool playSound) => Task.FromResult(false);

    public Task<bool> ScheduleTestOfferNotificationAsync(
        int id,
        string channelId,
        string title,
        string body,
        bool playSound,
        TimeSpan delay) => Task.FromResult(false);

    public Task ClearPreviousRunAsync(int? keepId)
    {
        if (!_ready)
        {
            return Task.CompletedTask;
        }

        lock (_gate)
        {
            _scheduled.Clear();
        }

#if WINDOWS
        try
        {
            RemoveAllScheduledToasts();
            if (keepId is null)
            {
                ToastNotificationManager.History.Clear(Aumid);
            }
            else
            {
                RemoveHistoryExcept(keepId.Value);
            }
        }
        catch (Exception error)
        {
            _log?.Invoke($"rest reminders: platform error: {error}");
        }
#else
        _ = keepId;
#endif
        return Task.CompletedTask;
    }

    public Task CancelAllAsync(int? keepId = null)
    {
        if (!_ready)
        {
            return Task.CompletedTask;
        }

        Dictionary<int, DateTime> snapshot;
        lock (_gate)
        {
            snapshot = new Dictionary<int, DateTime>(_scheduled);
            _scheduled.Clear();
        }

        var cancelIds = WindowsToastRules.ScheduledIdsToCancel(
            snapshot,
            keepId,
            _now().Add(WindowsToastRules.DueWindow));
        foreach (var id in cancelIds)
        {
            CancelOne(id);
        }

        return Task.CompletedTask;
    }

    public Task CancelAsync(int id)
    {
        if (!_ready)
        {
            return Task.CompletedTask;
        }

        lock (_gate)
        {
            _scheduled.Remove(id);
        }

        CancelOne(id);
        return Task.CompletedTask;
    }

    public async Task<bool?> ScheduleAsync(
        int id,
        string title,
        string body,
        DateTime at,
        RestNotificationDetails details,
        string payload)
    {
        if (!_ready)
        {
            return null;
        }

        if (at <= _now())
        {
            return null;
        }

#if WINDOWS
        try
        {
            var xml = new XmlDocument();
            xml.LoadXml(WindowsToastXml.Build(
                title,
                body,
                WindowsToastXml.IsSilent(details.Windows)));
            var scheduled = new ScheduledToastNotification(xml, new DateTimeOffset(at))
            {
                Id = WindowsToastRules.ToastId(id),
                Tag = WindowsToastRules.ToastTag(id),
                Group = WindowsNotificationConstants.Group,
            };
            var notifier = ToastNotificationManager.CreateToastNotifier(Aumid);
            notifier.AddToSchedule(scheduled);
            lock (_gate)
            {
                _scheduled[id] = at;
            }

            return true;
        }
        catch (Exception error)
        {
            _log?.Invoke($"rest reminders: schedule failed: {error}");
            return null;
        }
#else
        _ = title;
        _ = body;
        _ = details;
        _ = payload;
        _log?.Invoke("rest reminders: schedule failed: Windows notifications require Windows");
        return null;
#endif
    }

    private void CancelOne(int id)
    {
#if WINDOWS
        try
        {
            var tag = WindowsToastRules.ToastTag(id);
            var toastId = WindowsToastRules.ToastId(id);
            var notifier = ToastNotificationManager.CreateToastNotifier(Aumid);
            var scheduled = notifier.GetScheduledToastNotifications()
                .Where(toast =>
                    string.Equals(toast.Tag, tag, StringComparison.Ordinal) ||
                    string.Equals(toast.Id, toastId, StringComparison.Ordinal))
                .ToList();
            foreach (var toast in scheduled)
            {
                notifier.RemoveFromSchedule(toast);
            }

            try
            {
                ToastNotificationManager.History.Remove(
                    tag,
                    WindowsNotificationConstants.Group,
                    Aumid);
            }
            catch (Exception)
            {
                // Показанного toast с таким тегом могло не быть.
            }
        }
        catch (Exception error)
        {
            _log?.Invoke($"rest reminders: platform error: {error}");
        }
#else
        _ = id;
#endif
    }

#if WINDOWS
    private static void RemoveAllScheduledToasts()
    {
        var notifier = ToastNotificationManager.CreateToastNotifier(Aumid);
        var scheduled = notifier.GetScheduledToastNotifications().ToList();
        foreach (var toast in scheduled)
        {
            notifier.RemoveFromSchedule(toast);
        }
    }

    private static void RemoveHistoryExcept(int keepId)
    {
        var keepTag = WindowsToastRules.ToastTag(keepId);
        var history = ToastNotificationManager.History.GetHistory(Aumid);
        var entries = history.ToList();
        foreach (var toast in entries)
        {
            var tag = toast.Tag ?? string.Empty;
            if (string.Equals(tag, keepTag, StringComparison.Ordinal))
            {
                continue;
            }

            try
            {
                ToastNotificationManager.History.Remove(
                    tag,
                    toast.Group ?? string.Empty,
                    Aumid);
            }
            catch (Exception)
            {
                // Запись уже исчезла или не поддерживает удаление по тегу.
            }
        }
    }

    /// <summary>
    /// Создаёт ярлык в меню «Пуск» с System.AppUserModel.ID: без него
    /// Windows молча теряет запланированные toast'ы неприпакованного
    /// приложения.
    /// </summary>
    public static void EnsureShortcut()
    {
        var programs = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
        if (string.IsNullOrEmpty(programs))
        {
            throw new InvalidOperationException("Programs folder is unavailable");
        }

        var shortcutPath = Path.Combine(programs, WindowsNotificationConstants.ShortcutName);
        var exe = Environment.ProcessPath ??
            throw new InvalidOperationException("Executable path is unknown");
        var link = (IShellLinkW)new ShellLink();
        link.SetPath(exe);
        link.SetWorkingDirectory(Path.GetDirectoryName(exe) ?? string.Empty);

        var store = (IPropertyStore)link;
        var key = new PropertyKey
        {
            fmtid = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"),
            pid = 5,
        };
        if (InitPropVariantFromString(Aumid, out var value) == 0)
        {
            try
            {
                store.SetValue(ref key, ref value);
                store.Commit();
            }
            finally
            {
                PropVariantClear(ref value);
            }
        }

        ((IPersistFile)link).Save(shortcutPath, true);
    }
#endif

    /// <summary>
    /// Инициализировать COM-апартамент главного потока до создания ярлыка
    /// (как <c>CoInitializeEx(COINIT_APARTMENTTHREADED)</c> в Flutter-раннере).
    /// </summary>
    public static void InitializeComApartment()
    {
#if WINDOWS
        CoInitializeEx(IntPtr.Zero, CoInitApartmentThreaded);
#endif
    }

    /// <summary>
    /// Снять запланированные toast'ы и очистить историю приложения при
    /// выходе (как Flutter-раннер: отдельный MTA-поток, ожидание до 2 с).
    /// </summary>
    public static void ClearAppNotifications(Action<string>? log = null)
    {
#if WINDOWS
        var thread = new Thread(() =>
        {
            var comResult = CoInitializeEx(IntPtr.Zero, CoInitMultithreaded);
            try
            {
                ToastNotificationManager.History.Clear(Aumid);
            }
            catch (Exception error)
            {
                log?.Invoke($"rest reminders: cannot clear history: {error}");
            }

            try
            {
                RemoveAllScheduledToasts();
            }
            catch (Exception error)
            {
                log?.Invoke($"rest reminders: cannot clear schedule: {error}");
            }
            finally
            {
                if (comResult >= 0)
                {
                    CoUninitialize();
                }
            }
        });
        thread.IsBackground = true;
        thread.SetApartmentState(ApartmentState.MTA);
        thread.Start();
        thread.Join(TimeSpan.FromSeconds(2));
#else
        _ = log;
#endif
    }

#if WINDOWS
    [ComImport]
    [Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink
    {
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLinkW
    {
        void GetPath(IntPtr pszFile, int cch, IntPtr pfd, uint fFlags);

        void GetIDList(out IntPtr ppidl);

        void SetIDList(IntPtr pidl);

        void GetDescription(IntPtr pszName, int cch);

        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);

        void GetWorkingDirectory(IntPtr pszDir, int cch);

        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);

        void GetArguments(IntPtr pszArgs, int cch);

        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);

        void GetHotkey(out short pwHotkey);

        void SetHotkey(short wHotkey);

        void GetShowCmd(out int piShowCmd);

        void SetShowCmd(int iShowCmd);

        void GetIconLocation(IntPtr pszIconPath, int cch, out int piIcon);

        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);

        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, uint dwReserved);

        void Resolve(IntPtr hwnd, uint fFlags);

        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("0000010b-0000-0000-C000-000000000046")]
    private interface IPersistFile
    {
        void GetClassID(out Guid pClassID);

        [PreserveSig]
        int IsDirty();

        void Load([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, uint dwMode);

        void Save([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, [MarshalAs(UnmanagedType.Bool)] bool fRemember);

        void SaveCompleted([MarshalAs(UnmanagedType.LPWStr)] string pszFileName);

        void GetCurFile(out IntPtr ppszFileName);
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct PropertyKey
    {
        public Guid fmtid;
        public uint pid;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropVariant
    {
        public ushort vt;
        public ushort r1;
        public ushort r2;
        public ushort r3;
        public IntPtr p1;
        public IntPtr p2;
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99")]
    private interface IPropertyStore
    {
        [PreserveSig]
        int GetCount(out uint cProps);

        [PreserveSig]
        int GetAt(uint iProp, out PropertyKey pkey);

        [PreserveSig]
        int GetValue(ref PropertyKey key, out PropVariant pv);

        [PreserveSig]
        int SetValue(ref PropertyKey key, ref PropVariant pv);

        [PreserveSig]
        int Commit();
    }

    [DllImport("propsys.dll", CharSet = CharSet.Unicode)]
    private static extern int InitPropVariantFromString(string psz, out PropVariant ppropvar);

    [DllImport("propsys.dll")]
    private static extern int PropVariantClear(ref PropVariant pvar);

    private const uint CoInitApartmentThreaded = 0x2;
    private const uint CoInitMultithreaded = 0x0;

    [DllImport("ole32.dll")]
    private static extern int CoInitializeEx(IntPtr pvReserved, uint dwCoInit);

    [DllImport("ole32.dll")]
    private static extern void CoUninitialize();
#endif
}
