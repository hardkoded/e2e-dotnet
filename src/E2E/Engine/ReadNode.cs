// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Serialization;

namespace E2E.Engine;

/// <summary>
/// What the in-page reader's callers share (upstream's <c>dom/src/read-node.ts</c>): the one secure-field selector, the registry
/// key an engine passes to a read that holds no element handles, and the flat node a read answers (its wire types were port-only
/// DTOs of the web walk until the shared reader, <see cref="ReadSemantics.Function"/>).
/// </summary>
internal static class ReadNode
{
    /// <summary>The <c>Symbol.for</c> key an engine passes as a read's <c>registry</c>, and resolves node ids under. Upstream's <c>REGISTRY_KEY</c>.</summary>
    public const string RegistryKey = "e2e.dom.refs";

    /// <summary>
    /// The one definition of a secure field (upstream's <c>SECURE_FIELD_SELECTOR</c>): the fields the page script marks secure. It is a
    /// selector because it is applied from two sides that cannot share code, the in-page reader and the screenshot masker. Upstream's
    /// value is <c>input[type="password" i]</c>; the port's reader also treats <c>autocomplete=current-password</c> as secure.
    /// </summary>
    public const string SecureFieldSelector = "input[type=password i], input[autocomplete=current-password i]";

    /// <summary>
    /// Picks a read's JSON data (everything but its live elements), called on the handle to that answer, and encodes it for transfer
    /// (<see cref="Transfer.EncodeJsonTransfer"/>, with <c>base64</c> as its own): one string instead of every field of every node
    /// encoded on its own across the protocol. Upstream's <c>transferDocumentMetadataFunction</c>.
    /// </summary>
    public const string TransferDocumentMetadataFunction = $$"""
        (observation, base64) => ({{Transfer.EncodeJsonTransfer}})({ ...observation, elements: undefined }, base64)
        """;
}

/// <summary>
/// Optional candidate filter for an <c>all</c> read: restricts <c>describe</c> and wire output to elements that could match a locator
/// query, skipping style and layout reads on non-candidates. Upstream's <c>AllCandidateFilter</c>. <c>role</c> carries <see cref="Role"/>;
/// the other kinds are <c>label</c>, <c>testId</c>, <c>placeholder</c> and <c>keep</c>.
/// </summary>
/// <param name="Kind"><c>role</c>, <c>label</c>, <c>testId</c>, <c>placeholder</c> or <c>keep</c>.</param>
/// <param name="Role">The role a <c>role</c> filter admits.</param>
internal sealed record AllCandidateFilter(string Kind, string? Role = null);

/// <summary>
/// One observed node as the shared reader (<see cref="ReadSemantics.Function"/>) answers it: what one element reports on its own
/// (upstream's <c>RawNodeData</c>, flattened as the port's reader reports it: states as fields, not a nested record), plus its
/// position in the flat list. <see cref="ProjectTree.AssembleTree"/> builds the contract tree from a list of these.
/// </summary>
internal sealed class RawObservedNode
{
    public string? Role { get; set; }

    public string? Name { get; set; }

    public List<string>? Labels { get; set; }

    public string? Text { get; set; }

    /// <summary>An <c>all</c> read's text in the node's own words; the tree the agent reads carries <see cref="Text"/>.</summary>
    public string? DomText { get; set; }

    public string? Value { get; set; }

    public string? Selection { get; set; }

    public string? TestId { get; set; }

    public string? Placeholder { get; set; }

    public string? InputPurpose { get; set; }

    /// <summary>The level <see cref="SemanticNode.Level"/> carries: a heading tag's digit, else the stated <c>aria-level</c>.</summary>
    public int? Level { get; set; }

    public bool Disabled { get; set; }

    /// <summary>Null for an element with no checked state, as upstream's <c>RawNodeData.checked</c>.</summary>
    public bool? Checked { get; set; }

    /// <summary>Its <c>checked</c> or <c>pressed</c> state is mixed (an indeterminate checkbox or radio under a checked role, or <c>aria-checked</c> or <c>aria-pressed</c> of <c>mixed</c>), which a role query reads as neither true nor false.</summary>
    public bool Mixed { get; set; }

    /// <summary>Whether the element holds nothing; null in a tree read, which has no empty state.</summary>
    public bool? Empty { get; set; }

    public bool ExpandedAbsent { get; set; }

    public bool Expanded { get; set; }

    public bool Selected { get; set; }

    public bool Pressed { get; set; }

    public bool Focused { get; set; }

    public bool Hidden { get; set; }

    public bool Secure { get; set; }

    public bool? Readonly { get; set; }

    /// <summary>Whether the element is an iframe; the reader answers it apart from the registry read's <see cref="FrameIndex"/>.</summary>
    [JsonPropertyName("isFrame")]
    public bool IsFrame { get; set; }

    public Dictionary<string, string>? Attributes { get; set; }

    public string? WholeHref { get; set; }

    public RawRect? Rect { get; set; }

    public RawPoint? Origin { get; set; }

    /// <summary>Index of the nearest included ancestor in the flat list, or -1 for the root.</summary>
    public int Parent { get; set; } = -1;

    /// <summary>Left out of a role query; differs from <see cref="Hidden"/> for a checkbox or radio with no box its label draws; set only in an <c>all</c> read.</summary>
    public bool RoleHidden { get; set; }

    /// <summary>Under <c>aria-hidden</c>, so out of the accessibility tree though it may paint; set only in an <c>all</c> read.</summary>
    public bool AriaHidden { get; set; }

    /// <summary>
    /// What a role query reads of this node when it differs from the listed role, name, and level: an editing host's tag role, or a name read
    /// by the strict role-query rules (<c>nameAs</c> with <c>accnameOnly</c>); set only in an <c>all</c> read. Upstream's <c>ariaRead</c>.
    /// </summary>
    public RawAriaRead? AriaRead { get; set; }

    /// <summary>
    /// This iframe renders nothing (not displayed, or <c>visibility</c> hides it), so its whole document is out of the accessibility
    /// tree; set only for iframes of an <c>all</c> read. Upstream's <c>frameHidden</c>.
    /// </summary>
    public bool FrameHidden { get; set; }

    /// <summary>Unique CSS selector of this iframe element; set only for iframes.</summary>
    public string? FrameSelector { get; set; }

    /// <summary>This iframe's index into a registry read's frames; set only for iframes of a registry read.</summary>
    [JsonPropertyName("frame")]
    public int? FrameIndex { get; set; }

    /// <summary>Where this iframe's content box sits inside its border box; set only for iframes.</summary>
    public RawRect? FrameInset { get; set; }
}

/// <summary>A box as the reader answers it, in its document's viewport (upstream's rect shape).</summary>
internal sealed class RawRect
{
    public double X { get; set; }

    public double Y { get; set; }

    public double Width { get; set; }

    public double Height { get; set; }

    /// <summary>The box as the contract carries it.</summary>
    public BoundingBox Box => new(X, Y, Width, Height);
}

/// <summary>A point as the reader answers it, in its document's viewport.</summary>
internal sealed class RawPoint
{
    public double X { get; set; }

    public double Y { get; set; }

    /// <summary>The point as the contract carries it.</summary>
    public Point Point => new(X, Y);
}

/// <summary>Overrides for role queries only, when a role query reads a node differently from the observation: a locator read can follow a label or button to another control. Upstream's <c>ariaRead</c> of <c>RawObservedNode</c> (<c>read-node.ts</c>).</summary>
internal sealed class RawAriaRead
{
    /// <summary>The ARIA role, or null when the element has none.</summary>
    public string? Role { get; set; }

    /// <summary>The strict accessible name, or null when none.</summary>
    public string? Name { get; set; }

    /// <summary>The level the role reads with, or null.</summary>
    public int? Level { get; set; }

    /// <summary>The element's own states, when they differ from the followed control's.</summary>
    public RawAriaReadStates? States { get; set; }
}

/// <summary>The element's own states a role query filters on. Upstream's <c>ariaRead.states</c>.</summary>
internal sealed class RawAriaReadStates
{
    public bool Disabled { get; set; }

    public bool Checked { get; set; }
}
