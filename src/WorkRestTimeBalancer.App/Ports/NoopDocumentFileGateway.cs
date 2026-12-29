using WorkRestTimeBalancer.Core;

namespace WorkRestTimeBalancer.App.Ports;

/// <summary>Заглушка файловых диалогов до подключения платформенного шлюза.</summary>
public sealed class NoopDocumentFileGateway : DocumentFileGateway
{
    public Task<bool> SaveAsync(string contents, string suggestedName) => Task.FromResult(false);

    public Task<string?> PickAsync() => Task.FromResult<string?>(null);
}
