// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.AgentFallbackHandoff;

namespace E2E.Tests.Engine;

/// <summary>
/// .NET-only: the port's engine-to-session adapter (<c>EngineSession</c>) keeps the nodes of a locate and rejects a superseded one, as
/// upstream's <c>createEngineSession</c> does. Upstream's own cases are in
/// <see cref="CreateEngineSessionTests"/>. The revision upstream stamps onto a ref is the node instance here.
/// </summary>
public sealed class EngineSessionLocatedTests
{
    private static readonly LocatorExpression Query = new() { Role = "button" };

    private static SemanticNode Node(string id, string name) =>
        new SemanticNode(new NodeRef(id, ""), Role: "button", Name: name);

    private static Task<IEngineSession> SessionAsync(
        Func<IReadOnlyList<SemanticNode>> locate,
        List<string>? performed = null
    ) =>
        Task.FromResult<IEngineSession>(
            EngineSession.Create(
                new FallbackEngine
                {
                    Locate = _ => locate(),
                    Perform = (node, _) => performed?.Add(node.Name ?? ""),
                }.StartSession(),
                "run",
                "attempt"
            )
        );

    [Fact]
    public async Task Rejects_a_superseded_located_node_but_lets_observed_nodes_through_to_the_engine()
    {
        var performed = new List<string>();
        var session = await SessionAsync(() => [Node("n1", "Save")], performed);
        var first = (await session.LocateAsync(Query, TimeSpan.FromSeconds(1), OperationContext.Test, default))[0];
        await session.LocateAsync(Query, TimeSpan.FromSeconds(1), OperationContext.Test, default);

        var error = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(first, new LocatorAction.Tap(), OperationContext.Test, default)
        );
        Assert.Equal(EngineErrorCodes.NodeStale, error.Code);

        var observed = Node("n1", "Observed");
        await session.PerformAsync(observed, new LocatorAction.Tap(), OperationContext.Test, default);
        Assert.Equal(["Observed"], performed);
    }
}
