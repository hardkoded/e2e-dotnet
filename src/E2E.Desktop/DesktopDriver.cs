// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.Json.Serialization;

namespace E2E.Desktop;

/// <summary>A rectangle in screen points, as the driver reports bounds. Port of upstream's <c>Rect</c> in <c>nodes.ts</c>.</summary>
public readonly record struct Rect(double X, double Y, double Width, double Height);

/// <summary>A native name and value pair a node carries, upstream's <c>native_id</c>.</summary>
public sealed record NativeId(string Kind, string Value);

/// <summary>One node of a driver snapshot. Port of upstream's <c>RawNode</c>.</summary>
public sealed record RawNode
{
    public string? RefId { get; init; }

    public required string Role { get; init; }

    public string? Name { get; init; }

    public string? Value { get; init; }

    public string? Description { get; init; }

    public string? Hint { get; init; }

    /// <summary>A heading's level, from the app's <c>AXHeadingLevel</c>.</summary>
    public int? Level { get; init; }

    public string? Placeholder { get; init; }

    public NativeId? NativeId { get; init; }

    public IReadOnlyList<string>? States { get; init; }

    public IReadOnlyList<string>? AvailableActions { get; init; }

    /// <summary>The axes a node offered <c>Scroll</c> scrolls along.</summary>
    public IReadOnlyList<string>? ScrollAxes { get; init; }

    public Rect? Bounds { get; init; }

    public bool? SubtreeTruncated { get; init; }

    /// <summary>How many children the element has, when the read stopped at the depth limit and listed none of them.</summary>
    public int? ChildrenCount { get; init; }

    /// <summary>How many children of a long list the read left out because each lies wholly out of view, so none is drawn.</summary>
    [JsonInclude]
    public int? Elided { get; internal set; }

    public IReadOnlyList<RawNode>? Children { get; init; }
}

/// <summary>The window a snapshot read, upstream's <c>RawSnapshot.window</c>.</summary>
public sealed record SnapshotWindow(string Id, string? Title);

/// <summary>The <c>data</c> of a driver <c>snapshot</c>. Port of upstream's <c>RawSnapshot</c>.</summary>
public sealed record RawSnapshot
{
    public string? App { get; init; }

    public required string SnapshotId { get; init; }

    public bool? Complete { get; init; }

    /// <summary>The deadline stopped the read, as opposed to a stall or a limit.</summary>
    public bool? TimedOut { get; init; }

    /// <summary>The app did not answer for the window itself: the tree is a bare window, no window read yet.</summary>
    public bool? RootUnread { get; init; }

    public bool? Truncated { get; init; }

    public required RawNode Tree { get; init; }

    public SnapshotWindow? Window { get; init; }
}

/// <summary>How the driver says whether a call reached the app. Upstream's <c>Disposition</c>.</summary>
public sealed record Disposition(string? Delivery);

/// <summary>The <c>error</c> of a failed envelope. Port of upstream's <c>DriverError</c>.</summary>
public sealed record DriverError(
    string Code,
    string Message,
    Disposition? Disposition = null,
    IReadOnlyDictionary<string, object?>? Details = null
);

/// <summary>What a driver call resolves with: <c>{ ok, data }</c> or <c>{ ok, error }</c>. Port of upstream's <c>Envelope</c>.</summary>
public sealed record Envelope<T>
{
    public bool Ok { get; init; }

    public T? Data { get; init; }

    public DriverError? Error { get; init; }

    public static Envelope<T> Success(T data) => new() { Ok = true, Data = data };

    public static Envelope<T> Failure(DriverError error) => new() { Ok = false, Error = error };
}

/// <summary>The window a point was taken in, which must still take a click at it. Port of upstream's <c>PointerTarget</c>.</summary>
public sealed record PointerTarget(int Pid, string WindowId, bool Sheet, string? SheetId = null, bool? Content = null);

/// <summary>The options of <see cref="IDesktopDriver.MouseMoveAsync"/>. Upstream's <c>MouseMoveOptions</c>.</summary>
public sealed record MouseMoveRequest
{
    public double X { get; init; }

    public double Y { get; init; }

    /// <summary>Pointer events along the path from the last point to the destination; null is one, or interpolated steps while a button is held.</summary>
    public int? Steps { get; init; }

    /// <summary>Names the session holding the pointer (an id from <see cref="IDesktopDriver.InputId"/>), so held buttons send drag events and <see cref="IDesktopDriver.ReleasePointerAsync"/> releases them.</summary>
    public uint PointerHolder { get; init; }

    /// <summary>Names the move, so <see cref="IDesktopDriver.CancelInput"/> can stop it before it sends input.</summary>
    public uint? InputId { get; init; }

    public int TimeoutMs { get; init; }

    public PointerTarget? Target { get; init; }
}

/// <summary>The options of <see cref="IDesktopDriver.MouseDownAsync"/>. Upstream's <c>MouseDownOptions</c>.</summary>
public sealed record MouseDownRequest
{
    public double X { get; init; }

    public double Y { get; init; }

    /// <summary><c>left</c>, <c>right</c>, or <c>middle</c>.</summary>
    public required string Button { get; init; }

    public uint PointerHolder { get; init; }

    public uint? InputId { get; init; }

    public int TimeoutMs { get; init; }

    public PointerTarget? Target { get; init; }
}

/// <summary>The options of <see cref="IDesktopDriver.MouseUpAsync"/>. Upstream's <c>MouseUpOptions</c>.</summary>
public sealed record MouseUpRequest
{
    /// <summary><c>left</c>, <c>right</c>, or <c>middle</c>.</summary>
    public required string Button { get; init; }

    public uint PointerHolder { get; init; }

    public uint? InputId { get; init; }

    public int TimeoutMs { get; init; }
}

/// <summary>What <see cref="IDesktopDriver.ReleasePointerAsync"/> answers: how many buttons were released.</summary>
public sealed record ReleasedPointer(int Released);

/// <summary>One window of a process, as <c>listWindows</c> answers. Port of upstream's <c>RawWindow</c>.</summary>
public sealed record RawWindow
{
    public required string Id { get; init; }

    public string? Title { get; init; }

    public bool? IsFocused { get; init; }

    public bool? SheetFocused { get; init; }

    public string? SheetId { get; init; }

    public bool? IsMain { get; init; }

    public bool? Visible { get; init; }

    public bool? Accessible { get; init; }

    public bool? Minimized { get; init; }

    public int? Pid { get; init; }

    public Rect? Bounds { get; init; }

    /// <summary>A dialog macOS itself adds to the app's windows, which a test never means by default.</summary>
    public bool? System { get; init; }
}

/// <summary>The process a launch started. Port of upstream's <c>Launched</c>.</summary>
/// <param name="Pid">The process the launch started.</param>
/// <param name="App">The app's name.</param>
/// <param name="BundleId">The app's bundle id.</param>
/// <param name="Started">When the process started, as the driver claimed it.</param>
/// <param name="RunningBefore">The copies of the app that ran before the launch, which the launch never claims; null from a driver that does not report them.</param>
public sealed record Launched(
    int Pid,
    string App,
    string? BundleId = null,
    long? Started = null,
    IReadOnlyList<int>? RunningBefore = null
);

/// <summary>A copy of an app that runs now, as <see cref="IDesktopDriver.RunningCopiesAsync"/> answers: one a session may attach to. Upstream's <c>RunningCopy</c>.</summary>
/// <param name="Pid">The process.</param>
/// <param name="App">The app's name.</param>
/// <param name="BundleId">The app's bundle id.</param>
/// <param name="Started">When the process started, in microseconds since the epoch.</param>
/// <param name="Active">The app is the active one, in front of every other.</param>
public sealed record RunningCopy(int Pid, string App, string BundleId, long? Started, bool Active);

/// <summary>What <see cref="IDesktopDriver.ReopenAsync"/> came to. Upstream's <c>Reopened</c>.</summary>
/// <param name="Sent">Whether the reopen event was sent: not when the app had a window already.</param>
/// <param name="Window">Whether the app shows a window now.</param>
public sealed record Reopened(bool Sent, bool Window);

/// <summary>What <see cref="IDesktopDriver.Status"/> answers.</summary>
public sealed record DriverStatus(bool Accessibility, bool ScreenRecording);

/// <summary>The options of <see cref="IDesktopDriver.LaunchAsync"/>.</summary>
public sealed record LaunchRequest
{
    public string? Path { get; init; }

    public string? BundleId { get; init; }

    public IReadOnlyList<string> Arguments { get; init; } = [];

    public IReadOnlyDictionary<string, string> Environment { get; init; } = new Dictionary<string, string>();

    public required string Token { get; init; }

    public bool Activate { get; init; }

    /// <summary>The whole launch's budget: <c>open</c>, then the search for the process it started.</summary>
    public int TimeoutMs { get; init; }

    /// <summary>How long that search may take once <c>open</c> has exited.</summary>
    public int ClaimMs { get; init; }

    /// <summary>Names the launch, so <see cref="IDesktopDriver.CancelInput"/> can stop it before it starts the app.</summary>
    public uint? InputId { get; init; }
}

/// <summary>
/// The options of <see cref="IDesktopDriver.SnapshotAsync"/>. <c>OffscreenItems</c> reads the items of a long list that are out of view too, after the
/// rest of the window, as far as the node budget and the deadline go; without it they are left out and counted (<c>Elided</c>).
/// </summary>
public sealed record SnapshotRequest(
    int Pid,
    string WindowId,
    int MaxDepth,
    bool Interactive,
    bool OffscreenItems,
    int TimeoutMs
);

/// <summary>
/// The options of <see cref="IDesktopDriver.StatusItemsAsync"/>. <c>OffscreenItems</c> reads the items of a long list in an open menu or popover
/// that are out of view too, as <see cref="SnapshotRequest"/> does for a window; without it they are left out and counted (<c>Elided</c>).
/// Upstream's <c>StatusItemsOptions</c>.
/// </summary>
public sealed record StatusItemsRequest(int Pid, int MaxDepth, bool Interactive, bool OffscreenItems, int TimeoutMs);

/// <summary>The options of <see cref="IDesktopDriver.ActAsync"/>.</summary>
public sealed record ActRequest
{
    public required string Ref { get; init; }

    public required string Action { get; init; }

    public string? Value { get; init; }

    public string? Direction { get; init; }

    public double? Pages { get; init; }

    public bool? Physical { get; init; }

    /// <summary>Names the action, so <see cref="IDesktopDriver.CancelInput"/> can stop it before it sends input.</summary>
    public uint? InputId { get; init; }

    public int TimeoutMs { get; init; }
}

/// <summary>The options of <see cref="IDesktopDriver.PressAsync"/>.</summary>
public sealed record PressRequest
{
    public int Pid { get; init; }

    public required string WindowId { get; init; }

    public required string Combo { get; init; }

    public bool Physical { get; init; }

    public uint? InputId { get; init; }

    /// <summary>
    /// Whether Select All, Copy, Cut, and Paste into an app in the background are done on its focused text through accessibility, without
    /// physical input on macOS. The press then answers the text a Copy or Cut took as <see cref="Pressed.Copied"/>, which the caller keeps for a
    /// later <see cref="Paste"/>. Off unless set: a caller that keeps no copied text gets the key. Upstream's <c>backgroundEdits</c>.
    /// </summary>
    public bool? BackgroundEdits { get; init; }

    /// <summary>The text a Paste into an app in the background inserts: what the session copied last. The system clipboard is never read.</summary>
    public string? Paste { get; init; }

    /// <summary>The record's text leaves <see cref="Paste"/> out: it is what a session copied, and may be a secret.</summary>
    private bool PrintMembers(StringBuilder builder)
    {
        builder
            .Append("Pid = ")
            .Append(Pid)
            .Append(", WindowId = ")
            .Append(WindowId)
            .Append(", Combo = ")
            .Append(Combo);
        return true;
    }

    /// <summary>
    /// Names the session pressing, an id from <see cref="IDesktopDriver.InputId"/>: before a Copy or Cut the general pasteboard is saved, and
    /// <see cref="IDesktopDriver.ReleaseClipboardAsync"/> with the same id ends the session's hold, which puts it back when no other session
    /// holds it and nothing but a session's key wrote it since.
    /// </summary>
    public uint? ClipboardHolder { get; init; }

    public int TimeoutMs { get; init; }

    public string? FocusedRef { get; init; }
}

/// <summary>What <see cref="IDesktopDriver.PressAsync"/> answers. Upstream's <c>Pressed</c>.</summary>
/// <param name="Copied">
/// The text a Copy or Cut into an app in the background took through accessibility. It is never put on the system clipboard: the session
/// keeps it for its next Paste.
/// </param>
public sealed record Pressed(string? Copied = null);

/// <summary>What <see cref="IDesktopDriver.ReleaseClipboardAsync"/> answers: whether the clipboard went back. Never what it holds.</summary>
public sealed record ReleasedClipboard(bool Restored);

/// <summary>One item of an app's menu bar, as <see cref="IDesktopDriver.MenuBarAsync"/> answers. Port of upstream's <c>RawMenuItem</c> in <c>driver.ts</c>.</summary>
/// <param name="Title">The item's title.</param>
/// <param name="Enabled">Whether the item is enabled.</param>
/// <param name="Checked">Whether the item shows a mark: a check, a dot, or a dash.</param>
/// <param name="Shortcut">Its key equivalent in the <c>press</c> grammar (<c>Shift+Meta+D</c>), when the driver can name it.</param>
/// <param name="Submenu">The items of its submenu; null for an item that runs something.</param>
public sealed record RawMenuItem(
    string Title,
    bool Enabled,
    bool Checked,
    string? Shortcut = null,
    IReadOnlyList<RawMenuItem>? Submenu = null
);

/// <summary>One item of one menu, as <see cref="IDesktopDriver.MenuLevelAsync"/> answers: what a path is matched against, with no shortcut and no submenu read. Port of upstream's <c>RawMenuLevelItem</c>.</summary>
/// <param name="Title">The item's title.</param>
/// <param name="Enabled">Whether the item is enabled.</param>
/// <param name="HasSubmenu">Whether the item opens a submenu.</param>
public sealed record RawMenuLevelItem(string Title, bool Enabled, bool HasSubmenu);

/// <summary>The options of <see cref="IDesktopDriver.MenuLevelAsync"/>.</summary>
/// <param name="Pid">The process whose menu bar is read.</param>
/// <param name="Path">One title per level from the menu bar down, each matched exactly; empty for the menu bar's own items.</param>
/// <param name="TimeoutMs">How long the read may take.</param>
public sealed record MenuLevelRequest(int Pid, IReadOnlyList<string> Path, int TimeoutMs);

/// <summary>The options of <see cref="IDesktopDriver.MenuClickAsync"/>.</summary>
/// <param name="Pid">The process whose menu item is pressed.</param>
/// <param name="Path">One title per level from the menu bar down, each matched exactly: <c>["File", "Save"]</c>.</param>
/// <param name="Titles">Per level of <paramref name="Path"/>, the titles of every item the caller read there; a level that reads otherwise now is refused.</param>
/// <param name="InputId">Names this press, so <see cref="IDesktopDriver.CancelInput"/> can stop it before the item is pressed.</param>
/// <param name="TimeoutMs">How long the press may take.</param>
public sealed record MenuClickRequest(
    int Pid,
    IReadOnlyList<string> Path,
    IReadOnlyList<IReadOnlyList<string>> Titles,
    uint? InputId,
    int TimeoutMs
);

/// <summary>The options of <see cref="IDesktopDriver.ScreenshotAsync"/>.</summary>
public sealed record ScreenshotRequest(string WindowId, string Path, int TimeoutMs);

/// <summary>What <see cref="IDesktopDriver.ScreenshotAsync"/> answers.</summary>
public sealed record ScreenshotResult(double? ScaleFactor);

/// <summary>An empty answer, upstream's <c>Record&lt;string, never&gt;</c>.</summary>
public sealed record Nothing
{
    public static Nothing Value { get; } = new();
}

/// <summary>
/// What the driver can do: one function per native call. Port of upstream's <c>DesktopDriver</c> in <c>driver.ts</c>, whose native
/// side is the <c>e2e-desktop-napi</c> crate. The implementations are <see cref="MacOsDriver"/> and <see cref="Win.WindowsDriver"/>;
/// tests script a fake one.
/// </summary>
public interface IDesktopDriver
{
    /// <summary>The version the driver came from.</summary>
    string Version { get; }

    DriverStatus Status();

    /// <summary>Whether the screen is locked; null when that cannot be told.</summary>
    bool? ScreenLocked();

    /// <summary>When a process started, in microseconds since the epoch; null when it is not running.</summary>
    long? ProcessStarted(int pid);

    /// <summary>Every process that carries the launch <paramref name="token"/>, in its environment or its arguments; null when the processes cannot be listed.</summary>
    Task<IReadOnlyList<int>?> ProcessesCarryingAsync(string token);

    /// <summary>Drops the refs of a process that quit.</summary>
    void ForgetProcess(int pid);

    Task<Envelope<Launched>> LaunchAsync(LaunchRequest request);

    /// <summary>
    /// The copies of an app that run now, for a session that attaches to one rather than launching its own. <paramref name="path"/> is a
    /// <c>.app</c> bundle, <paramref name="bundleId"/> an installed app by bundle id or name. Upstream's <c>runningCopies</c>.
    /// </summary>
    Task<Envelope<IReadOnlyList<RunningCopy>>> RunningCopiesAsync(string? path, string? bundleId);

    /// <summary>
    /// Sends a running app that shows no window the reopen event, as a click on its Dock icon does, without bringing it forward, and waits a
    /// moment for the window it opens. <paramref name="started"/> is when the attached copy started (microseconds since the epoch): a later
    /// process given the same id is refused. <paramref name="inputId"/> names the call, so <see cref="CancelInput"/> stops it before the event
    /// goes. Upstream's <c>reopen</c>.
    /// </summary>
    Task<Envelope<Reopened>> ReopenAsync(int pid, long? started, uint? inputId, int timeoutMs);

    Task<Envelope<IReadOnlyList<RawWindow>>> ListWindowsAsync(int pid);

    Task<Envelope<RawSnapshot>> SnapshotAsync(SnapshotRequest request);

    /// <summary>
    /// The app's status items in the menu bar, as a snapshot of their own: an <c>application</c> holding a <c>menubar</c> of one node per
    /// item, with its open menu or the popover it shows. Null when the app shows none. Upstream's <c>statusItems</c>.
    /// </summary>
    Task<Envelope<RawSnapshot?>> StatusItemsAsync(StatusItemsRequest request);

    /// <summary>
    /// Whether the app shows in the Dock; null when no app runs as <paramref name="pid"/>. An app that does not, such as a menu bar app, may
    /// run with no window at all. Upstream's <c>inDock</c>.
    /// </summary>
    bool? InDock(int pid);

    Task<Envelope<Nothing>> ActAsync(ActRequest request);

    /// <summary>A fresh id for one call's input, unique across every worker thread of the process.</summary>
    uint InputId();

    /// <summary>Stops the action given <paramref name="inputId"/>: it sends no input from then on.</summary>
    void CancelInput(uint inputId);

    Task<Envelope<Pressed>> PressAsync(PressRequest request);

    /// <summary>
    /// Ends the hold of <paramref name="holder"/> (a <see cref="PressRequest.ClipboardHolder"/>) on the clipboard. Once no session holds it, the
    /// clipboard saved before the first Copy or Cut goes back, unless something other than a session's key wrote it since. Answers whether it went
    /// back. Never reports what the clipboard holds.
    /// </summary>
    Task<Envelope<ReleasedClipboard>> ReleaseClipboardAsync(uint holder);

    /// <summary>Fails as <see cref="PressAsync"/> would for a combo this Mac's keyboard layout cannot type, and sends nothing.</summary>
    Task<Envelope<Nothing>> CheckComboAsync(string combo);

    Task<Envelope<Nothing>> FocusWindowAsync(int pid, string windowId, uint? inputId = null, int? timeoutMs = null);

    /// <summary>Closes a window as its close button does, and answers once it left the app's windows. <paramref name="inputId"/> names the call, so <see cref="CancelInput"/> stops it before the button is pressed.</summary>
    Task<Envelope<Nothing>> CloseWindowAsync(int pid, string windowId, uint? inputId = null, int? timeoutMs = null);

    Task<Envelope<Nothing>> PointerAsync(
        double x,
        double y,
        string kind,
        uint? inputId = null,
        int? timeoutMs = null,
        PointerTarget? target = null
    );

    /// <summary>Moves the real pointer, sending drag events while the request's holder has a button down. Upstream's <c>mouseMove</c>.</summary>
    Task<Envelope<Nothing>> MouseMoveAsync(MouseMoveRequest request);

    /// <summary>Presses a physical button down at a point without releasing it. Upstream's <c>mouseDown</c>.</summary>
    Task<Envelope<Nothing>> MouseDownAsync(MouseDownRequest request);

    /// <summary>Releases a button the request's holder has down, at its last point (Windows releases where the pointer is, as upstream does); one it does not hold is left alone. Upstream's <c>mouseUp</c>.</summary>
    Task<Envelope<Nothing>> MouseUpAsync(MouseUpRequest request);

    /// <summary>Releases every button <paramref name="holder"/> still has down and forgets its pointer state. Upstream's <c>releasePointer</c>.</summary>
    Task<Envelope<ReleasedPointer>> ReleasePointerAsync(uint holder);

    Task<Envelope<ScreenshotResult>> ScreenshotAsync(ScreenshotRequest request);

    /// <summary>Every item of an app's menu bar, with their submenus, read with the menus closed. Upstream's <c>menuBar</c>.</summary>
    Task<Envelope<IReadOnlyList<RawMenuItem>>> MenuBarAsync(int pid, int timeoutMs);

    /// <summary>
    /// The items of one menu of an app's menu bar, the one a path of titles opens, read with the menus closed and without reading
    /// any other menu. Upstream's <c>menuLevel</c>.
    /// </summary>
    Task<Envelope<IReadOnlyList<RawMenuLevelItem>>> MenuLevelAsync(MenuLevelRequest request);

    /// <summary>Presses the menu item a path of titles names, as choosing it from the open menu does, with the menus closed. Upstream's <c>menuClick</c>.</summary>
    Task<Envelope<Nothing>> MenuClickAsync(MenuClickRequest request);
}
