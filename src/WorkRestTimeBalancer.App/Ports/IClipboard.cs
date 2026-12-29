namespace WorkRestTimeBalancer.App.Ports;

/// <summary>Буфер обмена: кнопка «Копировать» на экране диагностики.</summary>
public interface IClipboard
{
    Task SetTextAsync(string text);
}

public sealed class NullClipboard : IClipboard
{
    public Task SetTextAsync(string text) => Task.CompletedTask;
}
