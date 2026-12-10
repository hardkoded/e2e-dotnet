// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Tests.ScreenPinning;

namespace E2E.Tests.ContextFixture;

/// <summary>Upstream's <c>describe('the context fixture')</c> of <c>context-fixture.test.ts</c> (tester-army/e2e#2689).</summary>
public sealed class TheContextFixtureTests
{
    [Fact]
    public async Task Is_named_default_on_the_target_holding_the_same_app_and_screen_as_the_fixtures()
    {
        await using var windowed = await Windowed.StartAsync();
        var context = windowed.Context;

        Assert.Equal("default", context.Name);
        Assert.Equal(ScreenPinningSession.Target, context.Target);
        Assert.Same(windowed.Session.App, context.App);
        Assert.Same(windowed.Session.Screen, context.Screen);
        Assert.Same(context, windowed.Session.Context.Context);
    }

    // Partial: the port's agent is built with the attempt, so there is no lazy read to observe; a context with no agent configured is made all the same,
    // and holds the attempt's own.
    [Fact]
    public async Task Partial_Reads_its_agent_on_first_use_not_when_the_context_is_made()
    {
        await using var windowed = await Windowed.StartAsync();

        Assert.Same(windowed.Session.Agent, windowed.Context.Agent);
    }

    [Fact]
    public async Task Has_no_screens_of_its_own_on_an_engine_that_declares_none()
    {
        var fake = new FakeScreensEngine();
        await using var session = await ScreenPinningSession.StartAsync(fake.Handle);
        var context = session.Context.Context!;

        Assert.Equal(("default", ScreenPinningSession.Target), (context.Name, context.Target));
        Assert.Same(session.Screen, context.Screen);
        Assert.IsNotType<WindowContext>(context, exactMatch: false);
        Assert.IsNotType<WindowScreen>(context.Screen, exactMatch: false);
    }
}
