// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Desktop.Win;

/// <summary>What a role is read from besides the control type.</summary>
/// <param name="Selects">The element offers the Selection pattern: a list whose items are picked.</param>
/// <param name="Heading">The element's heading level, from <c>HeadingLevel</c> (<c>HeadingLevel1</c> is 1).</param>
internal readonly record struct Traits(bool Selects = false, int? Heading = null);

/// <summary>
/// UI Automation control types in the engine's raw role vocabulary (<see cref="E2E.Desktop.Roles"/>), which the node projection maps
/// onto ARIA names, so a WinForms text box and an AppKit text field are both a <c>textbox</c>. Rust's <c>win/roles.rs</c>.
/// </summary>
internal static class Roles
{
    /// <summary>The raw role of an element of <paramref name="controlType"/>.</summary>
    public static string Role(int controlType, Traits traits) =>
        controlType switch
        {
            // WPF and UWP give a toggle button the Button type and the Toggle pattern.
            UiaIds.Button => "button",
            UiaIds.Calendar => "grid",
            UiaIds.CheckBox => "checkbox",
            UiaIds.ComboBox => "combobox",
            UiaIds.DataGrid => "grid",
            UiaIds.DataItem => "row",
            UiaIds.Document => "document",
            UiaIds.Edit => "textfield",
            UiaIds.Group => "group",
            UiaIds.Header => "group",
            UiaIds.HeaderItem => "column",
            UiaIds.Hyperlink => "link",
            UiaIds.Image => "image",
            UiaIds.List when traits.Selects => "listbox",
            UiaIds.List => "list",
            // An item of a list that selects is an option, as in a browser's list box.
            UiaIds.ListItem => "option",
            UiaIds.MenuBar or UiaIds.Menu => "menu",
            UiaIds.MenuItem => "menuitem",
            UiaIds.Pane => "group",
            UiaIds.ProgressBar => "progressbar",
            UiaIds.RadioButton => "radiobutton",
            UiaIds.ScrollBar => "scrollbar",
            UiaIds.SemanticZoom => "group",
            UiaIds.Separator => "separator",
            UiaIds.Slider => "slider",
            UiaIds.Spinner => "incrementor",
            UiaIds.SplitButton => "menubutton",
            UiaIds.StatusBar => "status",
            UiaIds.Tab => "tablist",
            UiaIds.TabItem => "tab",
            UiaIds.Table => "table",
            UiaIds.TextControl when traits.Heading is not null => "heading",
            UiaIds.TextControl => "statictext",
            UiaIds.Thumb => "handle",
            UiaIds.TitleBar => "titlebar",
            UiaIds.ToolBar or UiaIds.AppBar => "toolbar",
            UiaIds.ToolTip => "tooltip",
            UiaIds.Tree => "outline",
            UiaIds.TreeItem => "treeitem",
            UiaIds.Window => "window",
            _ => "unknown",
        };

    /// <summary>A heading's level from its <c>HeadingLevel</c> property: <c>HeadingLevel1</c> (80051) through <c>HeadingLevel9</c>, else none.</summary>
    public static int? HeadingLevel(int value)
    {
        var level = value - UiaIds.HeadingLevelNone;
        return level is >= 1 and <= 9 ? level : null;
    }
}
