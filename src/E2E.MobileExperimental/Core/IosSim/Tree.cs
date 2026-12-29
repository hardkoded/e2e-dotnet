// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;

namespace E2E.MobileExperimental.Core.IosSim;

// What a snapshot says, from the elements the accessibility reader delivers. Upstream's `ios_sim/tree.rs`.

/// <summary>Raw values of <c>XCUIElementType</c>. Upstream's <c>kind</c>.</summary>
internal static class Kinds
{
    public const ushort Any = (ushort)ElementType.Any;
    public const ushort Other = (ushort)ElementType.Other;
    public const ushort Application = (ushort)ElementType.Application;
    public const ushort Group = (ushort)ElementType.Group;
    public const ushort Window = (ushort)ElementType.Window;
    public const ushort Sheet = (ushort)ElementType.Sheet;
    public const ushort Drawer = (ushort)ElementType.Drawer;
    public const ushort Alert = (ushort)ElementType.Alert;
    public const ushort Dialog = (ushort)ElementType.Dialog;
    public const ushort Button = (ushort)ElementType.Button;
    public const ushort RadioButton = (ushort)ElementType.RadioButton;
    public const ushort CheckBox = (ushort)ElementType.CheckBox;
    public const ushort Popover = (ushort)ElementType.Popover;
    public const ushort Keyboard = (ushort)ElementType.Keyboard;
    public const ushort Key = (ushort)ElementType.Key;
    public const ushort NavigationBar = (ushort)ElementType.NavigationBar;
    public const ushort TabBar = (ushort)ElementType.TabBar;
    public const ushort Toolbar = (ushort)ElementType.Toolbar;
    public const ushort StatusBar = (ushort)ElementType.StatusBar;
    public const ushort Table = (ushort)ElementType.Table;
    public const ushort CollectionView = (ushort)ElementType.CollectionView;
    public const ushort PageIndicator = (ushort)ElementType.PageIndicator;
    public const ushort ProgressIndicator = (ushort)ElementType.ProgressIndicator;
    public const ushort ActivityIndicator = (ushort)ElementType.ActivityIndicator;
    public const ushort PickerWheel = (ushort)ElementType.PickerWheel;
    public const ushort Slider = (ushort)ElementType.Slider;
    public const ushort Switch = (ushort)ElementType.Switch;
    public const ushort Toggle = (ushort)ElementType.Toggle;
    public const ushort Link = (ushort)ElementType.Link;
    public const ushort Image = (ushort)ElementType.Image;
    public const ushort Icon = (ushort)ElementType.Icon;
    public const ushort SearchField = (ushort)ElementType.SearchField;
    public const ushort ScrollView = (ushort)ElementType.ScrollView;
    public const ushort StaticText = (ushort)ElementType.StaticText;
    public const ushort TextField = (ushort)ElementType.TextField;
    public const ushort SecureTextField = (ushort)ElementType.SecureTextField;
    public const ushort TextView = (ushort)ElementType.TextView;
    public const ushort Cell = (ushort)ElementType.Cell;
    public const ushort Map = (ushort)ElementType.Map;
    public const ushort WebView = (ushort)ElementType.WebView;

    /// <summary>Content of another process, such as a web page. Not in XCTest's public table.</summary>
    public const ushort Remote = 83;
}

/// <summary>Bits of <c>UIAccessibilityTraits</c>, by number. Upstream's <c>trait_bit</c>.</summary>
internal static class TraitBit
{
    public const int Button = 0;
    public const int Link = 1;
    public const int Image = 2;
    public const int Selected = 3;
    public const int KeyboardKey = 5;
    public const int StaticText = 6;
    public const int NotEnabled = 8;
    public const int Heading = 16;
    public const int TextEntry = 18;
    public const int Picker = 19;
    public const int IsEditing = 21;
    public const int LaunchIcon = 22;
    public const int Secure = 24;
    public const int TabButton = 28;
    public const int WebContentMap = 36;
    public const int TextArea = 47;
    public const int ToggleButton = 53;
    public const int Alert = 56;
}

/// <summary>One element, with its frame on the screen.</summary>
internal sealed record Element : IFramed
{
    public uint Depth { get; init; }

    public ushort Kind { get; init; }

    public ulong Traits { get; init; }

    public Rect Frame { get; set; }

    /// <summary>
    /// Where in the frame the app says that a tap is for the element. That is on the control of a form's row, which may take
    /// no tap beside it.
    /// </summary>
    public Point? Activation { get; set; }

    /// <summary>The nearest public UIKit class.</summary>
    public string Class { get; init; } = "";

    public string Label { get; init; } = "";

    public string Identifier { get; init; } = "";

    public string Value { get; init; } = "";

    public string Placeholder { get; init; } = "";

    /// <summary>The same for as long as the element lives. Empty when the system does not say.</summary>
    public string Address { get; init; } = "";

    /// <summary>The app is on the way from one view controller to another.</summary>
    public bool InTransition { get; init; }

    public bool Has(int bit) => ((Traits >> bit) & 1) == 1;

    /// <summary>Whether the other is the same control, which the system lists twice. One that only fills the same frame is not.</summary>
    public bool IsListedAgainAs(Element other)
    {
        if (Frame != other.Frame || Kind != other.Kind)
        {
            return false;
        }

        if (Address.Length > 0 && other.Address.Length > 0)
        {
            return Address == other.Address;
        }

        var named = !(Label.Length == 0 && Identifier.Length == 0);
        return named && Label == other.Label && Identifier == other.Identifier;
    }

    public bool IsField() => Kind is Kinds.TextField or Kinds.SecureTextField or Kinds.TextView or Kinds.SearchField;

    /// <summary>A field that breaks no lines.</summary>
    public bool HasOneLine() => Kind is Kinds.TextField or Kinds.SecureTextField or Kinds.SearchField;

    public bool IsSecure() => Kind == Kinds.SecureTextField || Has(TraitBit.Secure);

    public bool IsFocused() => Has(TraitBit.IsEditing);

    public bool IsScroller() => Kind is Kinds.ScrollView or Kinds.Table or Kinds.CollectionView or Kinds.WebView;

    public bool ShowsHint() => IsField() && Placeholder.Length > 0 && (Value.Length == 0 || Value == Placeholder);

    /// <summary>Whether a field holds text. A password's value is dots, one per character.</summary>
    public bool IsFilled() => Value.Length > 0 && !ShowsHint();

    /// <summary>
    /// Whether what looks like the placeholder may as well be text, since a field that holds the same words has the same value.
    /// A password can be taken only for a placeholder of dots.
    /// </summary>
    public bool MayBeFilled() =>
        ShowsHint() && Value.Length > 0 && (!IsSecure() || Value.All(character => character == '\u2022'));

    /// <summary>
    /// What React Native spells into the value of its views, which UIKit knows as buttons at most. The value of anything else
    /// is content, such as the row of a wheel that says <c>Timer</c>.
    /// </summary>
    public SpokenValue Spoken() => Kind is Kinds.Other or Kinds.Button ? IosTree.Spoken(Value) : default;

    /// <summary>Whether it takes a tap itself, unlike a view that only holds others.</summary>
    public bool TakesTap() =>
        Identifier != Tree.AroundPopover && (Kind is Kinds.Button or Kinds.Link || IsField() || Toggles());

    /// <summary>Whether UIKit itself says that it is on or off.</summary>
    public bool Toggles() =>
        Kind is Kinds.Switch or Kinds.Toggle or Kinds.CheckBox or Kinds.RadioButton
        || (Kind == Kinds.Button && Has(TraitBit.ToggleButton));
}

/// <summary>Reads the elements of one app as the nodes of a snapshot.</summary>
/// <param name="Nodes">The elements that are on the screen.</param>
/// <param name="Taps">Where a tap on each node goes: its activation point or its center, unless only another part of it is clear.</param>
/// <param name="Keyboard">The software keyboard.</param>
/// <param name="Truncated">Elements on the screen were left out.</param>
internal sealed record Tree(
    IReadOnlyList<RawNode> Nodes,
    IReadOnlyList<Point> Taps,
    KeyboardInfo Keyboard,
    bool Truncated
)
{
    internal const string ScrollIndicator = "_UIScrollViewScrollIndicator";

    internal const string KeyboardWindow = "UIRemoteKeyboardWindow";

    /// <summary>Holds one view controller that is presented over others, such as a sheet, and stands right under the window.</summary>
    internal const string Presentation = "UITransitionView";

    /// <summary>
    /// Holds the view of each view controller that a container, such as a navigation controller, shows. During a push it holds
    /// two, and it stays the same one afterwards.
    /// </summary>
    internal const string ControllerHolder = "UIViewControllerWrapperView";

    /// <summary>What a presentation draws and takes touches on, without the dimmed rest of the screen.</summary>
    internal const string Presented = "UIDropShadowView";

    internal const string Dimming = "UIDimmingView";

    /// <summary>
    /// The identifier of the element, as large as the screen, that dismisses a popover. It stands for what is around the popover,
    /// though UIKit may list it after.
    /// </summary>
    internal const string AroundPopover = "PopoverDismissRegion";

    /// <summary>Holds the menu of a button or of a long press for as long as it is open, and is as large as the window.</summary>
    internal const string Menu = "_UIContextMenuContainerView";

    /// <summary>
    /// Draws how a button turns into its menu since iOS 26. While the menu is open it holds a copy of each item, beside the menu.
    /// </summary>
    internal const string Morph = "_UIMagicMorphView";

    /// <summary>Holds the bar of a tab bar controller.</summary>
    internal const string Tabs = "_UITabContainerView";

    /// <summary>Dims the view controller that another one is pushed over, or taken from.</summary>
    internal const string Pushed = "_UIParallaxDimmingView";

    /// <summary>A bar taller than this share of the screen is a container of floating ones, and hides nothing by itself.</summary>
    private const double TallestBar = 0.4;

    /// <summary>
    /// How far beyond its frame a floating search bar of iOS 26 and later takes the touches of a simulator: up to 29 points
    /// above it. Beside it was not measured, and counts alike.
    /// </summary>
    private const double SearchBarReach = 30.0;

    /// <summary>The tabs at the top of an iPad. They float over the navigation bar of a pushed screen, which the system lists after them.</summary>
    private const string FloatingTabBar = "_UIFloatingTabBar";

    /// <summary>A column of a split view on iOS 26 and later. The last one fills the screen, and the columns before it float over it.</summary>
    private const string SplitColumn = "_UISplitViewControllerAdaptiveColumnView";

    /// <summary>
    /// The least width and height of a clear part of an element that a tap aims for. Upstream's <c>CLEAR_PART</c>, which
    /// would share its name with <c>ClearPart</c>.
    /// </summary>
    private const double ClearPartSize = 8.0;

    /// <summary>
    /// The strip above the keys that holds the suggestions. It takes every touch, also while an iPad has nothing to put in it.
    /// iOS gives it either name: its own, or the one of the property that holds it.
    /// </summary>
    internal static readonly string[] Assistant = ["SystemInputAssistantView", "inputAssistantView"];

    private static readonly ushort[] TextAndLayout =
    [
        Kinds.Any,
        Kinds.Other,
        Kinds.Group,
        Kinds.Window,
        Kinds.StatusBar,
        Kinds.PageIndicator,
        Kinds.ProgressIndicator,
        Kinds.ActivityIndicator,
        Kinds.Image,
        Kinds.StaticText,
        Kinds.Remote,
    ];

    private static readonly (int Bit, ushort Kind)[] ByTrait =
    [
        (TraitBit.Alert, Kinds.Alert),
        (TraitBit.TextArea, Kinds.TextView),
        (TraitBit.KeyboardKey, Kinds.Key),
        (TraitBit.Picker, Kinds.PickerWheel),
        (TraitBit.LaunchIcon, Kinds.Icon),
        (TraitBit.WebContentMap, Kinds.Map),
        (TraitBit.TextEntry, Kinds.TextField),
        (TraitBit.Button, Kinds.Button),
        // A tab of the bar that floats at the top of an iPad.
        (TraitBit.TabButton, Kinds.Button),
        (TraitBit.Link, Kinds.Link),
        (TraitBit.Image, Kinds.Image),
        (TraitBit.StaticText, Kinds.StaticText),
    ];

    private enum CoverKind
    {
        /// <summary>Nothing beside it takes a touch either.</summary>
        Alert,
        Panel,

        /// <summary>A view controller that is presented over others.</summary>
        Presented,

        /// <summary>A navigation bar is in front of the other bars in what it stands above, which ends at <see cref="Cover.Above"/>.</summary>
        Bar,

        /// <summary>What a floating search bar takes touches on. The system still names the element behind it there.</summary>
        SearchBar,
        Keyboard,
    }

    /// <summary>
    /// Maps UIKit's automation type to an <c>XCUIElementType</c>, as XCTest does: the tables are the ones of XCTAutomationSupport
    /// (<c>XCTElementTypeFromAXAutomationType</c> and <c>XCTElementTypeFromClassAndTraits</c>) on iOS 27. The second covers what
    /// UIKit leaves without a type, such as the fields of a web page.
    /// </summary>
    public static ushort ElementKind(ushort automation, ulong traits, string cls)
    {
        return automation switch
        {
            // An alert is typed as a sheet whatever its style.
            >= 3 and <= 8 when Has(TraitBit.Alert) => Kinds.Alert,
            // A checkbox of a web page, which has no UIKit class. A toggle button of UIKit stays a button.
            Kinds.Button when Has(TraitBit.ToggleButton) && cls == "NSObject" => Kinds.Switch,
            0 when Has(TraitBit.TextEntry) && Has(TraitBit.Secure) => Kinds.SecureTextField,
            0 => Array.Find(ByTrait, entry => Has(entry.Bit)) is { Kind: not 0 } found ? found.Kind : Kinds.Other,
            1 => Kinds.Application,
            2 => Kinds.Window,
            3 => Kinds.Sheet,
            4 => Kinds.Drawer,
            5 => Kinds.Group,
            6 => Kinds.Alert,
            7 => Kinds.Dialog,
            8 => Kinds.Remote,
            _ => automation,
        };

        bool Has(int bit) => ((traits >> bit) & 1) == 1;
    }

    /// <summary>
    /// Whether SpringBoard shows the sheet that Face ID or Touch ID runs in, with nothing on it to press. The app under it is
    /// what there is to read then. Once a try fails, the sheet has buttons.
    /// </summary>
    public static bool OnlyAuthenticates(IReadOnlyList<Element> springboard)
    {
        var at = IndexOf(springboard, element => element.Identifier == "authentication_ui");
        if (at < 0)
        {
            return false;
        }

        var depth = springboard[at].Depth;
        return !springboard
            .Skip(at + 1)
            .TakeWhile(element => element.Depth > depth)
            .Any(element => element.Kind is Kinds.Button or Kinds.Alert);
    }

    /// <summary>
    /// Whether UIKit drops touches: from when it presents or pushes a view controller, or takes it away, until that is done. That
    /// takes about half a second, and the elements are where they end up all the while. What a tab bar switches to takes touches
    /// at once, though it is as long on its way.
    /// </summary>
    public static bool DropsTouches(IReadOnlyList<Element> elements) =>
        elements is [{ InTransition: true }, ..]
        && (!HasClass(elements, Tabs) || HasClass(elements, Pushed) || Presents(elements));

    /// <summary>Whether there is a text field of a web page at the point.</summary>
    public static bool IsFieldOfPage(IReadOnlyList<Element> elements, Point point)
    {
        var ends = IosTree.SubtreeEnds(elements);
        return Enumerable
            .Range(0, elements.Count)
            .Where(page => elements[page].Kind == Kinds.WebView)
            .Any(page =>
                Enumerable
                    .Range(page, ends[page] - page)
                    .Any(at => elements[at].IsField() && elements[at].Frame.Contains(point))
            );
    }

    /// <summary>Reads the elements of one app as the nodes of a snapshot, which has those that are on the screen.</summary>
    public static Tree Read(IReadOnlyList<Element> elements, ViewportSize viewport, SnapshotParams parameters)
    {
        var ends = IosTree.SubtreeEnds(elements);
        var screen = viewport.Rect();
        var onKeyboard = KeyboardParts(elements, ends, screen);
        var keyboard = KeyboardBand(elements, onKeyboard, screen);
        var (onScreen, controls) = OnScreen(elements, screen);
        var presentationEnds = PresentationEnds(elements, ends);
        var covers = Covers(elements, ends, presentationEnds, viewport, keyboard);
        var front = new Front(elements, ends, covers, presentationEnds, controls);

        var taps = new List<Point>(elements.Count);
        var nodes = new List<RawNode>(elements.Count);
        var truncated = false;
        // Per open ancestor, the nearest last: its position, whether it was kept, and what it clips its content to.
        var open = new List<(int At, bool Kept, Rect Clip)>();
        for (var at = 0; at < elements.Count; at++)
        {
            var element = elements[at];
            while (open.Count > 0 && elements[open[^1].At].Depth >= element.Depth)
            {
                open.RemoveAt(open.Count - 1);
            }

            // The view of a view controller, whose address says which screen this is, when nothing else may.
            var isController =
                element.Class == Presentation || (open.Count > 0 && elements[open[^1].At].Class == ControllerHolder);
            var clip = open.Count > 0 ? open[^1].Clip : screen;
            var depth = (uint)open.Count(holder => holder.Kept);
            var tooDeep = parameters.MaxDepth is { } max && depth > max;
            truncated |= tooDeep && onScreen[at];
            var kept =
                !tooDeep
                && onScreen[at]
                && element.Class != ScrollIndicator
                && (!parameters.InteractiveOnly || IsInteractive(element));
            var clips = element.IsScroller() && !element.Frame.IsEmpty;
            // What comes after the list an element scrolls in, and is not of its cell, stays in front while the element moves.
            var (from, to) = (0, 0);
            if (EndOf(holder => holder.IsScroller()) is { } end)
            {
                from = Math.Max(end, EndOf(holder => holder.Kind == Kinds.Cell) ?? 0);
                to = EndOf(holder => holder.Kind == Kinds.Window) ?? elements.Count;
            }

            open.Add((at, kept, clips ? clip.Clip(element.Frame) : clip));
            if (!kept)
            {
                continue;
            }

            var (above, below) = clips ? Hidden(elements, at, ends[at]) : (false, false);
            var tap = front.TapPoint(at, onKeyboard[at], clip, (from, to));
            var spoken = element.Spoken();
            var secure = element.IsSecure();
            var enabled = !element.Has(TraitBit.NotEnabled);
            var kind =
                element.Kind == Kinds.Link && element.Has(TraitBit.StaticText) && IsPartOf(TraitBit.Link)
                    ? Kinds.StaticText
                    : element.Kind;
            nodes.Add(
                new RawNode
                {
                    Index = (uint)nodes.Count,
                    Depth = depth,
                    Role = Name(kind),
                    Subrole = Text(element.Class),
                    RoleDescription = spoken.Role,
                    Label = Text(element.Label),
                    Value = secure ? null : Text(element.Value),
                    Identifier = Text(element.Identifier),
                    Placeholder = Text(element.Placeholder),
                    Rect = element.Frame,
                    Enabled = enabled,
                    Selected = element.Has(TraitBit.Selected),
                    Checked = element.Toggles() ? IosTree.Toggled(element.Value) : spoken.Checked,
                    Focused = element.IsFocused(),
                    Secure = secure,
                    HintShowing = element.ShowsHint(),
                    Heading = element.Has(TraitBit.Heading) && !IsPartOf(TraitBit.Heading),
                    Scrollable = element.IsScroller(),
                    HiddenAbove = above,
                    HiddenBelow = below,
                    Hittable = enabled && tap is not null,
                    OnKeyboard = onKeyboard[at],
                    WindowId = isController ? Text(element.Address) : null,
                }
            );
            taps.Add(tap ?? element.Frame.Center());

            int? EndOf(Func<Element, bool> holds)
            {
                // The element itself is not open yet.
                for (var index = open.Count - 1; index >= 0; index--)
                {
                    if (holds(elements[open[index].At]))
                    {
                        return ends[open[index].At];
                    }
                }

                return null;
            }

            // All that is in a link or a heading of a web page has its trait too. The element itself is the last one open.
            bool IsPartOf(int bit) =>
                open.SkipLast(1)
                    .Any(holder =>
                        elements[holder.At].Has(bit)
                        && elements[holder.At].Label.Contains(element.Label, StringComparison.Ordinal)
                    );
        }

        return new Tree(nodes, taps, keyboard, truncated);

        static string? Text(string text) => text.Length == 0 ? null : text;
    }

    public static string Name(ushort kind) => IosTree.FromRaw(kind).ToString();

    /// <summary>Whether the keyboard is on the screen.</summary>
    public static bool ShowsKeyboard(IReadOnlyList<Element> elements, ViewportSize viewport) =>
        Board(elements, viewport.Rect()) is not null;

    /// <summary>Whether the popover for numbers is there, which an iPad shows for a field that gets the focus after keys were typed.</summary>
    public static bool ShowsNumberPopover(IReadOnlyList<Element> elements, ViewportSize viewport) =>
        Boards(elements, viewport.Rect()).Any(board => board.Kind == Kinds.Popover);

    /// <summary>
    /// Where a press dismisses the keyboard of an iPad: its last key of the last row, which has no identifier and a label in the
    /// language of the system. A keyboard that floats has none, and ends with Return, which does have one. Neither has the
    /// popover for numbers, which ends with the key that deletes.
    /// </summary>
    public static Point? HidesKeyboard(IReadOnlyList<Element> elements, ViewportSize viewport)
    {
        var screen = viewport.Rect();
        if (Board(elements, screen) is null || ShowsNumberPopover(elements, viewport))
        {
            return null;
        }

        var keys = elements
            .Where(element => element.Kind == Kinds.Key && screen.Contains(element.Frame.Center()))
            .ToList();
        if (keys.Count == 0)
        {
            return null;
        }

        var lowest = keys.Max(Bottom);
        // Keys of one row can differ by a fraction of a point.
        var last = LastMaxBy(keys.Where(key => lowest - Bottom(key) < 2.0), key => key.Frame.X)!;
        return last.Identifier.Length == 0 && last.Label.EnumerateRunes().Skip(1).Any() ? last.Frame.Center() : null;

        static double Bottom(Element key) => key.Frame.Y + key.Frame.Height;
    }

    /// <summary>Turns the frames of the home screen's process into the interface's, as an app's are.</summary>
    public static void FaceUser(IReadOnlyList<Element> elements, Orientation orientation, ViewportSize upright)
    {
        if (orientation != Orientation.Portrait)
        {
            foreach (var element in elements)
            {
                element.Activation = null;
            }
        }

        Facing.FaceUser(elements, orientation, upright);
    }

    /// <summary>Where the button that an earlier read found is now. Null once another alert, or none, is in front.</summary>
    public static Element? SameButton(IReadOnlyList<Element> elements, IReadOnlyList<Element> before, Element button)
    {
        if (!SameAlert(elements, before))
        {
            return null;
        }

        var from = button.Frame.Center();
        return AlertParts(elements)
            ?.Where(part => part.Kind == Kinds.Button && part.Label == button.Label && !part.Frame.IsEmpty)
            .MinBy(part => double.Hypot(part.Frame.Center().X - from.X, part.Frame.Center().Y - from.Y));
    }

    /// <summary>Whether the alert in front is the one of an earlier read. Another that asks something else may offer the same buttons.</summary>
    public static bool SameAlert(IReadOnlyList<Element> now, IReadOnlyList<Element> before) =>
        AlertParts(now) is { } shown
        && AlertParts(before) is { } earlier
        && shown.Select(part => part.Label).SequenceEqual(earlier.Select(part => part.Label));

    /// <summary>
    /// The button that opens a link in the app that handles it, when that is what the alert in front asks. The texts are the
    /// system's own, so no other question passes for it in any language.
    /// </summary>
    public static Element? LinkButton(IReadOnlyList<Element> elements, IReadOnlyList<LinkPrompt> prompts)
    {
        if (AlertParts(elements) is not { } parts)
        {
            return null;
        }

        return prompts
            .Where(prompt =>
                parts.Any(part => Fits(prompt.Title, part.Label) || Fits(prompt.TitleWithSource, part.Label))
            )
            .Select(prompt =>
                parts.FirstOrDefault(part =>
                    part.Kind == Kinds.Button && part.Label == prompt.Open && !part.Frame.IsEmpty
                )
            )
            .Where(button => button is not null)
            .Select(button => button! with { })
            .FirstOrDefault();
    }

    /// <summary>The button of an alert that accepts or dismisses it. Null when no alert shows.</summary>
    public static Element? AlertButton(IReadOnlyList<Element> elements, AlertAction action)
    {
        if (AlertParts(elements) is not { } parts)
        {
            return null;
        }

        var buttons = new List<Element>();
        foreach (var element in parts)
        {
            if (
                element.Kind == Kinds.Button
                && !element.Frame.IsEmpty
                && !buttons.Exists(known => known.Frame == element.Frame)
            )
            {
                buttons.Add(element);
            }
        }

        if (IosTree.AlertButton([.. buttons.Select(button => button.Label)], action) is { } named)
        {
            return buttons[named] with { };
        }

        var row = buttons.TrueForAll(button => Math.Abs(button.Frame.Y - buttons[0].Frame.Y) < 1.0);
        // UIKit puts the button that goes on last, on the right, and a stack of them with the one that cancels at the end.
        var byPlace = (action, row) switch
        {
            (AlertAction.Accept, true) => LastMaxBy(buttons, button => button.Frame.X),
            (AlertAction.Dismiss, true) => buttons.MinBy(button => button.Frame.X),
            (AlertAction.Accept, false) => buttons.MinBy(button => button.Frame.Y),
            _ => LastMaxBy(buttons, button => button.Frame.Y),
        };
        return byPlace is null ? null : byPlace with { };
    }

    /// <summary>Whether a user can act on the element, or needs it to place one that they can.</summary>
    internal static bool IsInteractive(Element element)
    {
        // An accessible view with no role is how a button looks when its app never said that it is one.
        var named = element.Kind == Kinds.Other && !(element.Label.Length == 0 && element.Value.Length == 0);
        return named || element.IsFocused() || !TextAndLayout.Contains(element.Kind);
    }

    private static bool HasClass(IReadOnlyList<Element> elements, string cls) =>
        elements.Any(element => element.Class == cls);

    /// <summary>Whether some window shows a view controller over its first one.</summary>
    private static bool Presents(IReadOnlyList<Element> elements)
    {
        // A window and what follows it, up to the next window.
        uint depth = 0;
        var presentations = 0;
        for (var at = 0; at < elements.Count; at++)
        {
            if (at == 0 || elements[at].Kind == Kinds.Window)
            {
                depth = elements[at].Depth;
                presentations = 0;
            }

            if (elements[at].Class == Presentation && elements[at].Depth == depth + 1 && ++presentations > 1)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Which elements the user can see some of, or hold one that they can. A list keeps rows far beyond its edges, and a
    /// screen the ones behind it. One with no size says nothing itself, so it goes with what holds it.
    /// Beside them the elements that take a tap themselves, each with the part of it that its scrollers show.
    /// </summary>
    private static (bool[] Shown, List<(int At, Rect Seen)> Controls) OnScreen(
        IReadOnlyList<Element> elements,
        Rect screen
    )
    {
        var shown = new bool[elements.Count];
        var controls = new List<(int At, Rect Seen)>();
        // Per open ancestor, the nearest last: its position, and what it clips its content to.
        var open = new List<(int At, Rect Clip)>();
        for (var at = 0; at < elements.Count; at++)
        {
            var element = elements[at];
            while (open.Count > 0 && elements[open[^1].At].Depth >= element.Depth)
            {
                open.RemoveAt(open.Count - 1);
            }

            var clip = open.Count > 0 ? open[^1].Clip : screen;
            var seen = clip.Clip(element.Frame);
            if (!seen.IsEmpty)
            {
                shown[at] = true;
                foreach (var (ancestor, _) in open)
                {
                    shown[ancestor] = true;
                }

                if (element.TakesTap())
                {
                    controls.Add((at, seen));
                }
            }

            // UIKit lists the rows of a table that it has not laid out. Such a cell says where it will be, and what it holds says
            // where the table starts.
            var clips =
                !element.Frame.IsEmpty && (element.IsScroller() || (element.Kind == Kinds.Cell && seen.IsEmpty));
            var inner = clips ? seen : clip;
            open.Add((at, element.Class == Morph ? default : inner));
        }

        var parents = new Stack<int>();
        for (var at = 0; at < elements.Count; at++)
        {
            var element = elements[at];
            while (parents.TryPeek(out var last) && elements[last].Depth >= element.Depth)
            {
                parents.Pop();
            }

            if (element.Frame.IsEmpty)
            {
                shown[at] |= !parents.TryPeek(out var parent) || shown[parent];
            }

            parents.Push(at);
        }

        return (shown, controls);
    }

    /// <summary>
    /// Which elements belong to the software keyboard: all that its window holds, but for the views as large as the screen
    /// that hold the keyboard in their place.
    /// </summary>
    private static bool[] KeyboardParts(IReadOnlyList<Element> elements, int[] ends, Rect screen)
    {
        var parts = new bool[elements.Count];
        for (var at = 0; at < elements.Count; at++)
        {
            var element = elements[at];
            var window = element.Kind == Kinds.Window && element.Class == KeyboardWindow;
            if (
                window
                && Enumerable.Range(at, ends[at] - at).Any(part => elements[part].Kind is Kinds.Keyboard or Kinds.Key)
            )
            {
                for (var part = at + 1; part < ends[at]; part++)
                {
                    var frame = elements[part].Frame;
                    parts[part] = !(frame.Width >= screen.Width && frame.Height >= screen.Height);
                }
            }
            else if (element.Kind == Kinds.Keyboard)
            {
                Array.Fill(parts, true, at, ends[at] - at);
            }
        }

        return parts;
    }

    /// <summary>
    /// The keyboard that is on the screen. One that was dismissed stays in the tree, below the screen. For a number an iPad
    /// may show a popover with keys instead, which has no keyboard in it.
    /// </summary>
    private static Element? Board(IReadOnlyList<Element> elements, Rect screen) =>
        Boards(elements, screen).MinBy(board => board.Kind != Kinds.Keyboard);

    private static IEnumerable<Element> Boards(IReadOnlyList<Element> elements, Rect screen)
    {
        var inKeyboardWindow = false;
        for (var at = 0; at < elements.Count; at++)
        {
            var element = elements[at];
            if (element.Kind == Kinds.Window)
            {
                inKeyboardWindow = element.Class == KeyboardWindow;
            }

            var isBoard =
                element.Kind == Kinds.Keyboard
                || (
                    inKeyboardWindow
                    && element.Kind == Kinds.Popover
                    && elements
                        .Skip(at + 1)
                        .TakeWhile(part => part.Depth > element.Depth)
                        .Any(part => part.Kind == Kinds.Key)
                );
            var shown = element.Frame.Clip(screen);
            if (isBoard && shown.Width >= 1.0 && shown.Height >= 1.0)
            {
                yield return element;
            }
        }
    }

    /// <summary>The band of the screen the keyboard takes. Upstream's <c>keyboard</c>.</summary>
    private static KeyboardInfo KeyboardBand(IReadOnlyList<Element> elements, bool[] onKeyboard, Rect screen)
    {
        if (Board(elements, screen) is not { } board)
        {
            return new KeyboardInfo.Absent();
        }

        if (board.Kind == Kinds.Popover)
        {
            return new KeyboardInfo.Visible(board.Frame.Clip(screen));
        }

        var (top, bottom) = (board.Frame.Y, board.Frame.Y + board.Frame.Height);
        // The suggestions above the keys and the buttons below them are elements beside the keyboard's own.
        for (var at = 0; at < elements.Count; at++)
        {
            var element = elements[at];
            if (!onKeyboard[at] || element.Frame.IsEmpty)
            {
                continue;
            }

            var bar = element.Kind != Kinds.Other || Assistant.Contains(element.Identifier);
            if (bar && element.Frame.Height < screen.Height * TallestBar)
            {
                top = Math.Min(top, element.Frame.Y);
                bottom = Math.Max(bottom, element.Frame.Y + element.Frame.Height);
            }
        }

        var band = new Rect(board.Frame.X, top, board.Frame.Width, bottom - top);
        return new KeyboardInfo.Visible(band.Clip(screen));
    }

    /// <summary>For each element, where the presentation it is in ends, or its window. The ones after that are in front of it.</summary>
    private static int[] PresentationEnds(IReadOnlyList<Element> elements, int[] ends)
    {
        var within = new int[elements.Count];
        Array.Fill(within, elements.Count);
        int? window = null;
        for (var at = 0; at < elements.Count; at++)
        {
            var element = elements[at];
            if (element.Kind == Kinds.Window)
            {
                window = at;
                Array.Fill(within, ends[at], at, ends[at] - at);
            }
            else if (window is { } start && element.Class == Presentation && elements[start].Depth + 1 == element.Depth)
            {
                for (var before = start; before < at; before++)
                {
                    within[before] = Math.Min(within[before], at);
                }

                Array.Fill(within, ends[at], at, ends[at] - at);
            }
        }

        return within;
    }

    private static List<Cover> Covers(
        IReadOnlyList<Element> elements,
        int[] ends,
        int[] presentationEnds,
        ViewportSize viewport,
        KeyboardInfo keyboard
    )
    {
        var screen = viewport.Rect();
        var covers = new List<Cover>();
        // The position of each open ancestor, the nearest last.
        var open = new List<int>();
        for (var at = 0; at < elements.Count; at++)
        {
            var element = elements[at];
            while (open.Count > 0 && elements[open[^1]].Depth >= element.Depth)
            {
                open.RemoveAt(open.Count - 1);
            }

            var (rect, end) = (element.Frame, ends[at]);
            int? parent = open.Count > 0 ? open[^1] : null;
            var cover = CoverOf();
            if (cover is not null && !rect.IsEmpty)
            {
                covers.Add(cover);
            }

            open.Add(at);

            Cover? CoverOf()
            {
                Cover Make(CoverKind kind, int from, int to, int above = 0) =>
                    new(kind, at, end, rect, from, to, above);

                switch (element.Kind)
                {
                    case Kinds.Alert:
                        return Make(CoverKind.Alert, 0, at);
                    case Kinds.Sheet or Kinds.Popover:
                        return Make(CoverKind.Panel, 0, at);
                    // One without a title and buttons draws nothing and takes no touch. React Native keeps such a bar beside a
                    // header of its own.
                    case Kinds.NavigationBar
                        when Enumerable.Range(at + 1, end - at - 1).All(part => elements[part].Frame.IsEmpty):
                        return null;
                    case Kinds.NavigationBar
                    or Kinds.TabBar
                    or Kinds.Toolbar when rect.Height <= viewport.Height * TallestBar:
                        var above = parent is { } holds && element.Kind == Kinds.NavigationBar ? ends[holds] : end;
                        var column = Holder(holder => holder.Class == SplitColumn);
                        return Make(CoverKind.Bar, column ?? 0, presentationEnds[at], above);
                }

                if (element.Class == Presented && parent is { } under && elements[under].Class == Presentation)
                {
                    // A page may embed another app's screen, as a contact does its poster. That one covers nothing outside it.
                    return open.Count > 1 ? Make(CoverKind.Presented, open[^2], at) : null;
                }

                // A tap around a popover or a menu only dismisses it.
                if (element.Identifier == AroundPopover || element.Class == Menu)
                {
                    var front = element.Class == Menu ? at : Holder(holder => holder.Class == Presentation);
                    var window = Holder(holder => holder.Kind == Kinds.Window);
                    return window is { } from && front is { } to ? Make(CoverKind.Presented, from, to) : null;
                }

                // UIKit has what it presented at the end of its way out at once, and gives the screen behind no touch until this
                // view is gone as well, about half a second later. By then little moves on the screen.
                if (
                    element.Class == Presentation
                    && Enumerable
                        .Range(at + 1, end - at - 1)
                        .All(part => elements[part].Class == Dimming || elements[part].Frame.Clip(screen).IsEmpty)
                    && parent is { } over
                    && elements[over].Kind == Kinds.Window
                )
                {
                    return Make(CoverKind.Presented, over, at);
                }

                return null;
            }

            int? Holder(Func<Element, bool> holds)
            {
                for (var index = open.Count - 1; index >= 0; index--)
                {
                    if (holds(elements[open[index]]))
                    {
                        return open[index];
                    }
                }

                return null;
            }
        }

        for (var at = 0; at < elements.Count; at++)
        {
            if (elements[at].Kind == Kinds.Toolbar && FloatingSearchBar(elements, ends, at, viewport) is { } bar)
            {
                const double reach = SearchBarReach;
                var rect = new Rect(bar.X - reach, bar.Y - reach, bar.Width + (2.0 * reach), bar.Height + reach);
                covers.Add(new Cover(CoverKind.SearchBar, at, ends[at], rect, 0, presentationEnds[at]));
            }
        }

        if (keyboard is KeyboardInfo.Visible visible)
        {
            var end = elements.Count;
            covers.Add(new Cover(CoverKind.Keyboard, end, end, visible.Frame, 0, end));
        }

        return covers;
    }

    /// <summary>The bar around the search field of a toolbar, when it floats: it stands clear of both sides of the screen.</summary>
    private static Rect? FloatingSearchBar(
        IReadOnlyList<Element> elements,
        int[] ends,
        int toolbar,
        ViewportSize viewport
    )
    {
        var field = toolbar;
        while (field < ends[toolbar] && !(elements[field].Kind == Kinds.SearchField && !elements[field].Frame.IsEmpty))
        {
            field++;
        }

        if (field == ends[toolbar])
        {
            return null;
        }

        for (var at = toolbar; at <= field; at++)
        {
            var frame = elements[at].Frame;
            if (ends[at] > field && !frame.IsEmpty && frame.Height <= viewport.Height * TallestBar)
            {
                return frame.X > 0.0 && frame.X + frame.Width < viewport.Width ? frame : null;
            }
        }

        return null;
    }

    /// <summary>The largest part of <paramref name="rect"/> that is beside everything taken, found by cutting off what is in its middle.</summary>
    private static Rect? ClearPart(Rect rect, List<Rect> taken)
    {
        while (taken.FindIndex(other => other.Contains(rect.Center())) is >= 0 and var at)
        {
            var other = taken[at];
            var (x, y, width, height) = rect;
            var (right, bottom) = (other.X + other.Width, other.Y + other.Height);
            Rect[] parts =
            [
                rect with
                {
                    Height = other.Y - y,
                },
                rect with
                {
                    Y = bottom,
                    Height = y + height - bottom,
                },
                rect with
                {
                    Width = other.X - x,
                },
                rect with
                {
                    X = right,
                    Width = x + width - right,
                },
            ];
            var clear = parts.Where(part => part.Width >= ClearPartSize && part.Height >= ClearPartSize).ToList();
            if (clear.Count == 0)
            {
                return null;
            }

            rect = LastMaxBy(clear, part => part.Area());
        }

        return rect;
    }

    /// <summary>Whether a vertical scroller has content above and below what it shows.</summary>
    /// <remarks>
    /// Its indicator says how far it is scrolled and over how many pages; without one, the elements outside its frame tell.
    /// They also tell of a list that is turned over, as React Native turns a chat, so that it starts at its bottom: its
    /// indicator does not say so.
    /// </remarks>
    private static (bool Above, bool Below) Hidden(IReadOnlyList<Element> elements, int at, int end)
    {
        var frame = elements[at].Frame;
        var parts = elements.Skip(at + 1).Take(end - at - 1).ToList();
        var indicator = parts.Find(part =>
            part.Class == ScrollIndicator
            && part.Depth == elements[at].Depth + 1
            && part.Frame.Height > part.Frame.Width
        );
        var (above, below) = (false, false);
        // What a scroller in this one has scrolled away says nothing against the indicator of this one.
        uint? inner = null;
        foreach (var part in parts)
        {
            if (!(indicator is null || inner is null || part.Depth <= inner))
            {
                continue;
            }

            inner = part.IsScroller() ? part.Depth : null;
            // One that is beside the scroller belongs to a row that scrolls sideways.
            if (
                part.Class != ScrollIndicator
                && !part.Frame.IsEmpty
                && part.Frame.X < frame.X + frame.Width
                && part.Frame.X + part.Frame.Width > frame.X
            )
            {
                above |= part.Frame.Y + part.Frame.Height <= frame.Y + 1.0;
                below |= part.Frame.Y >= frame.Y + frame.Height - 1.0;
            }
        }

        if (
            indicator is not null
            && Digits(indicator.Label) is { } pages
            && Digits(indicator.Value) is { } percent
            && pages > 1
        )
        {
            var says = (Above: percent > 0, Below: percent < 100);
            return (above, below) == (says.Below, says.Above) ? (above, below) : says;
        }

        return (above, below);

        static uint? Digits(string text)
        {
            var digits = string.Concat(text.SkipWhile(c => !char.IsAsciiDigit(c)).TakeWhile(char.IsAsciiDigit));
            return uint.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
                ? number
                : null;
        }
    }

    /// <summary>The parts of the alert in front. Upstream's <c>alert</c>.</summary>
    private static List<Element>? AlertParts(IReadOnlyList<Element> elements)
    {
        for (var at = elements.Count - 1; at >= 0; at--)
        {
            if (elements[at].Kind == Kinds.Alert)
            {
                return [.. elements.Skip(at).Take(IosTree.SubtreeEnds(elements)[at] - at)];
            }
        }

        return null;
    }

    /// <summary>Whether a text is what a format gives for some names.</summary>
    private static bool Fits(string format, string text)
    {
        var parts = Plain(format)
            .Replace("%1$@", "%@", StringComparison.Ordinal)
            .Replace("%2$@", "%@", StringComparison.Ordinal)
            .Split("%@");
        var plain = Plain(text);
        if (!plain.StartsWith(parts[0], StringComparison.Ordinal))
        {
            return false;
        }

        var rest = plain[parts[0].Length..];
        for (var index = 1; index < parts.Length; index++)
        {
            var part = parts[index];
            var name =
                index < parts.Length - 1 ? rest.IndexOf(part, StringComparison.Ordinal)
                : rest.EndsWith(part, StringComparison.Ordinal) ? rest.Length - part.Length
                : -1;
            if (name <= 0)
            {
                return false;
            }

            rest = rest[(name + part.Length)..];
        }

        return rest.Length == 0;

        // Text that runs both ways has marks around each name.
        static string Plain(string text) =>
            string.Concat(
                text.Where(c => c is not ('\u200e' or '\u200f' or '\u2066' or '\u2067' or '\u2068' or '\u2069'))
            );
    }

    // .NET-only: Rust's `position`, which `IReadOnlyList` has no method for.
    private static int IndexOf(IReadOnlyList<Element> elements, Func<Element, bool> matches)
    {
        for (var at = 0; at < elements.Count; at++)
        {
            if (matches(elements[at]))
            {
                return at;
            }
        }

        return -1;
    }

    // .NET-only: Rust's `max_by` takes the last of equal ones, and `MaxBy` the first.
    private static T? LastMaxBy<T>(IEnumerable<T> items, Func<T, double> key)
    {
        T? best = default;
        var bestKey = double.NegativeInfinity;
        foreach (var item in items)
        {
            var value = key(item);
            if (value.CompareTo(bestKey) >= 0)
            {
                (best, bestKey) = (item, value);
            }
        }

        return best;
    }

    /// <summary>Something in front of other elements.</summary>
    /// <param name="Kind">What it is.</param>
    /// <param name="At">Its position.</param>
    /// <param name="End">The position after its last descendant.</param>
    /// <param name="Rect">What it takes touches on.</param>
    /// <param name="OverFrom">
    /// The first of what it can be in front of. For an alert or a sheet that is what comes before it, for a bar all that is
    /// presented with it as well, and for the keyboard everything.
    /// </param>
    /// <param name="OverTo">The position after the last of them.</param>
    /// <param name="Above">Where what a navigation bar stands above ends.</param>
    private sealed record Cover(CoverKind Kind, int At, int End, Rect Rect, int OverFrom, int OverTo, int Above = 0);

    /// <summary>What decides where a tap on an element goes.</summary>
    private sealed class Front(
        IReadOnlyList<Element> elements,
        int[] ends,
        List<Cover> covers,
        int[] presentationEnds,
        List<(int At, Rect Seen)> controls
    )
    {
        /// <summary>
        /// Where a tap reaches an element: its activation point or its center, or the middle of a part that is clear when
        /// something takes the touch there. <paramref name="clip"/> is what its scrollers show, and
        /// <paramref name="inFront"/> which elements stay in front of it while it scrolls.
        /// </summary>
        public Point? TapPoint(int at, bool onKeyboard, Rect clip, (int From, int To) inFront)
        {
            var element = elements[at];
            var frame = element.Frame;
            var center = frame.Center();
            // A slider says where its thumb is, and a tap there does not move it.
            var points = new List<Point>(2);
            if (element.Activation is { } activation && element.Kind != Kinds.Slider)
            {
                points.Add(new Point(frame.X + activation.X, frame.Y + activation.Y));
            }

            points.Add(center);
            points.RemoveAll(point => !(clip.Contains(point) && !IsCovered(at, onKeyboard, point)));
            if (frame.IsEmpty || points.Count == 0)
            {
                return null;
            }

            var taken = controls
                .Where(control =>
                    control.At >= inFront.From
                    && control.At < inFront.To
                    && !element.IsListedAgainAs(elements[control.At])
                )
                .Select(control => control.Seen)
                .Concat(
                    covers
                        .Where(cover => cover.Kind == CoverKind.SearchBar && IsInFront(cover, at, onKeyboard))
                        .Select(cover => cover.Rect)
                )
                .ToList();
            var free = points.FindIndex(point => !taken.Exists(rect => rect.Contains(point)));
            if (free >= 0)
            {
                return points[free];
            }

            // A tap beside the center must not land on a control of the element's own either.
            taken.AddRange(
                controls
                    .Where(control => control.At > at && control.At < ends[at] && !control.Seen.Contains(center))
                    .Select(control => control.Seen)
            );
            var part = ClearPart(clip.Clip(frame), taken)?.Center();
            return part is { } beside && !IsCovered(at, onKeyboard, beside) ? beside : null;
        }

        private bool IsCovered(int at, bool onKeyboard, Point point) =>
            covers
                .Where(cover =>
                    cover.Kind == CoverKind.Alert || (cover.Kind != CoverKind.SearchBar && cover.Rect.Contains(point))
                )
                .Any(cover => IsInFront(cover, at, onKeyboard));

        private bool IsFloatingTab(int at)
        {
            var bar = at;
            while (bar >= 0 && elements[bar].Class != FloatingTabBar)
            {
                bar--;
            }

            return bar >= 0 && at < ends[bar];
        }

        private bool IsInFront(Cover cover, int at, bool onKeyboard)
        {
            var barOf = covers.Find(bar => bar.Kind == CoverKind.Bar && at >= bar.At && at < bar.End);
            var inside = at >= cover.At && at < cover.End;
            var isAncestor = at < cover.At && ends[at] > cover.At;
            var isBehind = cover.Kind switch
            {
                CoverKind.Keyboard => onKeyboard,
                CoverKind.Bar when barOf is not null => cover.At >= barOf.End && cover.At < barOf.Above,
                CoverKind.Bar => cover.At < presentationEnds[at] && IsFloatingTab(at),
                _ => false,
            };
            if (inside || isAncestor || isBehind || at < cover.OverFrom || at >= cover.OverTo)
            {
                return false;
            }

            // The system lists some elements twice, once in the bar they are on and once beside it.
            var twin =
                cover.Kind != CoverKind.Presented
                && Enumerable
                    .Range(cover.At, cover.End - cover.At)
                    .Any(part => elements[at].IsListedAgainAs(elements[part]));
            return !twin;
        }
    }
}
