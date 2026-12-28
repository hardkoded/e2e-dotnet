// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.MobileExperimental.Core;

namespace E2E.MobileExperimental;

/// <summary>Upstream's <c>CompiledSelector</c>.</summary>
internal delegate IReadOnlyList<ProjectedNode> CompiledSelector(IReadOnlyList<ProjectedNode> entries);

/// <summary>Upstream's <c>selector.ts</c>.</summary>
internal static class Selector
{
    public static CompiledSelector CompileSelector(string raw, Platform platform)
    {
        var chain = Parsed(raw);
        return entries =>
        {
            HashSet<ProjectedNode> candidates = [.. entries];
            var nodes = WithAncestors(entries);
            try
            {
                return
                [
                    .. chain([.. nodes.Select(entry => entry.Raw)], platform, position =>
                            candidates.Contains(nodes[position])
                        )
                        .Select(position => nodes[position]),
                ];
            }
            catch (RegexMatchTimeoutException cause)
            {
                // .NET-only: the patterns are bounded, where upstream's run to the end.
                throw new EngineException(
                    EngineErrorCodes.EngineFailure,
                    $"the selector {LocatorExpect.Quote(raw)} took too long to match",
                    retryable: false,
                    cause
                );
            }
        };
    }

    private static List<ProjectedNode> WithAncestors(IReadOnlyList<ProjectedNode> entries)
    {
        var seen = new HashSet<ProjectedNode>();
        var nodes = new List<ProjectedNode>();
        var missing = new Stack<ProjectedNode>();
        foreach (var entry in entries)
        {
            missing.Push(entry);
            for (var parent = entry.Parent; parent is not null && !seen.Contains(parent); parent = parent.Parent)
            {
                missing.Push(parent);
            }

            while (missing.TryPop(out var node))
            {
                if (seen.Add(node))
                {
                    nodes.Add(node);
                }
            }
        }

        return nodes;
    }

    private static SelectorChain Parsed(string raw)
    {
        try
        {
            return SelectorChains.ParseChain(raw);
        }
        catch (FormatException cause)
        {
            throw new EngineException(
                EngineErrorCodes.EngineFailure,
                $"invalid selector {LocatorExpect.Quote(raw)}: {cause.Message}",
                retryable: false,
                cause
            );
        }
    }
}
