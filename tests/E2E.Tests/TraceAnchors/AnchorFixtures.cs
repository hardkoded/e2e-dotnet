// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.TraceAnchors;

/// <summary>Nodes and checks the anchor tests share.</summary>
internal static class AnchorFixtures
{
    private static int _refs;

    internal static readonly EngineNode Heading = Node("heading", "Playbooks");
    internal static readonly EngineNode EmptyMarker = Node("status", "Marker", text: "empty");
    internal static readonly EngineNode SavedMarker = Node("status", "Marker", text: "saved");
    internal static readonly EngineNode Row = Node("link", "PB-Twin-Alpha");
    internal static readonly EngineNode Toast = Node(text: "Playbook saved");

    internal static EngineNode Node(
        string? role = null,
        string? name = null,
        string? text = null,
        string? value = null,
        EngineNodeStates? states = null,
        string? testId = null,
        IReadOnlyList<EngineNode>? children = null,
        string? selector = null
    )
    {
        return new EngineNode(
            new NodeRef("e" + Interlocked.Increment(ref _refs), ""),
            role,
            name,
            children ?? [],
            states ?? new EngineNodeStates(),
            text,
            value,
            TestId: testId,
            Selector: selector
        );
    }

    internal static RecordedTarget Anchor(
        string? role = null,
        string? name = null,
        string? text = null,
        string? value = null,
        List<string>? states = null,
        string? testId = null
    )
    {
        return new RecordedTarget
        {
            Role = role,
            Name = name,
            Text = text,
            Value = value,
            States = states,
            TestId = testId,
        };
    }

    internal static List<AnchorNode> Project(IEnumerable<EngineNode> nodes, Func<string, string>? record = null)
    {
        return Anchors.Project(
            LocatorResolver
                .Walk(nodes.Select(node => node).ToList())
                .ToDictionary(node => node.Ref.Id, StringComparer.Ordinal),
            record ?? (value => value),
            value => value
        );
    }

    internal static (List<RecordedTarget> Appeared, List<RecordedTarget> Gone) Describe(
        IEnumerable<EngineNode> start,
        IEnumerable<EngineNode> end,
        bool routeMoved = false
    )
    {
        return Anchors.Describe(Project(start), Project(end), routeMoved);
    }

    internal static bool Holds(
        List<RecordedTarget> appeared,
        IEnumerable<EngineNode> live,
        IEnumerable<EngineNode>? before = null,
        List<RecordedTarget>? gone = null
    )
    {
        return Anchors.Mismatch(
            new CacheEntry { Appeared = appeared, Gone = gone ?? [] },
            Project(live),
            Project(before ?? [])
        )
            is null;
    }

    /// <summary>An anchor as one line: <c>role|name</c>, then <c>~text</c>, <c>#testId</c>, <c>=value</c>, and <c>|states</c> when present.</summary>
    internal static string Shape(RecordedTarget anchor)
    {
        var shape = anchor.Role + "|" + anchor.Name;
        if (anchor.Text is not null)
        {
            shape += "~" + anchor.Text;
        }

        if (anchor.TestId is not null)
        {
            shape += "#" + anchor.TestId;
        }

        if (anchor.Value is not null)
        {
            shape += "=" + anchor.Value;
        }

        if (anchor.States is not null)
        {
            shape += "|" + string.Join(',', anchor.States);
        }

        return shape;
    }

    internal static List<string> Shapes(IEnumerable<RecordedTarget> anchors) => anchors.Select(Shape).ToList();
}
