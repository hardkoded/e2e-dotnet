// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;

namespace E2E.MobileExperimental.Core;

// What the elements of an iOS app mean, however they were read: through a simulator's own bridge or an XCTest runner.
// Upstream's `ios_tree.rs`.

/// <summary><c>XCUIElement.ElementType</c>, whose raw values are the positions in this list.</summary>
internal enum ElementType : ushort
{
    Any,
    Other,
    Application,
    Group,
    Window,
    Sheet,
    Drawer,
    Alert,
    Dialog,
    Button,
    RadioButton,
    RadioGroup,
    CheckBox,
    DisclosureTriangle,
    PopUpButton,
    ComboBox,
    MenuButton,
    ToolbarButton,
    Popover,
    Keyboard,
    Key,
    NavigationBar,
    TabBar,
    TabGroup,
    Toolbar,
    StatusBar,
    Table,
    TableRow,
    TableColumn,
    Outline,
    OutlineRow,
    Browser,
    CollectionView,
    Slider,
    PageIndicator,
    ProgressIndicator,
    ActivityIndicator,
    SegmentedControl,
    Picker,
    PickerWheel,
    Switch,
    Toggle,
    Link,
    Image,
    Icon,
    SearchField,
    ScrollView,
    ScrollBar,
    StaticText,
    TextField,
    SecureTextField,
    DatePicker,
    TextView,
    Menu,
    MenuItem,
    MenuBar,
    MenuBarItem,
    Map,
    WebView,
    IncrementArrow,
    DecrementArrow,
    Timeline,
    RatingIndicator,
    ValueIndicator,
    SplitGroup,
    Splitter,
    RelevanceIndicator,
    ColorWell,
    HelpTag,
    Matte,
    DockItem,
    Ruler,
    RulerMarker,
    Grid,
    LevelIndicator,
    Cell,
    LayoutArea,
    LayoutItem,
    Handle,
    Stepper,
    Tab,
    TouchBar,
    StatusItem,
}

/// <summary>An element of a tree that is a list in depth-first order. Upstream's <c>Nested</c>.</summary>
internal interface INested
{
    uint Depth { get; }
}

/// <summary>What React Native put at the start of a value: <c>radio button, checked</c>. Upstream's <c>Spoken</c>.</summary>
internal readonly record struct SpokenValue(string? Role, Checked? Checked);

internal static class IosTree
{
    /// <summary>The roles React Native spells into the value of a view that UIKit has no trait for.</summary>
    private static readonly string[] ReactNativeRoles =
    [
        "alert",
        "checkbox",
        "combo box",
        "menu",
        "menu bar",
        "menu item",
        "progress bar",
        "radio button",
        "radio group",
        "scroll bar",
        "spin button",
        "switch",
        "tab",
        "tab list",
        "timer",
        "tool bar",
    ];

    // What people tap, the likeliest first.
    private static readonly string[] Accepts =
    [
        "allow while using app",
        "allow full access",
        "allow",
        "ok",
        "open",
        "continue",
        "yes",
        "install",
        "allow once",
    ];

    private static readonly string[] Refuses =
    [
        "don't allow",
        "cancel",
        "not now",
        "no",
        "close",
        "ask app not to track",
        "deny",
        "later",
        "dismiss",
        "decline",
        "skip",
    ];

    /// <summary><c>Other</c> for a value that XCTest has no name for. Upstream's <c>ElementType::from_raw</c>.</summary>
    public static ElementType FromRaw(uint raw) =>
        raw <= (uint)ElementType.StatusItem ? (ElementType)raw : ElementType.Other;

    /// <summary>For each node, the position after its last descendant.</summary>
    public static int[] SubtreeEnds(IReadOnlyList<INested> nodes)
    {
        var ends = new int[nodes.Count];
        Array.Fill(ends, nodes.Count);
        var open = new Stack<int>();
        for (var at = 0; at < nodes.Count; at++)
        {
            while (open.TryPeek(out var last) && nodes[last].Depth >= nodes[at].Depth)
            {
                ends[open.Pop()] = at;
            }

            open.Push(at);
        }

        return ends;
    }

    /// <summary>
    /// Reads the role and the state as the engine does, whose <c>reactNativeValue</c> takes <c>expanded</c> from the same words.
    /// A button that has its role from UIKit says its state alone. The value of a text is what it shows, and never belongs here.
    /// </summary>
    public static SpokenValue Spoken(string value)
    {
        var words = value.Split(", ");
        var role = ReactNativeRoles.FirstOrDefault(role => Ascii.EqualsIgnoreCase(role, words[0]));
        Checked? checkedState = null;
        foreach (var word in words.Skip(role is null ? 0 : 1))
        {
            if (Says("checked"))
            {
                checkedState = Checked.True;
            }
            else if (Says("unchecked"))
            {
                checkedState = Checked.False;
            }
            else if (Says("mixed"))
            {
                checkedState = Checked.Mixed;
            }
            else if (!(Says("expanded") || Says("collapsed") || Says("busy")))
            {
                break;
            }

            bool Says(string known) => Ascii.EqualsIgnoreCase(word, known);
        }

        return new SpokenValue(role, checkedState);
    }

    /// <summary>The state in the value of a control that is on or off by itself, such as a switch.</summary>
    public static Checked? Toggled(string value) =>
        value switch
        {
            "0" => Checked.False,
            "1" => Checked.True,
            "2" => Checked.Mixed,
            _ => Spoken(value).Checked,
        };

    /// <summary>
    /// The button of an alert whose label says that it accepts or dismisses it. Null in a language not listed here, where the
    /// place of a button has to tell.
    /// </summary>
    public static int? AlertButton(IReadOnlyList<string> labels, AlertAction action)
    {
#pragma warning disable CA1308 // Upstream compares in lower case.
        var plain = labels.Select(label => label.Trim().Replace('\u2019', '\'').ToLowerInvariant()).ToList();
#pragma warning restore CA1308
        var known = action == AlertAction.Accept ? Accepts : Refuses;
        foreach (var name in known)
        {
            if (plain.IndexOf(name) is >= 0 and var named)
            {
                return named;
            }
        }

        // Beside a button that refuses, any other one agrees.
        var found =
            action == AlertAction.Dismiss ? plain.FindIndex(IsRefusal)
            : plain.Exists(IsRefusal) ? plain.FindIndex(label => !IsRefusal(label))
            : -1;
        return found < 0 ? null : found;

        static bool IsRefusal(string label) =>
            Refuses.Contains(label)
            || label.StartsWith("don't ", StringComparison.Ordinal)
            || label.StartsWith("ask app not to", StringComparison.Ordinal);
    }
}
