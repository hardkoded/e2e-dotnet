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
/// upstream's <c>runProject</c> (the port has no project runner). Not ported: "serializes overlapping opens and first-screen navigations", which needs
/// the web engine's lifecycle queue and an <c>app.open()</c> that keeps a running page.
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
    public async Task Arms_automatic_video_without_opening_the_app_including_after_storage_clear()
    {
        var root = Directory.CreateTempSubdirectory("e2e-app-open-video-").FullName;
        var results = Path.Combine(root, "results");
        try
        {
            var session = await E2ESession.StartAsync(
                new E2ESessionOptions
                {
                    EngineHandle = EngineHandleAdapter.ToHandle(new WebEngine()),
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
    public async Task Partial_Closes_every_tab_keeping_cookies_and_opens_it_again_on_the_same_screen()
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

            // Partial: upstream's it also checks that app.open() on a running app keeps the page and brings the first tab forward; the port's
            // app.open() navigates to the app URL, so that part waits for the follow-up issue named in the pull request.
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

    [Fact]
    public async Task Partial_Opens_a_fresh_tab_on_screen_navigate_after_app_close()
    {
        var context = await LaunchWebAsync();
        try
        {
            var web = Assert.IsType<WebContext>(context);
            await web.Screen.NavigateAsync("/a");
            await web.App.CloseAsync();
            await web.Screen.NavigateAsync("/b");
            Assert.Equal($"{_url}/b", await web.Screen.Members<WebScreenMembers>().UrlAsync());
            // Partial: the port has no screen.waitForURL, so the context's waitForURL stands in (see the pull request).
            await web.WaitForURLAsync("/b");
        }
        finally
        {
            await context.CloseAsync();
        }
    }
}
