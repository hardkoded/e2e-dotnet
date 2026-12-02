// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Engine;

/// <summary>Limits from the engine contract. Engines cut names and text before they reach the model.</summary>
public static class ObservationLimits
{
    public const int Name = 256;
    public const int Text = 512;

    /// <summary>Most nodes one web observation lists, across every frame of the page.</summary>
    public const int Nodes = 3000;
}

/// <summary>Boolean states a platform can report for one node.</summary>
public sealed class NodeStates
{
    public bool Checked
    {
        get;
        init
        {
            field = value;
            CheckedReported = true;
        }
    }

    /// <summary>
    /// The platform reported a checked state for the node, true or false. Setting <see cref="Checked"/> reports it; a node with none
    /// (a button, a heading) leaves it false, and <c>IsChecked</c> fails on it unless its role carries a checked state. List it after
    /// <see cref="Checked"/> in an initializer to override that (.NET-only; upstream reads the state as nullable).
    /// </summary>
    public bool CheckedReported { get; init; }

    public bool Disabled { get; init; }

    public bool Expanded { get; init; }

    /// <summary>The node has no <c>aria-expanded</c> of true or false. A role query for <c>Expanded = false</c> skips it. Web only (.NET-only; upstream reads the state as nullable).</summary>
    public bool ExpandedAbsent { get; init; }

    /// <summary>The node is a checkbox or a button in the mixed state. A role query for <c>Checked</c> or <c>Pressed</c> of either value skips it. Web only (.NET-only; upstream reads the state as nullable).</summary>
    public bool Mixed { get; init; }

    /// <summary>The node renders a box with no width or no height. It is not visible, though role queries and the agent still read it (.NET-only; upstream puts this in its <c>hidden</c> state). Web only.</summary>
    public bool EmptyBox { get; init; }

    public bool Focused { get; init; }

    /// <summary>The node does not render: <c>display: none</c>, <c>visibility</c>, skipped content, a closed <c>details</c>. This is what <c>isVisible</c> reads.</summary>
    public bool Hidden { get; init; }

    public bool Secure { get; init; }

    /// <summary>
    /// The node's read-only state, present only where the platform has one: on the web as Playwright's <c>getReadonly</c> decides
    /// (an input, textarea, or select by its <c>readonly</c> attribute, an element whose ARIA role takes <c>aria-readonly</c> by that
    /// attribute, any other editing host false), on Android a text field or combobox. Null means the node has no read-only state to read,
    /// not false. <c>ToBeEditableAsync</c> reads it.
    /// </summary>
    public bool? Readonly { get; init; }

    public bool Selected { get; init; }

    public bool Pressed { get; init; }

    /// <summary>The node has no checked state. A role query for <c>Checked</c> of either value skips it. Set for a node a protocol engine sends with no <c>checked</c> flag (.NET-only; upstream reads the state as nullable).</summary>
    public bool CheckedAbsent { get; init; }

    /// <summary>The node has no pressed state. A role query for <c>Pressed</c> of either value skips it. Set for a node a protocol engine sends with no <c>pressed</c> flag (.NET-only; upstream reads the state as nullable).</summary>
    public bool PressedAbsent { get; init; }

    /// <summary>The states of a node as the engine contract reports them (<see cref="EngineNodeStates"/>); an absent flag reads false and sets its <c>Absent</c> twin.</summary>
    internal static NodeStates Of(EngineNodeStates? states) =>
        new()
        {
            Checked = states?.Checked ?? false,
            CheckedReported = states?.Checked is not null,
            CheckedAbsent = states?.Checked is null,
            Disabled = states?.Disabled ?? false,
            Expanded = states?.Expanded ?? false,
            ExpandedAbsent = states?.Expanded is null,
            Focused = states?.Focused ?? false,
            Hidden = states?.Hidden ?? false,
            Secure = states?.Secure ?? false,
            Readonly = states?.Readonly,
            Selected = states?.Selected ?? false,
            Pressed = states?.Pressed ?? false,
            PressedAbsent = states?.Pressed is null,
        };
}

/// <summary>A viewport-relative rectangle in CSS pixels.</summary>
public sealed record BoundingBox(double X, double Y, double Width, double Height);

/// <summary>Upstream's <c>TraceViewport</c>: the size of the viewport a capture was taken in, in CSS pixels.</summary>
public sealed record TraceViewport(int Width, int Height);

/// <summary>One node of an observation tree. <see cref="Ref"/> is valid only for the observation it came from.</summary>
public sealed class SemanticNode
{
    public required string Ref { get; init; }

    public string? Role { get; init; }

    /// <summary>The accessible name, by the accname rules Playwright follows, or null when the node has none.</summary>
    public string? Name { get; init; }

    /// <summary>The rendered text, which locator reads and text queries use.</summary>
    public string? Text { get; init; }

    public string? Value { get; init; }

    /// <summary>The text selected inside the focused field or editing host. Null for a caret, an unfocused field, or a secure one.</summary>
    public string? Selection { get; init; }

    public string? TestId { get; init; }

    public string? Placeholder { get; init; }

    /// <summary>What a field takes: <c>username</c>, <c>password</c>, <c>one-time-code</c>, <c>generic-secret</c>, or <c>none</c>.</summary>
    public string? InputPurpose { get; init; }

    public int? Level { get; init; }

    public NodeStates States { get; init; } = new();

    /// <summary>
    /// Platform attributes by name, what <c>getAttribute</c> and <c>toHaveAttribute</c> read.
    /// A secure field never reports its value.
    /// </summary>
    public IReadOnlyDictionary<string, string> Attributes { get; init; } =
        new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>Whether the node is a frame element, whose children are its own document's nodes. A query under another node stops at it.</summary>
    internal bool Frame { get; init; }

    /// <summary>The node's box in viewport CSS pixels, when the platform measures one.</summary>
    public BoundingBox? Rect { get; init; }

    /// <summary>
    /// The point an offset into the node is measured from, in <see cref="Rect"/>'s space, when it is not <see cref="Rect"/>'s top-left corner: a
    /// document element's padding box, inside its border, or the corner of a box a frame clipped <see cref="Rect"/> from.
    /// <c>tap({ position })</c> adds the offset to it.
    /// </summary>
    public Point? Origin { get; init; }

    /// <summary>
    /// Platform selector that addresses this node within its own document, when the platform has one. It is structural, not semantic: it
    /// survives the content changes that rename a node, and a runner may store it to re-find the node cheaply on a later run. It is never
    /// part of the node's identity, so whatever it resolves to is still checked before it is used. It should be anchored on an attribute
    /// naming the node or one of its ancestors, and absent rather than positional all the way to the document root.
    /// </summary>
    public string? Selector { get; init; }

    /// <summary>The enclosing nested-document chain as selectors of each boundary node, outermost first. Null for a node in the main document.</summary>
    public IReadOnlyList<string>? FramePath { get; init; }

    public IReadOnlyList<SemanticNode> Children { get; init; } = [];

    /// <summary>
    /// A node of the engine contract as the engine session still takes it (.NET-only: <see cref="IEngineSession"/> takes this type, which an
    /// action on a node of a <see cref="PreparedObservation"/> crosses here; the engine finds the node by <see cref="Ref"/>).
    /// </summary>
    internal static SemanticNode Of(EngineNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        // One engine node is one semantic node for as long as it lives: a locate hands the node out as an EngineNode and the locator engine
        // reads it back as a SemanticNode, and the session knows it by that instance.
        return Converted.GetValue(node, found => Of(found, [.. (found.Children ?? []).Select(Of)]));
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<EngineNode, SemanticNode> Converted =
        new();

    /// <summary>Records that <paramref name="engine"/> was built from <paramref name="node"/>, so the node an engine keeps state on (by instance) is the one the session reads back.</summary>
    internal static EngineNode Pair(EngineNode engine, SemanticNode node)
    {
        Converted.AddOrUpdate(engine, node);
        return engine;
    }

    /// <summary>The same conversion with the children already converted, so a tree converts each node once.</summary>
    internal static SemanticNode Of(EngineNode node, IReadOnlyList<SemanticNode> children)
    {
        ArgumentNullException.ThrowIfNull(node);
        return new SemanticNode
        {
            Ref = node.Ref.Id,
            Role = node.Role,
            Name = node.Name,
            Text = node.Text,
            Value = node.Value,
            Selection = node.Selection,
            TestId = node.TestId,
            Placeholder = node.Attributes?.GetValueOrDefault("placeholder"),
            InputPurpose = node.InputPurpose,
            Level = node.Level,
            States = NodeStates.Of(node.States),
            Attributes = node.Attributes ?? new Dictionary<string, string>(StringComparer.Ordinal),
            Rect = node.Rect,
            Origin = node.Origin,
            Selector = node.Selector,
            FramePath = node.FramePath,
            Children = children,
        };
    }
}

/// <summary>A redacted semantic snapshot of the current screen.</summary>
public sealed class Observation
{
    public required string Route { get; init; }

    /// <summary>
    /// Where the surface was when captured (upstream's <c>location</c>): the page's address on the web. Null on a platform with no
    /// location. <see cref="Route"/> is the same address without its origin (.NET-only; upstream derives that path from this).
    /// </summary>
    public string? Location { get; init; }

    /// <summary>
    /// The tabs the surface has open, when it has more than one (upstream's <c>EngineSnapshot.tabs</c>), such as a browser with a tab the app
    /// opened: how many, and the zero-based place, in the order the tabs opened, of the one this observation reads. Null with one tab. The
    /// agent switches between the tabs with <see cref="IEngineSession.SwitchTabAsync(int, OperationContext, CancellationToken)"/> and closes
    /// them with <see cref="IEngineSession.CloseTabAsync(int, OperationContext, CancellationToken)"/>.
    /// </summary>
    public EngineTabs? Tabs { get; init; }

    public required IReadOnlyList<EngineNode> Roots { get; init; }

    /// <summary>True when the engine left nodes out to stay within its node budget. Scrolling brings them in.</summary>
    public bool Truncated { get; init; }

    /// <summary>
    /// Whether an on-screen keyboard is showing, as the engine measured it apart from the tree: false when it measured none,
    /// null only when it did not measure it.
    /// </summary>
    public bool? KeyboardVisible { get; init; }

    /// <summary>
    /// Where the engine's viewport and scrolled elements stand, when it can tell. Paging
    /// compares it to see whether a scroll moved anything the tree does not show.
    /// </summary>
    internal string? ScrollPosition { get; init; }

    /// <summary>
    /// Upstream's <c>ObservedScreen.viewport</c>: the viewport the capture was taken in. Null when the engine did not measure it: the
    /// web engine does, and a scroll on a list then records the share of it the list covered.
    /// </summary>
    public TraceViewport? Viewport { get; init; }

    /// <summary>
    /// Which capture of the attempt this is (upstream's <c>revision</c>: <c>b1</c>, <c>b2</c>, and so on). The harness stamps it, not the
    /// engine, as the observation reaches the attempt's agent; it reads empty before then. A step's report names the revision of the
    /// screen it last read.
    /// </summary>
    public string Revision { get; internal set; } = "";

    /// <summary>
    /// The screen's pixels, with every secure field covered, when <see cref="ObserveOptions.Pixels"/> asked for them and the engine could
    /// take them (upstream's <c>EngineSnapshot.pixels</c> and <c>maskedRegionCount</c>, as <see cref="EngineScreenshot"/>). Null when it did
    /// not ask, or when the image could not be taken or proven redacted: the observation is then the tree alone.
    /// </summary>
    public EngineScreenshot? Pixels { get; init; }

    /// <summary>
    /// How many regions the engine masked when it took pixels and withheld them itself, or answered a pixels request with a count and no image
    /// (upstream's <c>maskedRegionCount</c> of an <c>EngineSnapshot</c> without <c>pixels</c>), such as a screen with a secure field it could not
    /// bound. The session reads it against the secure nodes and marks <see cref="PixelsWithheld"/>. Null when the image came with its own count
    /// (<see cref="EngineScreenshot.MaskedRegionCount"/>), or none was taken.
    /// </summary>
    public int? MaskedRegionCount { get; init; }

    /// <summary>
    /// Why pixels the engine answered a pixels request with are not in <see cref="Pixels"/> (upstream's <c>pixelsWithheld</c>): the session
    /// decides it once, when its masked regions are fewer than the secure nodes. Null when nothing was withheld, and for a screen with no
    /// tree, whose pixels rest on the engine's own proof.
    /// </summary>
    public PixelsWithheld? PixelsWithheld { get; init; }

    /// <summary>
    /// The engine read no semantic tree, and <see cref="Pixels"/> are the only evidence of the screen (upstream's <c>kind: 'pixels'</c>
    /// observation, which an engine answers when <see cref="ObserveOptions.PixelFallback"/> allows it). <see cref="Roots"/> is empty then,
    /// the node refs of earlier observations name nothing, and a step that saw such a screen records no replay.
    /// </summary>
    public bool TreeUnavailable { get; init; }

    /// <summary>
    /// How many secure nodes the engine saw (upstream's <c>redaction.secureNodeCount</c>), which <see cref="EngineScreenshot.MaskedRegionCount"/> of
    /// <see cref="Pixels"/> must cover for the image to be proven redacted. A pixel-only observation (<see cref="TreeUnavailable"/>) has no
    /// tree to count, so the engine reports it. Null when the engine does not: the secure nodes of <see cref="Roots"/> are counted instead.
    /// </summary>
    public int? SecureNodeCount { get; init; }

    /// <summary>
    /// This observation with the session's decision about its pixels (<see cref="Pixels"/> and <see cref="PixelsWithheld"/>), every other field
    /// as it is. .NET-only: upstream builds the decided observation as a new object literal in <c>observe</c>.
    /// </summary>
    internal Observation WithPixels(EngineScreenshot? pixels, PixelsWithheld? withheld) =>
        new()
        {
            Route = Route,
            Location = Location,
            Tabs = Tabs,
            Roots = Roots,
            Truncated = Truncated,
            KeyboardVisible = KeyboardVisible,
            ScrollPosition = ScrollPosition,
            Viewport = Viewport,
            Revision = Revision,
            Pixels = pixels,
            MaskedRegionCount = MaskedRegionCount,
            PixelsWithheld = withheld,
            TreeUnavailable = TreeUnavailable,
            SecureNodeCount = SecureNodeCount,
        };
}

/// <summary>What an observation takes besides the tree. Upstream's <c>EngineObserveOptions</c>.</summary>
public sealed record ObserveOptions
{
    /// <summary>Take the screen's pixels with the tree (<see cref="Observation.Pixels"/>).</summary>
    public bool Pixels { get; init; }

    /// <summary>Take the pixels in a state fit for comparing against a stored one: the status bar normalized.</summary>
    public bool Comparable { get; init; }

    /// <summary>
    /// Let the engine answer a screen whose semantic tree it could not read with a pixel-only observation
    /// (<see cref="Observation.TreeUnavailable"/>) instead of an error. The agent asks; a locator or an assertion does not.
    /// </summary>
    public bool PixelFallback { get; init; }
}
