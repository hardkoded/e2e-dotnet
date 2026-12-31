// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Cli.Tests.Helpers;
using E2E.Engine;

namespace E2E.Cli.Tests.SessionScreenPolicy;

/// <summary>Upstream's <c>describe('locate')</c> (<c>session-screen-policy.test.ts</c>).</summary>
public sealed class LocateTests
{
    private const string Submit = """{"role":"button","name":"Submit"}""";

    [Fact]
    public async Task Returns_the_matching_nodes_on_a_screen_the_model_may_read()
    {
        var reads = 0;
        var observations = 0;
        var engine = new FakeEngine { OnObserve = () => observations++, OnLocate = _ => reads++ };
        await using var session = await PolicySession.OpenAsync(engine);
        var before = observations;

        var result = await session.CallAsync("locate", Submit);

        Assert.Contains("Submit", PolicySession.Text(result), StringComparison.Ordinal);
        Assert.Equal(1, reads);
        // The read itself is the fake's look at the screen: the tool observes nothing more.
        Assert.Equal(before + 1, observations);
    }
}
