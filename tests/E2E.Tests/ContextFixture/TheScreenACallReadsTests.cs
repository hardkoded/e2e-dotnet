// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.ContextFixture;

/// <summary>Upstream's <c>describe('the screen a call reads')</c> of <c>context-fixture.test.ts</c> (e2e-inc/e2e#2689).</summary>
public sealed class TheScreenACallReadsTests
{
    private static readonly ActionOptions Short = new() { Timeout = TimeSpan.FromMilliseconds(50) };

    [Fact]
    public async Task Is_the_one_it_names_whichever_is_active_and_never_another_once_that_one_has_closed()
    {
        await using var windowed = await Windowed.StartAsync();
        windowed.Windows.Add("Popup");
        var screens = await windowed.Context.ScreensAsync();
        var (first, popup) = (screens[0], screens[1]);
        // The fake shows each screen's title as its button's text.
        Assert.Equal("Main", await first.GetByRole("button").TextContentAsync());
        Assert.Equal("Popup", await popup.GetByRole("button").TextContentAsync());
        await popup.ActivateAsync();
        Assert.Equal("Main", await windowed.Session.Screen.GetByRole("button").TextContentAsync());
        Assert.Contains("Main", await windowed.Session.Screen.TreeAsync(), StringComparison.Ordinal);
        Assert.Contains("Popup", await popup.TreeAsync(), StringComparison.Ordinal);
        await first.ActivateAsync();
        Assert.Equal("Popup", await popup.GetByRole("button").TextContentAsync());

        await popup.CloseAsync();
        var read = await Assert.ThrowsAsync<TestException>(() => popup.GetByRole("button").TextContentAsync());
        var tap = await Assert.ThrowsAsync<TestException>(() => popup.GetByRole("button").TapAsync(Short));
        Assert.All([read, tap], error => Assert.Equal("ACTION_FAILED", error.Code));
        Assert.Equal("Main", await windowed.Session.Screen.GetByRole("button").TextContentAsync());
    }

    [Fact]
    public async Task Is_for_the_screen_fixture_the_next_screen_to_open_once_every_screen_has_closed()
    {
        await using var windowed = await Windowed.StartAsync();
        var first = (WindowScreen)windowed.Session.Screen;
        var original = (await windowed.Context.ScreensAsync())[0];
        windowed.Windows.Add("Popup");
        await first.CloseAsync();
        // While another screen is open, the first one stays closed: no other takes its place.
        Assert.True(await first.IsClosedAsync());
        var refused = await Assert.ThrowsAsync<TestException>(() => first.GetByRole("button").TextContentAsync());
        Assert.Equal("ACTION_FAILED", refused.Code);
        await (await windowed.Context.ScreensAsync())[0].CloseAsync();
        Assert.Empty(await windowed.Context.ScreensAsync());

        windowed.Windows.Add("Again");
        Assert.True(await original.IsClosedAsync());
        Assert.NotSame(original, (await windowed.Context.ScreensAsync())[0]);
        Assert.Equal("Again", await first.TitleAsync());
        Assert.Equal("Again", await first.GetByRole("button").TextContentAsync());
    }
}
