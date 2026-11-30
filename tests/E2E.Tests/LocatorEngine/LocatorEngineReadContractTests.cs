// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.LocatorEngine;

/// <summary>
/// Upstream's <c>describe('LocatorEngine read contract')</c> (<c>packages/e2e/tests/unit/locator-engine.test.ts</c>). Not ported: 'direct
/// read surfaces stale nodes as LOCATOR_NOT_FOUND', because the port's <c>ReadAsync</c> resolves the node and does not read it again from
/// the resolution that minted it (tracked in the PR report).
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
}
