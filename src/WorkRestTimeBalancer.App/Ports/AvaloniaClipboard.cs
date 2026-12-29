using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Threading;

namespace WorkRestTimeBalancer.App.Ports;

/// <summary>Буфер обмена Avalonia для кнопки «Копировать» в диагностике.</summary>
public sealed class AvaloniaClipboard : IClipboard
{
    private Func<TopLevel?> _topLevel = () => null;

    public void Attach(TopLevel topLevel) => _topLevel = () => topLevel;

    public void AttachProvider(Func<TopLevel?> topLevel) => _topLevel = topLevel;

    public async Task SetTextAsync(string text)
    {
        var topLevel = _topLevel();
        if (topLevel is null)
        {
            return;
        }

        if (Dispatcher.UIThread.CheckAccess())
        {
            await SetOnTopLevelAsync(topLevel, text).ConfigureAwait(true);
            return;
        }

        await Dispatcher.UIThread.InvokeAsync(() => SetOnTopLevelAsync(topLevel, text));
    }

    private static async Task SetOnTopLevelAsync(TopLevel topLevel, string text)
    {
        var clipboard = topLevel.Clipboard;
        if (clipboard is null)
        {
            return;
        }

        await clipboard.SetTextAsync(text).ConfigureAwait(true);
    }
}
