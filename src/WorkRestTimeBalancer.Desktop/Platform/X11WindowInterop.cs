using System;
using System.Runtime.InteropServices;

namespace WorkRestTimeBalancer.Desktop.Platform;

/// <summary>
/// Минимальный набор X11/EWMH-операций для строгого удержания окна:
/// keep-above, липкость на всех рабочих областях, активация, urgency hint и
/// проверка, что фокус у панели или всплывающего меню (тогда окно не поднимаем).
/// Операции — лучшее усилие: если libX11 или окно недоступны, они ничего не
/// делают и не роняют приложение.
/// </summary>
internal static class X11WindowInterop
{
    private const string LibX11 = "libX11.so.6";
    private const int ClientMessageType = 33;
    private const long SubstructureRedirectMask = 0x80000;
    private const long SubstructureNotifyMask = 0x100000;
    private const long UrgencyHintFlag = 0x100;
    private const ulong XaAtom = 4;
    private const ulong XaWindow = 33;
    private const int XEventSize = 192;

    private static readonly string[] PanelOrPopupTypes =
    [
        "_NET_WM_WINDOW_TYPE_DOCK",
        "_NET_WM_WINDOW_TYPE_POPUP_MENU",
        "_NET_WM_WINDOW_TYPE_DROPDOWN_MENU",
        "_NET_WM_WINDOW_TYPE_TOOLTIP",
        "_NET_WM_WINDOW_TYPE_NOTIFICATION",
        "_NET_WM_WINDOW_TYPE_COMBO",
        "_NET_WM_WINDOW_TYPE_DND",
    ];

    public static readonly (bool Above, bool Sticky) DefaultState = (false, false);

    public static (bool Above, bool Sticky) QueryWindowState(IntPtr xid)
    {
        var result = DefaultState;
        TryWithDisplay((display, _) =>
        {
            var stateAtom = XInternAtom(display, "_NET_WM_STATE", false);
            if (stateAtom == 0)
            {
                return;
            }

            if (!TryReadAtomList(display, (ulong)xid.ToInt64(), stateAtom, out var atoms))
            {
                return;
            }

            var above = XInternAtom(display, "_NET_WM_STATE_ABOVE", true);
            var sticky = XInternAtom(display, "_NET_WM_STATE_STICKY", true);
            result = (atoms.Contains(above), atoms.Contains(sticky));
        });
        return result;
    }

    public static void SetWmState(IntPtr xid, bool above, bool sticky)
    {
        TryWithDisplay((display, root) =>
        {
            var stateAtom = XInternAtom(display, "_NET_WM_STATE", false);
            var aboveAtom = XInternAtom(display, "_NET_WM_STATE_ABOVE", false);
            var stickyAtom = XInternAtom(display, "_NET_WM_STATE_STICKY", false);
            if (stateAtom == 0)
            {
                return;
            }

            SendWmState(display, root, (ulong)xid.ToInt64(), stateAtom, aboveAtom, 0, above ? 1 : 0);
            SendWmState(display, root, (ulong)xid.ToInt64(), stateAtom, stickyAtom, 0, sticky ? 1 : 0);
        });
    }

    public static void RequestActivate(IntPtr xid)
    {
        TryWithDisplay((display, root) =>
        {
            var window = (ulong)xid.ToInt64();
            XRaiseWindow(display, window);
            var activeAtom = XInternAtom(display, "_NET_ACTIVE_WINDOW", false);
            if (activeAtom != 0)
            {
                SendClientMessage(display, root, window, activeAtom, 2, 0, 0, 0);
            }

            XFlush(display);
        });
    }

    public static void SetUrgencyHint(IntPtr xid, bool urgent)
    {
        TryWithDisplay((display, _) =>
        {
            var window = (ulong)xid.ToInt64();
            var existing = XGetWMHints(display, window);
            var hints = existing != IntPtr.Zero
                ? Marshal.PtrToStructure<XWMHints>(existing)
                : default;
            if (existing != IntPtr.Zero)
            {
                XFree(existing);
            }

            var flags = hints.Flags.ToInt64();
            if (urgent)
            {
                flags |= UrgencyHintFlag;
            }
            else
            {
                if (existing == IntPtr.Zero)
                {
                    return;
                }

                flags &= ~UrgencyHintFlag;
            }

            hints.Flags = (IntPtr)flags;
            XSetWMHints(display, window, ref hints);
            XFlush(display);
        });
    }

    /// <summary>
    /// Фокус сейчас у панели или всплывающего меню (например, меню трея):
    /// поднимать удержанное окно в ответ на такую потерю фокуса нельзя, иначе
    /// меню закроется и «Выход» или «Закончить сейчас» не нажать.
    /// </summary>
    public static bool IsActiveWindowPanelOrPopup()
    {
        var result = false;
        TryWithDisplay((display, root) =>
        {
            var active = 0UL;
            var activeAtom = XInternAtom(display, "_NET_ACTIVE_WINDOW", false);
            if (activeAtom != 0 &&
                XGetWindowProperty(
                    display,
                    root,
                    activeAtom,
                    0,
                    1,
                    false,
                    XaWindow,
                    out var actualType,
                    out var actualFormat,
                    out var nitems,
                    out _,
                    out var data) == 0 &&
                data != IntPtr.Zero)
            {
                try
                {
                    if (actualType == XaWindow && actualFormat == 32 && nitems >= 1)
                    {
                        active = (ulong)Marshal.ReadInt64(data);
                    }
                }
                finally
                {
                    XFree(data);
                }
            }

            if (active != 0 && IsPanelOrPopup(display, active))
            {
                result = true;
                return;
            }

            if (XGetInputFocus(display, out var focused, out _) != 0 &&
                focused != 0 &&
                focused != 1 &&
                focused != active &&
                IsPanelOrPopup(display, focused))
            {
                result = true;
            }
        });
        return result;
    }

    private static bool IsPanelOrPopup(IntPtr display, ulong window)
    {
        if (XGetWindowAttributes(display, window, out var attributes) != 0 &&
            attributes.OverrideRedirect != 0)
        {
            return true;
        }

        var typeAtom = XInternAtom(display, "_NET_WM_WINDOW_TYPE", false);
        if (typeAtom == 0 ||
            !TryReadAtomList(display, window, typeAtom, out var types))
        {
            return false;
        }

        foreach (var name in PanelOrPopupTypes)
        {
            var atom = XInternAtom(display, name, true);
            if (atom != 0 && types.Contains(atom))
            {
                return true;
            }
        }

        return false;
    }

    private static bool TryReadAtomList(
        IntPtr display,
        ulong window,
        ulong property,
        out System.Collections.Generic.HashSet<ulong> atoms)
    {
        atoms = new System.Collections.Generic.HashSet<ulong>();
        if (XGetWindowProperty(
                display,
                window,
                property,
                0,
                32,
                false,
                XaAtom,
                out var actualType,
                out var actualFormat,
                out var nitems,
                out _,
                out var data) != 0 ||
            data == IntPtr.Zero)
        {
            return false;
        }

        try
        {
            if (actualType != XaAtom || actualFormat != 32)
            {
                return false;
            }

            for (var index = 0UL; index < nitems; index++)
            {
                atoms.Add((ulong)Marshal.ReadInt64(data, (int)index * 8));
            }

            return true;
        }
        finally
        {
            XFree(data);
        }
    }

    private static void SendWmState(
        IntPtr display,
        ulong root,
        ulong window,
        ulong stateAtom,
        ulong atom1,
        ulong atom2,
        long action)
    {
        SendClientMessage(
            display,
            root,
            window,
            stateAtom,
            action,
            (long)atom1,
            (long)atom2,
            1);
    }

    private static void SendClientMessage(
        IntPtr display,
        ulong root,
        ulong window,
        ulong messageType,
        long data0,
        long data1,
        long data2,
        long data3)
    {
        var message = Marshal.AllocHGlobal(XEventSize);
        try
        {
            for (var index = 0; index < XEventSize; index++)
            {
                Marshal.WriteByte(message, index, 0);
            }

            Marshal.WriteInt32(message, 0, ClientMessageType);
            Marshal.WriteInt32(message, 16, 1);
            Marshal.WriteIntPtr(message, 24, display);
            Marshal.WriteInt64(message, 32, (long)window);
            Marshal.WriteInt64(message, 40, (long)messageType);
            Marshal.WriteInt32(message, 48, 32);
            Marshal.WriteInt64(message, 56, data0);
            Marshal.WriteInt64(message, 64, data1);
            Marshal.WriteInt64(message, 72, data2);
            Marshal.WriteInt64(message, 80, data3);
            XSendEvent(
                display,
                root,
                false,
                SubstructureRedirectMask | SubstructureNotifyMask,
                message);
            XFlush(display);
        }
        finally
        {
            Marshal.FreeHGlobal(message);
        }
    }

    private static void TryWithDisplay(Action<IntPtr, ulong> action)
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")))
        {
            return;
        }

        IntPtr display = IntPtr.Zero;
        try
        {
            display = XOpenDisplay(IntPtr.Zero);
            if (display == IntPtr.Zero)
            {
                return;
            }

            action(display, XDefaultRootWindow(display));
        }
        catch
        {
            // X11 — лучшее усилие: отсутствие libX11 или дисплея не ошибка.
        }
        finally
        {
            if (display != IntPtr.Zero)
            {
                XCloseDisplay(display);
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XWMHints
    {
        public IntPtr Flags;
        public int Input;
        public int InitialState;
        public IntPtr IconPixmap;
        public IntPtr IconWindow;
        public int IconX;
        public int IconY;
        public IntPtr IconMask;
        public IntPtr WindowGroup;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XWindowAttributes
    {
        public int X;
        public int Y;
        public int Width;
        public int Height;
        public int BorderWidth;
        public int Depth;
        public IntPtr Visual;
        public ulong Root;
        public int Class;
        public int BitGravity;
        public int WinGravity;
        public int BackingStore;
        public ulong BackingPlanes;
        public ulong BackingPixel;
        public int SaveUnder;
        public ulong Colormap;
        public int MapInstalled;
        public int MapState;
        public long AllEventMasks;
        public long YourEventMask;
        public long DoNotPropagateMask;
        public int OverrideRedirect;
        public IntPtr Screen;
    }

    [DllImport(LibX11)]
    private static extern IntPtr XOpenDisplay(IntPtr display);

    [DllImport(LibX11)]
    private static extern int XCloseDisplay(IntPtr display);

    [DllImport(LibX11)]
    private static extern ulong XDefaultRootWindow(IntPtr display);

    [DllImport(LibX11)]
    private static extern ulong XInternAtom(
        IntPtr display,
        [MarshalAs(UnmanagedType.LPStr)] string atomName,
        [MarshalAs(UnmanagedType.Bool)] bool onlyIfExists);

    [DllImport(LibX11)]
    private static extern int XSendEvent(
        IntPtr display,
        ulong window,
        [MarshalAs(UnmanagedType.Bool)] bool propagate,
        long eventMask,
        IntPtr eventPtr);

    [DllImport(LibX11)]
    private static extern int XFlush(IntPtr display);

    [DllImport(LibX11)]
    private static extern int XRaiseWindow(IntPtr display, ulong window);

    [DllImport(LibX11)]
    private static extern int XGetWindowAttributes(
        IntPtr display,
        ulong window,
        out XWindowAttributes attributes);

    [DllImport(LibX11)]
    private static extern int XGetWindowProperty(
        IntPtr display,
        ulong window,
        ulong property,
        long longOffset,
        long longLength,
        [MarshalAs(UnmanagedType.Bool)] bool delete,
        ulong reqType,
        out ulong actualType,
        out int actualFormat,
        out ulong nitems,
        out ulong bytesAfter,
        out IntPtr prop);

    [DllImport(LibX11)]
    private static extern int XFree(IntPtr data);

    [DllImport(LibX11)]
    private static extern int XGetInputFocus(IntPtr display, out ulong focus, out int revertTo);

    [DllImport(LibX11)]
    private static extern IntPtr XGetWMHints(IntPtr display, ulong window);

    [DllImport(LibX11)]
    private static extern int XSetWMHints(IntPtr display, ulong window, ref XWMHints hints);
}
