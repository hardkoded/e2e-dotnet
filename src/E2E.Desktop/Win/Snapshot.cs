// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Runtime.Versioning;

namespace E2E.Desktop.Win;

/// <summary>One element a ref names, and where it was read.</summary>
/// <param name="Element">The element the snapshot read.</param>
/// <param name="Pid">The process the element belongs to.</param>
/// <param name="Home">The window the element was read in.</param>
/// <param name="Host">
/// The window the element is in: its own, or the nearest one above it. A control in a window that takes no input takes none
/// either.
/// </param>
internal sealed record Entry(Element Element, int Pid, Home Home, nint Host) : IRefEntry;

/// <summary>
/// One window's UI Automation tree, read into the raw snapshot shape the node projection reads: a node per element of the control
/// view, a ref for every control, and the tree cut where the depth limit, the node budget, or the deadline stops it. Each level is
/// one request to the app, which answers every property the driver reads of its children at once (a cache request). The menus and
/// drop-down lists the window shows are popups of their own on Windows; each is read as a child of the window it shows over
/// (<see cref="WindowList.Popups"/>). Rust's <c>win/snapshot.rs</c>.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class Snapshot
{
    /// <summary>The most nodes one snapshot reads; a window with more is read in part (<c>truncated</c>).</summary>
    private const int MaxNodes = 8_000;

    /// <summary>The most children read under one node; the rest are left out, and the node says so.</summary>
    private const int MaxChildren = MaxNodes;

    /// <summary>Every property one request reads of a node.</summary>
    private static readonly int[] s_properties =
    [
        UiaIds.ControlType,
        UiaIds.Name,
        UiaIds.AutomationId,
        UiaIds.IsEnabled,
        UiaIds.HasKeyboardFocus,
        UiaIds.IsKeyboardFocusable,
        UiaIds.IsOffscreen,
        UiaIds.BoundingRectangle,
        UiaIds.HelpText,
        UiaIds.IsPassword,
        UiaIds.NativeWindowHandle,
        UiaIds.FullDescription,
        UiaIds.HeadingLevel,
        UiaIds.IsInvokePatternAvailable,
        UiaIds.IsTogglePatternAvailable,
        UiaIds.IsValuePatternAvailable,
        UiaIds.IsRangeValuePatternAvailable,
        UiaIds.IsExpandCollapsePatternAvailable,
        UiaIds.IsSelectionItemPatternAvailable,
        UiaIds.IsSelectionPatternAvailable,
        UiaIds.IsScrollPatternAvailable,
        UiaIds.IsScrollItemPatternAvailable,
        UiaIds.ValueValue,
        UiaIds.ValueIsReadOnly,
        UiaIds.RangeValueValue,
        UiaIds.RangeValueIsReadOnly,
        UiaIds.ToggleState,
        UiaIds.ExpandCollapseState,
        UiaIds.SelectionItemIsSelected,
        UiaIds.ScrollVerticallyScrollable,
        UiaIds.ScrollHorizontallyScrollable,
    ];

    /// <summary>What a snapshot is asked for.</summary>
    /// <param name="Pid">The process.</param>
    /// <param name="Window">The window's id.</param>
    /// <param name="MaxDepth">How deep the tree is read.</param>
    /// <param name="Interactive">Keep only controls and the nodes that hold them.</param>
    /// <param name="Deadline">When the read stops.</param>
    public sealed record Request(int Pid, uint Window, int MaxDepth, bool Interactive, Instant Deadline);

    /// <summary>What one element answered.</summary>
    private sealed record Read
    {
        public required string Role { get; init; }
        public string? Name { get; init; }
        public string? AutomationId { get; init; }
        public bool Enabled { get; set; }
        public bool Focused { get; init; }
        public bool Focusable { get; init; }
        public bool Offscreen { get; init; }
        public Rect? Bounds { get; init; }
        public string? Help { get; init; }
        public string? Description { get; init; }
        public int? Heading { get; init; }
        public bool Password { get; init; }
        public nint? Native { get; init; }
        public bool Invoke { get; init; }
        public bool Toggle { get; init; }
        public bool ValuePattern { get; init; }
        public bool Range { get; init; }
        public bool Expand { get; init; }
        public bool SelectionItem { get; init; }
        public bool Selection { get; init; }
        public bool Scroll { get; init; }
        public bool ScrollItem { get; init; }
        public string? Value { get; init; }
        public bool ValueReadOnly { get; init; }
        public double? RangeValue { get; init; }
        public bool RangeReadOnly { get; init; }
        public int? ToggleState { get; init; }
        public int? ExpandState { get; init; }
        public bool Selected { get; init; }
        public bool Vertical { get; init; }
        public bool Horizontal { get; init; }
    }

    /// <summary>A label: a whitespace-only one is no label.</summary>
    private static string? Label(string? text) => string.IsNullOrWhiteSpace(text) ? null : text;

    private static bool Flag(Element element, int property) => Uia.Cached(element, property).AsBool() ?? false;

    private static string? Text(Element element, int property) => Label(Uia.Cached(element, property).AsText());

    /// <summary>.NET-only: the element's rectangle, which Rust reads with `.ok()`: null when it has none, or one with no size.</summary>
    private static Rect? Bounds(Element element)
    {
        try
        {
            var rect = WindowList.FromRect(element.CachedBoundingRectangle());
            return rect.Width > 0.0 || rect.Height > 0.0 ? rect : null;
        }
        catch (ComError)
        {
            return null;
        }
    }

    /// <summary>.NET-only: the element's own window, which Rust reads with `.ok()`: null when it has none.</summary>
    private static nint? NativeWindow(Element element)
    {
        try
        {
            var window = element.CachedNativeWindowHandle();
            return window is 0 or -1 ? null : window;
        }
        catch (ComError)
        {
            return null;
        }
    }

    /// <summary>
    /// Reads one element's cached properties. A property of a control pattern is read only where the element offers the pattern:
    /// for one it does not, UI Automation answers the property's default (a range value of 0, an empty value), which would read as
    /// the control's own.
    /// </summary>
    private static Read ReadElement(Element element)
    {
        var controlType = Uia.Cached(element, UiaIds.ControlType).AsInt() ?? 0;
        var heading = Uia.Cached(element, UiaIds.HeadingLevel).AsInt() is { } level ? Roles.HeadingLevel(level) : null;
        var selection = Flag(element, UiaIds.IsSelectionPatternAvailable);
        var bounds = Bounds(element);
        var native = NativeWindow(element);

        var toggle = Flag(element, UiaIds.IsTogglePatternAvailable);
        var valuePattern = Flag(element, UiaIds.IsValuePatternAvailable);
        var range = Flag(element, UiaIds.IsRangeValuePatternAvailable);
        var expand = Flag(element, UiaIds.IsExpandCollapsePatternAvailable);
        var selectionItem = Flag(element, UiaIds.IsSelectionItemPatternAvailable);
        var scroll = Flag(element, UiaIds.IsScrollPatternAvailable);
        return new Read
        {
            Role = Roles.Role(controlType, new Traits(selection, heading)),
            Name = Text(element, UiaIds.Name),
            AutomationId = Text(element, UiaIds.AutomationId),
            Enabled = Uia.Cached(element, UiaIds.IsEnabled).AsBool() ?? true,
            Focused = Flag(element, UiaIds.HasKeyboardFocus),
            Focusable = Flag(element, UiaIds.IsKeyboardFocusable),
            Offscreen = Flag(element, UiaIds.IsOffscreen),
            Bounds = bounds,
            Help = Text(element, UiaIds.HelpText),
            Description = Text(element, UiaIds.FullDescription),
            Heading = heading,
            Password = Flag(element, UiaIds.IsPassword),
            Native = native,
            Invoke = Flag(element, UiaIds.IsInvokePatternAvailable),
            Toggle = toggle,
            ValuePattern = valuePattern,
            Range = range,
            Expand = expand,
            SelectionItem = selectionItem,
            Selection = selection,
            Scroll = scroll,
            ScrollItem = Flag(element, UiaIds.IsScrollItemPatternAvailable),
            Value = valuePattern ? Uia.Cached(element, UiaIds.ValueValue).AsText() : null,
            ValueReadOnly = valuePattern && Flag(element, UiaIds.ValueIsReadOnly),
            RangeValue = range ? Uia.Cached(element, UiaIds.RangeValueValue).AsNumber() : null,
            RangeReadOnly = range && Flag(element, UiaIds.RangeValueIsReadOnly),
            ToggleState = toggle ? Uia.Cached(element, UiaIds.ToggleState).AsInt() : null,
            ExpandState = expand ? Uia.Cached(element, UiaIds.ExpandCollapseState).AsInt() : null,
            Selected = selectionItem && Flag(element, UiaIds.SelectionItemIsSelected),
            Vertical = scroll && Flag(element, UiaIds.ScrollVerticallyScrollable),
            Horizontal = scroll && Flag(element, UiaIds.ScrollHorizontallyScrollable),
        };
    }

    /// <summary>The request that reads every property in <see cref="s_properties"/> of the elements it finds.</summary>
    private static CacheRequest CacheRequestOf(UiAutomation automation)
    {
        var request = automation.CreateCacheRequest();
        foreach (var property in s_properties)
        {
            request.AddProperty(property);
        }

        return request;
    }

    /// <summary>The actions a control takes, in the raw vocabulary, and the axes it scrolls along when it takes <c>Scroll</c>.</summary>
    private static (List<string> Actions, List<string> Axes) Actions(Read read)
    {
        var role = read.Role;
        var actions = new List<string>();
        var axes = new List<string>();
        if (E2E.Desktop.Roles.Inert(role) || (role is "window" or "statictext" or "heading" or "image" && !read.Invoke))
        {
            return (actions, axes);
        }

        var picks =
            read.SelectionItem
            && role is "row" or "cell" or "treeitem" or "option" or "tab" or "radiobutton" or "listitem";
        var expands = read.Expand && read.ExpandState != UiaIds.LeafNode;
        if (
            read.Invoke
            || read.Toggle
            || picks
            || (expands && role is "combobox" or "menuitem" or "menubutton" or "button")
        )
        {
            actions.Add("Click");
            if (E2E.Desktop.Roles.Toggleable(role) && (read.Toggle || picks))
            {
                actions.Add("Toggle");
            }
        }

        // A context menu is asked of a control's own window, which only a Win32 control has.
        if (read.Native is not null && role is not ("window" or "group" or "unknown" or "titlebar"))
        {
            actions.Add("RightClick");
        }

        if (read.ScrollItem)
        {
            actions.Add("ScrollTo");
        }

        if (read.Scroll && read.Vertical)
        {
            axes.Add("vertical");
        }

        if (read.Scroll && read.Horizontal)
        {
            axes.Add("horizontal");
        }

        if (axes.Count > 0)
        {
            actions.Add("Scroll");
        }

        var valueSettable = read.ValuePattern && !read.ValueReadOnly;
        var rangeSettable = read.Range && !read.RangeReadOnly;
        if ((valueSettable && (E2E.Desktop.Roles.BearsValue(role) || role == "textfield")) || rangeSettable)
        {
            actions.Add("SetValue");
        }

        if (role == "combobox" || (E2E.Desktop.Roles.Collection(role) && read.Selection))
        {
            actions.Add("Select");
        }

        if (
            read.Focusable
            && read.Enabled
            && (E2E.Desktop.Roles.Interactive(role) || E2E.Desktop.Roles.Collection(role))
        )
        {
            actions.Add("SetFocus");
        }

        if (
            E2E.Desktop.Roles.TakesText(role)
            && read.Focusable
            && read.Enabled
            && (role != "combobox" || valueSettable)
            && !(read.ValuePattern && read.ValueReadOnly)
        )
        {
            actions.Add("TypeText");
        }

        if (expands && E2E.Desktop.Roles.Expandable(role))
        {
            actions.Add("Expand");
            actions.Add("Collapse");
        }

        return (actions, axes);
    }

    /// <summary>The value a node shows, in the raw shape: a field's text, a slider's number, a combo box's choice. A password field's is never read.</summary>
    private static string? ShownValue(Read read)
    {
        if (read.Password || E2E.Desktop.Roles.Text(read.Role))
        {
            return null;
        }

        return read.Role switch
        {
            "slider" or "incrementor" or "progressbar" or "scrollbar" => read.RangeValue is { } number
                ? FormatNumber(number)
                : read.Value,
            "checkbox" or "radiobutton" or "switch" => null,
            _ => read.Value,
        };
    }

    /// <summary>A number as JavaScript prints it: no <c>.0</c> on a whole one.</summary>
    internal static string FormatNumber(double value) =>
        value == Math.Truncate(value) && Math.Abs(value) < 1e15
            ? ((long)value).ToString(CultureInfo.InvariantCulture)
            : value.ToString(CultureInfo.InvariantCulture);

    /// <summary>Whether <paramref name="inner"/> shows in none of <paramref name="clip"/>.</summary>
    internal static bool Outside(Rect inner, Rect clip) =>
        inner.X + inner.Width <= clip.X
        || inner.Y + inner.Height <= clip.Y
        || inner.X >= clip.X + clip.Width
        || inner.Y >= clip.Y + clip.Height;

    private static Rect Intersect(Rect a, Rect b)
    {
        var x = Math.Max(a.X, b.X);
        var y = Math.Max(a.Y, b.Y);
        var right = Math.Min(a.X + a.Width, b.X + b.Width);
        var bottom = Math.Min(a.Y + a.Height, b.Y + b.Height);
        return new Rect(x, y, Math.Max(right - x, 0.0), Math.Max(bottom - y, 0.0));
    }

    /// <summary>The names of the texts inside a node, in reading order, which a row or a cell with no name of its own is named by.</summary>
    private static void ContentTexts(IReadOnlyList<RawNode> children, List<string> texts)
    {
        foreach (var child in children)
        {
            if (child.Name is { } name && E2E.Desktop.Roles.Text(child.Role))
            {
                texts.Add(name.Trim());
            }
            else
            {
                ContentTexts(child.Children ?? [], texts);
            }
        }
    }

    private static IReadOnlyList<T>? NonEmpty<T>(List<T> items) => items.Count > 0 ? items : null;

    private sealed class Walk
    {
        public required int Pid { get; init; }
        public required uint Window { get; init; }
        public required string SnapshotId { get; init; }
        public required int MaxDepth { get; init; }
        public required bool Interactive { get; init; }
        public required Instant Deadline { get; init; }

        /// <summary>The control of the app's thread that holds its keyboard focus, which Windows keeps while the app is in the background: a Win32 control is its own window.</summary>
        public nint? Focus { get; init; }

        /// <summary>The top-level window being read: the window, then each popup over it.</summary>
        public nint Top { get; set; }

        public required CacheRequest Cache { get; init; }
        public required Condition Condition { get; init; }
        public List<(string Reference, Entry Entry)> Refs { get; } = [];
        private int _nodes;
        public bool Complete { get; set; } = true;
        public bool TimedOut { get; set; }
        public bool Truncated { get; private set; }
        public bool RootUnread { get; set; }

        public bool Expired() => Instant.Now >= Deadline;

        /// <summary>
        /// The children of an element in the control view, each with its properties read, and whether every one was read. A child
        /// gone since the list was made is nothing a later read would find; any other miss leaves a hole.
        /// </summary>
        private (List<Element> Children, bool Whole) Children(Element element)
        {
            var children = new List<Element>();
            ElementArray array;
            try
            {
                array = element.FindAllBuildCache(Element.ScopeChildren, Condition, Cache);
            }
            catch (ComError error)
            {
                if (!Uia.Gone(error.Code))
                {
                    Complete = false;
                }

                return (children, false);
            }

            int length;
            try
            {
                length = array.Length();
            }
            catch (ComError)
            {
                Complete = false;
                return (children, false);
            }

            var whole = true;
            for (var index = 0; index < Math.Min(Math.Max(length, 0), MaxChildren); index++)
            {
                try
                {
                    children.Add(array.GetElement(index));
                }
                catch (ComError error)
                {
                    whole &= Uia.Gone(error.Code);
                }
            }

            if (!whole)
            {
                Complete = false;
            }

            return (children, whole);
        }

        /// <summary>How many children an element has, for a node the depth limit stops at.</summary>
        private int Count(Element element)
        {
            try
            {
                var array = element.FindAll(Element.ScopeChildren, Condition);
                try
                {
                    return Math.Max(array.Length(), 0);
                }
                catch (ComError)
                {
                    return 0;
                }
            }
            catch (ComError error)
            {
                if (!Uia.Gone(error.Code))
                {
                    Complete = false;
                }

                return 0;
            }
        }

        /// <summary>
        /// Reads one node and the levels under it. Null for a node an interactive read leaves out, the window's title bar (its
        /// system menu and caption buttons, which the window's own commands stand for), or one past the budget.
        /// <paramref name="clip"/> is the part of the screen the node can show in: the window, cut by every scrolling container
        /// above it. <paramref name="host"/> is the nearest window above the node and <paramref name="input"/> whether it takes
        /// input (<see cref="WindowList.TakesInput"/>); a node in one that takes none reads as disabled.
        /// </summary>
        public RawNode? Node(Element element, int level, bool root, Rect? clip, nint host, bool input)
        {
            if (_nodes >= MaxNodes)
            {
                Truncated = true;
                return null;
            }

            _nodes++;
            var read = ReadElement(element);
            if (read.Native is { } own)
            {
                (host, input) = (own, WindowList.TakesInput(own));
            }

            read.Enabled &= input;
            if (!root && read.Role == "titlebar")
            {
                return null;
            }

            // UI Automation lists a window's owned windows (a dialog, a menu) among its children. Each is read where it
            // belongs: a dialog as a window of its own, a popup over the window it shows on (`WindowList.Popups`).
            if (!root && read.Native is { } native && native != Top && WindowList.Root(native) == native)
            {
                return null;
            }

            var role = root ? "window" : read.Role;
            var (actions, scrollAxes) = root ? ([], []) : Actions(read);

            var states = new List<string>();
            // A control that is a window of its own holds the focus when its thread's focus is that window. UI Automation's
            // own flag lags a focus change: just after one, the control that lost it still reads as focused.
            var focused =
                read.Native is { } control && Focus is { } focus
                    ? control == focus && E2E.Desktop.Roles.Interactive(role)
                    : read.Focused;
            if (!root && focused)
            {
                states.Add("focused");
            }

            if (!read.Enabled)
            {
                states.Add("disabled");
            }

            if (read.Password)
            {
                states.Add("secure");
            }

            if (
                read.Expand
                && E2E.Desktop.Roles.Expandable(role)
                && read.ExpandState is UiaIds.Expanded or UiaIds.PartiallyExpanded
            )
            {
                states.Add("expanded");
            }

            if (read.SelectionItem && read.Selected && !E2E.Desktop.Roles.Toggleable(role))
            {
                states.Add("selected");
            }

            if (E2E.Desktop.Roles.Toggleable(role))
            {
                if (read.ToggleState == UiaIds.ToggleOn || (role == "radiobutton" && read.Selected))
                {
                    states.Add("checked");
                }
                else if (read.ToggleState == UiaIds.ToggleIndeterminate)
                {
                    states.Add("indeterminate");
                }
            }

            if (role == "button" && read.Toggle && read.ToggleState == UiaIds.ToggleOn)
            {
                states.Add("pressed");
            }

            if (role is "textfield" or "combobox" && !actions.Contains("SetValue"))
            {
                states.Add("readonly");
            }

            // A popup floats above the window, so the window's frame does not hide it.
            var offscreen =
                !root && (read.Offscreen || (read.Bounds is { } shown && clip is { } limit && Outside(shown, limit)));
            if (offscreen)
            {
                states.Add("offscreen");
            }

            string? refId = null;
            if (
                !root
                && (
                    E2E.Desktop.Roles.Interactive(role)
                    || role == "row"
                    || actions.Any(action =>
                        action
                            is "Click"
                                or "SetValue"
                                or "Select"
                                or "Scroll"
                                or "RightClick"
                                or "TypeText"
                                or "Expand"
                                or "ScrollTo"
                    )
                )
            )
            {
                refId = $"@{SnapshotId}:e{Refs.Count + 1}";
                Refs.Add((refId, new Entry(element, Pid, Home.InWindow(Window), host)));
            }

            // A container that scrolls shows its children only inside its own bounds.
            var inner = clip;
            if (read.Scroll && (read.Vertical || read.Horizontal) && read.Bounds is { } bounds)
            {
                inner = clip is { } outer ? Intersect(bounds, outer) : bounds;
            }

            var subtreeTruncated = false;
            int? childrenCount = null;
            var nodes = new List<RawNode>();
            var readChildren = false;
            if (role == "scrollbar")
            {
                // A scroll bar's arrows and thumb are its parts, not controls of their own.
            }
            else if (level >= MaxDepth)
            {
                var count = Count(element);
                childrenCount = count > 0 ? count : null;
            }
            else if (Expired())
            {
                Complete = false;
                TimedOut = true;
                subtreeTruncated = true;
            }
            else
            {
                var (children, whole) = Children(element);
                readChildren = whole;
                if (children.Count >= MaxChildren)
                {
                    subtreeTruncated = true;
                }

                foreach (var child in children)
                {
                    if (Expired())
                    {
                        Complete = false;
                        TimedOut = true;
                        subtreeTruncated = true;
                        break;
                    }

                    if (_nodes >= MaxNodes)
                    {
                        Truncated = true;
                        subtreeTruncated = true;
                        break;
                    }

                    if (Node(child, level + 1, false, inner, host, input) is { } node)
                    {
                        nodes.Add(node);
                    }
                }
            }

            // An editable combo box holds a text field; one that only lists its choices (a Win32 drop-down list) has none,
            // though its Value pattern may still take a write, which picks no choice the app hears of. Only a whole read of
            // its children says it has none.
            if (
                role == "combobox"
                && readChildren
                && !subtreeTruncated
                && actions.Contains("SetValue")
                && !nodes.Any(child => child.Role == "textfield")
            )
            {
                actions.RemoveAll(action => action is "SetValue" or "TypeText");
                states.Add("readonly");
            }

            var name = read.Name;
            if (name is null && E2E.Desktop.Roles.NamedByContent(role))
            {
                var texts = new List<string>();
                ContentTexts(nodes, texts);
                name = Label(string.Join(' ', texts.Where(text => text.Length > 0)));
            }

            if (
                Interactive
                && !root
                && refId is null
                && nodes.Count == 0
                && !subtreeTruncated
                && childrenCount is null
                && !states.Contains("secure")
            )
            {
                return null;
            }

            return new RawNode
            {
                RefId = refId,
                Role = role,
                Name = name,
                Value = ShownValue(read),
                Description = read.Description,
                Hint = read.Help,
                Level = role == "heading" ? read.Heading : null,
                NativeId = read.AutomationId is { } id ? new NativeId("automation_id", id) : null,
                States = NonEmpty(states),
                AvailableActions = NonEmpty(actions),
                ScrollAxes = NonEmpty(scrollAxes),
                Bounds = read.Bounds,
                SubtreeTruncated = subtreeTruncated ? true : null,
                ChildrenCount = childrenCount,
                Children = NonEmpty(nodes),
            };
        }
    }

    /// <summary>A bare window node, for a window the app did not answer for.</summary>
    private static RawNode BareWindow(string? title, Rect? bounds) =>
        new()
        {
            Role = "window",
            Name = title,
            Bounds = bounds,
            SubtreeTruncated = true,
        };

    /// <summary>Reads one window of a process, with the popups it shows. Upstream's <c>snapshot</c>.</summary>
    public static RawSnapshot Take(Request request)
    {
        var window = WindowList.Find(request.Pid, request.Window);
        var automation = Uia.Automation();
        CacheRequest cache;
        Condition condition;
        try
        {
            cache = CacheRequestOf(automation);
            condition = automation.ControlViewCondition();
        }
        catch (ComError error)
        {
            throw Failure.Refused(Codes.Internal, $"UI Automation refused a read: {error.Message}");
        }

        var title = WindowList.Title(window);
        var frame = WindowList.Frame(window);
        var walk = new Walk
        {
            Pid = request.Pid,
            Window = request.Window,
            SnapshotId = E2E.Desktop.Refs.SnapshotId(),
            MaxDepth = Math.Max(request.MaxDepth, 1),
            Interactive = request.Interactive,
            Deadline = request.Deadline,
            Focus = WindowList.FocusWindow(WindowList.OwnerThread(window)),
            Top = window,
            Cache = cache,
            Condition = condition,
        };
        RawNode tree;
        try
        {
            var element = automation.ElementFromHandleBuildCache(window, walk.Cache);
            tree = walk.Node(element, 0, true, frame, window, true) ?? BareWindow(title, frame);
        }
        catch (ComError error) when (Uia.Gone(error.Code))
        {
            throw Failure.Refused(Codes.WindowNotFound, $"window {request.Window} closed while it was read");
        }
        catch (ComError)
        {
            walk.Complete = false;
            walk.RootUnread = true;
            tree = BareWindow(title, frame);
        }

        // The window's frame as it shows, which a capture of it holds: UI Automation's includes the invisible resize borders.
        var popups = new List<RawNode>();
        if (!walk.RootUnread)
        {
            foreach (var popup in WindowList.Popups(request.Pid, window))
            {
                if (walk.Expired())
                {
                    walk.Complete = false;
                    walk.TimedOut = true;
                    tree = tree with { SubtreeTruncated = true };
                    break;
                }

                walk.Top = popup;
                try
                {
                    var element = automation.ElementFromHandleBuildCache(popup, walk.Cache);
                    if (walk.Node(element, 1, false, null, popup, true) is { } node)
                    {
                        popups.Add(node);
                    }
                }
                catch (ComError error)
                {
                    if (!Uia.Gone(error.Code))
                    {
                        walk.Complete = false;
                    }
                }
            }
        }

        tree = tree with
        {
            Bounds = frame ?? tree.Bounds,
            Name = tree.Name ?? title,
            Children = popups.Count > 0 ? [.. tree.Children ?? [], .. popups] : tree.Children,
        };
        E2E.Desktop.Refs.InsertAll(walk.Refs);
        return new RawSnapshot
        {
            SnapshotId = walk.SnapshotId,
            Complete = walk.Complete,
            TimedOut = walk.TimedOut ? true : null,
            RootUnread = walk.RootUnread ? true : null,
            Truncated = walk.Truncated,
            Tree = tree,
            Window = new SnapshotWindow(request.Window.ToString(CultureInfo.InvariantCulture), title),
        };
    }
}
