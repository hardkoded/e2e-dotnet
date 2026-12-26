// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Engine;

/// <summary>A deterministic action <see cref="IEngineSession.PerformAsync(SemanticNode, LocatorAction, CancellationToken)"/> carries out on one node.</summary>
public abstract record LocatorAction
{
    private LocatorAction() { }

    /// <summary>
    /// A tap. <paramref name="Modifiers"/> are held for the click, and only an engine that declares <see cref="EngineCapabilities.TapModifiers"/> receives them.
    /// <paramref name="Pointer"/> is <see cref="TapPointer.Mouse"/> when the test called <c>click()</c> rather than <c>tap()</c>. Upstream's <c>pointer?: 'mouse'</c>.
    /// </summary>
    public sealed record Tap(IReadOnlyList<KeyModifier>? Modifiers = null, TapPointer? Pointer = null) : LocatorAction;

    /// <summary>
    /// A double tap. <paramref name="Modifiers"/> are held for both clicks, as for <see cref="Tap"/>. <paramref name="Pointer"/> is
    /// <see cref="TapPointer.Mouse"/> when the test called <c>dblclick()</c> or <c>click({ count: 2 })</c>.
    /// </summary>
    public sealed record DoubleTap(IReadOnlyList<KeyModifier>? Modifiers = null, TapPointer? Pointer = null)
        : LocatorAction;

    /// <summary>
    /// <paramref name="Count"/> taps in a row on one point: 3 or more, since 2 is <see cref="DoubleTap"/>. A browser reads them as one multi-click (a
    /// triple click selects a paragraph); a device presses them at its own cadence, which a gesture detector may not read as one. Not a kind of SPI v1,
    /// so an engine lists it explicitly. <paramref name="Modifiers"/> are held for every click, as for <see cref="Tap"/>. <paramref name="Pointer"/> is
    /// <see cref="TapPointer.Mouse"/> when the test called <c>click({ count })</c>. Upstream's <c>multiTap</c>.
    /// </summary>
    public sealed record MultiTap(long Count, IReadOnlyList<KeyModifier>? Modifiers = null, TapPointer? Pointer = null)
        : LocatorAction;

    /// <summary>A right click, or the platform's equivalent. <paramref name="Modifiers"/> are held for the click, as for <see cref="Tap"/>.</summary>
    public sealed record SecondaryTap(IReadOnlyList<KeyModifier>? Modifiers = null) : LocatorAction;

    /// <summary>A press held on the node for <paramref name="Duration"/>, or for the engine's own default hold when it is null.</summary>
    public sealed record LongPress(TimeSpan? Duration = null) : LocatorAction;

    /// <summary>Moves the pointer over the node.</summary>
    public sealed record Hover : LocatorAction;

    /// <summary>Drags the node onto <paramref name="Target"/>, a ref of the observation or locate that named the node.</summary>
    public sealed record DragTo(NodeRef Target) : LocatorAction;

    public sealed record Fill(string Value, bool Sensitive = false) : LocatorAction;

    public sealed record Press(string Key) : LocatorAction;

    /// <summary>
    /// Selects one option: the one whose value or label is <paramref name="Text"/>, or the one <paramref name="Option"/> names by its label,
    /// its value, or its index. Exactly one of the two is set.
    /// </summary>
    public sealed record Select(string? Text, SelectOption? Option = null) : LocatorAction
    {
        public Select(SelectOption option)
            : this(null, option) { }
    }

    /// <summary>
    /// Sets the files of a file input, or of a control that opens a file chooser when clicked, such as a button over a hidden input.
    /// <paramref name="Paths"/> are absolute: the locator resolves them from the project root.
    /// </summary>
    public sealed record SetInputFiles(IReadOnlyList<string> Paths) : LocatorAction;

    /// <summary>
    /// Sets the files of a file input, or of a control that opens a file chooser, from memory. An empty <paramref name="Files"/> clears the
    /// input. Upstream's <c>setInputFilePayloads</c>; only an engine that declares that kind receives it.
    /// </summary>
    public sealed record SetInputFilePayloads(IReadOnlyList<FilePayload> Files) : LocatorAction;

    public sealed record Check : LocatorAction;

    public sealed record Uncheck : LocatorAction;

    public sealed record Clear : LocatorAction;

    public sealed record Focus : LocatorAction;

    /// <summary>Removes focus from the node if it is focused. Web only: a device engine does not declare it.</summary>
    public sealed record Blur : LocatorAction;

    /// <summary>Scrolls the node's nearest scrollable container until the node is in the viewport.</summary>
    public sealed record ScrollIntoView : LocatorAction;

    /// <summary>
    /// Scrolls a box <paramref name="Distance"/> along <paramref name="Direction"/>: the node's own box, or the scroll container under the
    /// viewport's center for the root. <paramref name="Distance"/> is a fraction above 0 and up to 1; touch engines may split a long
    /// distance into multiple drags. <paramref name="Duration"/> is the length of each touch drag, which wheel engines ignore.
    /// <paramref name="Continuation"/> is set after rechecking the target on repeat viewport swipes in <c>Screen.ScrollUntilVisibleAsync</c> or a
    /// replayed <c>scroll_to</c> text search: an engine can use it to shorten the wait between swipes. A replay sets it only after a complete
    /// screen read shows a new page of content. The first swipe, standalone swipes, and swipes on a specific list leave it
    /// <see langword="false"/> (upstream's <c>continuation?: true</c>).
    /// </summary>
    public sealed record Swipe(ScrollDirection Direction, double Distance, TimeSpan Duration, bool Continuation = false)
        : LocatorAction;

    /// <summary>
    /// Scrolls a container to one of its edges, as far as it goes. On a node: the node when it scrolls along the edge's axis, else its nearest
    /// ancestor that does; an engine that cannot tell which node scrolls drags inside the node's own box. On the observation root: the screen's
    /// main scrolling content, else what is under the viewport's center. The engine resolves once the container cannot scroll further toward
    /// <paramref name="Edge"/>, at once when it is there already or nothing scrolls along that axis, and stops when the operation's budget runs
    /// out. Not a kind of SPI v1, so an engine lists it explicitly. Upstream's <c>scrollTo</c>.
    /// </summary>
    public sealed record ScrollTo(ScrollEdge Edge) : LocatorAction;
}

/// <summary>
/// What sends a tap the test named as a mouse action rather than a touch: <see cref="Mouse"/> is upstream's <c>pointer: 'mouse'</c>. An engine that
/// emulates a touchscreen sends a mouse click for it; any other engine reads it as a tap.
/// </summary>
public enum TapPointer
{
    /// <summary>The test called <c>click()</c>, <c>dblclick()</c>, or <c>click({ count })</c>.</summary>
    Mouse,
}

/// <summary>An edge of a scroll container, which <see cref="LocatorAction.ScrollTo"/> scrolls to. Upstream's <c>ScrollEdge</c> (<c>SCROLL_EDGES</c>).</summary>
public enum ScrollEdge
{
    Top,
    Bottom,
    Left,
    Right,
}

/// <summary>Which way a scroll moves the content into view. <see cref="Down"/> reveals what is below.</summary>
public enum ScrollDirection
{
    Up,
    Down,
    Left,
    Right,
}

/// <summary>
/// Default step for <c>screen.scrollUntilVisible</c> and the agent's <c>scroll_to</c>: each step scrolls <see cref="Distance"/> of the
/// container, which fits in one device drag, and <see cref="Duration"/> limits coasting after the finger lifts. Upstream's <c>SCROLL_STEP</c>.
/// </summary>
public static class ScrollStep
{
    /// <summary>The fraction of the container each step scrolls.</summary>
    public const double Distance = 0.65;

    /// <summary>The length of each touch drag: 800 ms.</summary>
    public static readonly TimeSpan Duration = TimeSpan.FromMilliseconds(800);
}
