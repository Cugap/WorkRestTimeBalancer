using System.Text.Json;
using System.Text.Json.Serialization;

namespace WorkRestTimeBalancer.App.Diagnostics;

/// <summary>Одна запись журнала: когда и что произошло.</summary>
public sealed record DiagnosticsEntry(DateTime At, string Message);

/// <summary>Хранилище журнала. В приложении — файл или локальные настройки, в тестах — память.</summary>
public interface IDiagnosticsStore
{
    Task<List<DiagnosticsEntry>> ReadAsync();

    Task WriteAsync(IReadOnlyList<DiagnosticsEntry> entries);
}

/// <summary>
/// Журнал последних событий приложения. Хранится ограниченное число записей,
/// они переживают закрытие процесса, а записи идут строго по очереди.
/// </summary>
public sealed class DiagnosticsLog
{
    private readonly IDiagnosticsStore _store;
    private readonly int _limit;
    private readonly Func<DateTime> _now;
    private readonly List<DiagnosticsEntry> _entries = new();
    private Task _writes = Task.CompletedTask;

    public DiagnosticsLog(IDiagnosticsStore store, int limit = 200, Func<DateTime>? now = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        _store = store;
        _limit = limit;
        _now = now ?? (() => DateTime.Now);
    }

    public IReadOnlyList<DiagnosticsEntry> Entries => _entries.ToArray();

    public async Task LoadAsync()
    {
        try
        {
            var loaded = await _store.ReadAsync().ConfigureAwait(false);
            _entries.Clear();
            if (loaded.Count > _limit)
            {
                _entries.AddRange(loaded.Skip(loaded.Count - _limit));
            }
            else
            {
                _entries.AddRange(loaded);
            }
        }
        catch
        {
            // Журнал не должен мешать запуску приложения: начинаем с пустого.
        }
    }

    public void Record(string message)
    {
        _entries.Add(new DiagnosticsEntry(_now(), message));
        if (_entries.Count > _limit)
        {
            _entries.RemoveRange(0, _entries.Count - _limit);
        }

        var snapshot = _entries.ToArray();
        _writes = ContinueWriteAsync(_writes, async () =>
        {
            try
            {
                await _store.WriteAsync(snapshot).ConfigureAwait(false);
            }
            catch
            {
                // Сбой записи журнала не должен мешать приложению.
            }
        });
    }

    public async Task ClearAsync()
    {
        _entries.Clear();
        _writes = ContinueWriteAsync(_writes, async () =>
        {
            try
            {
                await _store.WriteAsync(Array.Empty<DiagnosticsEntry>()).ConfigureAwait(false);
            }
            catch
            {
                // Сбой записи журнала не должен мешать приложению.
            }
        });
        await _writes.ConfigureAwait(false);
    }

    /// <summary>Дождаться записи всех уже поставленных в очередь изменений.</summary>
    public Task FlushAsync() => _writes;

    private static async Task ContinueWriteAsync(Task previous, Func<Task> write)
    {
        try
        {
            await previous.ConfigureAwait(false);
        }
        catch
        {
            // Предыдущая запись уже обработала свой сбой.
        }

        try
        {
            await write().ConfigureAwait(false);
        }
        catch
        {
            // Сбой записи журнала не должен мешать приложению.
        }
    }
}

/// <summary>Формат JSON журнала: массив объектов <c>{at, message}</c>.</summary>
public static class DiagnosticsJson
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
    };

    private sealed record EntryDto(string At, string Message);

    public static string Serialize(IReadOnlyList<DiagnosticsEntry> entries)
    {
        var dto = entries
            .Select(entry => new EntryDto(
                entry.At.ToString("yyyy-MM-ddTHH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture),
                entry.Message))
            .ToArray();
        return JsonSerializer.Serialize(dto, Options);
    }

    public static List<DiagnosticsEntry> Parse(string? raw)
    {
        if (string.IsNullOrEmpty(raw))
        {
            return new List<DiagnosticsEntry>();
        }

        try
        {
            var items = JsonSerializer.Deserialize<List<EntryDto>>(raw, Options);
            if (items is null)
            {
                return new List<DiagnosticsEntry>();
            }

            var result = new List<DiagnosticsEntry>();
            foreach (var item in items)
            {
                if (item is null || item.At is null || item.Message is null)
                {
                    continue;
                }

                result.Add(new DiagnosticsEntry(DateTime.Parse(item.At, System.Globalization.CultureInfo.InvariantCulture), item.Message));
            }

            return result;
        }
        catch
        {
            return new List<DiagnosticsEntry>();
        }
    }
}
