// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using static E2E.Tests.TraceReplay.TestHost;

namespace E2E.Tests.TraceReplayPoints;

/// <summary>The fixtures the bare-point replay suites share (upstream's <c>pin</c>, <c>within</c> and node literals of <c>trace-replay-points.test.ts</c>).</summary>
internal static class PointFixtures
{
    /// <summary>Upstream's <c>pin</c>: a tap at (300, 60) with a named verb.</summary>
    public static RecordedAction Pin(string verb = "tapAt") =>
        new()
        {
            Kind = verb,
            Point = new Point(300, 60),
            Viewport = Viewport,
        };

    public static RecordedPointPlace Within(RecordedTarget target, double fx, double fy) =>
        new()
        {
            Target = target,
            Fx = fx,
            Fy = fy,
        };

    public static SemanticNode Node(
        string id,
        string role,
        string? name,
        BoundingBox? rect = null,
        bool hidden = false,
        string? testId = null,
        string? text = null
    ) =>
        new(
            new NodeRef(id, "r1"),
            Role: role,
            Name: name,
            Rect: rect,
            States: hidden ? new SemanticNodeStates(Hidden: true) : null,
            TestId: testId,
            Text: text
        );

    public static BoundingBox Rect(double x, double y, double width, double height) => new(x, y, width, height);

    /// <summary>The "Set up" button of upstream's <c>setUp</c>.</summary>
    public static SemanticNode SetUp(string id, BoundingBox? rect = null, string? testId = null) =>
        Node(id, "button", "Set up", rect, testId: testId);

    public static SemanticNode Hidden(SemanticNode node) => node with { States = new SemanticNodeStates(Hidden: true) };

    public static SemanticNode At(SemanticNode node, double x) => node with { Rect = new BoundingBox(x, 0, 200, 100) };

    /// <summary>The node under another id, as an engine lists a second control of the same kind.</summary>
    public static SemanticNode As(SemanticNode node, string id) => node with { Ref = new NodeRef(id, "r1") };

    public static SemanticNode WithTestId(SemanticNode node, string testId) => node with { TestId = testId };

    /// <summary>Records the detail of each call of a verb.</summary>
    public static Action<string, object?> Collect(List<object?> into, string verb) =>
        (name, detail) =>
        {
            if (name == verb)
            {
                into.Add(detail);
            }
        };

    /// <summary>A host on a clock that runs a wait out at once, for a test that swaps its screen sequence in through <c>Capture</c>.</summary>
    public static E2E.Tests.TraceReplay.TestHost Waiting(
        Action<string, object?>? onAction = null,
        TraceViewport? viewport = null
    )
    {
        var host = MakeHost(onAction: onAction, viewport: viewport);
        host.Time = new E2E.Tests.TraceReplay.AutoAdvanceClock();
        return host;
    }
}
