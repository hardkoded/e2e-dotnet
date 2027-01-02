// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace E2E.MobileExperimental.Core;

// Every shape that crosses between the engine and the driver: upstream's `types.rs`, whose TypeScript form is `wire.ts`.
// The JSON names and casing are upstream's.
//
// Boxes and points are in the session's unit (CoordinateUnit), measured from the top left of the screen as the user sees it,
// so they turn with the interface. Durations are milliseconds.

/// <summary>Writes an enum in kebab case. .NET-only: serde's <c>rename_all = "kebab-case"</c>.</summary>
internal sealed class KebabCaseEnumConverter<TEnum>()
    : JsonStringEnumConverter<TEnum>(JsonNamingPolicy.KebabCaseLower, allowIntegerValues: false)
    where TEnum : struct, Enum;

/// <summary>Writes an enum in lower case. .NET-only: serde's <c>rename_all = "lowercase"</c>.</summary>
internal sealed class LowerCaseEnumConverter<TEnum>()
    : JsonStringEnumConverter<TEnum>(new LowerCasePolicy(), allowIntegerValues: false)
    where TEnum : struct, Enum
{
    private sealed class LowerCasePolicy : JsonNamingPolicy
    {
#pragma warning disable CA1308 // Upstream's wire names are lower case.
        public override string ConvertName(string name) => name.ToLowerInvariant();
#pragma warning restore CA1308
    }
}

/// <summary>Writes an enum in screaming snake case. .NET-only: serde's <c>rename_all = "SCREAMING_SNAKE_CASE"</c>.</summary>
internal sealed class ScreamingSnakeCaseEnumConverter<TEnum>()
    : JsonStringEnumConverter<TEnum>(JsonNamingPolicy.SnakeCaseUpper, allowIntegerValues: false)
    where TEnum : struct, Enum;

/// <summary>Writes an enum by the names of its members, and never reads a number. .NET-only.</summary>
internal sealed class NamedEnumConverter<TEnum>()
    : JsonStringEnumConverter<TEnum>(namingPolicy: null, allowIntegerValues: false)
    where TEnum : struct, Enum;

[JsonConverter(typeof(KebabCaseEnumConverter<Platform>))]
public enum Platform
{
    Ios,
    Android,
}

[JsonConverter(typeof(KebabCaseEnumConverter<DeviceKind>))]
public enum DeviceKind
{
    Simulator,
    Emulator,

    /// <summary>A phone or tablet, connected by cable or network.</summary>
    Device,

    /// <summary>An Apple TV or Android TV, simulated or real.</summary>
    Tv,
}

/// <summary>The module that drives a device.</summary>
[JsonConverter(typeof(KebabCaseEnumConverter<DeviceBackend>))]
public enum DeviceBackend
{
    IosSim,
    IosXctest,
    Android,

    /// <summary>Google's droidsim, which runs an APK as a process of this machine.</summary>
    Apksim,
}

public sealed record DeviceInfo
{
    /// <summary>A simulator or iPhone's UDID, an Android serial, or <c>apksim:&lt;instance&gt;</c>.</summary>
    public required string Id { get; init; }

    public required string Name { get; init; }

    public required Platform Platform { get; init; }

    public required DeviceKind Kind { get; init; }

    /// <summary>The backend that lists the device, and drives it unless a session names another.</summary>
    public required DeviceBackend Backend { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? OsVersion { get; init; }

    /// <summary>Ready for a session with no boot: a booted simulator or emulator, or a phone that can be reached.</summary>
    public required bool Booted { get; init; }
}

/// <summary>
/// The devices of a platform. A backend that could not list its own is named in <see cref="Warnings"/>, while another one's
/// devices are still here.
/// </summary>
public sealed record DeviceList
{
    public required IReadOnlyList<DeviceInfo> Devices { get; init; }

    public IReadOnlyList<string> Warnings { get; init; } = [];
}

/// <summary>The unit an Android session measures in; iOS always uses points.</summary>
[JsonConverter(typeof(KebabCaseEnumConverter<AndroidCoordinates>))]
public enum AndroidCoordinates
{
    Dp,
    Px,
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DeviceSessionConfig
{
    public required Platform Platform { get; init; }

    public required string DeviceId { get; init; }

    /// <summary>
    /// Omitted, the platform decides: an Android id that starts with <c>apksim:</c> is one of apksim's, and an iOS one that is a
    /// UUID is a simulator's.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DeviceBackend? Backend { get; init; }

    /// <summary>Android only; <c>dp</c> when omitted.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public AndroidCoordinates? Coordinates { get; init; }

    /// <summary>
    /// The ADB server that reaches an Android device. Omitted, it is the one <c>adb</c> itself would use, which is started when it
    /// does not run yet.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? AdbHost { get; init; }

    /// <summary>5037 when omitted.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ushort? AdbPort { get; init; }
}

public sealed record SessionInfo
{
    public required string SessionId { get; init; }

    public required DeviceInfo Device { get; init; }

    public required DeviceBackend Backend { get; init; }

    public required CoordinateUnit Unit { get; init; }

    /// <summary>Screen pixels per unit when the session opened. A snapshot carries its own, since a density can change.</summary>
    public required double Scale { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public readonly record struct Rect(double X, double Y, double Width, double Height)
{
    [JsonIgnore]
    public bool IsEmpty => Width <= 0.0 || Height <= 0.0;

    public Point Center() => new(X + (Width / 2.0), Y + (Height / 2.0));

    public double Area() => IsEmpty ? 0.0 : Width * Height;

    public bool Contains(Point point) => point.X >= X && point.X < X + Width && point.Y >= Y && point.Y < Y + Height;

    /// <summary>The part of it that is inside <paramref name="other"/>, which is empty when they do not meet.</summary>
    public Rect Clip(Rect other)
    {
        var (x, y) = (Math.Max(X, other.X), Math.Max(Y, other.Y));
        var right = Math.Min(X + Width, other.X + other.Width);
        var bottom = Math.Min(Y + Height, other.Y + other.Height);
        return new Rect(x, y, Math.Max(right - x, 0.0), Math.Max(bottom - y, 0.0));
    }

    public bool Overlaps(Rect other) => !Clip(other).IsEmpty;

    /// <summary>The smallest one that holds both.</summary>
    public Rect Union(Rect other)
    {
        var (x, y) = (Math.Min(X, other.X), Math.Min(Y, other.Y));
        var right = Math.Max(X + Width, other.X + other.Width);
        var bottom = Math.Max(Y + Height, other.Y + other.Height);
        return new Rect(x, y, right - x, bottom - y);
    }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public readonly record struct Point(double X, double Y);

public readonly record struct ViewportSize(double Width, double Height)
{
    public Rect Rect() => new(0.0, 0.0, Width, Height);

    public bool Contains(Point point) => point.X >= 0.0 && point.X < Width && point.Y >= 0.0 && point.Y < Height;
}

[JsonConverter(typeof(KebabCaseEnumConverter<Orientation>))]
public enum Orientation
{
    Portrait,
    PortraitUpsideDown,
    LandscapeLeft,
    LandscapeRight,
}

[JsonConverter(typeof(KebabCaseEnumConverter<CoordinateUnit>))]
public enum CoordinateUnit
{
    /// <summary>Points, on iOS.</summary>
    Pt,

    /// <summary>Density-independent pixels, on Android.</summary>
    Dp,

    /// <summary>The screen's own pixels, on Android.</summary>
    Px,
}

/// <summary>The software keyboard. <c>unknown</c> is an answer of its own: a keyboard that could not be read is never reported absent.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "state")]
[JsonDerivedType(typeof(Visible), "visible")]
[JsonDerivedType(typeof(Absent), "absent")]
[JsonDerivedType(typeof(Unknown), "unknown")]
public abstract record KeyboardInfo
{
    public sealed record Visible(Rect Frame) : KeyboardInfo;

    public sealed record Absent : KeyboardInfo;

    public sealed record Unknown : KeyboardInfo;
}

/// <summary>Whether a control is checked: <c>true</c>, <c>false</c>, or <c>"mixed"</c>.</summary>
[JsonConverter(typeof(CheckedConverter))]
public enum Checked
{
    False,
    True,
    Mixed,
}

/// <summary>.NET-only: serde's <c>untagged</c> form of <c>Checked</c>.</summary>
internal sealed class CheckedConverter : JsonConverter<Checked>
{
    public override Checked Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType switch
        {
            JsonTokenType.True => Checked.True,
            JsonTokenType.False => Checked.False,
            JsonTokenType.String when reader.ValueTextEquals("mixed") => Checked.Mixed,
            _ => throw new JsonException("checked is true, false, or \"mixed\""),
        };

    public override void Write(Utf8JsonWriter writer, Checked value, JsonSerializerOptions options)
    {
        if (value == Checked.Mixed)
        {
            writer.WriteStringValue("mixed");
        }
        else
        {
            writer.WriteBooleanValue(value == Checked.True);
        }
    }
}

/// <summary>
/// One element of the tree. The nodes of a snapshot are in depth-first order, so a node's parent is the nearest one before it
/// with a smaller <see cref="Depth"/>. A text that the platform did not report is absent, never empty.
/// </summary>
public sealed record RawNode : INested
{
    /// <summary>The node's position in the snapshot.</summary>
    public required uint Index { get; init; }

    public required uint Depth { get; init; }

    /// <summary>
    /// What the platform calls the element: an XCTest type with no prefix (<c>Button</c>), or an Android class
    /// (<c>android.widget.Button</c>).
    /// </summary>
    public required string Role { get; init; }

    /// <summary>The UIKit class behind the element, when it was read.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Subrole { get; init; }

    /// <summary>
    /// The role an app described in words (<c>radio button</c>), as Android reports it. On iOS, React Native puts it at the start
    /// of <c>value</c>, and the backend copies it here.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? RoleDescription { get; init; }

    /// <summary>The text the element shows, or its accessibility label when it shows none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Label { get; init; }

    /// <summary>An Android content description that differs from <see cref="Label"/>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ContentDescription { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Value { get; init; }

    /// <summary>An accessibility identifier, or an Android resource id.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Identifier { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Placeholder { get; init; }

    /// <summary>All zero when the platform gave the element no frame.</summary>
    public Rect Rect { get; init; }

    public bool Enabled { get; init; }

    public bool Selected { get; init; }

    /// <summary>Absent on a control that cannot be checked.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Checked? Checked { get; init; }

    /// <summary>Whether what the control opens is open. Absent on one that opens nothing, or does not say.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? Expanded { get; init; }

    public bool Focused { get; init; }

    /// <summary>A password field: its <see cref="Value"/> is never read.</summary>
    public bool Secure { get; init; }

    /// <summary>Absent when the platform did not say; the role decides then.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? Editable { get; init; }

    /// <summary>The field shows its placeholder, so <see cref="Label"/> and <see cref="Value"/> are not its content.</summary>
    public bool HintShowing { get; init; }

    public bool Heading { get; init; }

    public bool Scrollable { get; init; }

    /// <summary>Content a vertical scroller holds above what it shows.</summary>
    public bool HiddenAbove { get; init; }

    /// <summary>Content a vertical scroller holds below what it shows.</summary>
    public bool HiddenBelow { get; init; }

    /// <summary>A tap at the node's center reaches it: on screen, enabled, and with nothing in front.</summary>
    public bool Hittable { get; init; }

    /// <summary>Keeps a touch from what is behind it. Absent when the platform did not say; the role decides then.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? Touchable { get; init; }

    /// <summary>The system says the user cannot see the node.</summary>
    public bool Invisible { get; init; }

    /// <summary>The names of the accessibility actions the app defined on the node.</summary>
    [JsonIgnore]
    public IReadOnlyList<string> Actions { get; init; } = [];

    /// <summary>The Android view behind the node, by a number it keeps for as long as it lives.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public uint? ViewId { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? WindowId { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? WindowTitle { get; init; }

    /// <summary>The app that owns the node, when it is not the snapshot's: a system bar, an alert, the keyboard.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? BundleId { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? AppName { get; init; }

    /// <summary>Part of the software keyboard, its suggestion bar included.</summary>
    public bool OnKeyboard { get; init; }

    /// <summary>.NET-only: <see cref="Actions"/> as it crosses, left out when the node defines none.</summary>
    [JsonInclude, JsonPropertyName("actions"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    private IReadOnlyList<string>? WireActions
    {
        get => Actions.Count == 0 ? null : Actions;
        init => Actions = value ?? [];
    }

    /// <summary>An enabled node with nothing else known about it. Upstream's <c>RawNode::new</c>.</summary>
    public static RawNode New(uint index, uint depth, string role) =>
        new()
        {
            Index = index,
            Depth = depth,
            Role = role,
            Enabled = true,
        };
}

public sealed record RawSnapshot
{
    public required IReadOnlyList<RawNode> Nodes { get; init; }

    public required ViewportSize Viewport { get; init; }

    /// <summary>Screenshot pixels per unit of <c>rect</c>.</summary>
    public required double Scale { get; init; }

    public required CoordinateUnit Unit { get; init; }

    public required Orientation Orientation { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? AppName { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? AppBundleId { get; init; }

    public required KeyboardInfo Keyboard { get; init; }

    /// <summary>Nodes were left out, so one that is missing here may still be on screen.</summary>
    public required bool Truncated { get; init; }

    public required IReadOnlyList<string> Warnings { get; init; }

    public required double CaptureMs { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AppOpenParams
{
    /// <summary>May be left out only with a <see cref="Url"/>, which Android then opens in the app that handles it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? BundleId { get; init; }

    /// <summary>A link to open in the app.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Url { get; init; }

    /// <summary>Ends a running copy first. Without it, a running app comes to the front as it is.</summary>
    public required bool Relaunch { get; init; }

    /// <summary>The process arguments on iOS; on Android, <c>am start</c> options such as <c>--es name value</c>.</summary>
    public required IReadOnlyList<string> Arguments { get; init; }

    /// <summary>iOS only.</summary>
    public required IReadOnlyDictionary<string, string> Environment { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AppInstallParams
{
    /// <summary>An absolute path to an <c>.app</c>, <c>.ipa</c>, or <c>.apk</c>.</summary>
    public required string Path { get; init; }

    /// <summary>The app a reinstall removes. The build names itself when this is left out.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? BundleId { get; init; }

    /// <summary>Removes the installed app and its data first.</summary>
    public required bool Reinstall { get; init; }
}

public sealed record InstalledAppInfo
{
    public required string BundleId { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Name { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Version { get; init; }

    /// <summary>Shipped with the system.</summary>
    public required bool System { get; init; }
}

public sealed record ForegroundAppInfo
{
    public required string BundleId { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Name { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public uint? Pid { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SnapshotParams
{
    /// <summary>Leaves out nodes that only hold text or layout.</summary>
    public required bool InteractiveOnly { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public uint? MaxDepth { get; init; }

    /// <summary>Children read per node. A node with more marks the snapshot <c>truncated</c>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public uint? MaxChildren { get; init; }
}

[JsonConverter(typeof(KebabCaseEnumConverter<ImageFormat>))]
public enum ImageFormat
{
    Png,
    Jpeg,
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ScreenshotParams
{
    public required ImageFormat Format { get; init; }

    /// <summary>JPEG quality from 1 to 100.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public byte? Quality { get; init; }

    /// <summary>Shows a fixed time and full signal while the screen is captured, so two captures compare.</summary>
    public required bool NormalizeStatusBar { get; init; }
}

/// <summary>A captured screen. It is never written as JSON, so it has no wire form. Upstream's <c>ScreenshotResult</c>.</summary>
/// <param name="Data">The encoded file.</param>
/// <param name="Width">Pixels, as <paramref name="Height"/> is.</param>
/// <param name="Height">Pixels.</param>
/// <param name="Scale">Pixels per unit of the session.</param>
/// <param name="Format">The encoding of <paramref name="Data"/>.</param>
public sealed record ScreenshotResult(byte[] Data, uint Width, uint Height, double Scale, ImageFormat Format);

/// <summary>
/// The element an action was aimed at, as the snapshot that resolved it read it. With it, a backend finds the element again and
/// acts once it holds still, at the center it has by then; without it, the action goes to its point as given.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record NodeTarget
{
    public required string Role { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Identifier { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Label { get; init; }

    public required Rect Rect { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public NodeTargetParent? Parent { get; init; }

    /// <summary>A password field that a text is for. One that shows what is in it is another field.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Secure { get; init; }

    public bool IsLike(RawNode node) =>
        node.Role == Role && node.Identifier == Identifier && node.Label == Label && (node.Secure || !Secure);

    /// <summary>
    /// The node that is this element in a newer snapshot: the same role, identifier, and label, a password field if it was one,
    /// and the nearest one when several match, as the rows of a list do.
    /// </summary>
    public RawNode? Find(IReadOnlyList<RawNode> nodes)
    {
        var from = Rect.Center();
        double Distance(RawNode node)
        {
            var center = node.Rect.Center();
            return double.Hypot(center.X - from.X, center.Y - from.Y);
        }

        if (Parent is not { } parent)
        {
            return nodes.Where(IsLike).MinBy(Distance);
        }

        var scopes = new Stack<(uint Depth, bool Matched)>();
        var scopedNodes = new List<RawNode>();
        foreach (var node in nodes)
        {
            while (scopes.TryPeek(out var scope) && scope.Depth >= node.Depth)
            {
                scopes.Pop();
            }

            var scoped = scopes.TryPeek(out var top) && top.Matched;
            if (node.Role == parent.Role)
            {
                scopes.Push((node.Depth, node.Identifier == parent.Identifier && node.Label == parent.Label));
            }

            if (scoped && !node.Invisible && !node.Rect.IsEmpty)
            {
                scopedNodes.Add(node);
            }
        }

        return scopedNodes.Where(IsLike).MinBy(Distance);
    }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record NodeTargetParent
{
    public required string Role { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Identifier { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Label { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TapParams
{
    public required Point Point { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public NodeTarget? Target { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MultiTapParams
{
    public required Point Point { get; init; }

    public required uint Count { get; init; }

    /// <summary>Between one tap and the next. Omitted, the taps are close enough to count as a double tap.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public uint? IntervalMs { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public NodeTarget? Target { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record LongPressParams
{
    public required Point Point { get; init; }

    public required uint DurationMs { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public NodeTarget? Target { get; init; }
}

/// <summary>A finger that moves from one point to another and lifts there.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SwipeParams
{
    public required Point From { get; init; }

    public required Point To { get; init; }

    public required uint DurationMs { get; init; }
}

/// <summary>A press that picks an element up, carries it, and drops it.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DragParams
{
    public required Point From { get; init; }

    public required Point To { get; init; }

    /// <summary>The press before the finger moves.</summary>
    public required uint HoldMs { get; init; }

    public required uint DurationMs { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public NodeTarget? Target { get; init; }
}

/// <summary>Replaces what a field holds; an empty <see cref="Text"/> clears it.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FillParams
{
    public required Point Point { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public NodeTarget? Target { get; init; }

    public required string Text { get; init; }

    /// <summary>
    /// The text is a secret: it never goes through the clipboard, a log, or a failure's message. An app that crashes in apksim
    /// still leaves it in the engine's own report.
    /// </summary>
    public required bool Sensitive { get; init; }

    /// <summary>Types one key at a time with this pause, for a field that formats as it goes.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public uint? KeyDelayMs { get; init; }

    /// <summary>Leaves a secret text out, as upstream's <c>Debug</c> does.</summary>
    public override string ToString() =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"FillParams {{ Point = {Point}, Target = {Target}, Text = {(Sensitive ? "[secret]" : Text)}, KeyDelayMs = {KeyDelayMs} }}"
        );
}

/// <summary>Types into whatever has the focus.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TypeParams
{
    public required string Text { get; init; }

    /// <summary>
    /// The text is a secret: it never goes through the clipboard, a log, or a failure's message. Android refuses one here, since
    /// only a fill names the field it is for.
    /// </summary>
    public required bool Sensitive { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public uint? KeyDelayMs { get; init; }

    /// <summary>Leaves a secret text out, as upstream's <c>Debug</c> does.</summary>
    public override string ToString() =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"TypeParams {{ Text = {(Sensitive ? "[secret]" : Text)}, KeyDelayMs = {KeyDelayMs} }}"
        );
}

/// <summary>A key with a name of its own. A character goes through <see cref="TypeParams"/>.</summary>
[JsonConverter(typeof(NamedEnumConverter<Key>))]
public enum Key
{
    Enter,
    Backspace,
    Delete,
    Tab,
    Escape,
    ArrowUp,
    ArrowDown,
    ArrowLeft,
    ArrowRight,
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PressKeyParams
{
    public required Key Key { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SettleParams
{
    /// <summary>How long the screen must hold still.</summary>
    public required uint QuietMs { get; init; }

    /// <summary>When to stop waiting for that; the call's own deadline still applies.</summary>
    public required uint TimeoutMs { get; init; }
}

/// <summary>
/// <see cref="Settled"/> is false when the screen was still moving at the timeout, which is an answer and not a failure: some
/// screens never stop.
/// </summary>
public sealed record SettleResult
{
    public required bool Settled { get; init; }

    public required double WaitedMs { get; init; }

    /// <summary>The frames compared.</summary>
    public required uint Frames { get; init; }
}

[JsonConverter(typeof(KebabCaseEnumConverter<Permission>))]
public enum Permission
{
    /// <summary>Every permission the platform can set for the app.</summary>
    All,
    Camera,
    Microphone,
    Photos,
    Contacts,
    Notifications,
    Calendar,
    Location,
    Reminders,
    Motion,
    Siri,
    MediaLibrary,
}

[JsonConverter(typeof(KebabCaseEnumConverter<PermissionState>))]
public enum PermissionState
{
    Grant,
    Deny,
    Reset,
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PermissionParams
{
    public required string BundleId { get; init; }

    public required Permission Permission { get; init; }

    public required PermissionState State { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record LocationParams
{
    public required double Latitude { get; init; }

    public required double Longitude { get; init; }
}

[JsonConverter(typeof(LowerCaseEnumConverter<BiometricSensor>))]
public enum BiometricSensor
{
    FaceId,
    TouchId,
    Fingerprint,
}

[JsonConverter(typeof(LowerCaseEnumConverter<BiometricMatch>))]
public enum BiometricMatch
{
    Match,
    Nonmatch,
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record BiometricParams
{
    public required BiometricSensor Sensor { get; init; }

    public required BiometricMatch Result { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record EnrollBiometricParams
{
    public required BiometricSensor Sensor { get; init; }

    public required bool Enrolled { get; init; }
}

[JsonConverter(typeof(KebabCaseEnumConverter<Appearance>))]
public enum Appearance
{
    Light,
    Dark,
}

/// <summary>What <c>setLocale</c> replaced, to put back when a test ends.</summary>
public sealed record LocaleChange
{
    /// <summary>
    /// Null when the device had no locale set, which <c>setLocale(null)</c> restores. An Android device with several languages has
    /// them all here, in order and between commas, which <c>setLocale</c> takes too.
    /// </summary>
    public required string? Previous { get; init; }
}

[JsonConverter(typeof(KebabCaseEnumConverter<FoldPose>))]
public enum FoldPose
{
    Closed,
    HalfOpen,
    Open,
}

[JsonConverter(typeof(KebabCaseEnumConverter<HardwareButton>))]
public enum HardwareButton
{
    VolumeUp,
    VolumeDown,
    Power,
}

/// <summary>A button of a TV remote.</summary>
[JsonConverter(typeof(KebabCaseEnumConverter<RemoteKey>))]
public enum RemoteKey
{
    Up,
    Down,
    Left,
    Right,
    Select,
    Back,
    Menu,
    Home,
    Play,
    Pause,
    PlayPause,
    Stop,
    Rewind,
    FastForward,
    Next,
    Previous,
}

[JsonConverter(typeof(KebabCaseEnumConverter<AlertAction>))]
public enum AlertAction
{
    Accept,
    Dismiss,
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VideoStartParams
{
    /// <summary>An absolute path for the MP4, whose directory exists.</summary>
    public required string Path { get; init; }

    /// <summary>Draws a mark where a finger is.</summary>
    public required bool ShowTouches { get; init; }
}

/// <summary>A recording that plays: the file is complete when the stop resolves.</summary>
public sealed record VideoStopResult
{
    public required string Path { get; init; }

    public required double DurationMs { get; init; }
}

[JsonConverter(typeof(KebabCaseEnumConverter<DoctorStatus>))]
public enum DoctorStatus
{
    Pass,
    Warn,
    Fail,
}

public sealed record DoctorCheck
{
    public required string Name { get; init; }

    public required DoctorStatus Status { get; init; }

    public required string Detail { get; init; }

    /// <summary>What to do about it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Hint { get; init; }

    /// <summary>It is about the device that was asked for, and not about this machine.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool OnDevice { get; init; }
}

public sealed record DoctorReport
{
    /// <summary>No check failed.</summary>
    public required bool Ok { get; init; }

    public required IReadOnlyList<DoctorCheck> Checks { get; init; }
}

[JsonConverter(typeof(ScreamingSnakeCaseEnumConverter<DriverErrorCode>))]
public enum DriverErrorCode
{
    /// <summary>The session's configuration cannot work, whatever the device does.</summary>
    InvalidConfig,

    /// <summary>One call's arguments cannot work, or name a session that is not open.</summary>
    InvalidArgument,
    AppNotOpen,
    AppNotInstalled,
    ElementNotFound,
    ElementNotActionable,

    /// <summary>The device, or its backend, has no way to do this.</summary>
    UnsupportedCapability,

    /// <summary>Another session or run has the device.</summary>
    DeviceBusy,
    EngineFailure,
    Timeout,
    Cancelled,
}

public sealed record DriverFailure
{
    /// <summary>A failure that changed nothing. Upstream's <c>DriverFailure::new</c>.</summary>
    public DriverFailure(DriverErrorCode code, string message)
    {
        Code = code;
        Message = message;
    }

    [JsonInclude]
    public DriverErrorCode Code { get; private init; }

    [JsonInclude]
    public string Message { get; private init; }

    /// <summary>What to do about it.</summary>
    [JsonInclude, JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Hint { get; private init; }

    /// <summary>The call may have changed the device or the app before it failed, so the engine must never send it again.</summary>
    [JsonInclude]
    public bool Delivered { get; private init; }

    /// <summary>The same call may work in a moment. Never set together with <see cref="Delivered"/>.</summary>
    [JsonInclude]
    public bool Retryable { get; private init; }

    public static DriverFailure Unsupported(string message) => new(DriverErrorCode.UnsupportedCapability, message);

    public static DriverFailure Engine(string message) => new(DriverErrorCode.EngineFailure, message);

    public static DriverFailure InvalidArgument(string message) => new(DriverErrorCode.InvalidArgument, message);

    public static DriverFailure InvalidConfig(string message) => new(DriverErrorCode.InvalidConfig, message);

    /// <summary>.NET-only: Rust writes <c>DriverFailure { message, ..failure }</c>.</summary>
    public DriverFailure WithMessage(string message) => this with { Message = message };

    public DriverFailure WithHint(string hint) => this with { Hint = hint };

    /// <summary>The same failure after input may have reached the device. Upstream's <c>delivered</c>.</summary>
    public DriverFailure AsDelivered() => this with { Delivered = true, Retryable = false };

    /// <summary>The same failure, worth another try unless something was delivered. Upstream's <c>retryable</c>.</summary>
    public DriverFailure AsRetryable() => this with { Retryable = !Delivered };
}

/// <summary>A <see cref="DriverFailure"/> on its way up the driver core. .NET-only: Rust's <c>Err</c> of <c>Outcome</c>.</summary>
public sealed class DriverFailureException(DriverFailure failure) : Exception(failure.Message)
{
    public DriverFailure Failure { get; } = failure;
}

/// <summary>What every call answers: <c>{ ok: true, value }</c> or <c>{ ok: false, error }</c>. Upstream's <c>envelope</c>.</summary>
[JsonConverter(typeof(EnvelopeConverterFactory))]
public sealed record Envelope<T>
{
    private Envelope(bool ok, T? value, DriverFailure? error)
    {
        Ok = ok;
        Value = value;
        Error = error;
    }

    public bool Ok { get; }

    /// <summary>The answer of a call that worked.</summary>
    public T? Value { get; }

    /// <summary>The failure of one that did not.</summary>
    public DriverFailure? Error { get; }

#pragma warning disable CA1000 // The factories of a generic result, as `Ok` and `Err` are of Rust's.
    public static Envelope<T> Success(T value) => new(true, value, null);

    public static Envelope<T> Failed(DriverFailure error) => new(false, default, error);
#pragma warning restore CA1000
}

/// <summary>.NET-only: writes an <see cref="Envelope{T}"/>, with a value or an error and never both.</summary>
internal sealed class EnvelopeConverterFactory : JsonConverterFactory
{
    public override bool CanConvert(Type typeToConvert) =>
        typeToConvert.IsGenericType && typeToConvert.GetGenericTypeDefinition() == typeof(Envelope<>);

    public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options) =>
        (JsonConverter)
            Activator.CreateInstance(
                typeof(EnvelopeConverter<>).MakeGenericType(typeToConvert.GetGenericArguments()[0])
            )!;

    private sealed class EnvelopeConverter<T> : JsonConverter<Envelope<T>>
    {
        public override Envelope<T> Read(
            ref Utf8JsonReader reader,
            Type typeToConvert,
            JsonSerializerOptions options
        ) => throw new NotSupportedException("an envelope is only written");

        public override void Write(Utf8JsonWriter writer, Envelope<T> value, JsonSerializerOptions options)
        {
            writer.WriteStartObject();
            writer.WriteBoolean("ok", value.Ok);
            if (value.Ok)
            {
                writer.WritePropertyName("value");
                JsonSerializer.Serialize(writer, value.Value, options);
            }
            else
            {
                writer.WritePropertyName("error");
                JsonSerializer.Serialize(writer, value.Error, options);
            }

            writer.WriteEndObject();
        }
    }
}
