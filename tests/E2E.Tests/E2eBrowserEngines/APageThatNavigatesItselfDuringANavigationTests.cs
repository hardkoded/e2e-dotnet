// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Net;
using E2E.Engine;
using E2E.Tests.Helpers;
using Microsoft.Playwright;

namespace E2E.Tests.E2eBrowserEngines;

/// <summary>
/// Upstream's <c>describe.each(['chromium', 'firefox', 'webkit'])('a %s page that navigates itself during a navigation')</c> of
/// <c>packages/web/tests/integration/e2e-browser-engines.test.ts</c>. The port runs all three through Playwright; without its build a test
/// returns at once, as upstream's <c>it.skipIf(!ready)</c> skips it.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class APageThatNavigatesItselfDuringANavigationTests : IAsyncLifetime
{
    private TinySite _site = null!;
    private string _url = "";
    private string _own = "";
    private bool _answersAsked;
    private TaskCompletionSource? _gate;
    private TaskCompletionSource? _asked;

    public async Task InitializeAsync()
    {
        _site = await TinySite.StartAsync(HandleAsync);
        _url = _site.Url.TrimEnd('/');
    }

    public Task DisposeAsync()
    {
        _gate?.TrySetResult();
        _asked?.TrySetResult();
        _site.Dispose();
        return Task.CompletedTask;
    }

    private async Task HandleAsync(HttpListenerContext context)
    {
        var path = context.Request.Url!.AbsolutePath;
        if (path == "/gate")
        {
            var gate = _gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            await gate.Task;
            context.Response.Close();
            return;
        }

        if (path == "/tried")
        {
            if (_answersAsked)
            {
                _asked?.TrySetResult();
            }

            context.Response.Close();
            return;
        }

        context.Response.ContentType = "text/html; charset=utf-8";
        if (context.Request.UrlReferrer is not null)
        {
            await TinySite.RespondAsync(context, "<h1>Own</h1>");
            return;
        }

        if (_gate is { } held)
        {
            var asked = _asked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            held.TrySetResult();
            await asked.Task;
            await TinySite.RespondAsync(context, "<h1>Asked</h1>");
            return;
        }

        await TinySite.RespondAsync(
            context,
            $$"""
            <button>Go</button><script>
              fetch('/gate').catch(() => {}).then(() => {
                location.href = {{System.Text.Json.JsonSerializer.Serialize(_own)}};
                return navigator.locks.request('navigation reached the browser', () => {});
              }).then(() => fetch('/tried')).catch(() => {});
            </script>
            """
        );
    }

    private async Task<Context?> OpenAsync(BrowserName browser, string own, bool answersAsked)
    {
        if (browser != BrowserName.Chromium)
        {
            using var playwright = await Playwright.CreateAsync();
            if (!File.Exists((browser == BrowserName.Firefox ? playwright.Firefox : playwright.Webkit).ExecutablePath))
            {
                return null;
            }
        }

        _own = own;
        _answersAsked = answersAsked;
        var client = await Launch.LaunchAsync(
            WebEngine.Create(new WebEngineOptions { Headless = true, BrowserName = browser }),
            new LaunchOptions
            {
                App = new LaunchApp { Url = _url },
                Cwd = Directory.CreateTempSubdirectory("e2e-replaced-").FullName,
            }
        );
        try
        {
            await client.Screen.NavigateAsync("/page");
            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (_gate is null && DateTime.UtcNow < deadline)
            {
                await Task.Delay(20);
            }

            Assert.NotNull(_gate);
        }
        catch
        {
            await client.DisposeAsync();
            throw;
        }

        return client;
    }

    private static Task<string?> ShownAsync(Context client) =>
        ((WebContext)client).EvaluateAsync<string>("() => `${location.pathname} ${document.body.textContent}`");

    [Theory]
    [InlineData(BrowserName.Chromium)]
    public async Task Finishes_reload_when_the_clicked_page_loads_the_same_URL_itself(BrowserName browser)
    {
        await using var client = await OpenAsync(browser, "/page", answersAsked: false);
        await client!.Screen.GetByRole("button", "Go").ClickAsync();
        await client.Screen.Members<WebScreenMembers>().ReloadAsync();
        Assert.Equal("/page Own", await ShownAsync(client));
    }

    [Theory]
    [InlineData(BrowserName.Chromium, "/asked")]
    [InlineData(BrowserName.Chromium, "/asked?code=private")]
    [InlineData(BrowserName.Firefox, "/asked")]
    [InlineData(BrowserName.Firefox, "/asked?code=private")]
    public async Task Says_the_clicked_page_replaced_navigate(BrowserName browser, string target)
    {
        await using var client = await OpenAsync(browser, "/own?token=secret", answersAsked: false);
        if (client is null)
        {
            return;
        }

        await client.Screen.GetByRole("button", "Go").ClickAsync();
        var failure = await Assert.ThrowsAsync<TestException>(() => client.Screen.NavigateAsync(target));
        Assert.Equal("ACTION_FAILED", failure.Code);
        Assert.Equal(
            target == "/asked"
                ? $"navigation failed: net::ERR_ABORTED at {_url}/asked: the page replaced it with its own navigation to {_url}/own"
                : "navigation to /asked failed: net::ERR_ABORTED: the page replaced it with its own navigation",
            failure.Message
        );
    }

    [Theory]
    [InlineData(BrowserName.Firefox)]
    public async Task Says_where_the_clicked_page_went_when_it_replaces_reload(BrowserName browser)
    {
        await using var client = await OpenAsync(browser, "/own?token=secret", answersAsked: false);
        if (client is null)
        {
            return;
        }

        await client.Screen.GetByRole("button", "Go").ClickAsync();
        var failure = await Assert.ThrowsAsync<TestException>(() =>
            client.Screen.Members<WebScreenMembers>().ReloadAsync()
        );
        Assert.Equal("ACTION_FAILED", failure.Code);
        Assert.Equal(
            $"navigation failed: net::ERR_ABORTED at {_url}/page: the page replaced it with its own navigation to {_url}/own",
            failure.Message
        );
    }

    [Theory]
    [InlineData(BrowserName.Chromium, "/asked")]
    [InlineData(BrowserName.Chromium, "/page")]
    public async Task Finishes_a_navigation_when_a_page_nobody_clicked_navigates_elsewhere(
        BrowserName browser,
        string target
    )
    {
        await using var client = await OpenAsync(browser, "/own", answersAsked: true);
        if (target == "/page")
        {
            await client!.Screen.Members<WebScreenMembers>().ReloadAsync();
        }
        else
        {
            await client!.Screen.NavigateAsync(target);
        }

        Assert.Equal($"{target} Asked", await ShownAsync(client));
    }
}
