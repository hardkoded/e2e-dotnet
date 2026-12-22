// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Engine;

/// <summary>What a <c>text</c> query reads. Upstream's <c>ResolveExpressionOptions.textQuery</c>.</summary>
public enum TextQuery
{
    /// <summary>What a node shows (<see cref="ExpressionResolution.ShownText"/>): its text, or its name when it has no text of its own.</summary>
    NameOrText,

    /// <summary>
    /// The text alone, as a browser's text query does, for a tree that carries every element's text: a field named by its label is then no
    /// second match for the label's words, and a text query scoped to an element whose own text matches answers with that element. A
    /// <c>filter</c>'s <c>hasText</c> reads the name, the text, and the value either way.
    /// </summary>
    Text,
}

/// <summary>
/// The type of <see cref="ResolveExpressionOptions.Custom"/>: a custom node, the candidates it searches, and a function that resolves another
/// expression over the same range. .NET-only: C# names the function type TypeScript writes inline.
/// </summary>
public delegate IReadOnlyList<SemanticNode> CustomResolver(
    LocatorExpression expression,
    IReadOnlyList<SemanticNode> candidates,
    Func<LocatorExpression, IReadOnlyList<SemanticNode>> resolve
);

/// <summary>Options for <see cref="ExpressionResolution.ResolveExpression"/>: upstream's <c>ResolveExpressionOptions</c> (<c>engine/resolve.ts</c>).</summary>
public sealed record ResolveExpressionOptions
{
    /// <summary>What a <c>text</c> query reads. Default: <see cref="TextQuery.NameOrText"/>.</summary>
    public TextQuery TextQuery { get; init; }

    /// <summary>
    /// Answers a <c>custom</c> expression, the engine's own kind of node (a platform selector, say): the nodes it addresses among the
    /// candidates, in document order. The candidates are the descendants of what the node's scope matches, or the whole range without one;
    /// the third argument resolves another expression (the node's <c>Source</c>, say) over the same candidates, within each scope match on its own, merged in document order. Without it a custom node is
    /// <c>UNSUPPORTED_CAPABILITY</c>, since a semantic tree knows no engine's own kinds. Upstream's <c>ResolveExpressionOptions.custom</c>.
    /// </summary>
    public CustomResolver? Custom { get; init; }

    /// <summary>
    /// Whether a node is out of the accessibility tree though it may render, as one under <c>aria-hidden</c> is on the web. A
    /// <c>role</c> query leaves such a node out, as it leaves out a hidden one; every other kind still answers with it, and a
    /// <c>visible</c> query keeps it. Without it a role query reads <see cref="SemanticNodeStates.Hidden"/> alone. Upstream's
    /// <c>ResolveExpressionOptions.offTree</c>.
    /// </summary>
    public Func<SemanticNode, bool>? OffTree { get; init; }

    /// <summary>
    /// Whether a role query leaves a node out as hidden; when given, a <c>role</c> query reads it in place of
    /// <see cref="SemanticNodeStates.Hidden"/>. Upstream's <c>ResolveExpressionOptions.roleHidden</c>.
    /// </summary>
    public Func<SemanticNode, bool>? RoleHidden { get; init; }

    /// <summary>
    /// The labels the reader found for a node (an <c>aria-label</c>, an <c>aria-labelledby</c> target, a <c>&lt;label&gt;</c>), which a
    /// <c>label</c> query matches instead of the node's name; null for a node nothing labels. Without it a label query reads the name, and
    /// answers the innermost matches. Upstream's <c>ResolveExpressionOptions.labels</c>.
    /// </summary>
    public Func<SemanticNode, IReadOnlyList<string>?>? Labels { get; init; }

    /// <summary>
    /// Whether a node's <c>checked</c> or <c>pressed</c> state is mixed, as an indeterminate checkbox's is on the web. A <c>role</c> query
    /// that requires either state matches a mixed node with neither <c>true</c> nor <c>false</c>, as a browser's role selector does.
    /// Without it every node reads as its boolean state. Upstream's <c>ResolveExpressionOptions.mixed</c>.
    /// </summary>
    public Func<SemanticNode, bool>? Mixed { get; init; }
}

/// <summary>
/// The reference locator semantics over a semantic tree, as upstream's <c>resolveExpression</c> in <c>engine/resolve.ts</c>. An engine over such a
/// tree (a device's accessibility snapshot, an in-memory fake) calls this instead of interpreting the expression itself; an engine with a native
/// query engine (a browser) reproduces these rules. One immediate pass, every match in document order; polling, strictness, and staleness stay
/// with the runner. .NET-only holder name: C# has no free functions.
/// </summary>
public static class ExpressionResolution
{
    /// <summary>
    /// Resolves one expression to the nodes it currently matches, in document order. <paramref name="nodes"/> are the tree's top-level nodes
    /// (an observation root's children, or the root itself); every node under them is a candidate.
    /// A <c>custom</c> node goes to <see cref="ResolveExpressionOptions.Custom"/>, and is <c>UNSUPPORTED_CAPABILITY</c> without one.
    /// </summary>
    public static IReadOnlyList<SemanticNode> ResolveExpression(
        LocatorExpression expression,
        IReadOnlyList<SemanticNode> nodes,
        ResolveExpressionOptions? options = null
    )
    {
        ArgumentNullException.ThrowIfNull(expression);
        ArgumentNullException.ThrowIfNull(nodes);
        return LocatorResolver.ResolveExpression(
            expression,
            nodes,
            options?.Custom,
            options?.TextQuery == TextQuery.Text,
            options?.OffTree,
            options?.Labels,
            options?.Mixed,
            options?.RoleHidden
        );
    }

    /// <summary>
    /// The text a <c>text</c> query reads a node by: its <c>text</c>, or its <c>name</c> when it has no text of its own (omitted, empty, or
    /// all whitespace). So a value named by the label beside it (a <c>5</c> named <c>Words</c>) is found by <c>5</c>, and an icon button by
    /// its name. Upstream's <c>shownText</c> (<c>engine/resolve.ts</c>).
    /// </summary>
    internal static string? ShownText(SemanticNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return node.Text is not null && node.Text.Any(static c => !char.IsWhiteSpace(c)) ? node.Text : node.Name;
    }
}
