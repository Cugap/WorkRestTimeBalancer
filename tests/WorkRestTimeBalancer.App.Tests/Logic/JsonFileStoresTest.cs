using System.Text;
using WorkRestTimeBalancer.App.Diagnostics;
using WorkRestTimeBalancer.App.Session;
using WorkRestTimeBalancer.App.Storage;
using WorkRestTimeBalancer.App.Tests.Support;
using WorkRestTimeBalancer.Core;
using Xunit;

namespace WorkRestTimeBalancer.App.Tests.Logic;

/// <summary>
/// Хранение документа и журнала в JSON-файлах: атомарная запись,
/// последовательность записей и защита повреждённого файла.
/// </summary>
public sealed class JsonFileStoresTest : IDisposable
{
    private readonly string _dir;

    public JsonFileStoresTest()
    {
        _dir = Path.Combine(Path.GetTempPath(), "wrb-atomic-" + Guid.NewGuid().ToString("N"));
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
    public async Task DocumentWriteUsesTempFileInSameDirectoryAndLeavesOnlyTarget()
    {
        var store = new JsonFileDocumentStore(_dir);

        await store.WriteAsync("first");
        await store.WriteAsync("second");

        var files = Directory.GetFiles(_dir).Select(name => Path.GetFileName(name)!).ToArray();
        Assert.Equal([JsonFileDocumentStore.DefaultKey + ".json"], files);
        Assert.Equal("second", await store.ReadAsync());
    }

    [Fact]
    public async Task DocumentWritesAreSerializedInCallOrder()
    {
        var store = new JsonFileDocumentStore(_dir);
        var large = new string('a', 200_000);

        var first = store.WriteAsync(large);
        var second = store.WriteAsync("последний");
        await Task.WhenAll(first, second);

        Assert.Equal("последний", await store.ReadAsync());
        Assert.Equal(
            [JsonFileDocumentStore.DefaultKey + ".json"],
            Directory.GetFiles(_dir).Select(name => Path.GetFileName(name)!).ToArray());
    }

    [Fact]
    public async Task DocumentFileIsUtf8WithoutBom()
    {
        var store = new JsonFileDocumentStore(_dir);

        await store.WriteAsync("{\"formatVersion\":1}");

        var bytes = await File.ReadAllBytesAsync(store.FilePath, TestContext.Current.CancellationToken);
        Assert.False(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF);
        Assert.Equal("{\"formatVersion\":1}", Encoding.UTF8.GetString(bytes));
    }

    [Fact]
    public async Task CorruptDocumentOnDiskIsNotOverwrittenAndLeavesNoTempFiles()
    {
        var store = new JsonFileDocumentStore(_dir);
        await File.WriteAllTextAsync(
            store.FilePath,
            "{это не документ",
            TestContext.Current.CancellationToken);
        var session = await WorkDaySession.RestoreAsync(store);

        Assert.True(session.PersistenceBlocked);
        session.Engine.StartWorkDay(At(9));
        await session.SaveAsync();

        Assert.Equal(
            "{это не документ",
            await File.ReadAllTextAsync(store.FilePath, TestContext.Current.CancellationToken));
        Assert.Equal(
            [JsonFileDocumentStore.DefaultKey + ".json"],
            Directory.GetFiles(_dir).Select(name => Path.GetFileName(name)!).ToArray());
    }

    [Fact]
    public async Task ForeignVersionOnDiskIsNotOverwritten()
    {
        const string payload = "{\"formatVersion\":99,\"settings\":{},\"journal\":[]}";
        var store = new JsonFileDocumentStore(_dir);
        await File.WriteAllTextAsync(store.FilePath, payload, TestContext.Current.CancellationToken);
        var session = await WorkDaySession.RestoreAsync(store);

        Assert.True(session.PersistenceBlocked);
        await session.SaveAsync();

        Assert.Equal(
            payload,
            await File.ReadAllTextAsync(store.FilePath, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ReadFailureBlocksPersistenceInsteadOfOverwriting()
    {
        var store = new ThrowingReadStore();
        var session = await WorkDaySession.RestoreAsync(store);

        Assert.True(session.PersistenceBlocked);
        session.Engine.StartWorkDay(At(9));
        await session.SaveAsync();

        Assert.Equal(0, store.Writes);
    }

    [Fact]
    public async Task DocumentWriteFailureDoesNotLeaveTempFile()
    {
        var store = new JsonFileDocumentStore(_dir);
        Directory.CreateDirectory(store.FilePath);

        await Assert.ThrowsAnyAsync<Exception>(() => store.WriteAsync("x"));

        Assert.Empty(Directory.GetFiles(_dir, "*.tmp"));
        Assert.Empty(Directory.GetFiles(_dir));
    }

    [Fact]
    public async Task DiagnosticsStoreRoundTripsAndWritesAtomically()
    {
        var store = new JsonFileDiagnosticsStore(_dir);
        var entries = new List<DiagnosticsEntry>
        {
            new(At(9, 0), "первое"),
            new(At(9, 1), "второе"),
        };

        await store.WriteAsync(entries);

        var restored = await store.ReadAsync();
        Assert.Equal(entries, restored);
        var files = Directory.GetFiles(_dir).Select(name => Path.GetFileName(name)!).ToArray();
        Assert.Equal([JsonFileDiagnosticsStore.DefaultKey + ".json"], files);
    }

    [Fact]
    public async Task DiagnosticsWritesAreSerializedInCallOrder()
    {
        var store = new JsonFileDiagnosticsStore(_dir);
        var many = Enumerable.Range(0, 1000)
            .Select(index => new DiagnosticsEntry(At(9, 0).AddSeconds(index), new string('ж', 200)))
            .ToList();
        var last = new List<DiagnosticsEntry> { new(At(10, 0), "последнее") };

        var first = store.WriteAsync(many);
        var second = store.WriteAsync(last);
        await Task.WhenAll(first, second);

        var restored = await store.ReadAsync();
        Assert.Single(restored);
        Assert.Equal("последнее", restored[0].Message);
        Assert.Equal(
            [JsonFileDiagnosticsStore.DefaultKey + ".json"],
            Directory.GetFiles(_dir).Select(name => Path.GetFileName(name)!).ToArray());
    }

    [Fact]
    public async Task DiagnosticsLogPersistsThroughRealFileStore()
    {
        var first = new DiagnosticsLog(new JsonFileDiagnosticsStore(_dir));
        await first.LoadAsync();
        first.Record("запись");
        await first.FlushAsync();

        var second = new DiagnosticsLog(new JsonFileDiagnosticsStore(_dir));
        await second.LoadAsync();

        Assert.Equal(["запись"], second.Entries.Select(entry => entry.Message));
    }


    [Fact]
    public async Task CorruptDiagnosticsFileReadsAsEmpty()
    {
        var store = new JsonFileDiagnosticsStore(_dir);
        await File.WriteAllTextAsync(store.FilePath, "{не массив", TestContext.Current.CancellationToken);

        Assert.Empty(await store.ReadAsync());
    }

    private sealed class ThrowingReadStore : LocalDocumentStore
    {
        public int Writes { get; private set; }

        public Task<string?> ReadAsync() => throw new IOException("диск недоступен");

        public Task WriteAsync(string document)
        {
            Writes++;
            return Task.CompletedTask;
        }
    }
}
