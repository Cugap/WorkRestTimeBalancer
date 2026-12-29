using System.Text;
using WorkRestTimeBalancer.App.Notifications;
using WorkRestTimeBalancer.App.Ports;
using WorkRestTimeBalancer.Core;
using Xunit;

namespace WorkRestTimeBalancer.App.Tests.Logic;

public sealed class PlatformHelpersTest : IDisposable
{
    private readonly string _dir;

    public PlatformHelpersTest()
    {
        _dir = Path.Combine(Path.GetTempPath(), "wrb-plan-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    [Fact]
    public void FileTextEncodeWritesUtf8WithoutBom()
    {
        var bytes = DocumentFileText.Encode("Привет, JSON");

        Assert.False(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF);
        Assert.Equal("Привет, JSON", Encoding.UTF8.GetString(bytes));
    }

    [Fact]
    public void FileTextDecodeToleratesMalformedBytesLikeDartAllowMalformed()
    {
        var bytes = new byte[] { 0xC3, 0x28, (byte)'a' };

        var text = DocumentFileText.Decode(bytes);

        Assert.Equal("\uFFFD(a", text);
    }

    [Fact]
    public void FileTextDecodeStripsUtf8Bom()
    {
        var bytes = new byte[] { 0xEF, 0xBB, 0xBF, (byte)'{', (byte)'}' };

        Assert.Equal("{}", DocumentFileText.Decode(bytes));
    }

    [Fact]
    public void AndroidExactAlarmRuleUsesExactBeforeSAndWhenAllowed()
    {
        Assert.True(AndroidNotificationRules.ShouldUseExactAlarm(sdkInt: 30, canScheduleExactAlarms: false));
        Assert.False(AndroidNotificationRules.ShouldUseExactAlarm(sdkInt: 31, canScheduleExactAlarms: false));
        Assert.True(AndroidNotificationRules.ShouldUseExactAlarm(sdkInt: 31, canScheduleExactAlarms: true));
        Assert.True(AndroidNotificationRules.ShouldUseExactAlarm(sdkInt: 34, canScheduleExactAlarms: true));
    }

    [Fact]
    public void AndroidNotificationRequestCodesAndPayloadMatchContract()
    {
        Assert.Equal(5650 + 100000, AndroidNotificationRules.OfferContentRequestCode(5650));
        Assert.Equal(RestNotifications.TestNotificationId + 200000, AndroidNotificationRules.TestOfferRequestCode(RestNotifications.TestNotificationId));
        Assert.True(AndroidNotificationRules.IsOfferPayload(RestNotifications.RestReminderPayload));
        Assert.False(AndroidNotificationRules.IsOfferPayload("other"));
        Assert.False(AndroidNotificationRules.IsOfferPayload(null));
    }

    [Fact]
    public void AndroidStrictModeConstantsMatchContract()
    {
        Assert.Equal("strict_mode_service", AndroidNotificationRules.StrictModeChannelId);
        Assert.Equal("Строгий режим", AndroidNotificationRules.StrictModeChannelName);
        Assert.Equal(
            "Держит приложение активным, пока действует строгий режим",
            AndroidNotificationRules.StrictModeChannelDescription);
        Assert.Equal(1001, AndroidNotificationRules.StrictModeNotificationId);
        Assert.Equal("com.cugap.work_rest_time_balancer.STRICT_START", AndroidNotificationRules.StrictModeActionStart);
        Assert.Equal("com.cugap.work_rest_time_balancer.STRICT_STOP", AndroidNotificationRules.StrictModeActionStop);
        Assert.Equal("Строгий режим", AndroidNotificationRules.StrictModeNotificationTitle);
        Assert.Equal(
            "Рабочий день идёт: приложение следит за отдыхом",
            AndroidNotificationRules.StrictModeNotificationText);
    }

    [Fact]
    public async Task PlanStoreRoundTripsItems()
    {
        var store = new ScheduledReminderPlanStore(_dir);
        var items = new List<ScheduledReminderPlanItem>
        {
            new(
                5650,
                "Пора отдохнуть",
                "Короткий отдых · 3 мин",
                new DateTime(2026, 3, 4, 9, 25, 0),
                "rest_short",
                true,
                RestNotifications.RestReminderPayload),
            new(
                990001,
                "Проверка",
                "Тело",
                new DateTime(2026, 3, 4, 9, 30, 0),
                "rest_long",
                false,
                RestNotifications.RestReminderPayload),
        };

        await store.SaveAsync(items);

        var restored = await store.LoadAsync();
        Assert.Equal(items, restored);
        Assert.Equal([ScheduledReminderPlanStore.FileName], Directory.GetFiles(_dir).Select(name => Path.GetFileName(name)!).ToArray());
    }

    [Fact]
    public async Task PlanStoreUpsertAndRemoveUpdatePersistedPlan()
    {
        var store = new ScheduledReminderPlanStore(_dir);
        var first = new ScheduledReminderPlanItem(
            1, "t", "b", new DateTime(2026, 3, 4, 9, 25, 0), "rest_short", true, "rest:offer");
        var second = new ScheduledReminderPlanItem(
            2, "t", "b", new DateTime(2026, 3, 4, 9, 30, 0), "rest_long", false, "rest:offer");

        await store.UpsertAsync(first);
        await store.UpsertAsync(second);
        await store.UpsertAsync(first with { Body = "обновлено" });

        var restored = await store.LoadAsync();
        Assert.Equal(2, restored.Count);
        Assert.Equal("обновлено", restored.Single(item => item.Id == 1).Body);
        Assert.Equal(2, restored.Single(item => item.Id == 2).Id);

        await store.RemoveAsync(1);
        Assert.Equal([2], (await store.LoadAsync()).Select(item => item.Id));

        await store.ClearAsync();
        Assert.Empty(await store.LoadAsync());
    }

    [Fact]
    public async Task PlanStoreCorruptFileReadsAsEmptyWithoutThrowing()
    {
        var store = new ScheduledReminderPlanStore(_dir);
        await File.WriteAllTextAsync(store.FilePath, "{не json", TestContext.Current.CancellationToken);

        Assert.Empty(await store.LoadAsync());
    }

    [Fact]
    public async Task PlanStoreWritesAreSerializedAndLeaveOnlyTargetFile()
    {
        var store = new ScheduledReminderPlanStore(_dir);
        var first = new ScheduledReminderPlanItem(
            1, "t", new string('a', 10_000), new DateTime(2026, 3, 4, 9, 25, 0), "rest_short", true, "rest:offer");
        var second = new ScheduledReminderPlanItem(
            2, "t", "b", new DateTime(2026, 3, 4, 9, 30, 0), "rest_long", false, "rest:offer");

        await Task.WhenAll(store.UpsertAsync(first), store.UpsertAsync(second));

        var restored = await store.LoadAsync();
        Assert.Equal([1, 2], restored.Select(item => item.Id).OrderBy(id => id).ToArray());
        Assert.Equal(
            [ScheduledReminderPlanStore.FileName],
            Directory.GetFiles(_dir).Select(name => Path.GetFileName(name)!).ToArray());
    }
}
