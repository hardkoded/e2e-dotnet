// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.ScreenPinning;

namespace E2E.Tests.ContextFixture;

/// <summary>Upstream's <c>describe('engine members')</c> of <c>context-fixture.test.ts</c> (tester-army/e2e#2689).</summary>
public sealed class EngineMembersTests
{
    [Fact]
    public async Task Adds_the_context_members_to_the_context_and_the_screen_members_to_each_screen_over_its_own_id()
    {
        await using var windowed = await Windowed.StartAsync(new FakeEngineBehavior { Members = true });
        var (fake, context) = (windowed.Fake, windowed.Context);
        var id = windowed.Windows.Add("Popup");

        Assert.Equal("pong", await context.Members<FakeContextMembers>().PingAsync());
        var screens = await context.ScreensAsync();
        var (first, popup) = (screens[0], screens[1]);
        Assert.Equal(OperationContext.FirstScreen, await first.Members<FakeScreenMembers>().WhoAmIAsync());
        Assert.Equal(id, await popup.Members<FakeScreenMembers>().WhoAmIAsync());

        Assert.Equal(["ping", $"whoami:{OperationContext.FirstScreen}", $"whoami:{id}"], fake.ExtensionCalls);
        Assert.Equal(["context.ping:passed", "screen.whoami:passed", "screen.whoami:passed"], windowed.Apis());
        // The core members are still there beside them.
        Assert.Equal("Popup", await popup.TitleAsync());
    }

    [Fact]
    public async Task Gives_the_screen_fixture_its_window_and_engine_members_without_the_context_being_read()
    {
        await using var windowed = await Windowed.StartAsync(new FakeEngineBehavior { Members = true });
        var screen = (WindowScreen)windowed.Session.Screen;

        Assert.Equal(OperationContext.FirstScreen, await screen.Members<FakeScreenMembers>().WhoAmIAsync());
        Assert.False(await screen.IsClosedAsync());
        Assert.Equal([$"whoami:{OperationContext.FirstScreen}"], windowed.Fake.ExtensionCalls);
    }
}
