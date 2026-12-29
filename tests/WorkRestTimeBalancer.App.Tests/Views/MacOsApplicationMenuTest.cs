using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using WorkRestTimeBalancer.App.Desktop;
using WorkRestTimeBalancer.Desktop.Platform;
using Xunit;

namespace WorkRestTimeBalancer.App.Tests.Views;

/// <summary>
/// Нативное меню приложения: строится только на macOS, «Выход» идёт тем же
/// путём, что «Выход» в трее, меню «Правка» даёт Cut/Copy/Paste/Select All.
/// </summary>
public sealed class MacOsApplicationMenuTest : IDisposable
{
    public void Dispose() => NativeMenu.SetMenu(Application.Current!, null);

    private static NativeMenu? Install(PlatformKind platform, Action onQuit)
    {
        MacOsApplicationMenu.Install(platform, onQuit);
        return NativeMenu.GetMenu(Application.Current!);
    }

    private static NativeMenuItem Item(NativeMenu menu, string header) =>
        Flatten(menu).Single(item => item.Header == header);

    private static IEnumerable<NativeMenuItem> Flatten(NativeMenu menu)
    {
        foreach (var item in menu.Items.OfType<NativeMenuItem>())
        {
            yield return item;
            if (item.Menu is not null)
            {
                foreach (var nested in Flatten(item.Menu))
                {
                    yield return nested;
                }
            }
        }
    }

    private static void Press(NativeMenuItem item)
    {
        var command = item.Command
            ?? throw new InvalidOperationException($"item '{item.Header}' has no command");
        command.Execute(null);
    }

    [AvaloniaTheory]
    [InlineData(PlatformKind.Windows)]
    [InlineData(PlatformKind.Linux)]
    [InlineData(PlatformKind.Android)]
    [InlineData(PlatformKind.Other)]
    public void OtherPlatformsGetNoNativeMenu(PlatformKind platform)
    {
        Assert.Null(Install(platform, () => { }));
    }

    [AvaloniaFact]
    public void MacOsGetsAppAndEditMenus()
    {
        var menu = Install(PlatformKind.MacOS, () => { });

        Assert.NotNull(menu);
        Assert.Equal(
            ["WorkRestTimeBalancer", "Правка"],
            menu!.Items.OfType<NativeMenuItem>().Select(item => item.Header));

        var appMenu = (NativeMenuItem)menu.Items[0];
        Assert.Equal(
            ["О программе", "Выход"],
            appMenu.Menu!.Items
                .OfType<NativeMenuItem>()
                .Where(item => item is not NativeMenuItemSeparator)
                .Select(item => item.Header));
    }

    [AvaloniaFact]
    public void QuitItemIsCmdPlusQAndRoutesToTheExitPath()
    {
        var exits = 0;
        var menu = Install(PlatformKind.MacOS, () => exits++);

        var quit = Item(menu!, "Выход");
        Assert.Equal(Key.Q, quit.Gesture?.Key);
        Assert.Equal(KeyModifiers.Meta, quit.Gesture?.KeyModifiers);

        Press(quit);

        Assert.Equal(1, exits);
    }

    [AvaloniaFact]
    public void AboutItemHasACmdFreeCommand()
    {
        var menu = Install(PlatformKind.MacOS, () => { });

        var about = Item(menu!, "О программе");

        Assert.NotNull(about.Command);
        Assert.Null(about.Gesture);
    }

    [AvaloniaFact]
    public void EditMenuHasCutCopyPasteAndSelectAll()
    {
        var menu = Install(PlatformKind.MacOS, () => { });

        var edit = (NativeMenuItem)menu!.Items[1];
        Assert.Equal(
            ["Вырезать", "Копировать", "Вставить", "Выделить всё"],
            edit.Menu!.Items.OfType<NativeMenuItem>().Select(item => item.Header));
        Assert.Equal(
            [Key.X, Key.C, Key.V, Key.A],
            edit.Menu!.Items.OfType<NativeMenuItem>().Select(item => item.Gesture?.Key));
        Assert.All(
            edit.Menu!.Items.OfType<NativeMenuItem>(),
            item => Assert.Equal(KeyModifiers.Meta, item.Gesture?.KeyModifiers));
    }

    [AvaloniaFact]
    public void EditCommandsActOnTheFocusedTextBox()
    {
        var box = new TextBox { Text = "привет мир" };
        var menu = MacOsApplicationMenu.Build(() => { }, focused: () => box);

        Press(Item(menu, "Выделить всё"));

        Assert.Equal(0, box.SelectionStart);
        Assert.Equal("привет мир".Length, box.SelectionEnd);
    }

    [AvaloniaFact]
    public void EditCommandsDoNothingWithoutAFocusedTextBox()
    {
        var menu = MacOsApplicationMenu.Build(() => { }, focused: () => null);

        foreach (var header in new[] { "Вырезать", "Копировать", "Вставить", "Выделить всё" })
        {
            Press(Item(menu, header));
        }
    }
}
