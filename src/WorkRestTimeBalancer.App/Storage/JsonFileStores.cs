using System.Text;
using WorkRestTimeBalancer.App.Diagnostics;
using WorkRestTimeBalancer.Core;

namespace WorkRestTimeBalancer.App.Storage;

/// <summary>
/// Локальное хранилище документа в JSON-файле каталога данных приложения.
/// Ключ задаёт имя файла; по умолчанию — <see cref="DefaultKey"/>.
/// Запись атомарна, а вызовы записи выполняются строго по очереди.
/// </summary>
public sealed class JsonFileDocumentStore : LocalDocumentStore
{
    public const string DefaultKey = "work_rest_document";

    private static readonly UTF8Encoding Utf8WithoutBom = new(false);

    private readonly string _path;
    private readonly SemaphoreSlim _writeGate = new(1, 1);

    public JsonFileDocumentStore(string directory, string key = DefaultKey)
    {
        Key = key;
        _path = Path.Combine(directory, key + ".json");
    }

    public string Key { get; }

    public string FilePath => _path;

    public async Task<string?> ReadAsync()
    {
        if (!File.Exists(_path))
        {
            return null;
        }

        return await File.ReadAllTextAsync(_path, Encoding.UTF8).ConfigureAwait(false);
    }

    public async Task WriteAsync(string document)
    {
        await _writeGate.WaitAsync().ConfigureAwait(false);
        try
        {
            await AtomicFile.WriteAllTextAsync(_path, document, Utf8WithoutBom).ConfigureAwait(false);
        }
        finally
        {
            _writeGate.Release();
        }
    }
}

/// <summary>
/// Хранилище журнала диагностики в JSON-файле каталога данных приложения.
/// Запись атомарна и сериализована.
/// </summary>
public sealed class JsonFileDiagnosticsStore : IDiagnosticsStore
{
    public const string DefaultKey = "work_rest_diagnostics";

    private static readonly UTF8Encoding Utf8WithoutBom = new(false);

    private readonly string _path;
    private readonly SemaphoreSlim _writeGate = new(1, 1);

    public JsonFileDiagnosticsStore(string directory, string key = DefaultKey)
    {
        Key = key;
        _path = Path.Combine(directory, key + ".json");
    }

    public string Key { get; }

    public string FilePath => _path;

    public async Task<List<DiagnosticsEntry>> ReadAsync()
    {
        if (!File.Exists(_path))
        {
            return new List<DiagnosticsEntry>();
        }

        var raw = await File.ReadAllTextAsync(_path, Encoding.UTF8).ConfigureAwait(false);
        return DiagnosticsJson.Parse(raw);
    }

    public async Task WriteAsync(IReadOnlyList<DiagnosticsEntry> entries)
    {
        await _writeGate.WaitAsync().ConfigureAwait(false);
        try
        {
            await AtomicFile.WriteAllTextAsync(
                _path,
                DiagnosticsJson.Serialize(entries),
                Utf8WithoutBom).ConfigureAwait(false);
        }
        finally
        {
            _writeGate.Release();
        }
    }
}
