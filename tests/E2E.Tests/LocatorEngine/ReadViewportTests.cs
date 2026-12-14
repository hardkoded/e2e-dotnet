// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.LocatorEngine;

/// <summary>
/// Upstream's <c>describe('readViewport')</c> (<c>packages/e2e/tests/unit/locator-engine.test.ts</c>). A foreign (cross-realm) stale measure has no
/// .NET counterpart: an engine here throws <see cref="EngineException"/>.
/// </summary>
public sealed class ReadViewportTests
{
    [Fact]
    public async Task Reads_a_ref_the_engine_reports_stale_and_retryable_at_the_measure_as_stale_not_as_gone()
    {
        var scripted = ScriptedLocatorEngine.Make(
            measuresViewport: true,
            measure: [ScriptedLocatorEngine.MeasureStale]
        );
        var engine = scripted.Engine;
        var reads = engine.Reads(engine.DeadlineFor(TimeSpan.FromSeconds(1)));

        var stale = await engine.ReadViewportAsync(ScriptedLocatorEngine.Expression, CancellationToken.None, reads);
        Assert.Same(ScriptedLocatorEngine.Node, stale.Node);
        Assert.Equal(1, stale.Count);
        Assert.True(stale.Stale);

        var fresh = await engine.ReadViewportAsync(ScriptedLocatorEngine.Expression, CancellationToken.None, reads);
        Assert.Same(ScriptedLocatorEngine.Node, fresh.Node);
        Assert.Equal(1, fresh.Count);
        Assert.False(fresh.Stale);
        Assert.Equal(new global::E2E.Engine.ViewportIntersection(true, 1), fresh.Intersection);
    }

    [Fact]
    public async Task Fails_a_measure_the_engine_reports_stale_but_not_retryable_rather_than_sampling_again()
    {
        var scripted = ScriptedLocatorEngine.Make(
            measuresViewport: true,
            measure: [ScriptedLocatorEngine.MeasureStaleFinal]
        );
        var engine = scripted.Engine;

        var error = await Assert.ThrowsAsync<TestException>(() =>
            engine.ReadViewportAsync(
                ScriptedLocatorEngine.Expression,
                CancellationToken.None,
                engine.Reads(engine.DeadlineFor(TimeSpan.FromSeconds(1)))
            )
        );

        Assert.Equal("LOCATOR_NOT_FOUND", error.Code);
        Assert.Equal(1, scripted.Measures);
    }
}
