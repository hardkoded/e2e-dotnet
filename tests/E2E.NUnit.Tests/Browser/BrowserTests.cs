// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E;
using E2E.Engine;

namespace E2E.NUnit.Tests.Browser;

/// <summary>
/// The tests of upstream's <c>apps/testbed/tests/browser.e2e.ts</c> outside its <c>browser fixture</c>
/// <c>describe</c>, against the playground's <c>/browser</c> page.
/// </summary>
public sealed class BrowserTests : E2ETest
{
    private static readonly E2EConfig FixtureConfig = E2EConfig.Parse(
        """{ "cache": { "mode": "off" } }""",
        AppContext.BaseDirectory,
        _ => null
    );

    protected override E2EConfig Config => FixtureConfig;

    protected override string? BaseUrl => E2E.Playground.Testbed.Url;

    [Test]
    public async Task Emulated_media_reaches_the_pages_own_media_rules_from_the_first_paint_on()
    {
        await WebContext.EmulateMediaAsync(new WebMedia { ColorScheme = WebColorScheme.Dark });
        await Screen.NavigateAsync("/browser");
        await Expect.That(Screen.GetByLabel("Media")).ToHaveTextAsync("dark, full motion");
        await WebContext.EmulateMediaAsync(new WebMedia { ReducedMotion = WebReducedMotion.Reduce });
        await Expect.That(Screen.GetByLabel("Media")).ToHaveTextAsync("dark, reduced motion");
        await App.RestartAsync();
        await Screen.NavigateAsync("/browser");
        await Expect.That(Screen.GetByLabel("Media")).ToHaveTextAsync("dark, reduced motion");
        await WebContext.EmulateMediaAsync(
            new WebMedia { ColorScheme = WebColorScheme.Light, ReducedMotion = WebReducedMotion.NoPreference }
        );
        await Expect.That(Screen.GetByLabel("Media")).ToHaveTextAsync("light, full motion");
    }

    [Test]
    public async Task Offline_fails_the_pages_requests_and_navigations_until_the_test_goes_back_online()
    {
        await Screen.NavigateAsync("/browser");
        await Expect.That(Screen.GetByLabel("Network")).ToHaveTextAsync("online");
        await WebContext.SetNetworkAsync(WebNetworkState.Offline);
        await Expect.That(Screen.GetByLabel("Network")).ToHaveTextAsync("offline");
        await Screen.GetByRole("button", "Ping").TapAsync();
        await Expect.That(Screen.GetByLabel("Ping")).ToHaveTextAsync("no answer");
        var failure = await Assert.ThrowsAsync<TestException>(() => WebContext.ReloadAsync());
        Assert.That(failure!.Code, Is.EqualTo("ACTION_FAILED"));
        await WebContext.SetNetworkAsync(WebNetworkState.Online);
        await Screen.NavigateAsync("/browser");
        await Expect.That(Screen.GetByLabel("Network")).ToHaveTextAsync("online");
        await Screen.GetByRole("button", "Ping").TapAsync();
        await Expect.That(Screen.GetByLabel("Ping")).ToHaveTextAsync("answered");
    }

    [Test]
    public void The_browser_names_its_engine_and_reports_a_version_before_any_page_opens()
    {
        Assert.That(
            new[] { BrowserName.Chromium, BrowserName.Firefox, BrowserName.Webkit },
            Does.Contain(WebContext.Metadata.Browser)
        );
        Assert.That(WebContext.Metadata.Version, Does.Match(@"^\d+(\.\d+)*\z"));
    }

    [Test]
    public void A_test_skips_on_the_browsers_it_does_not_cover()
    {
        if (WebContext.Metadata.Browser != BrowserName.Chromium)
        {
            Assert.Ignore("covers Chromium only");
        }

        Assert.That(WebContext.Metadata.Browser, Is.EqualTo(BrowserName.Chromium));
    }

    private static async Task<List<string>> TextsAsync(LogStream<LogEntry> logs) =>
        [.. (await logs.SnapshotAsync()).Select(entry => entry.Text)];

    [Test]
    public async Task App_logs_and_app_errors_hold_nothing_before_app_open_and_a_context_create_context_keeps_its_own()
    {
        Assert.That(await App.Logs.SnapshotAsync(), Is.Empty);
        Assert.That(await App.Errors.SnapshotAsync(), Is.Empty);

        await Screen.NavigateAsync("/browser");
        await ((WindowScreen)Screen)
            .Members<WebScreenMembers>()
            .EvaluateAsync<object>("() => { console.log('default context'); return null; }");
        await Expect.Poll(async () => await TextsAsync(App.Logs)).ToEqualAsync(new List<string> { "default context" });

        var other = await Context.Context!.CreateAsync(new ContextOptions { Name = "other" });
        Assert.That(await other.App.Logs.SnapshotAsync(), Is.Empty);
        var otherScreen = ((WindowContext)other).Screen;
        await otherScreen.NavigateAsync("/browser");
        await otherScreen
            .Members<WebScreenMembers>()
            .EvaluateAsync<object>("() => { console.log('other context'); return null; }");

        await Expect
            .Poll(async () => await TextsAsync(other.App.Logs))
            .ToEqualAsync(new List<string> { "other context" });
        Assert.That(await TextsAsync(App.Logs), Is.EqualTo(new List<string> { "default context" }));
        await other.CloseAsync();
    }
}
