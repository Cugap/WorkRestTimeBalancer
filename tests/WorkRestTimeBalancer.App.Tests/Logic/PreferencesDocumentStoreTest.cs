using WorkRestTimeBalancer.App.Storage;
using WorkRestTimeBalancer.Core;
using Xunit;

namespace WorkRestTimeBalancer.App.Tests.Logic;

/// <summary>
/// Адаптер локального хранилища: в Flutter это SharedPreferences, в .NET —
/// JSON-файл каталога данных. Проверяется тот же контракт порта.
/// </summary>
public sealed class PreferencesDocumentStoreTest : IDisposable
{
    private readonly string _dir;

    public PreferencesDocumentStoreTest()
    {
        _dir = Path.Combine(Path.GetTempPath(), "wrb-store-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    private static DateTime At(int hour, int minute = 0) => new(2026, 3, 4, hour, minute, 0);

    [Fact]
    public async Task AdapterReturnsWrittenDocumentAsIs()
    {
        var engine = new WorkDayEngine(
            settings: RhythmSettings.Defaults with { SoundEnabled = false });
        engine.StartWorkDay(At(9));
        var document = engine.Document().ToJsonString();

        await new JsonFileDocumentStore(_dir).WriteAsync(document);

        Assert.Equal(document, await new JsonFileDocumentStore(_dir).ReadAsync());
    }

    [Fact]
    public async Task WithoutDocumentAdapterReturnsNull()
    {
        Assert.Null(await new JsonFileDocumentStore(_dir).ReadAsync());
    }

    [Fact]
    public async Task WrittenDocumentParsesInCoreAfterRestart()
    {
        var engine = new WorkDayEngine();
        engine.StartWorkDay(At(9));
        engine.Snapshot(At(9, 10));

        await new JsonFileDocumentStore(_dir).WriteAsync(engine.Document().ToJsonString());

        var payload = await new JsonFileDocumentStore(_dir).ReadAsync();
        var restored = PersistedDocument.FromJsonString(payload!);

        Assert.NotNull(restored.Day);
        Assert.Equal(WorkDayPhase.Running, restored.Day!.Phase);
        Assert.Equal([WorkDayEvent.Started(At(9))], restored.Journal);
        Assert.Equal(RhythmSettings.Defaults, restored.Settings);
    }

    [Fact]
    public async Task DocumentUnderCustomKeyDoesNotCollideWithMain()
    {
        var store = new JsonFileDocumentStore(_dir);
        var other = new JsonFileDocumentStore(_dir, JsonFileDocumentStore.DefaultKey + ".export");

        await store.WriteAsync("основной");
        await other.WriteAsync("перенос");

        Assert.Equal("основной", await store.ReadAsync());
        Assert.Equal("перенос", await other.ReadAsync());
    }
}
