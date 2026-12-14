// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.AgentFallbackHandoff;

namespace E2E.Tests.Engine;

/// <summary>
/// .NET-only: the target session over a handle bound to a started engine session keeps the refs of a resolution, however many it returns, and a
/// ref located again keeps working, as upstream's <c>located</c> map does (<c>createEngineSession</c>, <c>engine/session.ts</c>). Upstream's own cases
/// are in <see cref="CreateEngineSessionTests"/>; the port-only adapter (<see cref="EngineHandleAdapter"/>) has none.
/// </summary>
public sealed class TargetSessionLocatedTests
{
    private static readonly LocatorExpression Query = new() { Role = "button" };

    private static SemanticNode Node(string id, string name, params SemanticNode[] children) =>
        new(new NodeRef(id, ""), Role: "button", Name: name, Children: children.Length == 0 ? null : children);

    private static async Task<ITargetSession> TargetAsync(
        Func<IReadOnlyList<SemanticNode>> locate,
        List<string> performed
    )
    {
        var engine = new FallbackEngine
        {
            Locate = _ => locate(),
            Perform = (node, _) => performed.Add(node.Name ?? ""),
        };
        await engine.Handle.StartAttempt!(
            new EngineAttemptContext
            {
                AttemptId = "attempt-1",
                ArtifactsDir = Path.GetTempPath(),
                ResolveSecret = (_, _) => Task.FromResult(""),
                AppLog = _ => { },
                Navigation = _ => { },
                Environment = _ => { },
            }
        );
        return EngineSessionFactory.CreateEngineSession(
            new EngineSessionOptions { Engine = EngineHandleBridge.ToSessionHandle(engine.Handle), TargetName = "t" }
        );
    }

    // Upstream's engine.test.ts, createHandleSession: the port has no createHandleSession (#3521), so the cases run on the target session.
    [Fact]
    public async Task Returns_each_match_once_and_keeps_the_original_tree_for_observations()
    {
        var performed = new List<string>();
        var child = Node("child", "Save");
        var parent = Node("parent", "Form", child);
        var target = await TargetAsync(() => [parent, child], performed);

        var matches = await target.LocateNodesAsync(Query, OperationContext.Test);

        Assert.Equal(["Form", "Save"], matches.Select(match => match.Name));
        Assert.Null(matches[0].Children);
        Assert.Equal("", child.Ref.Revision);
        Assert.NotEqual("", matches[0].Ref.Revision);
    }

    [Fact]
    public async Task Guards_even_the_first_match_when_a_single_lookup_exceeds_the_revision_bound()
    {
        var performed = new List<string>();
        IReadOnlyList<SemanticNode> nodes = Enumerable.Range(0, 2100).Select(i => Node($"a{i}", $"Row {i}")).ToArray();
        var target = await TargetAsync(() => nodes, performed);

        var first = (await target.LocateNodesAsync(Query, OperationContext.Test))[0];
        var matches = await target.LocateNodesAsync(Query, OperationContext.Test);

        Assert.Equal(nodes.Select(match => match.Name), matches.Select(match => match.Name));
        var stale = await Assert.ThrowsAsync<EngineException>(() =>
            target.PerformAsync(first.Ref, new LocatorAction.Tap(), OperationContext.Test)
        );
        Assert.Equal(EngineErrorCodes.NodeStale, stale.Code);
        await target.PerformAsync(matches[0].Ref, new LocatorAction.Tap(), OperationContext.Test);
        Assert.Equal(["Row 0"], performed);
    }

    [Fact]
    public async Task Keeps_the_newest_ref_of_a_node_located_more_times_than_the_located_bound()
    {
        var performed = new List<string>();
        var target = await TargetAsync(() => [Node("n1", "Save")], performed);
        NodeRef latest = null!;
        for (var i = 0; i < EngineSessionFactory.MaxLocatedRefs + 5; i++)
        {
            latest = (await target.LocateNodesAsync(Query, OperationContext.Test))[0].Ref;
        }

        await target.PerformAsync(latest, new LocatorAction.Tap(), OperationContext.Test);
        Assert.Equal(["Save"], performed);
    }
}
