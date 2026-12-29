// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Desktop;

/// <summary>
/// Where a call goes among the app's windows: the active one for a call that names no screen, the window a screen id names, or
/// <see cref="PendingFirst"/> for <see cref="OperationContext.FirstScreen"/> while the app has no window, where the next one to open is it.
/// Upstream's <c>CallWindow</c>.
/// </summary>
internal abstract record CallWindow
{
    /// <summary>The window the test made active, else the focused one.</summary>
    public static CallWindow Active { get; } = new ActiveWindow();

    /// <summary>The next window to open, which will be the first.</summary>
    public static CallWindow PendingFirst { get; } = new PendingFirstWindow();

    /// <summary>The window an id names. Upstream's <c>{ kind: 'window', id }</c>.</summary>
    public static CallWindow Window(string id) => new NamedWindow(id);

    /// <summary>The call names no screen.</summary>
    public sealed record ActiveWindow : CallWindow;

    /// <summary>The call names the first screen, and the app has shown no window yet.</summary>
    public sealed record PendingFirstWindow : CallWindow;

    /// <summary>The call names an open window.</summary>
    public sealed record NamedWindow(string Id) : CallWindow;
}

/// <summary>The window a screen was read from, and the sheet that held its focus then: where a point taken in it was taken. Upstream's <c>PointWindow</c>.</summary>
internal sealed record PointWindow(string Id, string? Sheet);

/// <summary>
/// What a listing of the app's windows comes to when there is none to give. <see cref="Lenient"/>: none, for an app that quit and for a listing
/// that failed. <see cref="AppMustRun"/>, for a read of the screen: an app that quit is <c>INVALID_STATE</c>, never an empty screen.
/// <see cref="WhileRunning"/>: an app that quit has none. The last two take no failed listing of a running app for none. Upstream's <c>WindowListing</c>.
/// </summary>
internal enum WindowListing
{
    /// <summary>None, for an app that quit and for a listing that failed.</summary>
    Lenient,

    /// <summary>An app that quit is <c>INVALID_STATE</c>.</summary>
    AppMustRun,

    /// <summary>An app that quit has none.</summary>
    WhileRunning,
}

/// <summary>What <see cref="OpenWindows"/> asks of the OS: whether its screen is locked, and the app's name for the failure that says so. Upstream's <c>ScreenLock</c>.</summary>
internal interface IScreenLock
{
    /// <summary>Whether the Mac's screen is locked.</summary>
    bool Locked();

    /// <summary>The app's name, when it is known.</summary>
    string? AppName();
}

/// <summary>
/// The app's windows as the surface tells them apart: which one a call with no screen reads, which one <see cref="OperationContext.FirstScreen"/>
/// names, the order they opened in, and the sheet that held a window's focus when a point was taken in it. Upstream's <c>windows.ts</c>; a C#
/// file cannot hold free functions, so they are static members of this class.
/// </summary>
internal static class DesktopWindows
{
    /// <summary>Stands for a sheet the driver gave no key: it is never known to be the same sheet as another. Upstream's <c>UNKNOWN_SHEET</c>.</summary>
    public const string UnknownSheet = "?";

    /// <summary>Marks a failure as a read that could tell nothing of the app's windows, rather than one that found none. Upstream's <c>UNREADABLE</c>.</summary>
    public static readonly Exception Unreadable = new InvalidOperationException("no window of the app could be read");

    /// <summary>
    /// The app's windows in the order a command reads them when the test chose none: the focused one, the main one (an app in the background may
    /// have no focused window), the visible ones, the rest. A dialog macOS adds (Siri's, which macOS 27 shows over an app after a press in a
    /// SwiftUI sheet, and lists first) is left out, though it may take focus: read in place of an unreadable window of the app, it would let a
    /// negative assertion pass. <c>ActivateAsync()</c> on its window still picks it. Upstream's <c>byPreference</c>.
    /// </summary>
    public static List<RawWindow> ByPreference(IReadOnlyList<RawWindow> windows)
    {
        static int Rank(RawWindow window) =>
            window.IsFocused == true ? 0
            : window.IsMain == true ? 1
            : window.Visible != false ? 2
            : 3;
        return [.. windows.Where(window => window.System != true).OrderBy(Rank)];
    }

    /// <summary>Whether a window is one of the app's own that accessibility reads: not a dialog macOS put over the app, nor one only the window server lists. Upstream's <c>isReadable</c>.</summary>
    public static bool IsReadable(RawWindow window) => window.System != true && window.Accessible != false;

    /// <summary>The window a screen was read from, and the sheet that held its focus then. Upstream's <c>pointIn</c>.</summary>
    public static PointWindow? PointIn(ProjectedScreen screen) =>
        screen.WindowId is null ? null : new PointWindow(screen.WindowId, screen.Sheet);

    /// <summary>The sheet that holds a window's focus: its key, <see cref="UnknownSheet"/> when the driver gave none, null for no sheet. Upstream's <c>sheetKey</c>.</summary>
    public static string? SheetKey(RawWindow window) =>
        window.SheetFocused == true ? window.SheetId ?? UnknownSheet : null;

    /// <summary>What happened to the sheet between two reads, for a refusal; null when it is the same one. Upstream's <c>sheetChange</c>.</summary>
    public static string? SheetChange(string? before, string? now) =>
        SameSheet(before, now) ? null
        : before is null ? "a sheet opened over the window"
        : now is null ? "the sheet the point was taken on closed"
        : "another sheet took the place of the one the point was taken on";

    /// <summary>Whether two sheet keys name the same sheet: both none, or both sheets with the same key. A sheet with no key matches none. Upstream's <c>sameSheet</c>.</summary>
    public static bool SameSheet(string? a, string? b)
    {
        if (a is null || b is null)
        {
            return a == b;
        }

        return a != UnknownSheet && a == b;
    }

    /// <summary>
    /// A locked screen: macOS then lists the app's windows as unreadable, or none of them, which must not read as a window that closed or an
    /// app with none open. It is no race a read gets past: only the user can unlock it, so it is never retryable, or a read would wait out its
    /// whole deadline, which in an <c>e2e mcp</c> session is the session's lifetime. Upstream's <c>lockedScreen</c>.
    /// </summary>
    public static EngineException LockedScreen(string? appName) =>
        new(
            "ENGINE_FAILURE",
            $"the screen is locked, so no window of {appName ?? "the app"} can be read through accessibility; unlock it and run again",
            retryable: false
        );

    /// <summary>The failure of a call that names a window no longer open: never a read of another window, nor an empty screen. Upstream's <c>closedWindow</c>.</summary>
    public static TestException ClosedWindow(string screen) =>
        new(
            "ACTION_FAILED",
            $"{(screen == OperationContext.FirstScreen ? "the first screen, the one `screen` stays on," : "the screen")} has closed; context.screens() lists the open ones"
        );
}

/// <summary>
/// Where a point is measured: the window of the newest screen handed to the harness, by observe or locate, and the sheet that held its focus
/// then (one that opened since was not where the point was taken). Kept once for calls that name no screen, and per window for calls that name
/// one. Upstream's <c>PointWindows</c>.
/// </summary>
internal sealed class PointWindows
{
    private PointWindow? _active;
    private readonly Dictionary<string, string?> _named = new(StringComparer.Ordinal);

    /// <summary>Records the window a read of <paramref name="call"/> handed to the harness; a call that named a screen records it under the window read, which is the one it named. Upstream's <c>taken</c>.</summary>
    public void Taken(CallWindow call, PointWindow? point)
    {
        if (call is CallWindow.ActiveWindow)
        {
            _active = point;
        }
        else if (point is not null)
        {
            _named[point.Id] = point.Sheet;
        }
    }

    /// <summary>Where the last read of a call's window took its points; null before any. Upstream's <c>observed</c>.</summary>
    public PointWindow? Observed(CallWindow call) =>
        call switch
        {
            CallWindow.ActiveWindow => _active,
            CallWindow.NamedWindow named => _named.TryGetValue(named.Id, out var sheet)
                ? new PointWindow(named.Id, sheet)
                : null,
            _ => null,
        };

    /// <summary>A point of a call that names no screen is no longer in the coordinates of the window in use. Upstream's <c>forgetActive</c>.</summary>
    public void ForgetActive() => _active = null;

    /// <summary>Drops the windows a listing no longer has, so windows opened and closed one after another do not pile up. Upstream's <c>keep</c>.</summary>
    public void Keep(IReadOnlySet<string> open)
    {
        foreach (var id in _named.Keys.ToList())
        {
            if (!open.Contains(id))
            {
                _named.Remove(id);
            }
        }
    }

    /// <summary>Forgets every window. Upstream's <c>clear</c>.</summary>
    public void Clear()
    {
        _active = null;
        _named.Clear();
    }
}

/// <summary>
/// What the listings of the app's windows have shown since it launched: the first window, and the order the others came in. macOS keeps no such
/// record, so it is kept here, from every listing the surface makes. Upstream's <c>OpenWindows</c>.
/// </summary>
internal sealed class OpenWindows(IScreenLock @lock)
{
    private string? _first;

    /// <summary>A listing can omit the first window while another stays open: only the same id can bring it back.</summary>
    private string? _missingFirst;

    /// <summary>When each open window was first listed, as a rank.</summary>
    private readonly Dictionary<string, int> _ranks = new(StringComparer.Ordinal);

    private int _rank;

    /// <summary>The id of the first window, null while it is missing or the app has shown none. Upstream's <c>firstId</c>.</summary>
    public string? FirstId => _first;

    /// <summary>After a launch or a quit: the next window listed is the first. Upstream's <c>reset</c>.</summary>
    public void Reset()
    {
        _first = null;
        _missingFirst = null;
        _ranks.Clear();
    }

    /// <summary>The window a launch showed, which is the first whatever a listing made while the app was still opening took for it (a splash window). Upstream's <c>launched</c>.</summary>
    public void Launched(string id)
    {
        _first = id;
        _missingFirst = null;
    }

    /// <summary>
    /// Takes in one listing of the app's windows. The lock is asked only of a listing with no window of the app's own: a locked screen lists none
    /// of the windows it hides, which is no proof that they closed. Upstream's <c>see</c>.
    /// </summary>
    public void See(IReadOnlyList<RawWindow> windows)
    {
        if (windows.All(window => window.System == true))
        {
            if ((_first is not null || _ranks.Count > 0) && !@lock.Locked())
            {
                Reset();
            }

            return;
        }

        var open = new HashSet<string>(windows.Select(window => window.Id), StringComparer.Ordinal);
        foreach (var id in _ranks.Keys.ToList())
        {
            if (!open.Contains(id))
            {
                _ranks.Remove(id);
            }
        }

        // The window server numbers windows as they open, which orders the ones one listing shows for the first time.
        var fresh = windows
            .Where(window => !_ranks.ContainsKey(window.Id))
            .OrderBy(window => NumberOf(window.Id), Comparer<double>.Default)
            .ToList();
        foreach (var window in fresh)
        {
            _ranks[window.Id] = ++_rank;
        }

        if (_first is not null && !open.Contains(_first))
        {
            _missingFirst = _first;
            _first = null;
        }

        if (_missingFirst is not null)
        {
            if (
                open.Contains(_missingFirst)
                && windows.Any(window => window.Id == _missingFirst && DesktopWindows.IsReadable(window))
            )
            {
                _first = _missingFirst;
                _missingFirst = null;
            }
            else if (!windows.Any(DesktopWindows.IsReadable) && !@lock.Locked())
            {
                // Only unreadable helpers remain. The next window to open is the first.
                _missingFirst = null;
            }

            return;
        }

        if (_first is null)
        {
            _first = DesktopWindows.ByPreference(windows).FirstOrDefault(DesktopWindows.IsReadable)?.Id;
        }
    }

    /// <summary>
    /// Where a call goes, in a listing made for it. A named window that closed is <c>ACTION_FAILED</c>, never another window or an empty screen in
    /// its place: <see cref="OperationContext.FirstScreen"/> once the first window closed with another still open, and an id the listing lacks. A
    /// locked screen lists no window, which is no proof that one closed: it is <see cref="DesktopWindows.LockedScreen"/>. Upstream's <c>resolve</c>.
    /// </summary>
    public CallWindow Resolve(string? screen, IReadOnlyList<RawWindow> windows)
    {
        if (screen is null)
        {
            return CallWindow.Active;
        }

        if (screen == OperationContext.FirstScreen && _first is null)
        {
            return _missingFirst is not null ? throw DesktopWindows.ClosedWindow(screen) : CallWindow.PendingFirst;
        }

        var id = screen == OperationContext.FirstScreen ? _first : screen;
        if (id is not null && windows.Any(window => window.Id == id))
        {
            return CallWindow.Window(id);
        }

        if (@lock.Locked())
        {
            throw DesktopWindows.LockedScreen(@lock.AppName());
        }

        throw DesktopWindows.ClosedWindow(screen);
    }

    /// <summary>The windows a test can name, the first one first and the rest in the order they opened. Upstream's <c>inOrder</c>.</summary>
    public List<RawWindow> InOrder(IReadOnlyList<RawWindow> windows)
    {
        int Rank(RawWindow window) =>
            window.Id == _first ? 0
            : _ranks.TryGetValue(window.Id, out var rank) ? rank
            : int.MaxValue;
        return [.. windows.Where(DesktopWindows.IsReadable).OrderBy(Rank)];
    }

    /// <summary>A window server id as a number, for ordering; one that is no number sorts as 0, as <c>Number(id) - Number(id) || 0</c> does for NaN.</summary>
    private static double NumberOf(string id) =>
        double.TryParse(
            id,
            System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture,
            out var number
        )
            ? number
            : 0;
}
