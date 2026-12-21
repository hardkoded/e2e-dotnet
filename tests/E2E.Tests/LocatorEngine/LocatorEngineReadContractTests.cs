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
    public async Task Translates_read_failures()
    {
        var scripted = ScriptedLocatorEngine.Make(nodes: [ScriptedLocatorEngine.NodeFailure]);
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
