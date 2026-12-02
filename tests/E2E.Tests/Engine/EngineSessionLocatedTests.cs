// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.AgentFallbackHandoff;

namespace E2E.Tests.Engine;

/// <summary>
/// .NET-only: the port's engine-to-session adapter (<c>EngineSession</c>) keeps the nodes of a locate and answers <c>read</c> from the
/// resolution that minted them, as upstream's <c>createEngineSession</c> does. Upstream's own cases are in
/// <see cref="CreateEngineSessionTests"/>. The revision upstream stamps onto a ref is the node instance here.
/// </summary>
public sealed class EngineSessionLocatedTests
{
    private static readonly LocatorExpression Query = new() { Role = "button" };

    private static SemanticNode Node(string id, string name) =>
        new()
        {
            Ref = id,
            Role = "button",
            Name = name,
        };

    private static async Task<IEngineSession> SessionAsync(
        Func<IReadOnlyList<SemanticNode>> locate,
        List<string>? performed = null
    ) =>
        EngineSession.Create(
            await new FallbackEngine
            {
                Locate = _ => locate(),
                Perform = (node, _) => performed?.Add(node.Name ?? ""),
            }.StartAsync(new EngineStartOptions(), CancellationToken.None),
            "run",
            "attempt"
        );

    [Fact]
    public async Task Rejects_a_superseded_located_node_but_lets_observed_nodes_through_to_the_engine()
    {
        var performed = new List<string>();
        var session = await SessionAsync(() => [Node("n1", "Save")], performed);
        var first = (await session.LocateAsync(Query, TimeSpan.FromSeconds(1), OperationContext.Test, default))[0];
        await session.LocateAsync(Query, TimeSpan.FromSeconds(1), OperationContext.Test, default);

        var error = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(SemanticNode.Of(first), new LocatorAction.Tap(), OperationContext.Test, default)
        );
        Assert.Equal(EngineErrorCodes.NodeStale, error.Code);

        var observed = Node("n1", "Observed");
        await session.PerformAsync(observed, new LocatorAction.Tap(), OperationContext.Test, default);
        Assert.Equal(["Observed"], performed);
    }

    [Fact]
    public async Task Reads_back_every_node_of_a_locate_with_more_matches_than_the_located_bound()
    {
        IReadOnlyList<SemanticNode> nodes = Enumerable.Range(0, 2100).Select(i => Node($"a{i}", $"Row {i}")).ToArray();
        var session = (EngineSession)await SessionAsync(() => nodes);
        var located = await session.LocateAsync(Query, TimeSpan.FromSeconds(1), OperationContext.Test, default);
        Assert.Equal(2100, located.Count);
        foreach (var node in located)
        {
            Assert.Same(
                SemanticNode.Of(node),
                await session.ReadAsync(SemanticNode.Of(node), OperationContext.Test, default)
            );
        }

        nodes = Enumerable.Range(0, 10).Select(i => Node($"b{i}", $"Row {i}")).ToArray();
        var later = await session.LocateAsync(Query, TimeSpan.FromSeconds(1), OperationContext.Test, default);
        foreach (var node in later)
        {
            await session.ReadAsync(SemanticNode.Of(node), OperationContext.Test, default);
        }

        var stale = await Assert.ThrowsAsync<EngineException>(() =>
            session.ReadAsync(SemanticNode.Of(located[0]), OperationContext.Test, default)
        );
        Assert.Equal(EngineErrorCodes.NodeStale, stale.Code);
        Assert.Equal(
            "Row 2099",
            (await session.ReadAsync(SemanticNode.Of(located[^1]), OperationContext.Test, default)).Name
        );
    }
}
