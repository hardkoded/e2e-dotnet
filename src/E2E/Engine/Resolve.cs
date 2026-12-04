// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Engine;

/// <summary>Options for <see cref="ExpressionResolution.ResolveExpression"/>: upstream's <c>ResolveExpressionOptions</c> (<c>engine/resolve.ts</c>).</summary>
public sealed record ResolveExpressionOptions
{
    /// <summary>
    /// Answers a <c>selector</c> expression: the nodes the platform-native selector addresses among the candidates, in document
    /// order. Without it a selector is <c>UNSUPPORTED_CAPABILITY</c>, since a semantic tree has no selector language of its own.
    /// </summary>
    public Func<string, IReadOnlyList<SemanticNode>, IReadOnlyList<SemanticNode>>? Selector { get; init; }

    /// <summary>
    /// Reads a <c>text</c> query by the node's <c>text</c> alone, where the default reads its text, or else its name. Upstream's
    /// <c>textQuery: 'text'</c> (the default is <c>'nameOrText'</c>), for a tree that carries every element's text, as a browser's does.
    /// </summary>
    public bool TextQueryText { get; init; }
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
    /// <c>frame</c> is <c>FRAME_NOT_FOUND</c>: a semantic tree has no nested documents.
    /// </summary>
    public static IReadOnlyList<SemanticNode> ResolveExpression(
        LocatorExpression expression,
        IReadOnlyList<SemanticNode> nodes,
        ResolveExpressionOptions? options = null
    )
    {
        ArgumentNullException.ThrowIfNull(expression);
        ArgumentNullException.ThrowIfNull(nodes);
        return LocatorResolver.ResolveExpression(expression, nodes, options?.Selector, options?.TextQueryText ?? false);
    }

    /// <summary>
    /// Every selector the expression's <c>selector</c> queries name, each once, so an engine can query them all first and answer a
    /// <c>selector</c> from what it read. A <c>frame</c> expression's selector is not among them: <see cref="ResolveExpression"/> refuses a frame.
    /// Upstream's <c>expressionSelectors</c> (<c>engine/resolve.ts</c>).
    /// </summary>
    public static IReadOnlyList<string> ExpressionSelectors(LocatorExpression expression)
    {
        ArgumentNullException.ThrowIfNull(expression);
        var found = new List<string>();

        void Walk(LocatorExpression node)
        {
            switch (node.Kind)
            {
                case "selector":
                    if (node.Selector is not null && !found.Contains(node.Selector))
                    {
                        found.Add(node.Selector);
                    }

                    return;
                case "filter":
                    Walk(node.Source!);
                    if (node.Has is not null)
                    {
                        Walk(node.Has);
                    }

                    if (node.HasNot is not null)
                    {
                        Walk(node.HasNot);
                    }

                    return;
                case "index":
                    Walk(node.Source!);
                    return;
                case "frame":
                    return;
                case "union":
                    Walk(node.Left!);
                    Walk(node.Right!);
                    return;
                default:
                    // A query: its scope, when it has one.
                    if (node.Parent is not null)
                    {
                        Walk(node.Parent);
                    }

                    return;
            }
        }

        Walk(expression);
        return found;
    }

    /// <summary>
    /// The text a <c>text</c> query reads a node by: its <c>text</c>, or its <c>name</c> when it has no text of its own (omitted, empty, or
    /// all whitespace). So a value named by the label beside it (a <c>5</c> named <c>Words</c>) is found by <c>5</c>, and an icon button by
    /// its name. Upstream's <c>shownText</c> (<c>engine/resolve.ts</c>).
    /// </summary>
    public static string? ShownText(SemanticNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return node.Text is not null && node.Text.Any(static c => !char.IsWhiteSpace(c)) ? node.Text : node.Name;
    }
}
