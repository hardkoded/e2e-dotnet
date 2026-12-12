// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace E2E.Desktop.Win;

/// <summary>
/// The windows of one process: its top-level windows in z-order, each with its title, focus, and frame. A menu, a drop-down list,
/// or a tooltip the app shows is a top-level popup of its own on Windows; it is no window of the list, and a snapshot reads it over
/// the window it belongs to (<see cref="Popups"/>). Rust's <c>win/window_list.rs</c>.
/// </summary>
[SupportedOSPlatform("windows")]
internal static unsafe class WindowList
{
    private const uint ExtendedFrameBounds = 9;
    private const uint Cloaked_ = 14;

    /// <summary>Classes of the popups Windows itself draws for an app: a menu, a combo box's drop-down list, a tooltip.</summary>
    private static readonly string[] s_popupClasses = ["#32768", "ComboLBox", "tooltips_class32", "SysShadow"];

    /// <summary>A rectangle in screen pixels, top-left origin, from Win32's <c>RECT</c>. Upstream's <c>Rect::from_rect</c>.</summary>
    public static Rect FromRect(NativeRect rect) =>
        new(rect.Left, rect.Top, (double)rect.Right - rect.Left, (double)rect.Bottom - rect.Top);

    /// <summary>Upstream's <c>Rect::center</c>.</summary>
    public static (double X, double Y) Center(Rect rect) => (rect.X + rect.Width / 2.0, rect.Y + rect.Height / 2.0);

    /// <summary>A window's id as the engine names it: its handle, which Windows keeps to 32 bits on every architecture.</summary>
    public static uint IdOf(nint window) => unchecked((uint)window);

    /// <summary>The handle an id names.</summary>
    public static nint Handle(uint id) => unchecked((nint)(nuint)id);

    /// <summary>The process that owns a window.</summary>
    public static int OwnerPid(nint window)
    {
        uint pid = 0;
        _ = Native.GetWindowThreadProcessId(window, &pid);
        return unchecked((int)pid);
    }

    /// <summary>The thread that owns a window.</summary>
    public static uint OwnerThread(nint window) => Native.GetWindowThreadProcessId(window, null);

    public static string ClassName(nint window)
    {
        var buffer = stackalloc char[256];
        var length = Native.GetClassName(window, buffer, 256);
        return new string(buffer, 0, Math.Max(length, 0));
    }

    public static string? Title(nint window)
    {
        var length = Native.GetWindowTextLength(window);
        if (length <= 0)
        {
            return null;
        }

        var buffer = new char[length + 1];
        fixed (char* text = buffer)
        {
            var read = Math.Max(Native.GetWindowText(window, text, buffer.Length), 0);
            var title = Mod.FromWide(buffer.AsSpan(0, read));
            return title.Length == 0 ? null : title;
        }
    }

    /// <summary>The window's frame as it shows on screen: without the invisible resize borders Windows 10 and later draw around a window, which a capture of the window leaves out too.</summary>
    public static Rect? Frame(nint window)
    {
        var rect = default(NativeRect);
        var shown = Native.DwmGetWindowAttribute(window, ExtendedFrameBounds, &rect, (uint)sizeof(NativeRect));
        if ((shown < 0 || rect.Right <= rect.Left) && !Native.GetWindowRect(window, &rect))
        {
            return null;
        }

        return FromRect(rect);
    }

    /// <summary>Whether the desktop window manager hides the window: one on another virtual desktop, or a packaged app's window that is not shown yet.</summary>
    private static bool Cloaked(nint window)
    {
        uint value = 0;
        return Native.DwmGetWindowAttribute(window, Cloaked_, &value, sizeof(uint)) >= 0 && value != 0;
    }

    public static uint Style(nint window) => unchecked((uint)Native.GetWindowLong(window, Native.GwlStyle));

    private static uint ExStyle(nint window) => unchecked((uint)Native.GetWindowLong(window, Native.GwlExStyle));

    /// <summary>Whether a top-level window is a transient popup of the app (a menu, a drop-down, a tooltip) rather than a window of its own: a popup with no title bar that another window owns or that stays off the taskbar.</summary>
    public static bool Transient(nint window)
    {
        if (s_popupClasses.Contains(ClassName(window)))
        {
            return true;
        }

        var style = Style(window);
        var exStyle = ExStyle(window);
        var popup = (style & Native.WsPopup) != 0 && (style & Native.WsCaption) != Native.WsCaption;
        var owned = Native.GetWindow(window, Native.GwOwner) != 0;
        return popup && (exStyle & Native.WsExAppWindow) == 0 && (owned || (exStyle & Native.WsExToolWindow) != 0);
    }

    private sealed record Search(int Pid, List<nint> Found);

    [UnmanagedCallersOnly]
    private static int Each(nint window, nint parameter)
    {
        var search = (Search)GCHandle.FromIntPtr(parameter).Target!;
        if (OwnerPid(window) == search.Pid)
        {
            search.Found.Add(window);
        }

        return 1;
    }

    /// <summary>Every top-level window of <paramref name="pid"/>, front to back.</summary>
    private static List<nint> TopLevel(int pid)
    {
        var search = new Search(pid, []);
        var handle = GCHandle.Alloc(search);
        try
        {
            _ = Native.EnumWindows(&Each, GCHandle.ToIntPtr(handle));
        }
        finally
        {
            handle.Free();
        }

        return search.Found;
    }

    /// <summary>Whether a top-level window is one of the app's windows the list holds: shown or minimized, not hidden by the window manager, with an area, and no transient popup.</summary>
    private static bool Listed(nint window)
    {
        var minimized = Native.IsIconic(window);
        if (!(Native.IsWindowVisible(window) || minimized) || Cloaked(window) || Transient(window))
        {
            return false;
        }

        return minimized || Frame(window) is { Width: >= 1.0, Height: >= 1.0 };
    }

    private static GuiThreadInfo? ThreadInfo(uint thread)
    {
        var info = default(GuiThreadInfo);
        info.Size = (uint)sizeof(GuiThreadInfo);
        return Native.GetGUIThreadInfo(thread, &info) ? info : null;
    }

    /// <summary>The window a thread's keyboard input goes to, which Windows keeps for the thread while its app is in the background.</summary>
    public static nint? ActiveWindow(uint thread) => ThreadInfo(thread) is { Active: not 0 } info ? info.Active : null;

    /// <summary>The control of a thread that holds its keyboard focus, which Windows keeps while its app is in the background.</summary>
    public static nint? FocusWindow(uint thread) => ThreadInfo(thread) is { Focus: not 0 } info ? info.Focus : null;

    /// <summary>The top-level window a window is part of.</summary>
    public static nint Root(nint window) => Native.GetAncestor(window, Native.GaRoot);

    /// <summary>Whether a window takes the user's input. Windows gives none to a disabled window or to any window inside one, as a window is while a dialog is open over it; the controls in it still read as enabled themselves.</summary>
    public static bool TakesInput(nint window)
    {
        var top = Root(window);
        var current = window;
        while (true)
        {
            if (!Native.IsWindowEnabled(current))
            {
                return false;
            }

            if (current == top)
            {
                return true;
            }

            current = Native.GetAncestor(current, Native.GaParent);
        }
    }

    /// <summary>The window that owns a popup, followed to the window no other owns.</summary>
    public static nint RootOwner(nint window) => Native.GetAncestor(window, Native.GaRootOwner);

    public static nint? Foreground()
    {
        var window = Native.GetForegroundWindow();
        return window == 0 ? null : window;
    }

    /// <summary>The windows of one process, front to back.</summary>
    public static List<RawWindow> List(int pid)
    {
        if (!ProcessInfo.Alive(pid))
        {
            throw Failure.Refused(Codes.AppNotFound, $"no process {pid} is running");
        }

        var foreground = Foreground();
        var mainTaken = false;
        var windows = new List<RawWindow>();
        foreach (var window in TopLevel(pid).Where(Listed))
        {
            var active = ActiveWindow(OwnerThread(window));
            var minimized = Native.IsIconic(window);
            var isMain = Native.GetWindow(window, Native.GwOwner) == 0 && !mainTaken;
            mainTaken |= isMain;
            windows.Add(
                new RawWindow
                {
                    Id = IdOf(window).ToString(System.Globalization.CultureInfo.InvariantCulture),
                    Title = Title(window),
                    IsFocused = active == window || foreground == window,
                    IsMain = isMain,
                    Visible = !minimized && Native.IsWindowVisible(window),
                    Accessible = true,
                    Minimized = minimized,
                    Pid = pid,
                    Bounds = Frame(window),
                }
            );
        }

        return windows;
    }

    /// <summary>The handle of a window of <paramref name="pid"/> by its id, while it stays open.</summary>
    public static nint Find(int pid, uint id)
    {
        var window = Handle(id);
        if (id != 0 && Native.IsWindow(window) && OwnerPid(window) == pid)
        {
            return window;
        }

        if (!ProcessInfo.Alive(pid))
        {
            throw Failure.Refused(Codes.AppNotFound, $"no process {pid} is running");
        }

        throw Failure.Refused(Codes.WindowNotFound, $"the app has no window {id}");
    }

    /// <summary>Whether a window of <paramref name="pid"/> is gone: destroyed, hidden for good, or its app quit.</summary>
    public static bool Closed(int pid, uint id)
    {
        var window = Handle(id);
        return !ProcessInfo.Alive(pid) || !Native.IsWindow(window) || OwnerPid(window) != pid || !Listed(window);
    }

    /// <summary>Whether a point lies inside a rectangle.</summary>
    private static bool Contains(Rect rect, (double X, double Y) point) =>
        point.X >= rect.X && point.Y >= rect.Y && point.X < rect.X + rect.Width && point.Y < rect.Y + rect.Height;

    /// <summary>
    /// The window of the app a popup shows over, among <paramref name="windows"/> (front to back). Its owner when the popup shows
    /// over it; else the frontmost window it shows over, as a framework that owns every popup by the app's active window (Windows
    /// Forms) shows a context menu over another window; else, over none, its owner or its thread's active window. A popup's
    /// top-left corner is where it was opened (a context menu's click, the bottom of a drop-down's box), and its center stands in
    /// for a popup moved to fit the screen.
    /// </summary>
    private static nint? PopupHome(nint popup, List<nint> windows)
    {
        var rootOwner = RootOwner(popup);
        nint? owner = rootOwner != popup && windows.Contains(rootOwner) ? rootOwner : null;
        if (Frame(popup) is not { } rect)
        {
            return null;
        }

        (double X, double Y)[] anchors = [(rect.X + 1.0, rect.Y + 1.0), Center(rect)];
        bool Over(nint window) => Frame(window) is { } shown && anchors.Any(anchor => Contains(shown, anchor));
        if (owner is { } owning && Over(owning))
        {
            return owning;
        }

        foreach (var window in windows)
        {
            if (Over(window))
            {
                return window;
            }
        }

        return owner ?? (ActiveWindow(OwnerThread(popup)) is { } active && windows.Contains(active) ? active : null);
    }

    /// <summary>Whether a transient popup shows over <paramref name="window"/>, as a snapshot assigns it (<see cref="Popups"/>): it is read as part of that window and of no other.</summary>
    public static bool PopupOf(nint popup, nint window) =>
        Transient(popup) && Popups(OwnerPid(popup), window).Contains(popup);

    /// <summary>The transient popups of <paramref name="pid"/> on screen that show over <paramref name="window"/>: the menus, drop-down lists, and tooltips it shows, front to back. A shadow Windows draws under a menu is no popup of its own.</summary>
    public static List<nint> Popups(int pid, nint window)
    {
        var all = TopLevel(pid);
        var windows = all.Where(Listed).ToList();
        return
        [
            .. all.Where(popup =>
                    popup != window && Native.IsWindowVisible(popup) && Transient(popup) && !Cloaked(popup)
                )
                .Where(popup => ClassName(popup) != "SysShadow")
                .Where(popup => Frame(popup) is { Width: >= 1.0, Height: >= 1.0 })
                .Where(popup => PopupHome(popup, windows) == window),
        ];
    }
}
