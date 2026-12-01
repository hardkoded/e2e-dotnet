// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.LocatorEngine;

/// <summary>
/// Upstream's <c>describe('LocatorEngine read contract')</c> (<c>packages/e2e/tests/unit/locator-engine.test.ts</c>).
/// </summary>
public sealed class LocatorEngineReadContractTests
{
    [Fact]
    public async Task Marks_a_stale_read_as_a_stale_sample_with_no_node_so_assertion_polls_re_resolve()
    {
        var scripted = ScriptedLocatorEngine.Make(read: [ScriptedLocatorEngine.ReadStale]);
        var engine = scripted.Engine;

        var sample = await engine.TryReadAsync(
            ScriptedLocatorEngine.Expression,
            CancellationToken.None,
            engine.Reads(engine.DeadlineFor(TimeSpan.FromSeconds(5)))
        );

        Assert.Equal((null, 1, true), sample);
    }

    [Fact]
    public async Task Translates_non_stale_read_failures()
    {
        var scripted = ScriptedLocatorEngine.Make(read: [ScriptedLocatorEngine.ReadFailure]);
        var engine = scripted.Engine;

        var error = await Assert.ThrowsAnyAsync<Exception>(() =>
            engine.TryReadAsync(
                ScriptedLocatorEngine.Expression,
                CancellationToken.None,
                engine.Reads(engine.DeadlineFor(TimeSpan.FromSeconds(5)))
            )
        );

        var classified = ErrorSerializer.Classify(error);
        Assert.Equal("ENGINE_FAILURE", classified.Code);
        Assert.Equal("infrastructure", classified.Category);
    }

    [Fact]
    public async Task Direct_read_surfaces_stale_nodes_as_LOCATOR_NOT_FOUND()
    {
        var scripted = ScriptedLocatorEngine.Make(read: [ScriptedLocatorEngine.ReadStale]);

        var error = await Assert.ThrowsAsync<TestException>(() =>
            scripted.Engine.ReadAsync(ScriptedLocatorEngine.Expression, CancellationToken.None)
        );

        Assert.Equal("LOCATOR_NOT_FOUND", error.Code);
    }
}
