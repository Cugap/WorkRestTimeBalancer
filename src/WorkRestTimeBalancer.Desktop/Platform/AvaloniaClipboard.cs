using Avalonia.Controls;
using Avalonia.Input.Platform;
using AppClipboard = WorkRestTimeBalancer.App.Ports.IClipboard;

namespace WorkRestTimeBalancer.Desktop.Platform;

/// <summary>Буфер обмена Avalonia для кнопки «Копировать» в диагностике.</summary>
public sealed class AvaloniaClipboard : AppClipboard
{
    private TopLevel? _topLevel;

    public void Attach(TopLevel topLevel) => _topLevel = topLevel;

    public async Task SetTextAsync(string text)
    {
        var clipboard = _topLevel?.Clipboard;
        if (clipboard is null)
        {
            return;
        }

        await clipboard.SetTextAsync(text).ConfigureAwait(false);
    }
}
