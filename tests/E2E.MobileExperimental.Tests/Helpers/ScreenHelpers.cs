// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.MobileExperimental.Core;
using Rect = E2E.MobileExperimental.Core.Rect;
using ViewportSize = E2E.MobileExperimental.Core.ViewportSize;

namespace E2E.MobileExperimental.Tests.Helpers;

/// <summary>Upstream's <c>NodeFixture</c>: a raw node with everything but its role left out.</summary>
internal sealed record Node(string Role)
{
    public uint? Depth { get; init; }

    public string? Label { get; init; }

    public string? Value { get; init; }

    public string? Identifier { get; init; }

    public string? Placeholder { get; init; }

    public string? ContentDescription { get; init; }

    public string? RoleDescription { get; init; }

    public string? Subrole { get; init; }

    public string? BundleId { get; init; }

    public Rect? Rect { get; init; }

    public bool? Enabled { get; init; }

    public bool? Hittable { get; init; }

    public bool? Editable { get; init; }

    public bool? Touchable { get; init; }

    public Checked? Checked { get; init; }

    public bool Selected { get; init; }

    public bool Focused { get; init; }

    public bool Secure { get; init; }

    public bool Invisible { get; init; }

    public bool Heading { get; init; }

    public bool HintShowing { get; init; }

    public bool OnKeyboard { get; init; }

    public bool Scrollable { get; init; }

    public bool HiddenAbove { get; init; }

    public bool HiddenBelow { get; init; }

    public IReadOnlyList<string>? Actions { get; init; }

    public uint? ViewId { get; init; }

    public string? WindowId { get; init; }

    public string? WindowTitle { get; init; }

    public string? AppName { get; init; }
}

/// <summary>Upstream's <c>ScreenFixture</c>: a snapshot fixture with everything but its nodes left out.</summary>
internal sealed record ScreenFixture
{
    public required IReadOnlyList<Node> Nodes { get; init; }

    public ViewportSize? Viewport { get; init; }

    public KeyboardInfo? Keyboard { get; init; }

    public string? AppName { get; init; }

    public string? AppBundleId { get; init; }

    public bool? Truncated { get; init; }

    public IReadOnlyList<string>? Warnings { get; init; }

    public double? CaptureMs { get; init; }

    public double? Scale { get; init; }

    public CoordinateUnit? Unit { get; init; }

    public Orientation? Orientation { get; init; }
}

/// <summary>Upstream's <c>tests/helpers/screens.ts</c>.</summary>
internal static class ScreenHelpers
{
    public const string AndroidAppPackage = "dev.e2e.examples.maui";

    public const string SettingsId = "com.apple.Preferences";

    public static ScreenFixture SettingsSnapshot =>
        new()
        {
            Nodes = SettingsNodes,
            AppName = "Settings",
            AppBundleId = SettingsId,
        };

    public static ScreenFixture AndroidIdSnapshot =>
        new()
        {
            Nodes = AndroidIdNodes,
            AppName = "with-maui",
            AppBundleId = AndroidAppPackage,
        };

    public static ViewportSize Phone { get; } = new(390, 844);

    public static IReadOnlyList<Node> SettingsNodes { get; } =
    [
        new("Application")
        {
            Depth = 0,
            Label = "Settings",
            Rect = new Rect(0, 0, 390, 844),
        },
        new("NavigationBar")
        {
            Depth = 1,
            Label = "General",
            Identifier = "General",
            Rect = Row(47),
        },
        new("Button")
        {
            Depth = 2,
            Label = "Back",
            Identifier = "BackButton",
            Rect = Row(47),
        },
        new("StaticText")
        {
            Depth = 2,
            Label = "General",
            Rect = Row(47),
        },
        new("Cell")
        {
            Depth = 1,
            Label = "About",
            Identifier = "ABOUT",
            Rect = Row(120),
        },
        new("StaticText")
        {
            Depth = 2,
            Label = "About",
            Rect = Row(120),
        },
        new("Switch")
        {
            Depth = 1,
            Label = "Airplane Mode",
            Value = "0",
            Rect = Row(170),
        },
        new("TextField")
        {
            Depth = 1,
            Label = "Search",
            Value = "wifi",
            Rect = Row(220),
        },
        new("SecureTextField")
        {
            Depth = 1,
            Label = "Password",
            Secure = true,
            Rect = Row(270),
        },
        new("Button")
        {
            Depth = 1,
            Label = "Hidden",
            Invisible = true,
            Enabled = false,
            Rect = Row(900),
        },
        new("Cell")
        {
            Depth = 1,
            Label = "Scroller",
            Rect = Row(320, 400),
        },
    ];

    public static IReadOnlyList<Node> AndroidIdNodes { get; } =
    [
        new("android.widget.FrameLayout")
        {
            Depth = 0,
            Identifier = "android:id/content",
            Rect = new Rect(0, 0, 390, 844),
        },
        new("android.view.ViewGroup")
        {
            Depth = 1,
            Identifier = $"{AndroidAppPackage}:id/form",
            Rect = Row(100, 300),
        },
        new("android.widget.EditText")
        {
            Depth = 2,
            Identifier = $"{AndroidAppPackage}:id/name",
            Label = "Ada Lovelace",
            HintShowing = true,
            Rect = Row(120),
        },
        new("android.widget.Button")
        {
            Depth = 2,
            Identifier = $"{AndroidAppPackage}:id/greet",
            Label = "Greet",
            Rect = Row(180),
        },
        new("android.widget.TextView")
        {
            Depth = 1,
            Identifier = "com.example.other:id/banner",
            Label = "Elsewhere",
            Rect = Row(420),
        },
        new("android.widget.TextView")
        {
            Depth = 1,
            Identifier = "greeting",
            Label = "Hello, Ada!",
            Rect = Row(480),
        },
    ];

    public static IReadOnlyList<RawNode> RawNodes(IReadOnlyList<Node> fixtures, ViewportSize? viewport = null)
    {
        var screen = viewport ?? Phone;
        return
        [
            .. fixtures.Select(
                (fixture, index) =>
                {
                    var rect = fixture.Rect ?? default;
                    var enabled = fixture.Enabled ?? true;
                    return new RawNode
                    {
                        Index = (uint)index,
                        Depth = fixture.Depth ?? 0,
                        Role = fixture.Role,
                        Subrole = fixture.Subrole,
                        RoleDescription = fixture.RoleDescription,
                        Label = fixture.Label,
                        ContentDescription = fixture.ContentDescription,
                        Value = fixture.Value,
                        Identifier = fixture.Identifier,
                        Placeholder = fixture.Placeholder,
                        Rect = rect,
                        Enabled = enabled,
                        Checked = fixture.Checked,
                        Focused = fixture.Focused,
                        Secure = fixture.Secure,
                        Editable = fixture.Editable,
                        Touchable = fixture.Touchable,
                        HintShowing = fixture.HintShowing,
                        Heading = fixture.Heading,
                        Hittable = fixture.Hittable ?? (enabled && !fixture.Invisible && OnScreen(rect, screen)),
                        Invisible = fixture.Invisible,
                        BundleId = fixture.BundleId,
                        OnKeyboard = fixture.OnKeyboard,
                        Scrollable = fixture.Scrollable,
                        HiddenAbove = fixture.HiddenAbove,
                        HiddenBelow = fixture.HiddenBelow,
                        Actions = fixture.Actions ?? [],
                        ViewId = fixture.ViewId,
                        WindowId = fixture.WindowId,
                        WindowTitle = fixture.WindowTitle,
                        AppName = fixture.AppName,
                        Selected = fixture.Selected,
                    };
                }
            ),
        ];
    }

    /// <summary>The fixtures projected with ids counted from <c>n1</c>, as each upstream file does.</summary>
    public static ProjectedSnapshot Project(
        IReadOnlyList<Node> fixtures,
        ViewportSize? viewport = null,
        Rect? keyboard = null
    )
    {
        var counter = 0;
        return E2E.MobileExperimental.Nodes.ProjectSnapshot(
            RawNodes(fixtures, viewport),
            () => $"n{++counter}",
            viewport ?? Phone,
            keyboard
        );
    }

    /// <summary>Upstream's <c>placed</c>: gives a fixture without a rect the layout its depth implies.</summary>
    private static IReadOnlyList<Node> Placed(IReadOnlyList<Node> fixtures, ViewportSize viewport)
    {
        var placed = new List<Node>(fixtures.Count);
        for (var index = 0; index < fixtures.Count; index++)
        {
            var fixture = fixtures[index];
            placed.Add(
                fixture.Rect is not null
                    ? fixture
                    : fixture with
                    {
                        Rect =
                            (fixture.Depth ?? 0) == 0
                                ? new Rect(0, 0, viewport.Width, viewport.Height)
                                : new Rect(0, index * 40, viewport.Width, 40),
                    }
            );
        }

        return placed;
    }

    /// <summary>Upstream's <c>screenOf</c>: a raw snapshot from a screen fixture.</summary>
    public static RawSnapshot ScreenOf(
        ScreenFixture fixture,
        Platform platform = Platform.Ios,
        CoordinateUnit? unit = null,
        double? scale = null
    )
    {
        ArgumentNullException.ThrowIfNull(fixture);
        var viewport = fixture.Viewport ?? Phone;
        var resolvedUnit = fixture.Unit ?? unit ?? (platform == Platform.Ios ? CoordinateUnit.Pt : CoordinateUnit.Dp);
        var resolvedScale = fixture.Scale ?? scale ?? (platform == Platform.Ios ? 3 : 2.625);
        return new RawSnapshot
        {
            Nodes = RawNodes(Placed(fixture.Nodes, viewport), viewport),
            Viewport = viewport,
            Scale = resolvedScale,
            Unit = resolvedUnit,
            Orientation = fixture.Orientation ?? Orientation.Portrait,
            AppName = fixture.AppName,
            AppBundleId = fixture.AppBundleId,
            Keyboard = fixture.Keyboard ?? new KeyboardInfo.Absent(),
            Truncated = fixture.Truncated ?? false,
            Warnings = fixture.Warnings ?? [],
            CaptureMs = fixture.CaptureMs ?? 0,
        };
    }

    private static Rect Row(double y, double height = 44) => new(0, y, 390, height);

    private static bool OnScreen(Rect rect, ViewportSize viewport)
    {
        var centre = rect.Center();
        return rect.Width > 0
            && rect.Height > 0
            && centre.X >= 0
            && centre.X <= viewport.Width
            && centre.Y >= 0
            && centre.Y <= viewport.Height;
    }
}
