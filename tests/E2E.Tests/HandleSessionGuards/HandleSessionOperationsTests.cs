// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Reports;

namespace E2E.Tests.HandleSessionGuards;

/// <summary>
/// Upstream: packages/e2e/tests/unit/handle-session-guards.test.ts, <c>describe('HandleSession operations')</c>. Partial: the port has no
/// <c>createHandleSession</c> (tracked in the follow-up named in the PR report), so the operation runs through <see cref="EngineSessionFactory"/>'s
/// session over the engine handle. Not ported: <c>calls the navigation method it checked even when a second read would lose it</c> and
/// <c>reads a grouped operation once and keeps its class receiver</c>, which exercise a handle member that is a getter or a class method; an
/// <see cref="EngineSessionHandle"/> member here is a delegate that is set once and carries its own receiver, so a second read cannot lose it.
/// </summary>
public sealed class HandleSessionOperationsTests
{
    [Fact]
    public async Task Partial_Holds_a_style_read_to_the_allowlist_before_the_engine_sees_it()
    {
        var asked = new List<string[]>();
        var handle = EngineManifest.DefineEngine(
            new EngineSpec
            {
                Name = "toy",
                Version = "1.0.0",
                Platform = "toy",
                Observe = (_, _) =>
                    Task.FromResult(
                        new EngineSnapshot(
                            new SemanticNode(new NodeRef("root", ""), Role: "document"),
                            new ViewportSize { Width = 1, Height = 1 }
                        )
                    ),
                Locate = (_, _) => Task.FromResult<IReadOnlyList<SemanticNode>>([]),
                ReadStyle = (_, properties, _) =>
                {
                    asked.Add([.. properties]);
                    return Task.FromResult<IReadOnlyDictionary<string, string>>(
                        new Dictionary<string, string> { ["color"] = "red" }
                    );
                },
            }
        );
        var session = EngineSessionFactory.CreateEngineSession(
            new EngineSessionOptions { Engine = handle, TargetName = "toy" }
        );
        var reference = new NodeRef("n1", "l1");
        var operation = OperationContext.Test;

        Assert.Equal(
            "INVALID_ARGUMENT",
            (
                await Assert.ThrowsAsync<TestException>(() => session.ReadStyleAsync(reference, ["content"], operation))
            ).Code
        );
        Assert.Equal(
            "INVALID_ARGUMENT",
            (await Assert.ThrowsAsync<TestException>(() => session.ReadStyleAsync(reference, [], operation))).Code
        );
        Assert.Empty(asked);

        var style = await session.ReadStyleAsync(reference, ["color", "color"], operation);

        Assert.Equal("red", style["color"]);
        Assert.Equal(
            [
                ["color"],
            ],
            asked
        );
    }
}
