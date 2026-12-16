// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using WebDriverBiDi.BrowsingContext;
using BrowserName = E2E.Bidi.Install.BrowserName;
using Fake = E2E.Bidi.Tests.FakeBrowserSession;

namespace E2E.Bidi.Tests.Screens;

/// <summary>Ported from <c>describe('BidiSurface tabs that could not be set up')</c> in upstream's <c>packages/bidi/tests/unit/screens.test.ts</c>.</summary>
public sealed class BidiSurfaceTabsThatCouldNotBeSetUpTests
{
    /// <summary>Refuses a tab's setup (its pointer reset) for the contexts <paramref name="refused"/> names. Upstream's <c>refuseSetup</c>.</summary>
    private static void RefuseSetup(FakeBrowserSession fake, Func<string, bool> refused) =>
        fake.Answer("input.performActions", parameters =>
            refused(FakePages.ContextOf(parameters)) ? FakeAnswer.Error("unknown error") : FakeAnswer.Success("{}")
        );

    // The pointer is moved first: on Firefox only a tab opened after a move resets the window pointer, so only then does its setup fail.
    [Fact]
    public async Task Closes_and_forgets_a_tab_whose_setup_failed()
    {
        var fake = await Fake.StartAsync(BrowserName.Firefox);
        FakePages.WithPages(fake);
        var surface = await fake.StartedAsync(new BidiOptions { Browser = BrowserName.Firefox });
        var first = surface.OpenTabs()[0];
        await first.Mouse.MoveAsync(10, 10);
        RefuseSetup(fake, context => context != first.Context);

        var failure = await Assert.ThrowsAsync<EngineException>(() => surface.OpenTabAsync(Fake.Operation()));
        Assert.Equal("ENGINE_FAILURE", failure.Code);
        Assert.Equal([first.Context], surface.OpenTabs().Select(tab => tab.Context));
        Assert.Equal(
            ["tab3"],
            fake.Calls("browsingContext.close").Select(each => each.Params.GetProperty("context").GetString())
        );
        Assert.Equal(["tab-1"], (await surface.ListScreensAsync(Fake.Operation())).Select(screen => screen.Id));
        Assert.Equal(first.Context, surface.ShownTab()!.Context);
        await surface.DisposeAsync(Fake.Cleanup);
    }

    [Fact]
    public async Task Leaves_no_first_tab_behind_a_navigation_whose_tab_could_not_be_set_up_so_the_next_one_opens_it()
    {
        var fake = await Fake.StartAsync(BrowserName.Firefox);
        FakePages.WithPages(fake);
        var surface = await fake.StartedAsync(new BidiOptions { Browser = BrowserName.Firefox });
        await surface.OpenTabs()[0].Mouse.MoveAsync(10, 10);
        await surface.CloseScreenAsync(OperationContext.FirstScreen, Fake.Operation());
        RefuseSetup(fake, _ => true);

        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            surface.NavigateAsync(
                "http://app/next",
                ReadinessState.Complete,
                Fake.Operation(5_000, OperationContext.FirstScreen),
                "navigation"
            )
        );
        Assert.Contains("navigation failed", failure.Message, StringComparison.Ordinal);
        Assert.Empty(surface.OpenTabs());
        Assert.Empty(fake.Calls("browsingContext.navigate"));
        var observe = await Assert.ThrowsAsync<EngineException>(() =>
            surface.ObserveAsync(null, Fake.Operation(5_000, OperationContext.FirstScreen))
        );
        Assert.Equal("INVALID_STATE", observe.Code);

        fake.Unanswer("input.performActions");
        await surface.NavigateAsync(
            "http://app/next",
            ReadinessState.Complete,
            Fake.Operation(5_000, OperationContext.FirstScreen),
            "navigation"
        );
        var screens = await surface.ListScreensAsync(Fake.Operation());
        var only = Assert.Single(screens);
        Assert.True(only.Active);
        Assert.True(only.First);
        await surface.DisposeAsync(Fake.Cleanup);
    }
}
