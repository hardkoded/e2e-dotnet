// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;
using E2E.MobileExperimental.Core;

namespace E2E.MobileExperimental;

/// <summary>Upstream's <c>locate.ts</c>.</summary>
internal static partial class Locate
{
    /// <summary>Upstream's <c>ECHOED_QUERY_KINDS</c>.</summary>
    private static readonly HashSet<string> s_echoedQueryKinds = ["text", "label"];

    public static IReadOnlyList<ProjectedNode> ResolveExpression(
        LocatorExpression expression,
        IReadOnlyList<ProjectedNode> index,
        Platform platform
    )
    {
        ArgumentNullException.ThrowIfNull(expression);
        ArgumentNullException.ThrowIfNull(index);
        switch (expression.Kind)
        {
            case "union":
            {
                HashSet<ProjectedNode> matches =
                [
                    .. ResolveExpression(expression.Left!, index, platform),
                    .. ResolveExpression(expression.Right!, index, platform),
                ];
                return [.. index.Where(matches.Contains)];
            }
            case "filter":
                return Filter(expression, index, platform);
            case "index":
            {
                var source = ResolveExpression(expression.Source!, index, platform);
                var position =
                    expression.Index == LocatorExpression.LastIndex ? source.Count - 1 : expression.Index!.Value;
                return position >= 0 && position < source.Count ? [source[position]] : [];
            }
            case "custom":
            {
                if (
                    expression.Type != "selector"
                    || expression.CustomValue?.AsString() is not { } selector
                    || expression.Source is not null
                )
                {
                    throw new EngineException(
                        EngineErrorCodes.UnsupportedCapability,
                        $"a device surface resolves selectors only, not a custom \"{expression.Type}\" node",
                        retryable: false
                    );
                }

                var matcher = Selector.CompileSelector(selector, platform);
                return matcher(Scoped(expression, index, platform));
            }
            default:
            {
                var candidates = Scoped(expression, index, platform);
                var full = candidates.Where(entry => MatchesQuery(entry, expression, withoutPackage: false)).ToList();
                var matches =
                    full.Count == 0 && platform == Platform.Android && expression.Kind == "testid"
                        ? candidates.Where(entry => MatchesQuery(entry, expression, withoutPackage: true)).ToList()
                        : full;
                return s_echoedQueryKinds.Contains(expression.Kind) ? InnermostOnly(matches) : matches;
            }
        }
    }

    // .NET-only: upstream's `scope` is the port's `Parent`.
    private static IReadOnlyList<ProjectedNode> Scoped(
        LocatorExpression expression,
        IReadOnlyList<ProjectedNode> index,
        Platform platform
    ) =>
        expression.Parent is null ? index : DescendantsOf(ResolveExpression(expression.Parent, index, platform), index);

    // Upstream's `filter` case.
    private static List<ProjectedNode> Filter(
        LocatorExpression expression,
        IReadOnlyList<ProjectedNode> index,
        Platform platform
    )
    {
        HashSet<ProjectedNode> source = [.. ResolveExpression(expression.Source!, index, platform)];
        var kept = new List<ProjectedNode>();
        for (var position = 0; position < index.Count; position++)
        {
            var entry = index[position];
            if (!source.Contains(entry))
            {
                continue;
            }

            List<ProjectedNode>? descendants = null;
            var start = position;
            IReadOnlyList<ProjectedNode> Within()
            {
                if (descendants is not null)
                {
                    return descendants;
                }

                var end = start + 1;
                while (end < index.Count && Nodes.IsWithin(index[end], entry))
                {
                    end++;
                }

                descendants = [.. index.Skip(start + 1).Take(end - start - 1)];
                return descendants;
            }

            if (
                (expression.HasText is { } hasText && !SubtreeHasText(entry, Within, hasText, expression.HasTextExact))
                || (
                    expression.HasNotText is { } hasNotText
                    && SubtreeHasText(entry, Within, hasNotText, expression.HasNotTextExact)
                )
                || (expression.Has is { } has && ResolveExpression(has, Within(), platform).Count == 0)
                || (expression.HasNot is { } hasNot && ResolveExpression(hasNot, Within(), platform).Count > 0)
            )
            {
                continue;
            }

            kept.Add(entry);
        }

        return kept;
    }

    private static bool MatchesWithoutPackage(string testId, TextMatch pattern, bool exact)
    {
        var match = AndroidResourceId().Match(testId);
        return match.Success && match.Groups[1].Value != "android" && pattern.Matches(match.Groups[2].Value, exact);
    }

    private static List<ProjectedNode> InnermostOnly(List<ProjectedNode> matches) =>
        [
            .. matches.Where(
                (entry, position) => position + 1 == matches.Count || !Nodes.IsWithin(matches[position + 1], entry)
            ),
        ];

    private static List<ProjectedNode> DescendantsOf(
        IReadOnlyList<ProjectedNode> ancestors,
        IReadOnlyList<ProjectedNode> index
    )
    {
        if (ancestors.Count == 0)
        {
            return [];
        }

        HashSet<ProjectedNode> scopes = [.. ancestors];
        return
        [
            .. index.Where(entry =>
            {
                for (var parent = entry.Parent; parent is not null; parent = parent.Parent)
                {
                    if (scopes.Contains(parent))
                    {
                        return true;
                    }
                }

                return false;
            }),
        ];
    }

    private static bool SubtreeHasText(
        ProjectedNode entry,
        Func<IReadOnlyList<ProjectedNode>> within,
        TextMatch pattern,
        bool exact
    )
    {
        bool Has(ProjectedNode candidate) =>
            new[] { candidate.Node.Name, candidate.Node.Text, candidate.Node.Value }.Any(text =>
                text is not null && pattern.Matches(text, exact)
            );

        return Has(entry) || within().Any(Has);
    }

    // Upstream's `roleState`: a node that cannot expand is neither expanded nor collapsed.
    private static bool RoleState(bool? wanted, bool? actual) => wanted is null || wanted == actual;

    private static bool MatchesQuery(ProjectedNode entry, LocatorExpression query, bool withoutPackage)
    {
        var node = entry.Node;
        if (query.Visible && node.States?.Hidden == true)
        {
            return false;
        }

        switch (query.Kind)
        {
            case "role":
            {
                if ((node.Role ?? "") != query.Role)
                {
                    return false;
                }

                if (query.Value is { } name && !name.Matches(node.Name ?? "", query.Exact))
                {
                    return false;
                }

                if (node.States?.Hidden == true)
                {
                    return false;
                }

                var states = node.States ?? new SemanticNodeStates();
                if (query.Checked is not null && states.Checked is null && entry.Raw.Checked == Core.Checked.Mixed)
                {
                    return false;
                }

                return RoleState(query.Checked, states.Checked ?? false)
                    && RoleState(query.Disabled, states.Disabled ?? false)
                    && RoleState(query.Selected, states.Selected ?? false)
                    && RoleState(query.Expanded, states.Expanded)
                    && RoleState(query.Pressed, states.Pressed ?? false)
                    && (query.Level is null || node.Level == query.Level);
            }
            case "label":
                return node.Name is not null && query.Value!.Matches(node.Name, query.Exact);
            case "placeholder":
                return node.Attributes?.GetValueOrDefault("placeholder") is { } placeholder
                    && query.Value!.Matches(placeholder, query.Exact);
            case "text":
                var shown = ShownText(node);
                return shown is not null && query.Value!.Matches(shown, query.Exact);
            case "displayValue":
                return node.Value is not null && query.Value!.Matches(node.Value, query.Exact);
            case "testid":
                return node.TestId is not null
                    && (
                        withoutPackage
                            ? MatchesWithoutPackage(node.TestId, query.Value!, query.Exact)
                            : query.Value!.Matches(node.TestId, query.Exact)
                    );
            default:
                return false;
        }
    }

    private static string? ShownText(SemanticNode node) => string.IsNullOrWhiteSpace(node.Text) ? node.Name : node.Text;

    /// <summary>Upstream's <c>ANDROID_RESOURCE_ID</c>.</summary>
    [System.Text.RegularExpressions.GeneratedRegex(@"\A([A-Za-z][A-Za-z0-9_.]*):id/(.+)\z")]
    private static partial System.Text.RegularExpressions.Regex AndroidResourceId();
}
