// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E;
using E2E.Engine;
using static E2E.NUnit.Tests.Helpers;

namespace E2E.NUnit.Tests.Browser;

/// <summary>
/// The browser fixture against the playground's <c>/browser</c> page, ported from
/// upstream's <c>apps/testbed/tests/browser.e2e.ts</c>.
/// </summary>
public sealed class BrowserFixtureTests : E2ETest
{
    private static readonly E2EConfig FixtureConfig = E2EConfig.Parse(
        """{ "cache": { "mode": "off" } }""",
        AppContext.BaseDirectory,
        _ => null
    );

    protected override E2EConfig Config => FixtureConfig;

    protected override string? BaseUrl => E2E.Playground.Testbed.Url;

    [SetUp]
    public Task OpenBrowserPageAsync() => Screen.NavigateAsync("/browser");

    [Test]
    public async Task Navigation_verbs_and_the_URL_and_title_matchers()
    {
        await Expect.That(WebContext).ToHaveTitleAsync("Browser");

        await WebContext.GotoAsync("/about");
        await Expect.That(WebContext).ToHaveURLAsync("/about");
        await Expect.That(WebContext).ToHaveTitleAsync("About page");
        Assert.That(await WebContext.UrlAsync(), Does.Match("/about$"));
        Assert.That(await WebContext.TitleAsync(), Is.EqualTo("About page"));

        await WebContext.BackAsync();
        await Expect.That(WebContext).ToHaveURLAsync("/browser");
        await WebContext.ForwardAsync();
        await Expect.That(WebContext).ToHaveURLAsync(new Regex("about$"));
    }

    [Test]
    public async Task A_background_tab_keeps_its_own_screen_logs_and_screen_errors_read_without_showing_it_and_after_it_closes()
    {
        var second = await ((WindowContext)Context.Context!).NewScreenAsync();
        await second.NavigateAsync(
            Content(
                "<script>console.warn('second tab'); setTimeout(() => { throw new Error('second tab'); });</script>"
            )
        );

        await Expect
            .Poll(async () => (await second.Errors.SnapshotAsync()).Select(error => error.Message).ToList())
            .ToEqualAsync(new List<string> { "second tab" });
        Assert.That(
            (await second.Logs.SnapshotAsync()).Select(entry => entry.Text).ToList(),
            Is.EqualTo(new List<string> { "second tab" })
        );
        Assert.That(
            (await App.Logs.SnapshotAsync()).Select(entry => entry.Text).ToList(),
            Is.EqualTo(new List<string> { "second tab" })
        );
        Assert.That(await WebContext.Screen.Logs.SnapshotAsync(), Is.Empty);
        Assert.That(await WebContext.Screen.Errors.SnapshotAsync(), Is.Empty);
        await Expect.That(WebContext).ToHaveURLAsync("/browser");

        await second.CloseAsync();

        Assert.That(
            (await second.Logs.SnapshotAsync()).Select(entry => entry.Text).ToList(),
            Is.EqualTo(new List<string> { "second tab" })
        );
        Assert.That(
            (await second.Errors.SnapshotAsync()).Select(error => error.Message).ToList(),
            Is.EqualTo(new List<string> { "second tab" })
        );
    }

    [Test]
    public async Task A_negated_matcher_passes_on_the_first_read_that_sees_the_negation()
    {
        // Each save hides the banner and renames the page for 900 ms, then puts both back.
        await WebContext.GotoAsync(
            Content(
                """
                <title>Idle</title>
                <button onclick="setTimeout(() => { banner.hidden = true; document.title = 'Saving'; }, 200); setTimeout(() => { banner.hidden = false; document.title = 'Idle'; }, 1100)">Save</button>
                <p id="banner" role="status">All changes saved</p>
                """
            )
        );
        var banner = Screen.GetByRole("status");
        await Screen.GetByRole("button", "Save").TapAsync();
        await Expect.That(banner).Not.ToBeVisibleAsync();
        await Expect.That(banner).ToBeVisibleAsync();

        await Screen.GetByRole("button", "Save").TapAsync();
        await Expect.That(WebContext).Not.ToHaveTitleAsync("Idle");
        await Expect.That(WebContext).ToHaveTitleAsync("Idle");
    }

    [Test]
    public async Task WaitForURL_waits_out_a_delayed_navigation()
    {
        await Screen.GetByRole("button", "Go to about, soon").TapAsync();
        await WebContext.WaitForURLAsync("/about");
        await Expect.That(Screen.GetByRole("heading", "About")).ToBeVisibleAsync();
    }

    [Test]
    public async Task Reload_runs_the_page_again()
    {
        await Expect.That(Screen.GetByLabel("Loads")).ToHaveTextAsync("loads: 1");
        await WebContext.ReloadAsync();
        await Expect.That(Screen.GetByLabel("Loads")).ToHaveTextAsync("loads: 2");
    }

    [Test]
    public async Task An_init_script_runs_before_the_page_reads_it_from_the_next_load_on()
    {
        await Expect.That(Screen.GetByLabel("Random")).ToHaveTextAsync("random: unseeded");
        await WebContext.AddInitScriptAsync(
            WebInitScript.FromFunction("(value) => { Math.random = () => value; }"),
            0.5
        );
        await WebContext.ReloadAsync();
        await Expect.That(Screen.GetByLabel("Random")).ToHaveTextAsync("random: seeded");
    }

    [Test]
    [FailOnAppError]
    public async Task FailOnAppError_passes_a_test_whose_page_threw_nothing()
    {
        Assert.That(await App.Errors.SnapshotAsync(), Is.Empty);
    }

    [Test]
    [FailOnAppError]
    [Property("E2E.Fail", "the tab throws on purpose, and failOnAppError fails the test for it")]
    public async Task FailOnAppError_fails_a_test_whose_closed_tab_threw()
    {
        var second = await WebContext.NewScreenAsync();
        await second.NavigateAsync(
            Content("<script>setTimeout(() => { throw new Error('thrown on purpose'); });</script>")
        );
        await Expect.That(async () => Expect.That((await App.Errors.SnapshotAsync()).Count).ToBe(1)).ToPassAsync();
        await second.CloseAsync();
    }

    [Test]
    public async Task The_viewport_size_is_what_the_page_measures()
    {
        await WebContext.SetViewportAsync(500, 700);
        await Expect.That(Screen.GetByLabel("Viewport")).ToHaveTextAsync("500x700");
        await WebContext.SetViewportAsync(1024, 640);
        await Expect.That(Screen.GetByLabel("Viewport")).ToHaveTextAsync("1024x640");
    }

    [Test]
    public async Task Cookies_set_from_the_test_reach_the_page_and_read_back()
    {
        await Expect.That(Screen.GetByLabel("Cookies")).ToHaveTextAsync("no cookies");

        await WebContext.SetCookiesAsync([
            new BrowserCookie
            {
                Name = "theme",
                Value = "dark",
                Url = await WebContext.UrlAsync(),
            },
        ]);
        await WebContext.ReloadAsync();
        await Expect.That(Screen.GetByLabel("Cookies")).ToContainTextAsync("theme=dark");
        var theme = (await WebContext.CookiesAsync()).FirstOrDefault(cookie => cookie.Name == "theme");
        Assert.That(theme?.Value, Is.EqualTo("dark"));
    }

    [Test]
    public async Task Cookies_url_returns_only_the_cookies_a_request_to_the_URL_carries()
    {
        var hostname = new Uri(E2E.Playground.Testbed.Url).Host;
        var baseUrl = E2E.Playground.Testbed.Url;
        await WebContext.SetCookiesAsync([
            new BrowserCookie
            {
                Name = "everywhere",
                Value = "1",
                Url = baseUrl,
            },
            new BrowserCookie
            {
                Name = "scoped",
                Value = "1",
                Domain = hostname,
                Path = "/browser",
            },
            new BrowserCookie
            {
                Name = "elsewhere",
                Value = "1",
                Domain = "other.example",
                Path = "/",
            },
            new BrowserCookie
            {
                Name = "encrypted",
                Value = "1",
                Domain = "shop.example",
                Path = "/",
                Secure = true,
            },
            new BrowserCookie
            {
                Name = "shared",
                Value = "1",
                Domain = ".shop.example",
                Path = "/",
            },
        ]);

        async Task<string[]> Names(IReadOnlyList<string>? urls = null) =>
            (await WebContext.CookiesAsync(urls)).Select(cookie => cookie.Name).Order(StringComparer.Ordinal).ToArray();

        Assert.That(await Names([baseUrl]), Is.EqualTo(new[] { "everywhere" }));
        Assert.That(await Names(["/browser"]), Is.EqualTo(new[] { "everywhere", "scoped" }));
        Assert.That(await Names(["/browsers"]), Is.EqualTo(new[] { "everywhere" }));
        Assert.That(await Names(["http://shop.example/"]), Is.EqualTo(new[] { "shared" }));
        Assert.That(await Names(["https://shop.example/"]), Is.EqualTo(new[] { "encrypted", "shared" }));
        Assert.That(await Names(["http://api.shop.example/"]), Is.EqualTo(new[] { "shared" }));
        Assert.That(
            await Names(["http://other.example/", "/browser"]),
            Is.EqualTo(new[] { "elsewhere", "everywhere", "scoped" })
        );
        Assert.That(await Names(), Is.EqualTo(new[] { "elsewhere", "encrypted", "everywhere", "scoped", "shared" }));
    }

    [Test]
    public async Task App_logs_and_app_errors_read_the_console_and_uncaught_errors_and_watch_and_subscribe_what_arrives_after_it_across_a_restart()
    {
        await Screen.NavigateAsync(
            Content(
                """
                <script>
                console.log('ready');
                console.warn('slow');
                console.debug('details');
                setTimeout(() => { throw new TypeError('thrown'); });
                </script>
                """
            )
        );

        await Expect
            .Poll(async () =>
                (await App.Errors.SnapshotAsync()).Select(error => $"{error.Name}: {error.Message}").ToArray()
            )
            .ToMatchAsync(Is.EqualTo(new[] { "TypeError: thrown" }));
        Assert.That((await App.Errors.SnapshotAsync())[0].Stack, Does.Contain("TypeError: thrown"));

        var snapshot = await App.Logs.SnapshotAsync();
        Assert.That(
            snapshot.Select(entry => (entry.Level, entry.Text)).ToArray(),
            Is.EqualTo(
                new[]
                {
                    (E2E.AppLogLevel.Info, "ready"),
                    (E2E.AppLogLevel.Warning, "slow"),
                    (E2E.AppLogLevel.Debug, "details"),
                }
            )
        );
        Assert.That(snapshot[0].Location, Is.Not.Null);
        Assert.That(snapshot[0].Location!.Url, Does.Contain("/content?html="));
        Assert.That(snapshot[0].Location!.Line, Is.EqualTo(2));
        Assert.That(snapshot[0].Location!.Column, Is.EqualTo(9));

        var later = App.Logs.Watch();
        var delivered = new List<string>();
        using var subscription = later.Subscribe(entry => delivered.Add(entry.Text));
        await App.RestartAsync();
        await WebContext.EvaluateAsync<object>(
            """
            () => {
              console.log('after restart');
              return null;
            }
            """
        );

        await Expect
            .Poll(async () => (await later.SnapshotAsync()).Select(entry => entry.Text).ToArray())
            .ToMatchAsync(Is.EqualTo(new[] { "after restart" }));
        Assert.That(delivered, Is.EqualTo(new[] { "after restart" }));
        Assert.That(
            (await App.Logs.SnapshotAsync()).Select(entry => entry.Text).ToArray(),
            Is.EqualTo(new[] { "ready", "slow", "details", "after restart" })
        );
    }
}
