// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Net;
using System.Text;
using E2E.Engine;
using E2E.Reports;

namespace E2E.Tests.AppOpenClose;

/// <summary>
/// Upstream's <c>describe('app.open() and app.close() on web')</c> of <c>app-open-close.test.ts</c>. The video test runs one session instead of
/// upstream's <c>runProject</c> (the port has no project runner).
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
            new WebEngineAdapter(new WebEngineOptions { Headless = true }),
            new LaunchOptions { App = new LaunchApp { Url = _url } }
        );

    [Fact]
    public async Task Arms_automatic_video_without_opening_the_app_including_after_storage_clear()
    {
        var root = Directory.CreateTempSubdirectory("e2e-app-open-video-").FullName;
        var results = Path.Combine(root, "results");
        try
        {
            var session = await E2ESession.StartAsync(
                new E2ESessionOptions
                {
                    Definition = EngineDefinitions.Of(WebEngine.Create()),
                    HookApp = HookApps.At(_url),
                    BaseUrl = _url,
                    TestTitle = "closed while recording",
                    Video = new ResolvedRecording(RecordingMode.On, RecordingSource.Test),
                    ResultsDirectory = results,
                    ProjectRoot = results,
                    CacheEnabled = false,
                }
            );
            try
            {
                var app = session.App;
                var context = Assert.IsType<WebContext>(session.Context.Context);
                var screen = context.Screen;
                async Task AssertClosedAsync()
                {
                    foreach (
                        var read in new Func<Task>[]
                        {
                            () => screen.TitleAsync(),
                            () => screen.TreeAsync(),
                            () => context.NewScreenAsync(),
                        }
                    )
                    {
                        Assert.Equal("APP_NOT_OPEN", (await Assert.ThrowsAsync<TestException>(read)).Code);
                    }
                }

                await AssertClosedAsync();
                await app.OpenAsync();
                Assert.Equal("Page /", await screen.TitleAsync());
                await context.Storage.ClearAsync();
                await AssertClosedAsync();
                await app.OpenAsync();
                Assert.Equal("Page /", await screen.TitleAsync());
                session.Complete();
            }
            finally
            {
                await session.DisposeAsync();
            }

            var attempt = Assert.Single(Assert.Single(session.Report()!.Run.Results).Attempts);
            Assert.Equal(Reports.AttemptStatus.Passed, attempt.Status);
            Assert.Equal(Reports.AttemptCleanup.Complete, attempt.Cleanup);
            var videos = attempt.Artifacts.Where(artifact => artifact.Kind == ArtifactKind.Video).ToList();
            Assert.Equal(2, videos.Count);
            foreach (var video in videos)
            {
                var file = new FileInfo(Path.Combine(results, video.Path!));
                Assert.True(file.Exists && file.Length > 0, video.Path);
            }
        }
        finally
        {
            try
            {
                Directory.Delete(root, recursive: true);
            }
            catch (IOException ex)
            {
                // A recording the browser still flushes (Windows) must not hide the test's own result.
                System.Diagnostics.Debug.WriteLine(ex.Message);
            }
        }
    }

    [Fact]
    public async Task Serializes_overlapping_opens_and_first_screen_navigations()
    {
        var context = await LaunchWebAsync();
        try
        {
            var web = Assert.IsType<WebContext>(context);
            var (app, screen) = (web.App, web.Screen);
            await Task.WhenAll(app.OpenAsync(), app.OpenAsync());
            Assert.Single(await web.ScreensAsync());
            await app.CloseAsync();
            await Task.WhenAll(screen.NavigateAsync("/slow"), app.OpenAsync());
            Assert.Equal($"{_url}/slow", await screen.Members<WebScreenMembers>().UrlAsync());
            await web.Storage.ClearAsync();
            await Task.WhenAll(app.OpenAsync(), screen.NavigateAsync("/other"));
            Assert.Equal($"{_url}/other", await screen.Members<WebScreenMembers>().UrlAsync());
            await screen.NavigateAsync("about:blank");
            await app.OpenAsync();
            Assert.Equal("about:blank", await screen.Members<WebScreenMembers>().UrlAsync());
        }
        finally
        {
            await context.CloseAsync();
        }
    }

    [Fact]
    public async Task Opens_the_app_at_its_URL_closes_every_tab_keeping_cookies_and_opens_it_again_on_the_same_screen()
    {
        var context = await LaunchWebAsync();
        try
        {
            var web = Assert.IsType<WebContext>(context);
            Assert.Equal("APP_NOT_OPEN", (await Assert.ThrowsAsync<TestException>(() => web.Screen.TitleAsync())).Code);
            Assert.Equal(
                "APP_NOT_OPEN",
                (await Assert.ThrowsAsync<TestException>(() => web.Screen.Members<WebScreenMembers>().UrlAsync())).Code
            );
            await web.App.OpenAsync();
            Assert.Equal($"{_url}/", await web.Screen.Members<WebScreenMembers>().UrlAsync());
            await web.SetCookiesAsync([
                new BrowserCookie
                {
                    Name = "kept",
                    Value = "1",
                    Domain = "127.0.0.1",
                    Path = "/",
                },
            ]);
            await web.NewScreenAsync("/other");
            Assert.Equal(2, (await web.ScreensAsync()).Count);

            // A running app keeps the page and brings the first tab forward.
            await web.Screen.NavigateAsync("/elsewhere");
            var tabs = await web.ScreensAsync();
            await tabs[1].ActivateAsync();
            await web.App.OpenAsync();
            Assert.Equal(2, (await web.ScreensAsync()).Count);
            Assert.Equal($"{_url}/elsewhere", await web.Screen.Members<WebScreenMembers>().UrlAsync());
            Assert.True(await web.Screen.IsActiveAsync());

            var screen = web.Screen;
            await web.App.CloseAsync();
            Assert.Empty(await web.ScreensAsync());
            Assert.True(await screen.IsClosedAsync());
            Assert.Equal("APP_NOT_OPEN", (await Assert.ThrowsAsync<TestException>(() => screen.TitleAsync())).Code);
            Assert.Equal(
                "APP_NOT_OPEN",
                (await Assert.ThrowsAsync<TestException>(() => web.Screen.Members<WebScreenMembers>().UrlAsync())).Code
            );
            Assert.Equal(["kept"], (await web.CookiesAsync()).Select(cookie => cookie.Name));

            await web.App.OpenAsync();
            Assert.Single(await web.ScreensAsync());
            Assert.Same(screen, web.Screen);
            Assert.False(await screen.IsClosedAsync());
            Assert.Equal("Page /", await web.Screen.TitleAsync());

            // A restart opens the app again, keeping the cookies.
            await web.App.OpenAsync(new AppOpenOptions { Restart = true });
            Assert.Equal("Page /", await web.Screen.TitleAsync());
            Assert.Equal(["kept"], (await web.CookiesAsync()).Select(cookie => cookie.Name));
        }
        finally
        {
            await context.CloseAsync();
        }
    }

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
                () => screen.Members<WebScreenMembers>().WaitForURLAsync("/"),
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
        await using var browser = Launch.Prepare(
            new WebEngineAdapter(new WebEngineOptions { Headless = true }),
            new PrepareOptions { App = new LaunchApp { Url = _url } }
        );
        var context = await Launch.LaunchAsync(browser);
        WebContext? other = null;
        try
        {
            var web = Assert.IsType<WebContext>(context);
            await web.App.OpenAsync();
            var popup = await web.NewScreenAsync("/popup");
            // The second context is made beside the first, on the same worker (upstream's second `launch(browser)` on the prepared browser).
            other = Assert.IsType<WebContext>(await Launch.LaunchAsync(browser));
            await other.App.OpenAsync();
            await Expect.That(web.Screen.GetByRole("heading")).ToHaveClassAsync("home");
            await Expect.That(popup.GetByRole("heading")).ToHaveClassAsync("popup");
            await Expect.That(other.Screen.GetByRole("heading")).ToHaveClassAsync("home");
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

    [Fact]
    public async Task Opens_a_fresh_tab_on_screen_navigate_after_app_close()
    {
        var context = await LaunchWebAsync();
        try
        {
            var web = Assert.IsType<WebContext>(context);
            var screen = web.Screen.Members<WebScreenMembers>();
            await web.Screen.NavigateAsync("/a");
            await web.App.CloseAsync();
            await web.Screen.NavigateAsync("/b");
            Assert.Equal($"{_url}/b", await screen.UrlAsync());
            await screen.WaitForURLAsync("/b");
        }
        finally
        {
            await context.CloseAsync();
        }
    }
}
