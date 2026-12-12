// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Desktop.Win;

/// <summary>The property, pattern, and control type ids of <c>UIAutomationClient.h</c> the driver reads. .NET-only: the <c>windows</c> crate's constants.</summary>
internal static class UiaIds
{
    public const int BoundingRectangle = 30001;
    public const int ControlType = 30003;
    public const int Name = 30005;
    public const int HasKeyboardFocus = 30008;
    public const int IsKeyboardFocusable = 30009;
    public const int IsEnabled = 30010;
    public const int AutomationId = 30011;
    public const int HelpText = 30013;
    public const int IsPassword = 30019;
    public const int NativeWindowHandle = 30020;
    public const int IsOffscreen = 30022;
    public const int IsExpandCollapsePatternAvailable = 30028;
    public const int IsInvokePatternAvailable = 30031;
    public const int IsRangeValuePatternAvailable = 30033;
    public const int IsScrollPatternAvailable = 30034;
    public const int IsScrollItemPatternAvailable = 30035;
    public const int IsSelectionItemPatternAvailable = 30036;
    public const int IsSelectionPatternAvailable = 30037;
    public const int IsTogglePatternAvailable = 30041;
    public const int IsValuePatternAvailable = 30043;
    public const int ValueValue = 30045;
    public const int ValueIsReadOnly = 30046;
    public const int RangeValueValue = 30047;
    public const int RangeValueIsReadOnly = 30048;
    public const int ScrollHorizontallyScrollable = 30057;
    public const int ScrollVerticallyScrollable = 30058;
    public const int ExpandCollapseState = 30070;
    public const int SelectionItemIsSelected = 30079;
    public const int ToggleState = 30086;
    public const int FullDescription = 30159;
    public const int HeadingLevel = 30173;

    public const int ToggleOff = 0;
    public const int ToggleOn = 1;
    public const int ToggleIndeterminate = 2;
    public const int Collapsed = 0;
    public const int Expanded = 1;
    public const int PartiallyExpanded = 2;
    public const int LeafNode = 3;
    public const double ScrollNoScroll = -1;
    public const int SelectionFlagTakeSelection = 2;
    public const int HeadingLevelNone = 80050;

    public const int InvokePatternId = 10000;
    public const int ValuePatternId = 10002;
    public const int RangeValuePatternId = 10003;
    public const int ScrollPatternId = 10004;
    public const int ExpandCollapsePatternId = 10005;
    public const int SelectionItemPatternId = 10010;
    public const int TextPatternId = 10014;
    public const int TogglePatternId = 10015;
    public const int ScrollItemPatternId = 10017;
    public const int LegacyAccessiblePatternId = 10018;

    public static readonly Guid Invoke = new("fb377fbe-8ea6-46d5-9c73-6499642d3059");
    public static readonly Guid Value = new("a94cd8b1-0844-4cd6-9d2d-640537ab39e9");
    public static readonly Guid RangeValue = new("59213f4f-7346-49e5-b120-80555987a148");
    public static readonly Guid Scroll = new("88f4d42a-e881-459d-a77c-73bbbb7e02dc");
    public static readonly Guid ExpandCollapse = new("619be086-1f4e-4ee4-bafa-210128738730");
    public static readonly Guid SelectionItem = new("a8efa66a-0fda-421a-9194-38021f3578ea");
    public static readonly Guid Text = new("32eba289-3583-42c9-9c59-3b6d9a1e9b6a");
    public static readonly Guid Toggle = new("94cf8058-9b8d-4ab9-8bfd-4cd0a33c8c70");
    public static readonly Guid ScrollItem = new("b488300f-d015-4f19-9c29-bb595e3645ef");
    public static readonly Guid LegacyAccessible = new("828055ad-355b-4435-86d5-3b51c14a9b1b");

    public const int Button = 50000;
    public const int Calendar = 50001;
    public const int CheckBox = 50002;
    public const int ComboBox = 50003;
    public const int Edit = 50004;
    public const int Hyperlink = 50005;
    public const int Image = 50006;
    public const int ListItem = 50007;
    public const int List = 50008;
    public const int Menu = 50009;
    public const int MenuBar = 50010;
    public const int MenuItem = 50011;
    public const int ProgressBar = 50012;
    public const int RadioButton = 50013;
    public const int ScrollBar = 50014;
    public const int Slider = 50015;
    public const int Spinner = 50016;
    public const int StatusBar = 50017;
    public const int Tab = 50018;
    public const int TabItem = 50019;
    public const int TextControl = 50020;
    public const int ToolBar = 50021;
    public const int ToolTip = 50022;
    public const int Tree = 50023;
    public const int TreeItem = 50024;
    public const int Custom = 50025;
    public const int Group = 50026;
    public const int Thumb = 50027;
    public const int DataGrid = 50028;
    public const int DataItem = 50029;
    public const int Document = 50030;
    public const int SplitButton = 50031;
    public const int Window = 50032;
    public const int Pane = 50033;
    public const int Header = 50034;
    public const int HeaderItem = 50035;
    public const int Table = 50036;
    public const int TitleBar = 50037;
    public const int Separator = 50038;
    public const int SemanticZoom = 50039;
    public const int AppBar = 50040;
}
