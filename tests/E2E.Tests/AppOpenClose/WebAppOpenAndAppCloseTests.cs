// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Net;
using System.Text;
using E2E.Engine;

namespace E2E.Tests.AppOpenClose;

/// <summary>
/// Upstream's <c>describe('app.open() and app.close() on web')</c> of <c>app-open-close.test.ts</c> (tester-army/e2e#2903). The port has no
/// <c>app.close()</c> yet, so the tests that close the app are not ported (see the pull request).
/// </summary>
public sealed class WebAppOpenAndAppCloseTests : IAsyncLifetime
{
    private readonly HttpListener _listener = new();
    private string _url = "";

    public Task InitializeAsync()
    {
        for (var port = 20_000 + Random.Shared.Next(20_000); ; port++)
        {
            _url = $"http://127.0.0.1:{port}";
            _listener.Prefixes.Clear();
            _listener.Prefixes.Add(_url + "/");
            try
            {
                _listener.Start();
                break;
            }
            catch (HttpListenerException)
            {
                // The port is taken; try the next one.
                continue;
            }
        }

        _ = Task.Run(async () =>
        {
            while (_listener.IsListening)
            {
                HttpListenerContext request;
                try
                {
                    request = await _listener.GetContextAsync();
                }
                catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException)
                {
                    return;
                }

                var body = Encoding.UTF8.GetBytes(
                    request.Request.Url!.AbsolutePath == "/"
                        ? "<title>Page /</title><h1 class=\"home\">Hello</h1>"
                        : "<title>Page other</title><h1 class=\"popup\">Hello</h1>"
                );
                request.Response.ContentType = "text/html";
                await request.Response.OutputStream.WriteAsync(body);
                request.Response.Close();
            }
        });
        return Task.CompletedTask;
    }

    public Task DisposeAsync()
    {
        _listener.Close();
        return Task.CompletedTask;
    }

    private Task<Context> LaunchWebAsync() =>
        Launch.LaunchAsync(
            new WebEngine(new WebEngineOptions { Headless = true }),
            new LaunchOptions { App = new LaunchApp { Url = _url } }
        );

    [Fact]
    public async Task Requires_an_open_app_before_adding_a_tab_and_revives_the_first_tab_beside_a_popup()
    {
        var context = await LaunchWebAsync();
        try
        {
            var web = Assert.IsType<WebContext>(context);
            var (screen, app) = (web.Screen, web.App);
            var closedReads = new Func<Task>[]
            {
                () => screen.TitleAsync(),
                () => screen.Members<WebScreenMembers>().UrlAsync(),
            };
            foreach (var read in closedReads)
            {
                Assert.Equal("APP_NOT_OPEN", (await Assert.ThrowsAsync<TestException>(read)).Code);
            }

            var refused = await Assert.ThrowsAsync<TestException>(() => web.NewScreenAsync("/n"));
            Assert.Equal("APP_NOT_OPEN", refused.Code);
            Assert.Empty(await web.ScreensAsync());
            await app.OpenAsync();
            await screen.CloseAsync();
            refused = await Assert.ThrowsAsync<TestException>(() => web.NewScreenAsync("/n"));
            Assert.Equal("APP_NOT_OPEN", refused.Code);
            Assert.Empty(await web.ScreensAsync());
            await app.OpenAsync();
            var popup = await web.NewScreenAsync("/popup");
            await screen.CloseAsync();
            await app.OpenAsync();
            Assert.Equal($"{_url}/", await screen.Members<WebScreenMembers>().UrlAsync());
            await screen.CloseAsync();
            await screen.NavigateAsync("/orders");
            Assert.Equal($"{_url}/orders", await screen.Members<WebScreenMembers>().UrlAsync());
            Assert.Equal($"{_url}/popup", await popup.Members<WebScreenMembers>().UrlAsync());
            Assert.Equal(2, (await web.ScreensAsync()).Count);
            await app.OpenAsync(new AppOpenOptions { Restart = true });
            Assert.Single(await web.ScreensAsync());
            Assert.Equal($"{_url}/", await screen.Members<WebScreenMembers>().UrlAsync());
        }
        finally
        {
            await context.CloseAsync();
        }
    }

    [Fact]
    public async Task Evaluates_locator_class_assertions_in_the_tab_or_context_that_created_the_locator()
    {
        var context = await LaunchWebAsync();
        WebContext? other = null;
        try
        {
            var web = Assert.IsType<WebContext>(context);
            await web.App.OpenAsync();
            var popup = await web.NewScreenAsync("/popup");
            // The second context is made beside the first, on the same worker (upstream's second `launch(browser)` on the prepared browser).
            other = Assert.IsType<WebContext>(await web.CreateAsync(new ContextOptions()));
            await other.App.OpenAsync();
            await Expect.That(web).ToHaveClassAsync(web.Screen.GetByRole("heading"), "home");
            await Expect.That(web).ToHaveClassAsync(popup.GetByRole("heading"), "popup");
            await Expect.That(other).ToHaveClassAsync(other.Screen.GetByRole("heading"), "home");
        }
        finally
        {
            if (other is not null)
            {
                await other.CloseAsync();
            }
            await context.CloseAsync();
        }
    }
}
