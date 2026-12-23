// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Engine;

namespace E2E.Mobile;

/// <summary>
/// Locator expression evaluation over one projected snapshot: the location capability's query language
/// answered against the accessibility tree the device just reported. One immediate pass, every match in
/// document order; polling, strictness, and staleness stay with the runner.
/// </summary>
internal static partial class DeviceLocator
{
    /// <summary>The <c>custom</c> node type of an agent-device selector, what <c>screen.locator()</c> makes.</summary>
    internal const string SelectorType = "selector";

    /// <summary>An agent-device selector as a locator expression node.</summary>
    internal static LocatorExpression SelectorExpression(string selector) =>
        new()
        {
            Kind = "custom",
            Type = SelectorType,
            CustomValue = selector,
        };

    /// <summary>Resolves one expression to the nodes it currently matches; <paramref name="platform"/> is the one agent-device selectors match for.</summary>
    public static List<ProjectedNode> ResolveExpression(
        LocatorExpression expression,
        IReadOnlyList<ProjectedNode> index,
        MobilePlatform platform
    )
    {
        switch (expression.Kind)
        {
            case "union":
            {
                var matches = new HashSet<ProjectedNode>(ReferenceEqualityComparer.Instance);
                matches.UnionWith(ResolveExpression(expression.Left!, index, platform));
                matches.UnionWith(ResolveExpression(expression.Right!, index, platform));
                return [.. index.Where(matches.Contains)];
            }
            case "filter":
                return Filter(expression, index, platform);
            case "index":
                return Pick(expression, index, platform);
            case "custom":
            {
                if (expression.Type != SelectorType || expression.CustomValue?.AsString() is not { } selector)
                {
                    throw new EngineException(
                        "UNSUPPORTED_CAPABILITY",
                        $"a device() target resolves no custom locator of type {System.Text.Json.JsonSerializer.Serialize(expression.Type)}",
                        retryable: false
                    );
                }

                // The selector parses even when the scope matches nothing.
                var matcher = AgentDeviceSelector.Compile(selector, platform);
                return
                [
                    .. matcher(
                        expression.Parent is null
                            ? index
                            : DescendantsOf(ResolveExpression(expression.Parent, index, platform), index)
                    ),
                ];
            }
            default:
                return Query(expression, index, platform);
        }
    }

    private static List<ProjectedNode> Filter(
        LocatorExpression expression,
        IReadOnlyList<ProjectedNode> index,
        MobilePlatform platform
    )
    {
        var source = new HashSet<ProjectedNode>(
            ResolveExpression(expression.Source!, index, platform),
            ReferenceEqualityComparer.Instance
        );
        var kept = new List<ProjectedNode>();
        for (var position = 0; position < index.Count; position++)
        {
            var entry = index[position];
            if (!source.Contains(entry))
            {
                continue;
            }

            List<ProjectedNode>? descendants = null;

            // Share the subtree across filters, skipping it when the node's own text decides the match.
            IReadOnlyList<ProjectedNode> Within()
            {
                if (descendants is not null)
                {
                    return descendants;
                }

                // Projection visits children immediately after their parent.
                var end = position + 1;
                while (end < index.Count && SnapshotProjection.IsWithin(index[end], entry))
                {
                    end++;
                }

                descendants = [.. index.Skip(position + 1).Take(end - position - 1)];
                return descendants;
            }

            if (
                expression.HasText is not null
                && !SubtreeHasText(entry, Within, expression.HasText, expression.HasTextExact)
            )
            {
                continue;
            }

            if (
                expression.HasNotText is not null
                && SubtreeHasText(entry, Within, expression.HasNotText, expression.HasNotTextExact)
            )
            {
                continue;
            }

            if (expression.Has is not null && ResolveExpression(expression.Has, Within(), platform).Count == 0)
            {
                continue;
            }

            if (expression.HasNot is not null && ResolveExpression(expression.HasNot, Within(), platform).Count > 0)
            {
                continue;
            }

            kept.Add(entry);
        }

        return kept;
    }

    private static List<ProjectedNode> Pick(
        LocatorExpression expression,
        IReadOnlyList<ProjectedNode> index,
        MobilePlatform platform
    )
    {
        var source = ResolveExpression(expression.Source!, index, platform);
        var position = expression.Index == LocatorExpression.LastIndex ? source.Count - 1 : expression.Index!.Value;
        return position >= 0 && position < source.Count ? [source[position]] : [];
    }

    private static List<ProjectedNode> Query(
        LocatorExpression expression,
        IReadOnlyList<ProjectedNode> index,
        MobilePlatform platform
    )
    {
        var candidates = expression.Parent is null
            ? index
            : DescendantsOf(ResolveExpression(expression.Parent, index, platform), index);
        var full = candidates.Where(entry => MatchesQuery(entry, expression, withoutPackage: false)).ToList();
        var matches =
            full.Count == 0 && platform == MobilePlatform.Android && expression.Kind == "testid"
                ? candidates.Where(entry => MatchesQuery(entry, expression, withoutPackage: true)).ToList()
                : full;
        return EchoedQueryKinds.Contains(expression.Kind) ? InnermostOnly(matches) : matches;
    }

    /// <summary>
    /// An Android resource id without its <c>&lt;package&gt;:id/</c> prefix. UIAutomator reports a native
    /// <c>android:id</c> with the package of the resource table, the build's namespace even when
    /// <c>applicationIdSuffix</c> renames the app, and a .NET MAUI <c>AutomationId</c> as
    /// <c>&lt;package&gt;:id/&lt;AutomationId&gt;</c>. React Native, Flutter, and Compose report the id the app set,
    /// and iOS never prefixes one, so a test names its views by that id on both platforms. A query tries the
    /// short form only when nothing matches the full id, so an app's own <c>clock</c> wins over the status bar's
    /// <c>com.android.systemui:id/clock</c>. The framework's own ids (<c>android:id/content</c>) keep their
    /// prefix, and two prefixed ids with the same name are ambiguous to the runner's strictness check.
    /// </summary>
    [GeneratedRegex(@"\A([A-Za-z][A-Za-z0-9_.]*):id/(.+)\z")]
    private static partial Regex AndroidResourceId();

    /// <summary>Whether a test id matches <paramref name="pattern"/> once its Android package prefix is left off.</summary>
    private static bool MatchesWithoutPackage(string testId, TextMatch pattern)
    {
        var match = AndroidResourceId().Match(testId);
        return match.Success
            && match.Groups[1].Value != "android"
            && pattern.Matches(match.Groups[2].Value, exact: true);
    }

    /// <summary>The query kinds a device answers with the innermost match, because it echoes what they match on up the tree.</summary>
    private static readonly HashSet<string> EchoedQueryKinds = ["text", "label"];

    /// <summary>
    /// Drops every match that contains another match, the way a browser's text selector answers with the
    /// innermost element. A device tree echoes text and labels upwards: iOS reports a React Native Text host
    /// view and its StaticText child with the same label, a TextInput host view and the text field inside
    /// it with the same label, and a container view inherits its descendants' labels, so without this rule
    /// every <c>GetByText</c> and <c>GetByLabel</c> on such a screen is ambiguous.
    /// </summary>
    private static List<ProjectedNode> InnermostOnly(List<ProjectedNode> matches)
    {
        // In depth-first order any matching descendant must precede the next match outside the subtree.
        var kept = new List<ProjectedNode>();
        for (var position = 0; position < matches.Count; position++)
        {
            if (position + 1 == matches.Count || !SnapshotProjection.IsWithin(matches[position + 1], matches[position]))
            {
                kept.Add(matches[position]);
            }
        }

        return kept;
    }

    /// <summary>Strict descendants of any node in <paramref name="ancestors"/>, in document order.</summary>
    private static List<ProjectedNode> DescendantsOf(
        IReadOnlyList<ProjectedNode> ancestors,
        IReadOnlyList<ProjectedNode> index
    )
    {
        if (ancestors.Count == 0)
        {
            return [];
        }

        if (ancestors.Count == 1)
        {
            return index.Where(entry => SnapshotProjection.IsWithin(entry, ancestors[0])).ToList();
        }

        var scopes = new HashSet<ProjectedNode>(ancestors, ReferenceEqualityComparer.Instance);
        return index
            .Where(entry =>
            {
                for (var parent = entry.Parent; parent is not null; parent = parent.Parent)
                {
                    if (scopes.Contains(parent))
                    {
                        return true;
                    }
                }

                return false;
            })
            .ToList();
    }

    /// <summary>Whether the node itself or any of its strict descendants contains the requested text.</summary>
    private static bool SubtreeHasText(
        ProjectedNode entry,
        Func<IReadOnlyList<ProjectedNode>> within,
        TextMatch pattern,
        bool exact
    )
    {
        bool Has(ProjectedNode node) =>
            new[] { node.Node.Name, node.Node.Text, node.Node.Value }.Any(text =>
                text is not null && pattern.Matches(text, exact)
            );

        return Has(entry) || within().Any(Has);
    }

    /// <summary>
    /// One node against one semantic query. Role queries skip hidden nodes, as a browser's role query does;
    /// the other kinds answer with every node and leave visibility to the action or assertion, unless the
    /// query says <c>visible</c>, which drops hidden nodes for every kind.
    /// <paramref name="withoutPackage"/> matches a test id by its short form (<see cref="AndroidResourceId"/>).
    /// </summary>
    private static bool MatchesQuery(ProjectedNode entry, LocatorExpression query, bool withoutPackage)
    {
        var node = entry.Node;
        if (query.Visible && node.States?.Hidden is true)
        {
            return false;
        }

        switch (query.Kind)
        {
            case "role":
                if ((node.Role ?? "") != query.Role)
                {
                    return false;
                }

                if (query.Value is not null && !query.Value.Matches(node.Name ?? "", query.Exact))
                {
                    return false;
                }

                if (node.States?.Hidden is true)
                {
                    return false;
                }

                var states = node.States ?? new SemanticNodeStates();
                // A node agent-device reported with a mixed checked state has no checked state, so a query that
                // asks for one cannot match it, not even for the opposite value.
                if (query.Checked is not null && states.Checked is null && entry.Raw.CheckedIsMixed)
                {
                    return false;
                }

                if (
                    !StateIs(query.Checked, states.Checked ?? false)
                    || !StateIs(query.Disabled, states.Disabled ?? false)
                    || !StateIs(query.Selected, states.Selected ?? false)
                    || !RoleState(query.Expanded, states.Expanded)
                    || !StateIs(query.Pressed, states.Pressed ?? false)
                )
                {
                    return false;
                }

                // A device tree reports no heading levels, so a level query matches nothing rather than everything.
                return query.Level is null || node.Level == query.Level;
            case "label":
                return node.Name is not null && query.Value!.Matches(node.Name, query.Exact);
            case "placeholder":
                return node.Attributes?.GetValueOrDefault("placeholder") is { } placeholder
                    && query.Value!.Matches(placeholder, query.Exact);
            case "text":
                var shown = ExpressionResolution.ShownText(node);
                return shown is not null && query.Value!.Matches(shown, query.Exact);
            case "displayValue":
                return node.Value is not null && query.Value!.Matches(node.Value, query.Exact);
            case "testid":
                return node.TestId is not null
                    && (
                        withoutPackage
                            ? MatchesWithoutPackage(node.TestId, query.Value!)
                            : query.Value!.Matches(node.TestId, exact: true)
                    );
            default:
                return false;
        }
    }

    private static bool StateIs(bool? wanted, bool actual) => wanted is null || wanted.Value == actual;

    /// <summary>
    /// A state a node may not report (<c>expanded</c>): a node that cannot expand is neither expanded nor collapsed, as a browser's role
    /// query reads it, so <c>Expanded = false</c> matches a collapsed node and not every plain button. Upstream's <c>roleState</c>.
    /// </summary>
    private static bool RoleState(bool? wanted, bool? actual) =>
        wanted is null || (actual is not null && wanted.Value == actual.Value);
}
