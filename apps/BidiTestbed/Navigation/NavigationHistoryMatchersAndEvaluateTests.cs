// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using BidiTestbed.E2ETests.Fixtures;
using BrowserName = E2E.Bidi.Install.BrowserName;

namespace BidiTestbed.E2ETests.Navigation;

/// <summary>Upstream's <c>describe('navigation, history, matchers, and evaluate')</c> of <c>apps/bidi-testbed/tests/navigation.e2e.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Bidi")]
public sealed class NavigationHistoryMatchersAndEvaluateTests : TestbedTest
{
    private sealed record Sum(int A, int B);

    [Fact]
    public async Task Reports_browser_metadata_and_navigates_with_goto_reload_back_and_forward()
    {
        Assert.Contains(BidiContext.Metadata.Browser, new[] { BrowserName.Chromium, BrowserName.Firefox });
        Assert.NotEmpty(BidiContext.Metadata.Version);

        await Screen.NavigateAsync("/navigation");
        await BidiContext.Expect.ToHaveTitleAsync("Navigation · start");
        await BidiContext.Expect.ToHaveUrlAsync("/navigation");
        var firstToken = await Screen.GetByRole("status", "Load token").TextContentAsync();

        await BidiContext.ReloadAsync();
        await Expect.Poll(() => Screen.GetByRole("status", "Load token").TextContentAsync()).Not.ToBeAsync(firstToken);

        await Screen.GetByRole("link", "Go to Alpha").TapAsync();
        await BidiContext.Expect.ToHaveUrlAsync("/navigation?step=alpha");
        await BidiContext.Expect.ToHaveTitleAsync("Navigation · alpha");

        await Screen.GetByRole("link", "Go to Beta").TapAsync();
        await BidiContext.Expect.ToHaveUrlAsync("/navigation?step=beta");

        await BidiContext.BackAsync();
        await BidiContext.Expect.ToHaveUrlAsync("/navigation?step=alpha");

        await BidiContext.ForwardAsync();
        await BidiContext.Expect.ToHaveUrlAsync("/navigation?step=beta");
    }

    [Fact]
    public async Task Supports_waitUntil_domcontentloaded_server_redirects_pushState_and_waitForURL()
    {
        await Screen.NavigateAsync("/navigation");

        await BidiContext.GotoAsync("/slow", new GotoOptions { WaitUntil = GotoWaitUntil.DomContentLoaded });
        Assert.False(await EvaluateAsync<bool>("() => window.__slowLoadDone"));
        await Expect.That(Screen.GetByRole("heading", "Slow Page")).ToBeVisibleAsync();
        await Expect.That(Screen.GetByRole("status", "Load state")).ToHaveTextAsync("loaded");

        await BidiContext.GotoAsync("/redirect");
        await BidiContext.Expect.ToHaveUrlAsync(new Regex(@"/navigation\?step=redirected&from=server$"));
        await Expect.That(Screen.GetByRole("status", "Navigation source")).ToHaveTextAsync("server");

        await Screen.GetByRole("button", "Push /navigation/spa/42").TapAsync();
        await BidiContext.Expect.ToHaveUrlAsync(
            "/navigation/spa/42?mode=preview",
            new BidiUrlExpectOptions { IgnoreCase = true }
        );
        await BidiContext.Expect.ToHaveTitleAsync("Navigation · SPA 42");

        await Screen.GetByRole("button", "Delayed redirect (200ms)").TapAsync();
        await BidiContext.WaitForUrlAsync("**/navigation?step=arrived*");
        await Expect.That(Screen.GetByRole("status", "Navigation step")).ToHaveTextAsync("arrived");
    }

    [Fact]
    public async Task Polls_toHaveTitle_toHaveClass_and_evaluates_sync_async_and_parameterized_scripts()
    {
        await Screen.NavigateAsync("/navigation");

        await Screen.GetByRole("button", "Update title").TapAsync();
        await BidiContext.Expect.ToHaveTitleAsync("Updated BiDi Title");
        Assert.Equal("Updated BiDi Title", await BidiContext.TitleAsync());

        var badge = Screen.GetByTestId("status-badge");
        await BidiContext.Expect.ToHaveClassAsync(badge, "badge idle");
        await Screen.GetByRole("button", "Activate badge").TapAsync();
        await BidiContext.Expect.ToHaveClassAsync(badge, "badge active ready");
        await BidiContext.Expect.ToHaveClassAsync(badge, new Regex("active"));
        await BidiContext.Expect.Not.ToHaveClassAsync(badge, new Regex("idle"));

        await Screen.GetByRole("button", "Remove class attribute").TapAsync();
        await BidiContext.Expect.Not.ToHaveClassAsync(badge, new Regex("badge"));

        var sum = await EvaluateAsync<int>("({ a, b }) => window.__bidiTest.add(a, b)", new Sum(19, 23));
        Assert.Equal(42, sum);

        var doubled = await EvaluateAsync<int>("(n) => window.__bidiTest.delayedDouble(n)", 21);
        Assert.Equal(42, doubled);
    }
}
