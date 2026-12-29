using System;
using System.Reflection;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Media;
using WorkRestTimeBalancer.App.Desktop;
using WorkRestTimeBalancer.App.ViewModels;

namespace WorkRestTimeBalancer.Desktop.Platform;

/// <summary>
/// Нативное меню приложения на macOS: меню приложения («О программе» и «Выход»
/// с Cmd+Q) и меню «Правка» (вырезать, копировать, вставить, выделить всё).
/// На других платформах меню не устанавливается: там им соответствует трей.
/// «Выход» идёт тем же путём, что «Выход» в трее — через
/// <see cref="DesktopShell.OnExitRequested"/>, который сохраняет данные и
/// завершает процесс.
/// </summary>
public static class MacOsApplicationMenu
{
    public const string AppMenuHeader = ShellViewModel.WindowTitle;
    public const string AboutHeader = "О программе";
    public const string QuitHeader = "Выход";
    public const string EditMenuHeader = "Правка";
    public const string CutHeader = "Вырезать";
    public const string CopyHeader = "Копировать";
    public const string PasteHeader = "Вставить";
    public const string SelectAllHeader = "Выделить всё";

    private static Window? _aboutWindow;

    /// <summary>Ставит меню приложению только на macOS; на остальных платформах ничего не делает.</summary>
    public static void Install(PlatformKind platform, Action onQuit)
    {
        if (platform != PlatformKind.MacOS)
        {
            return;
        }

        var application = Application.Current;
        if (application is null)
        {
            return;
        }

        NativeMenu.SetMenu(application, Build(onQuit));
    }

    /// <summary>
    /// Меню для текущего приложения. <paramref name="focused"/> — элемент в
    /// фокусе, к которому применяются команды «Правки»; по умолчанию — фокус
    /// главного окна.
    /// </summary>
    public static NativeMenu Build(Action onQuit, Func<IInputElement?>? focused = null)
    {
        focused ??= FocusedElement;

        var appMenu = new NativeMenu
        {
            Items =
            {
                new NativeMenuItem(AboutHeader) { Command = new ActionCommand(ShowAboutWindow) },
                new NativeMenuItemSeparator(),
                new NativeMenuItem(QuitHeader)
                {
                    Command = new ActionCommand(onQuit),
                    Gesture = new KeyGesture(Key.Q, KeyModifiers.Meta),
                },
            },
        };

        var editMenu = new NativeMenu
        {
            Items =
            {
                new NativeMenuItem(CutHeader)
                {
                    Command = new EditCommand(focused, box => box.Cut(), box => box.CanCut),
                    Gesture = new KeyGesture(Key.X, KeyModifiers.Meta),
                },
                new NativeMenuItem(CopyHeader)
                {
                    Command = new EditCommand(focused, box => box.Copy(), box => box.CanCopy),
                    Gesture = new KeyGesture(Key.C, KeyModifiers.Meta),
                },
                new NativeMenuItem(PasteHeader)
                {
                    Command = new EditCommand(focused, box => box.Paste(), box => box.CanPaste),
                    Gesture = new KeyGesture(Key.V, KeyModifiers.Meta),
                },
                new NativeMenuItem(SelectAllHeader)
                {
                    Command = new EditCommand(focused, box => box.SelectAll()),
                    Gesture = new KeyGesture(Key.A, KeyModifiers.Meta),
                },
            },
        };

        return new NativeMenu
        {
            Items =
            {
                new NativeMenuItem(AppMenuHeader) { Menu = appMenu },
                new NativeMenuItem(EditMenuHeader) { Menu = editMenu },
            },
        };
    }

    private static IInputElement? FocusedElement() =>
        (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)
            ?.MainWindow
            ?.FocusManager
            .GetFocusedElement();

    /// <summary>Одно окно о программе: повторный выбор поднимает уже открытое.</summary>
    private static void ShowAboutWindow()
    {
        if (_aboutWindow is not null)
        {
            _aboutWindow.Activate();
            return;
        }

        var version = typeof(MacOsApplicationMenu).Assembly.GetName().Version;
        var about = new Window
        {
            Title = AboutHeader,
            CanResize = false,
            SizeToContent = SizeToContent.WidthAndHeight,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Content = new StackPanel
            {
                Margin = new Thickness(24),
                Spacing = 6,
                Children =
                {
                    new TextBlock
                    {
                        Text = ShellViewModel.WindowTitle,
                        FontSize = 20,
                        FontWeight = FontWeight.SemiBold,
                    },
                    new TextBlock { Text = $"Версия {version?.ToString(3) ?? string.Empty}" },
                },
            },
        };
        about.Closed += (_, _) => _aboutWindow = null;
        _aboutWindow = about;
        about.Show();
    }

    private sealed class ActionCommand(Action action) : ICommand
    {
        public event EventHandler? CanExecuteChanged
        {
            add { }
            remove { }
        }

        public bool CanExecute(object? parameter) => true;

        public void Execute(object? parameter) => action();
    }

    /// <summary>Команда «Правки»: действует на <see cref="TextBox"/> в фокусе и молча
    /// пропускает случай, когда такого элемента нет.</summary>
    private sealed class EditCommand(Func<IInputElement?> focused, Action<TextBox> apply, Func<TextBox, bool>? applies = null) : ICommand
    {
        public event EventHandler? CanExecuteChanged
        {
            add { }
            remove { }
        }

        public bool CanExecute(object? parameter) => Target() is { } box && Applies(box);

        public void Execute(object? parameter)
        {
            if (Target() is { } box && Applies(box))
            {
                apply(box);
            }
        }

        private TextBox? Target() => focused() as TextBox;

        private bool Applies(TextBox box) => applies is null || applies(box);
    }
}
