// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.RegularExpressions;
using E2E.Electron.Tests.IntegrationLaunch;
using E2E.Electron.Tests.Support;
using static E2E.Electron.Tests.IntegrationLaunch.LaunchTestHelpers;
using Core = E2E;

namespace E2E.Electron.Tests.History;

/// <summary>Upstream's <c>describe('screen.back()')</c> of <c>packages/electron/tests/integration/history.test.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class ScreenBackTests
{
    [Fact]
    public async Task Goes_back_and_waits_for_the_previous_page_to_finish_loading_before_back_returns()
    {
        await using var app = await PublicApp.LaunchAsync(SlowFirstPage(1500));
        await app.App.OpenAsync();
        await app.ScreenEvaluateAsync<object>("() => { location.assign('/b'); }");
        await WaitForUrlAsync(app, @"/b\z");

        await app.Screen.BackAsync(Within(10_000));

        Assert.Matches(@"/a\z", await UrlAsync(app));
        Assert.Equal("complete", await app.ScreenEvaluateAsync<string>("() => document.readyState"));
    }

    [Fact]
    public async Task Fails_back_when_there_is_no_previous_page_and_reports_that_a_back_that_times_out_while_a_page_loads_may_have_happened()
    {
        await using var app = await PublicApp.LaunchAsync(SlowFirstPage(5000));
        await app.App.OpenAsync();

        var none = await FailureOfAsync(() => app.Screen.BackAsync(Within(1500)));
        Assert.Contains("the window has no page to go back to", none?.Message);

        await app.ScreenEvaluateAsync<object>("() => { location.assign('/b'); }");
        await WaitForUrlAsync(app, @"/b\z");

        var late = await FailureOfAsync(() => app.Screen.BackAsync(Within(1500)));
        Assert.Contains("its input may have reached the app", late?.Message);
        Assert.Matches(@"/a\z", await UrlAsync(app));
    }

    [Fact]
    public async Task Goes_back_to_the_previous_page_while_a_frame_of_the_current_page_keeps_navigating()
    {
        await using var app = await PublicApp.LaunchAsync(
            """
            app.on('web-contents-created', (_event, contents) => {
              contents.on('did-navigate', (_navigation, url) => console.log('page went to ' + url));
              contents.on('did-navigate-in-page', (_navigation, url, isMainFrame) => {
                if (!isMainFrame) console.log('frame went to ' + url);
              });
            });
            const server = require('node:http').createServer((request, response) => {
              const send = (html) => { response.writeHead(200, { 'Content-Type': 'text/html', 'Cache-Control': 'no-store' }); response.end(html); };
              if (request.url === '/b') return send('<title>B</title><iframe src="/frame"></iframe>');
              if (request.url === '/frame') return send('<script>let n = 0; setInterval(() => location.replace("#" + (n += 1)), 20);</script>');
              setTimeout(() => send('<title>A</title><h1>A</h1>'), 1000);
            });
            server.listen(0, '127.0.0.1', () => app.whenReady().then(() => new BrowserWindow({ show: false }).loadURL('http://127.0.0.1:' + server.address().port + '/a')));
            """
        );
        await app.App.OpenAsync();
        await app.ScreenEvaluateAsync<object>("() => { location.assign('/b'); }");
        await WaitForUrlAsync(app, @"/b\z");
        await DomReads.PollUntilAsync(
            async () => string.Join(',', await FrameUrlsAsync(app)),
            urls => Regex.IsMatch(urls, @"/frame#\d+\z")
        );
        var during = app.App.Logs.Watch();

        await app.Screen.BackAsync(Within(10_000));

        Assert.Matches(@"/a\z", await UrlAsync(app));
        Assert.Equal("A", await app.Screen.TitleAsync());

        await DomReads.PollUntilAsync(
            async () => (await during.SnapshotAsync()).Select(entry => entry.Text).ToList(),
            texts => texts.Any(text => Regex.IsMatch(text, @"page went to .*/a\z"))
        );
        var lines = (await during.SnapshotAsync()).Select(entry => entry.Text).ToList();
        var arrived = lines.FindIndex(text => Regex.IsMatch(text, @"page went to .*/a\z"));

        Assert.Contains(lines.Take(arrived), text => Regex.IsMatch(text, @"frame went to .*/frame#\d+\z"));
    }

    [Fact]
    public async Task Goes_back_through_a_pushState_entry_and_the_page_shows_it_when_back_returns()
    {
        const string page = """
            <title>Steps</title><h1>one</h1><script>
              history.pushState({ step: 'two' }, '');
              document.querySelector('h1').textContent = 'two';
              addEventListener('popstate', (event) => { document.querySelector('h1').textContent = event.state?.step ?? 'one'; });
            </script>
            """;
        await using var app = await PublicApp.LaunchAsync(OneWindow(page));
        await app.App.OpenAsync();

        var busy = app.ScreenEvaluateAsync<object>(
            "() => { const until = Date.now() + 300; while (Date.now() < until); }"
        );
        await app.Screen.BackAsync();

        Assert.Equal("one", await app.Screen.GetByRole("heading").TextContentAsync());

        // Upstream's `.catch(() => undefined)`: the outcome of the busy call is not the test's concern.
        await FailureOfAsync(() => busy);
    }

    [Fact]
    public async Task Goes_back_through_a_history_entry_that_a_frame_made()
    {
        await using var app = await PublicApp.LaunchAsync(
            "app.whenReady().then(() => new BrowserWindow({ show: false }).loadFile(require('node:path').join(__dirname, 'outer.html')));",
            files: new Dictionary<string, string>
            {
                ["outer.html"] = "<title>Outer</title><iframe src=\"inner.html\"></iframe>",
                ["inner.html"] = "<title>Inner</title><h1>Inner</h1>",
            }
        );
        await app.App.OpenAsync();
        await FrameLoadedAsync(app, @"inner\.html\z", "inner.html");

        await InFrameAsync(app, "inner.html", "location.hash = \"two\"");
        await DomReads.PollUntilAsync(
            async () => string.Join(',', await FrameUrlsAsync(app)),
            urls => Regex.IsMatch(urls, @"inner\.html#two\z")
        );

        await app.Screen.BackAsync();

        Assert.Matches(@"inner\.html\z", string.Join(',', await FrameUrlsAsync(app)));
    }

    [Fact]
    public async Task Goes_back_through_a_history_entry_that_a_cross_site_frame_made()
    {
        await using var app = await PublicApp.LaunchAsync(
            Servers(
                "<title>Outer</title><iframe src=\"http://localhost:{port}/inner\"></iframe>",
                "<title>Inner</title><h1>Inner</h1>"
            )
        );
        await app.App.OpenAsync();
        await FrameLoadedAsync(app, @"^http://localhost:\d+/inner\z", "/inner");

        await InFrameAsync(app, "/inner", "location.hash = \"two\"");
        await DomReads.PollUntilAsync(
            async () => string.Join(',', await FrameUrlsAsync(app)),
            urls => Regex.IsMatch(urls, @"/inner#two\z")
        );

        await app.Screen.BackAsync();

        Assert.Matches(@"/inner\z", string.Join(',', await FrameUrlsAsync(app)));
        Assert.Equal("Outer", await app.Screen.TitleAsync());

        await InFrameAsync(
            app,
            "/inner",
            "document.title = \"Renamed\"; history.pushState({ step: \"two\" }, \"\"); history.state.step"
        );
        await app.Screen.BackAsync();

        Assert.Equal(JsonValueKind.Null, (await InFrameAsync(app, "/inner", "history.state")).ValueKind);
    }

    [Fact]
    public async Task Goes_back_to_the_document_a_cross_site_frame_showed_before()
    {
        await using var app = await PublicApp.LaunchAsync(
            Servers(
                "<title>Outer</title><iframe src=\"http://localhost:{port}/inner\"></iframe>",
                "<title>{path}</title><h1>{path}</h1>"
            )
        );
        await app.App.OpenAsync();
        await FrameLoadedAsync(app, @"^http://localhost:\d+/inner\z", "/inner");

        await app.ScreenEvaluateAsync<object>(
            "() => { const frame = document.querySelector('iframe'); if (frame !== null) { frame.src += '2'; } }"
        );
        await DomReads.PollUntilAsync(
            async () => string.Join(',', await FrameUrlsAsync(app)),
            urls => Regex.IsMatch(urls, @"/inner2\z")
        );

        await app.Screen.BackAsync();

        Assert.Matches(@"/inner\z", string.Join(',', await FrameUrlsAsync(app)));
        Assert.Equal("Outer", await app.Screen.TitleAsync());
    }

    [Fact]
    public async Task Goes_back_through_a_history_entry_that_a_cross_site_frame_inside_another_frame_made()
    {
        await using var app = await PublicApp.LaunchAsync(
            Servers(
                "<title>Outer</title><iframe src=\"http://localhost:{port}/middle\"></iframe>",
                "<title>Middle</title><iframe src=\"http://127.0.0.1:{port}/deep\"></iframe>",
                "<title>Deep</title><h1>Deep</h1>"
            )
        );
        await app.App.OpenAsync();
        await FrameLoadedAsync(app, @"/deep\z", "/deep");

        await InFrameAsync(app, "/deep", "location.hash = \"two\"");
        await DomReads.PollUntilAsync(
            async () => string.Join(' ', await FrameUrlsAsync(app)),
            urls => Regex.IsMatch(urls, @"/deep#two\z")
        );

        await app.Screen.BackAsync();

        Assert.Matches(@"/middle http://127\.0\.0\.1:\d+/deep\z", string.Join(' ', await FrameUrlsAsync(app)));
        Assert.Equal("Outer", await app.Screen.TitleAsync());
    }

    [Fact]
    public async Task Goes_back_through_the_entries_that_a_same_site_frame_inside_a_cross_site_frame_made()
    {
        await using var app = await PublicApp.LaunchAsync(
            Servers(
                "<title>Outer</title><iframe src=\"http://localhost:{port}/middle\"></iframe>",
                "<title>Middle</title><iframe src=\"http://localhost:{port}/deep\"></iframe>",
                "<title>{path}</title><h1>{path}</h1>"
            )
        );
        await app.App.OpenAsync();
        await FrameLoadedAsync(app, @"/deep\z", "/deep");

        await InFrameAsync(app, "/middle", "document.querySelector(\"iframe\").src += \"2\"");
        await FrameLoadedAsync(app, @"/deep2\z", "/deep2");
        await InFrameAsync(app, "/deep2", "location.hash = \"two\"");
        await DomReads.PollUntilAsync(
            async () => string.Join(' ', await FrameUrlsAsync(app)),
            urls => Regex.IsMatch(urls, @"/deep2#two\z")
        );

        await app.Screen.BackAsync();
        Assert.Matches(@"/middle http://localhost:\d+/deep2\z", string.Join(' ', await FrameUrlsAsync(app)));

        await app.Screen.BackAsync();
        Assert.Matches(@"/middle http://localhost:\d+/deep\z", string.Join(' ', await FrameUrlsAsync(app)));
        Assert.Equal("Outer", await app.Screen.TitleAsync());
    }

    /// <summary>
    /// A window on a page that holds its load on an image the server answers after <paramref name="imageMs"/>, every time it is asked. Upstream's
    /// <c>slowFirstPage</c>.
    /// </summary>
    private static string SlowFirstPage(int imageMs) =>
        $$"""
            const server = require('node:http').createServer((request, response) => {
              if (request.url === '/slow.svg') {
                setTimeout(() => { response.writeHead(200, { 'Content-Type': 'image/svg+xml', 'Cache-Control': 'no-store' }); response.end('<svg xmlns="http://www.w3.org/2000/svg" width="1" height="1"/>'); }, {{imageMs}});
                return;
              }
              response.writeHead(200, { 'Content-Type': 'text/html', 'Cache-Control': 'no-store' });
              response.end(request.url === '/b' ? '<title>B</title><h1>B</h1>' : '<title>A</title><h1>A</h1><img src="/slow.svg">');
            });
            server.listen(0, '127.0.0.1', () => app.whenReady().then(() => new BrowserWindow({ show: false }).loadURL('http://127.0.0.1:' + server.address().port + '/a')));
            """;

    /// <summary>
    /// One server per page, each on its own port; <c>{port}</c> in a page is the port of the server of the page after it, and <c>{path}</c> the
    /// path asked for. The window loads the first one. Upstream's <c>servers</c>.
    /// </summary>
    private static string Servers(params string[] pages) =>
        $$"""
            const http = require('node:http');
            const pages = {{JsonSerializer.Serialize(pages)}};
            const start = (index, port) => {
              if (index < 0) return app.whenReady().then(() => new BrowserWindow({ show: false }).loadURL('http://127.0.0.1:' + port + '/'));
              const server = http.createServer((request, response) => {
                response.writeHead(200, { 'Content-Type': 'text/html', 'Cache-Control': 'no-store' });
                response.end(pages[index].replaceAll('{port}', String(port)).replaceAll('{path}', request.url));
              });
              server.listen(0, '127.0.0.1', () => start(index - 1, server.address().port));
            };
            start(pages.length - 1, 0);
            """;

    /// <summary>Upstream's <c>oneWindow</c> of <c>integration/app.ts</c>.</summary>
    private static string OneWindow(string html) =>
        $"app.whenReady().then(() => new BrowserWindow({{ show: false }}).loadURL({PublicApp.Literal(PublicApp.DataUrl(html))}));";

    /// <summary>The frames after the main one, in the app's first window. Upstream's <c>frameUrls</c>.</summary>
    private static async Task<string[]> FrameUrlsAsync(PublicApp app) =>
        await app.EvaluateAsync<string[]>(
            "({ BrowserWindow }) => BrowserWindow.getAllWindows()[0]?.webContents.mainFrame.framesInSubtree.slice(1).map((frame) => frame.url) ?? []"
        ) ?? [];

    /// <summary>
    /// Runs <paramref name="script"/> in the frame of the app's first window whose URL ends with <paramref name="suffix"/>, and returns its value.
    /// A missing frame reads as a string, so it never passes for a <c>null</c> value, as upstream's <c>undefined</c> does not. Upstream's
    /// <c>inFrame</c>.
    /// </summary>
    private static Task<JsonElement> InFrameAsync(PublicApp app, string suffix, string script) =>
        app.EvaluateAsync<JsonElement>(
            "async ({ BrowserWindow }, arg) => { const frame = BrowserWindow.getAllWindows()[0]?.webContents.mainFrame.framesInSubtree.find((each) => each.url.endsWith(arg.suffix)); return frame === undefined ? 'no frame' : await frame.executeJavaScript(arg.script); }",
            new Dictionary<string, string> { ["suffix"] = suffix, ["script"] = script }
        );

    /// <summary>
    /// Waits until the window's frames read as <paramref name="urls"/> and the frame whose URL ends with <paramref name="suffix"/> loaded its
    /// document: until then, a navigation of the frame replaces its history entry instead of adding one. A cross-site frame starts a renderer of
    /// its own, which a busy runner can take seconds to start. Upstream's <c>frameLoaded</c>.
    /// </summary>
    private static async Task FrameLoadedAsync(PublicApp app, string urls, string suffix) =>
        await DomReads.PollUntilAsync(
            async () =>
                (
                    Urls: string.Join(' ', await FrameUrlsAsync(app)),
                    State: (await InFrameAsync(app, suffix, "document.readyState")).ToString()
                ),
            seen => Regex.IsMatch(seen.Urls, urls) && seen.State == "complete",
            timeoutMs: 15_000
        );

    private static Core.ActionOptions Within(int timeoutMs) => new() { Timeout = TimeSpan.FromMilliseconds(timeoutMs) };

    private static Task<string> UrlAsync(PublicApp app) => app.Screen.Members<ElectronScreenMembers>().UrlAsync();

    private static Task WaitForUrlAsync(PublicApp app, string pattern) =>
        app.Screen.Members<ElectronScreenMembers>().WaitForUrlAsync(new Regex(pattern));

    [Fact]
    public async Task Fails_reload_and_back_when_the_page_they_load_does_not_arrive()
    {
        await using var app = await PublicApp.LaunchAsync(
            """
            let dropping = false;
            const server = require('node:http').createServer((request, response) => {
              if (request.url === '/drop') dropping = true;
              if (dropping && request.url !== '/drop') return request.socket.destroy();
              response.writeHead(200, { 'Content-Type': 'text/html', 'Cache-Control': 'no-store' });
              response.end('<title>' + request.url + '</title><h1>' + request.url + '</h1>');
            });
            server.listen(0, '127.0.0.1', () => app.whenReady().then(() => new BrowserWindow({ show: false }).loadURL('http://127.0.0.1:' + server.address().port + '/a')));
            """
        );
        await app.App.OpenAsync();
        await app.ScreenEvaluateAsync<object>("() => { location.assign('/b'); }");
        await WaitForUrlAsync(app, @"/b\z");
        await app.ScreenEvaluateAsync<object>("async () => { await fetch('/drop'); }");

        var reload = await Assert.ThrowsAnyAsync<E2EException>(() =>
            app.Screen.Members<ElectronScreenMembers>().ReloadAsync(Within(10_000))
        );
        Assert.Equal("ACTION_FAILED", reload.Code);
        Assert.Matches(@"navigation failed: .*/b\z", reload.Message);
        Assert.Equal("chrome-error://chromewebdata/", await UrlAsync(app));
        var back = await Assert.ThrowsAnyAsync<E2EException>(() => app.Screen.BackAsync(Within(10_000)));
        Assert.Equal("ACTION_FAILED", back.Code);
        Assert.Matches(@"navigation failed: .*/a\z", back.Message);
    }
}
