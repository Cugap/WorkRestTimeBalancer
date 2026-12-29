using System.Text.Json;
using WorkRestTimeBalancer.App.Storage;

namespace WorkRestTimeBalancer.App.Notifications;

/// <summary>Правила и константы Android-головы, не зависящие от Android API.</summary>
public static class AndroidNotificationRules
{
    public const string StrictModeChannelId = "strict_mode_service";
    public const string StrictModeChannelName = "Строгий режим";
    public const string StrictModeChannelDescription =
        "Держит приложение активным, пока действует строгий режим";
    public const int StrictModeNotificationId = 1001;
    public const string StrictModeActionStart =
        "com.cugap.work_rest_time_balancer.STRICT_START";
    public const string StrictModeActionStop =
        "com.cugap.work_rest_time_balancer.STRICT_STOP";
    public const string StrictModeNotificationTitle = "Строгий режим";
    public const string StrictModeNotificationText =
        "Рабочий день идёт: приложение следит за отдыхом";

    public const string ExtraId = "id";
    public const string ExtraTitle = "title";
    public const string ExtraBody = "body";
    public const string ExtraChannelId = "channelId";
    public const string ExtraPlaySound = "playSound";
    public const string ExtraPayload = "payload";

    public const int OfferRequestCodeOffset = 100000;
    public const int TestOfferRequestCodeOffset = 200000;

    /// <summary>API 31 (Android 12) и выше требует разрешения на точные будильники.</summary>
    public static bool ShouldUseExactAlarm(int sdkInt, bool canScheduleExactAlarms) =>
        sdkInt < 31 || canScheduleExactAlarms;

    public static bool IsOfferPayload(string? payload) =>
        payload == RestNotifications.RestReminderPayload;

    public static int OfferContentRequestCode(int id) => id + OfferRequestCodeOffset;

    public static int TestOfferRequestCode(int id) => id + TestOfferRequestCodeOffset;
}

/// <summary>Одно запланированное напоминание, сохранённое для перезапуска после загрузки.</summary>
public sealed record ScheduledReminderPlanItem(
    int Id,
    string Title,
    string Body,
    DateTime At,
    string ChannelId,
    bool PlaySound,
    string Payload);

/// <summary>
/// Раскладка напоминаний в приватном каталоге приложения: Android-платформа
/// обновляет её при планировании и отмене, а boot-receiver восстанавливает по
/// ней будильники после перезагрузки устройства.
/// </summary>
public sealed class ScheduledReminderPlanStore
{
    public const string FileName = "work_rest_scheduled_reminders.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
    };

    private readonly string _path;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public ScheduledReminderPlanStore(string directory)
    {
        _path = Path.Combine(directory, FileName);
    }

    public string FilePath => _path;

    public async Task<IReadOnlyList<ScheduledReminderPlanItem>> LoadAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            return await LoadCoreAsync().ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SaveAsync(IReadOnlyList<ScheduledReminderPlanItem> items)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            await SaveCoreAsync(items).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task UpsertAsync(ScheduledReminderPlanItem item)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            var items = (await LoadCoreAsync().ConfigureAwait(false)).ToList();
            items.RemoveAll(existing => existing.Id == item.Id);
            items.Add(item);
            await SaveCoreAsync(items).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task RemoveAsync(int id)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            var items = (await LoadCoreAsync().ConfigureAwait(false)).ToList();
            if (items.RemoveAll(existing => existing.Id == id) > 0)
            {
                await SaveCoreAsync(items).ConfigureAwait(false);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task ClearAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            await SaveCoreAsync(Array.Empty<ScheduledReminderPlanItem>()).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<List<ScheduledReminderPlanItem>> LoadCoreAsync()
    {
        if (!File.Exists(_path))
        {
            return new List<ScheduledReminderPlanItem>();
        }

        try
        {
            var raw = await File.ReadAllTextAsync(_path).ConfigureAwait(false);
            var items = JsonSerializer.Deserialize<List<ScheduledReminderPlanItem>>(raw, JsonOptions);
            if (items is null)
            {
                return new List<ScheduledReminderPlanItem>();
            }

            return items
                .Where(item => item is not null && !string.IsNullOrEmpty(item.Title))
                .ToList();
        }
        catch
        {
            // Повреждённая раскладка не должна мешать загрузке и будильникам.
            return new List<ScheduledReminderPlanItem>();
        }
    }

    private async Task SaveCoreAsync(IReadOnlyList<ScheduledReminderPlanItem> items)
    {
        var json = JsonSerializer.Serialize(items, JsonOptions);
        await AtomicFile.WriteAllTextAsync(_path, json).ConfigureAwait(false);
    }
}
