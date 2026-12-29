// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;

namespace E2E.Mobile;

/// <summary>Whether the soft keyboard is up, where the keyboard-dismissing drag may start on a screen without pressing anything, and what a pressed key sends to the focused field. Upstream's <c>keyboard.ts</c>.</summary>
internal static class Keyboard
{
    /// <summary>
    /// Roles to avoid even when their children are listed: the ones a touch presses, toggles, or focuses, and the bars, where a
    /// drag never reaches the content.
    /// </summary>
    private static readonly HashSet<string> ControlRoles =
    [
        "button",
        "link",
        "textbox",
        "searchbox",
        "combobox",
        "checkbox",
        "radio",
        "switch",
        "tab",
        "menuitem",
        "option",
        "slider",
        "spinbutton",
        "listitem",
        "navigation",
        "toolbar",
        "tablist",
    ];

    /// <summary>Platform kinds that scroll, so a short drag on them reads as the touch that sends the keyboard away.</summary>
    private static readonly HashSet<string> ScrollKinds =
    [
        "scroll-view",
        "table",
        "collection-view",
        "recycler-view",
        "list-view",
    ];

    /// <summary>Roles a touch does nothing to: a leaf with one of these is content, not a control.</summary>
    private static readonly HashSet<string> StaticRoles = ["text", "image", "heading", "status", "progressbar"];

    /// <summary>
    /// How far a drag starts from any control, in points: a control's touch area runs past its frame (React Native's
    /// <c>hitSlop</c>, UIKit's own padding), and the drag's first few points are inside touch slop, where it still
    /// counts as a tap on whatever it started on.
    /// </summary>
    private const double ControlClearance = 8;

    /// <summary>Beyond this share of the screen, an untyped leaf represents merged content and a navigation bar or toolbar represents its enclosing view.</summary>
    private const double MergedShare = 0.5;

    /// <summary>The share of each screen edge no drag starts in: the status bar, the home indicator, and the system edge gestures live there.</summary>
    private const double EdgeShare = 0.1;

    /// <summary>How many candidate points the search lays across the screen's shorter side.</summary>
    private const int GridSteps = 40;

    /// <summary>Where a keyboard-dismissing gesture starts, whether that point is on a list row, and whether the screen has a scroll view.</summary>
    internal sealed record KeyboardDragPoint(Point Point, bool OnRow, bool InScrollView);

    /// <summary>
    /// Where a keyboard-dismissing drag starts: the point nearest the middle of the screen that is above the keyboard
    /// and clear of every control. When the screen has a scroll view the point must be inside one, since a scroll view
    /// is what turns the drag into a dismissal and a drag anywhere else does nothing. A control is a node a touch acts
    /// on: one with a control role, or a leaf that is not plain content (text, an image), since a React Native
    /// <c>Pressable</c> with no role is an unnamed leaf like any other. A <c>Text</c> with its own <c>onPress</c> reads
    /// as plain text and is one this misses; a control inside a flattened tree, which shows as one leaf over most of
    /// the screen, is the other. A downward scroll can also start in the padding of a list row. A short horizontal drag
    /// there could select the row or reveal its swipe actions. Null when no point qualifies: a drag there would press a
    /// control or do nothing.
    /// </summary>
    public static KeyboardDragPoint? KeyboardDragStart(
        ProjectedSnapshot projected,
        ViewportSize viewport,
        double keyboardTop,
        MobilePlatform platform
    )
    {
        List<BoundingBox> controls = [];
        List<BoundingBox> rows = [];
        List<BoundingBox> scrollViews = [];
        var merged = viewport.Width * viewport.Height * MergedShare;
        foreach (var entry in projected.Index)
        {
            var node = entry.Node;
            if (
                node.Rect is not { } rect
                || node.States?.Hidden is true
                || SnapshotProjection.ScreenKinds.Contains(entry.Kind)
            )
            {
                continue;
            }

            if (ScrollKinds.Contains(entry.Kind))
            {
                // A scroll view under the keyboard's top edge (its suggestion strip) is not one a drag can start in.
                if (rect.Y < keyboardTop)
                {
                    scrollViews.Add(rect);
                }

                continue;
            }

            var oversized = rect.Width * rect.Height > merged;

            // SwiftUI can report the entire NavigationStack as a bar. Its buttons still have their own frames.
            if (platform == MobilePlatform.Ios && oversized && node.Role is "toolbar" or "navigation")
            {
                continue;
            }

            if (
                platform == MobilePlatform.Ios
                && node.Role == "listitem"
                && SnapshotProjection.ScrollBoxOf(entry.Parent) is not null
            )
            {
                rows.Add(Grow(rect, ControlClearance));
                continue;
            }

            if (
                (node.Role is not null && ControlRoles.Contains(node.Role))
                || ((node.Children ?? []).Count == 0 && !StaticRoles.Contains(node.Role ?? "") && !oversized)
            )
            {
                controls.Add(Grow(rect, ControlClearance));
            }
        }

        var left = viewport.Width * EdgeShare;
        var right = viewport.Width * (1 - EdgeShare);
        var top = viewport.Height * EdgeShare;
        var bottom = Math.Min(viewport.Height * (1 - EdgeShare), keyboardTop - ControlClearance);
        var centre = new Point(viewport.Width / 2, viewport.Height / 2);

        // The grid is anchored on the centre, so a screen with nothing there starts where a user's thumb would.
        var step = Math.Min(viewport.Width, viewport.Height) / GridSteps;
        KeyboardDragPoint? best = null;
        var bestDistance = 0.0;
        for (var y = centre.Y - (Math.Floor((centre.Y - top) / step) * step); y <= bottom; y += step)
        {
            for (var x = centre.X - (Math.Floor((centre.X - left) / step) * step); x <= right; x += step)
            {
                var point = new Point(x, y);
                if (scrollViews.Count > 0 && !scrollViews.Any(view => Contains(view, point)))
                {
                    continue;
                }

                if (controls.Any(control => Contains(control, point)))
                {
                    continue;
                }

                var distance = Math.Sqrt(((x - centre.X) * (x - centre.X)) + ((y - centre.Y) * (y - centre.Y)));
                var onRow = rows.Any(row => Contains(row, point));
                if (best is null || (best.OnRow != onRow ? !onRow : distance < bestDistance))
                {
                    best = new KeyboardDragPoint(point, onRow, scrollViews.Count > 0);
                    bestDistance = distance;
                }
            }
        }

        return best;
    }

    /// <summary>
    /// One key of the contract grammar on a touch surface. <c>Enter</c> submits through the soft keyboard: see <see cref="SendSoftKeyAsync"/>. <c>Space</c>, a single
    /// character, and <c>Backspace</c> are typed into the focused field: agent-device types a <c>\b</c> as the delete key, through
    /// XCUITest on iOS and as <c>KEYCODE_DEL</c> on Android, the same text its own Maestro <c>eraseText</c> sends. agent-device exposes no
    /// other key event, so modifiers and the other named keys (<c>Escape</c>, <c>Tab</c>, <c>Delete</c>, the arrows) have nothing to land
    /// on and are refused before anything is sent. Upstream's <c>softKey</c>.
    /// </summary>
    internal static SoftKey SoftKeyOf(string key)
    {
        var parsed = KeyGrammar.ParseKey(key)
            ?? throw DeviceSupport.Unsupported(
                $"\"{key}\" is not a key: press takes one key in the form [Modifier+]...Key, a named key ({string.Join(", ", KeyGrammar.KeyNames)}) or one character"
            );
        if (parsed.Modifiers.Count > 0)
        {
            throw DeviceSupport.Unsupported(
                $"agent-device cannot hold {string.Join('+', parsed.Modifiers)} on a device surface; press the key alone"
            );
        }

        return parsed switch
        {
            { Name: null } => new SoftKey.Text(parsed.Character!),
            { Name: "Enter" } => new SoftKey.Enter(),
            { Name: "Space" } => new SoftKey.Text(" "),
            { Name: "Backspace" } => new SoftKey.Delete(),
            _ => throw DeviceSupport.Unsupported(
                $"agent-device cannot press {parsed.Name} on a device surface; only Enter, Space, Backspace, and single characters reach the soft keyboard"
            ),
        };
    }

    /// <summary>
    /// Whether a press focuses this node before its key goes out: a node <c>fill</c> also types into (<c>takesText</c>, an unclassified
    /// iOS field included), except a <c>combobox</c> the platform does not say takes text, which is a picker. Anything else is pressed
    /// where focus already is. Upstream's <c>typesIntoNode</c>.
    /// </summary>
    internal static bool TypesIntoNode(NodeBinding field) =>
        field.TakesText && (field.Node.Role != "combobox" || field.Node.States?.Readonly == false);

    /// <summary>
    /// Whether Backspace may go to this node once it holds focus: a field by role (<c>textbox</c>, <c>searchbox</c>, or an editable
    /// <c>combobox</c>). An unclassified iOS <c>other</c> that <c>fill</c> takes is left out: it is as often a container of text as a
    /// drawn field, a tap on a container leaves focus where it was, and the delete would land in that field. Upstream's <c>deletesFromNode</c>.
    /// </summary>
    internal static bool DeletesFromNode(SemanticNode node) =>
        node.Role is "textbox" or "searchbox" || (node.Role == "combobox" && node.States?.Readonly == false);

    /// <summary>A node's role, with the state that kept a press from reaching its text. Upstream's <c>describeField</c>.</summary>
    internal static string DescribeField(SemanticNode node)
    {
        var role = node.Role ?? "unknown";
        if (node.States?.Disabled == true)
        {
            return $"a disabled {role}";
        }

        return node.States?.Readonly == true ? $"a read-only {role}" : role;
    }

    /// <summary>
    /// Sends a <see cref="SoftKey"/> to whatever holds focus. With <paramref name="newlineEnter"/>, Enter is typed as a newline,
    /// which does not wait for the app to go idle, and falls back to the keyboard command when the runner refused it unsent.
    /// Upstream's <c>sendSoftKey</c>.
    /// </summary>
    internal static async Task<JsonNode?> SendSoftKeyAsync(
        IDeviceClient client,
        SoftKey key,
        bool newlineEnter,
        CancellationToken cancellationToken
    )
    {
        Task<JsonNode?> TypeText(string text) =>
            client.CallAsync(
                DeviceMethods.InteractionsType,
                DeviceArgs.Of(("text", JsonValue.Create(text))),
                cancellationToken
            );

        if (key is SoftKey.Enter)
        {
            if (newlineEnter)
            {
                try
                {
                    return await TypeText("\n").ConfigureAwait(false);
                }
                catch (Exception error) when (DeviceErrors.CanFallbackEnter(error))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                }
            }

            return await client
                .CallAsync(
                    DeviceMethods.CommandKeyboard,
                    DeviceArgs.Of(("action", JsonValue.Create("enter"))),
                    cancellationToken
                )
                .ConfigureAwait(false);
        }

        return await TypeText(
                key switch
                {
                    SoftKey.Delete => "\b",
                    SoftKey.Text text => text.Value,
                    _ => throw new ArgumentOutOfRangeException(nameof(key)),
                }
            )
            .ConfigureAwait(false);
    }

    private const string CannotTell = "cannot tell whether the keyboard is shown:";

    /// <summary>What agent-device itself says about the keyboard, or null when it says neither way. Upstream's <c>reportedKeyboard</c>.</summary>
    private static bool? ReportedKeyboard(string? kind, bool? probeVisible) =>
        kind switch
        {
            "visibility-only" or "tree-rejected" => probeVisible,
            "visible" or "derived" => true,
            "absent" => false,
            _ => null,
        };

    /// <summary>
    /// Whether a capture shows the soft keyboard: the one rule behind <c>screen.keyboard.isShown()</c>, the dismissing drag,
    /// the keyboard state an action's target is bound with, and an observation's <c>keyboardVisible</c>. A visibility
    /// agent-device reported answers (a probe, or a rejected docked frame that still says), then a measured or derived frame (<c>true</c>) or a proven <c>absent</c> (<c>false</c>). A
    /// rejected docked frame that does not say answers from keyboard elements drawn on screen; with none, the keyboard is
    /// moving, or was left in the tree off screen, so the capture cannot answer yet. Any other reading answers <c>true</c>
    /// from a keyboard element drawn on screen (<see cref="SnapshotProjection.KeyboardOnScreen(IReadOnlyList{RawNode}, ViewportSize?)"/>) and never <c>false</c>:
    /// only <c>absent</c> proves there is no keyboard, so a tree with no keys fails, as incomplete when it was sparse or cut
    /// (<paramref name="truncated"/>), else as unsupported. Upstream's <c>keyboardShownIn</c>.
    /// </summary>
    internal static KeyboardAnswer KeyboardShownIn(MobileSurface.RawSnapshot capture, bool truncated)
    {
        var kind = capture.KeyboardKind;
        if (ReportedKeyboard(kind, capture.KeyboardProbeVisible) is { } reported)
        {
            return new KeyboardAnswer(reported, null);
        }

        if (SnapshotProjection.KeyboardOnScreen(capture.Nodes, capture.Viewport))
        {
            return new KeyboardAnswer(true, null);
        }

        if (kind == "tree-rejected")
        {
            return new KeyboardAnswer(
                null,
                new KeyboardUnknown(
                    EngineErrorCodes.EngineFailure,
                    $"{CannotTell} agent-device found keyboard elements but rejected where they sit, and none is drawn on screen, as while the keyboard slides in or out. Read it again once it settles.",
                    Settling: true
                )
            );
        }

        if (truncated)
        {
            return new KeyboardAnswer(
                null,
                new KeyboardUnknown(
                    EngineErrorCodes.EngineFailure,
                    $"{CannotTell} agent-device measured nothing, and the accessibility tree it returned was incomplete (sparse or cut), so missing keys cannot be read as no keyboard. Read it again once the screen has rendered."
                )
            );
        }

        var reading =
            kind == "unmeasurable"
                ? $"its keyboard reading was unmeasurable ({capture.KeyboardReason})"
                : "it reported no keyboard reading";
        return new KeyboardAnswer(
            null,
            new KeyboardUnknown(
                EngineErrorCodes.UnsupportedCapability,
                $"{CannotTell} the tree shows no keyboard drawn on screen, and agent-device did not prove the keyboard absent: {reading}"
            )
        );
    }

    /// <summary>A rect grown by <paramref name="margin"/> on every side.</summary>
    private static BoundingBox Grow(BoundingBox rect, double margin) =>
        new(rect.X - margin, rect.Y - margin, rect.Width + (margin * 2), rect.Height + (margin * 2));

    /// <summary>Whether a point lies inside a rect, edges included.</summary>
    private static bool Contains(BoundingBox rect, Point point) =>
        point.X >= rect.X && point.X <= rect.X + rect.Width && point.Y >= rect.Y && point.Y <= rect.Y + rect.Height;
}

/// <summary>
/// Why a capture cannot say whether the keyboard is shown, as the error <c>screen.keyboard.isShown()</c> fails with.
/// <paramref name="Settling"/> is set when the keyboard is moving, so a later capture can answer. Upstream's <c>KeyboardUnknown</c>.
/// </summary>
internal sealed record KeyboardUnknown(string Code, string Message, bool Settling = false);

/// <summary>
/// What <see cref="Keyboard.KeyboardShownIn"/> answers: <paramref name="Shown"/>, or why it cannot. .NET-only: upstream returns
/// <c>boolean | KeyboardUnknown</c>, and C# has no union type.
/// </summary>
internal readonly record struct KeyboardAnswer(bool? Shown, KeyboardUnknown? Unknown);

/// <summary>
/// What one pressed key sends: the soft keyboard's Enter, text typed into the focused field, or the delete key typed as
/// <c>\b</c>. Upstream's <c>SoftKey</c>.
/// </summary>
internal abstract record SoftKey
{
    /// <summary>The soft keyboard's return key.</summary>
    internal sealed record Enter : SoftKey;

    /// <summary>The delete key, typed as <c>\b</c>.</summary>
    internal sealed record Delete : SoftKey;

    /// <summary>Text typed into the focused field.</summary>
    internal sealed record Text(string Value) : SoftKey;
}
