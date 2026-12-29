using WorkRestTimeBalancer.Core;

namespace WorkRestTimeBalancer.App.Ports;

/// <summary>
/// Заглушка файловых диалогов по умолчанию: ничего не сохраняет и не открывает.
/// Головы подключают платформенный шлюз (например, <c>StorageProviderDocumentFileGateway</c>).
/// </summary>
public sealed class NoopDocumentFileGateway : DocumentFileGateway
{
    public Task<bool> SaveAsync(string contents, string suggestedName) => Task.FromResult(false);

    public Task<string?> PickAsync() => Task.FromResult<string?>(null);
}
