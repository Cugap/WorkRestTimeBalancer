using WorkRestTimeBalancer.App.Desktop;
using WorkRestTimeBalancer.App.Diagnostics;
using WorkRestTimeBalancer.App.Strict;
using WorkRestTimeBalancer.Core;

namespace WorkRestTimeBalancer.App.Tests.Support;

public sealed class FakeDocumentStore : LocalDocumentStore
{
    public FakeDocumentStore(string? document = null) => Document = document;

    public string? Document { get; set; }

    public int Writes { get; private set; }

    public Task<string?> ReadAsync() => Task.FromResult(Document);

    public Task WriteAsync(string document)
    {
        Writes++;
        Document = document;
        return Task.CompletedTask;
    }
}

public sealed class FakeFileGateway : DocumentFileGateway
{
    public FakeFileGateway(string? picked = null, bool saveSucceeds = true)
    {
        Picked = picked;
        SaveSucceeds = saveSucceeds;
    }

    public string? Picked { get; set; }

    public bool SaveSucceeds { get; set; }

    public List<string> Saved { get; } = new();

    public int Picks { get; private set; }

    public Task<bool> SaveAsync(string contents, string suggestedName)
    {
        Saved.Add(contents);
        return Task.FromResult(SaveSucceeds);
    }

    public Task<string?> PickAsync()
    {
        Picks++;
        return Task.FromResult(Picked);
    }
}

public sealed class FakeDiagnosticsStore : IDiagnosticsStore
{
    public List<DiagnosticsEntry> Entries { get; set; } = new();

    public int Writes { get; private set; }

    public Task<List<DiagnosticsEntry>> ReadAsync() => Task.FromResult(new List<DiagnosticsEntry>(Entries));

    public Task WriteAsync(IReadOnlyList<DiagnosticsEntry> entries)
    {
        Writes++;
        Entries = new List<DiagnosticsEntry>(entries);
        return Task.CompletedTask;
    }
}

public sealed class FakeKeepScreenOnPort : IKeepScreenOnPort
{
    public Exception? Failure { get; set; }

    public List<bool> Calls { get; } = new();

    public bool Enabled => Calls.Count > 0 && Calls[^1];

    public int EnableCalls => Calls.Count(value => value);

    public Task SetEnabledAsync(bool enabled)
    {
        Calls.Add(enabled);
        if (Failure is not null)
        {
            throw Failure;
        }

        return Task.CompletedTask;
    }
}

public sealed class FakeStrictHoldPort : IStrictHoldPort
{
    public List<bool> Calls { get; } = new();

    public Exception? Failure { get; set; }

    public Task SetHoldAsync(bool hold)
    {
        Calls.Add(hold);
        if (Failure is not null)
        {
            throw Failure;
        }

        return Task.CompletedTask;
    }
}

public sealed class FakeStrictBackgroundPort : IStrictBackgroundPort
{
    public List<bool> Calls { get; } = new();

    public bool Result { get; set; } = true;

    public Exception? Failure { get; set; }

    public Task<bool> SetEnabledAsync(bool enabled)
    {
        Calls.Add(enabled);
        if (Failure is not null)
        {
            throw Failure;
        }

        return Task.FromResult(Result);
    }
}

public sealed class RecordingReminderPort : RestReminderPort
{
    public List<RestReminder> Planned { get; } = new();

    public List<RestReminder> Dismissed { get; } = new();

    public RestReminder? LastKeep { get; set; }

    public int CancelAllCalls { get; set; }

    public Task CancelAllAsync(RestReminder? keep = null)
    {
        CancelAllCalls++;
        LastKeep = keep;
        Planned.Clear();
        return Task.CompletedTask;
    }

    public Task DismissAsync(RestReminder reminder)
    {
        Dismissed.Add(reminder);
        Planned.Remove(reminder);
        return Task.CompletedTask;
    }

    public Task ScheduleAsync(RestReminder reminder)
    {
        Planned.Add(reminder);
        return Task.CompletedTask;
    }
}

public sealed class FakeClipboard : global::WorkRestTimeBalancer.App.Ports.IClipboard
{
    public string? Text { get; private set; }

    public Task SetTextAsync(string text)
    {
        Text = text;
        return Task.CompletedTask;
    }
}
