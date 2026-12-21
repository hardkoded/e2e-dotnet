// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;

namespace E2E.Tests.LocatorEngine;

/// <summary>
/// Upstream's <c>LocatorEngine readAllNow contract</c>.
/// </summary>
public sealed class LocatorEngineReadAllNowContractTests
{
    private static readonly SemanticNode Other = new SemanticNode(
        new NodeRef("node-2", ""),
        Role: "button",
        Name: "Cancel"
    );

    [Fact]
    public async Task Reads_every_current_match_in_the_order_the_engine_resolved_them()
    {
        var scripted = ScriptedLocatorEngine.Make([ScriptedLocatorEngine.Nodes(ScriptedLocatorEngine.Node, Other)]);
        var engine = scripted.Engine;

        var nodes = await engine.ReadAllNowAsync(
            ScriptedLocatorEngine.Expression,
            CancellationToken.None,
            engine.Reads(engine.DeadlineFor())
        );

        Assert.Equal([ScriptedLocatorEngine.Node.Ref, Other.Ref], nodes.Select(node => node.Ref));
        Assert.Equal(1, scripted.Resolves);
        Assert.Equal(2, scripted.NodeReads);
    }

    [Fact]
    public async Task Answers_zero_matches_with_an_empty_list_without_waiting()
    {
        var scripted = ScriptedLocatorEngine.Make([ScriptedLocatorEngine.Nodes()]);
        var engine = scripted.Engine;

        Assert.Empty(
            await engine.ReadAllNowAsync(
                ScriptedLocatorEngine.Expression,
                CancellationToken.None,
                engine.Reads(engine.DeadlineFor())
            )
        );
        Assert.Equal(1, scripted.Resolves);
    }

    [Fact]
    public async Task Re_resolves_the_whole_set_while_the_resolve_is_stale_then_reads_what_it_matched()
    {
        var scripted = ScriptedLocatorEngine.Make(
            [ScriptedLocatorEngine.Stale, ScriptedLocatorEngine.Nodes(Other)],
            nodes: [_ => Other]
        );
        var engine = scripted.Engine;

        var nodes = await engine.ReadAllNowAsync(
            ScriptedLocatorEngine.Expression,
            CancellationToken.None,
            engine.Reads(engine.DeadlineFor())
        );

        Assert.Equal([Other], nodes);
        Assert.Equal(2, scripted.Resolves);
        Assert.Equal(1, scripted.NodeReads);
    }

    [Fact]
    public async Task Gives_up_on_a_resolve_that_stays_stale_at_the_deadline_as_LOCATOR_NOT_FOUND()
    {
        var scripted = ScriptedLocatorEngine.Make(afterScript: ScriptedLocatorEngine.Stale);
        var engine = scripted.Engine;

        var error = await Assert.ThrowsAsync<TestException>(() =>
            engine.ReadAllNowAsync(
                ScriptedLocatorEngine.Expression,
                CancellationToken.None,
                engine.Reads(new Deadline(TimeSpan.FromMilliseconds(150), TimeProvider.System))
            )
        );

        Assert.Equal("LOCATOR_NOT_FOUND", error.Code);
    }

    [Fact]
    public async Task Translates_read_failures()
    {
        var scripted = ScriptedLocatorEngine.Make(nodes: [ScriptedLocatorEngine.NodeFailure]);
        var engine = scripted.Engine;

        var error = await Assert.ThrowsAnyAsync<Exception>(() =>
            engine.ReadAllNowAsync(
                ScriptedLocatorEngine.Expression,
                CancellationToken.None,
                engine.Reads(engine.DeadlineFor())
            )
        );

        Assert.Equal("ENGINE_FAILURE", ErrorSerializer.Classify(error).Code);
    }
}
