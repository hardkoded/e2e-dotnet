// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using E2E.Engine;
using CdpConnection = E2E.Electron.Cdp.Connection;
using CdpSession = E2E.Electron.Cdp.Session;

namespace E2E.Electron.Tests.IntegrationLaunch;

/// <summary>Upstream's <c>describe('agent history navigation')</c> of <c>packages/electron/tests/integration/history.test.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class AgentHistoryNavigationTests : IAsyncDisposable
{
    private readonly LaunchApp _apps = new();

    public ValueTask DisposeAsync() => _apps.DisposeAsync();

    [Fact]
    public async Task Ends_once_the_window_shows_the_page_before_loaded()
    {
        var launched = _apps.AppWith(
            "app.whenReady().then(() => new BrowserWindow({ show: false }).loadFile(require('node:path').join(__dirname, 'a.html')));"
        );
        File.WriteAllText(Path.Combine(launched.Directory, "a.html"), "<title>A</title><h1>A</h1>");
        File.WriteAllText(Path.Combine(launched.Directory, "b.html"), "<title>B</title><h1>B</h1>");
        await launched.LaunchAsync();
        await launched.App.EvaluateAsync(
            "({ BrowserWindow }, file) => BrowserWindow.getAllWindows()[0]?.loadFile(file)",
            Path.Combine(launched.Directory, "b.html")
        );
        await DomReads.PollUntilAsync(
            () => Task.FromResult(launched.Windows.Require().Page.Url()),
            url => Regex.IsMatch(url, @"b\.html$")
        );
        var surface = SurfaceOver(launched);
        var operation = Operation(5000);
        await surface.BackAsync(operation);
        Assert.Matches(@"a\.html$", launched.Windows.Require().Page.Url());
        Assert.Matches(@"a\.html$", (await surface.ObserveAsync(operation, null)).Location);
    }

    [Fact]
    public async Task Ends_once_the_page_before_has_fired_its_load_event_not_as_its_document_commits()
    {
        // The page before holds its load on an image the server answers late, every time it is asked.
        var launched = _apps.AppWith(
            """
            const server = require('node:http').createServer((request, response) => {
              if (request.url === '/slow.svg') {
                setTimeout(() => { response.writeHead(200, { 'Content-Type': 'image/svg+xml', 'Cache-Control': 'no-store' }); response.end('<svg xmlns="http://www.w3.org/2000/svg" width="1" height="1"/>'); }, 1500);
                return;
              }
              response.writeHead(200, { 'Content-Type': 'text/html', 'Cache-Control': 'no-store' });
              response.end(request.url === '/b' ? '<title>B</title><h1>B</h1>' : '<title>A</title><h1>A</h1><img src="/slow.svg">');
            });
            server.listen(0, '127.0.0.1', () => app.whenReady().then(() => new BrowserWindow({ show: false }).loadURL('http://127.0.0.1:' + server.address().port + '/a')));
            """
        );
        await launched.LaunchAsync();
        var shown = launched.Windows.Require().Page;
        await shown.EvaluateInPageAsync("() => { location.href = \"/b\"; }", null);
        await DomReads.PollUntilAsync(() => Task.FromResult(shown.Url()), url => Regex.IsMatch(url, @"/b$"));
        var surface = SurfaceOver(launched);
        await surface.BackAsync(Operation(10_000));
        Assert.Matches(@"/a$", shown.Url());
        Assert.Equal("complete", DomReads.Text(await shown.EvaluateInPageAsync("() => document.readyState", null)));
    }

    [Fact]
    public async Task Says_the_back_may_have_happened_when_the_page_before_is_still_loading_as_the_step_runs_out_and_refuses_one_with_no_page_before()
    {
        // The page before holds its load on an image the server answers well after the step's timeout.
        var launched = _apps.AppWith(
            """
            const server = require('node:http').createServer((request, response) => {
              if (request.url === '/slow.svg') {
                setTimeout(() => { response.writeHead(200, { 'Content-Type': 'image/svg+xml', 'Cache-Control': 'no-store' }); response.end('<svg xmlns="http://www.w3.org/2000/svg" width="1" height="1"/>'); }, 5000);
                return;
              }
              response.writeHead(200, { 'Content-Type': 'text/html', 'Cache-Control': 'no-store' });
              response.end(request.url === '/b' ? '<title>B</title><h1>B</h1>' : '<title>A</title><h1>A</h1><img src="/slow.svg">');
            });
            server.listen(0, '127.0.0.1', () => app.whenReady().then(() => new BrowserWindow({ show: false }).loadURL('http://127.0.0.1:' + server.address().port + '/a')));
            """
        );
        await launched.LaunchAsync();
        var shown = launched.Windows.Require().Page;
        var surface = SurfaceOver(launched);
        var operation = Operation(1500);
        // Nothing was sent: there is no page to go back to.
        var none = await Assert.ThrowsAnyAsync<E2EException>(() => surface.BackAsync(operation));
        Assert.Equal("NOT_ACTIONABLE", none.Code);
        await shown.EvaluateInPageAsync("() => { location.href = \"/b\"; }", null);
        await DomReads.PollUntilAsync(() => Task.FromResult(shown.Url()), url => Regex.IsMatch(url, @"/b$"));
        // The back was sent and the page before committed, but its load had not ended when the step ran out.
        var late = await Assert.ThrowsAnyAsync<E2EException>(() => surface.BackAsync(operation));
        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", late.Code);
        Assert.Matches(@"/a$", shown.Url());
    }

    [Fact]
    public async Task Ends_at_the_page_before_not_at_a_navigation_a_frame_of_the_page_it_leaves_makes_on_its_own()
    {
        // The page before answers late, and the page it leaves holds a frame that keeps going to another fragment in place.
        var launched = _apps.AppWith(
            """
            const server = require('node:http').createServer((request, response) => {
              const send = (html) => { response.writeHead(200, { 'Content-Type': 'text/html', 'Cache-Control': 'no-store' }); response.end(html); };
              if (request.url === '/b') return send('<title>B</title><iframe src="/frame"></iframe>');
              if (request.url === '/frame') return send('<script>let n = 0; setInterval(() => location.replace("#" + (n += 1)), 20);</script>');
              setTimeout(() => send('<title>A</title><h1>A</h1>'), 1000);
            });
            server.listen(0, '127.0.0.1', () => app.whenReady().then(() => new BrowserWindow({ show: false }).loadURL('http://127.0.0.1:' + server.address().port + '/a')));
            """
        );
        await launched.LaunchAsync();
        var shown = launched.Windows.Require().Page;
        await shown.EvaluateInPageAsync("() => { location.href = \"/b\"; }", null);
        await DomReads.PollUntilAsync(() => Task.FromResult(shown.Url()), url => Regex.IsMatch(url, @"/b$"));
        await DomReads.PollUntilAsync(
            async () =>
                DomReads.Text(
                    await shown.EvaluateInPageAsync(
                        "() => document.querySelector(\"iframe\")?.contentWindow.location.hash ?? \"\"",
                        null
                    )
                ),
            hash => hash != ""
        );
        var surface = SurfaceOver(launched);
        var framed = shown.ChildFrameNavigations;
        await surface.BackAsync(Operation(10_000));
        // The frame navigated while the page before was on its way, and none of that ended the step.
        Assert.True(shown.ChildFrameNavigations > framed);
        Assert.Matches(@"/a$", shown.Url());
        Assert.Equal("A", DomReads.Text(await shown.EvaluateInPageAsync("() => document.title", null)));
    }

    [Fact]
    public async Task Ends_once_the_window_has_gone_back_to_an_entry_of_the_same_document_at_the_same_URL()
    {
        const string page = """
            <title>Steps</title><h1 id="step">one</h1><script>
                  history.pushState({ step: 'two' }, '');
                  document.getElementById('step').textContent = 'two';
                  addEventListener('popstate', (event) => { document.getElementById('step').textContent = event.state?.step ?? 'one'; });
                </script>
            """;
        var launched = _apps.AppWith(DomReads.LoadingPage(page));
        await launched.LaunchAsync();
        var surface = SurfaceOver(launched);
        var operation = Operation(5000);
        // The renderer is busy as the step starts, so the navigation commits well after the command answers.
        var shown = launched.Windows.Require().Page;
        var navigations = shown.SameDocumentNavigations;
        var busy = shown.EvaluateInPageAsync(
            "() => { const until = Date.now() + 300; while (Date.now() < until); }",
            null
        );
        await surface.BackAsync(operation);
        // The window has gone back by the time back() returns, not only been told to.
        Assert.Equal(navigations + 1, shown.SameDocumentNavigations);
        Assert.Equal(
            "one",
            DomReads.Text(await shown.EvaluateInPageAsync("() => document.getElementById(\"step\").textContent", null))
        );
        try
        {
            await busy;
        }
        catch (Exception cause)
        {
            // Upstream's `.catch(() => undefined)`: the outcome of this call is not the test's concern.
            System.Diagnostics.Trace.TraceInformation($"The busy window's call ended: {cause.Message}");
        }
    }

    [Fact]
    public async Task Ends_once_the_window_has_gone_back_to_an_entry_only_a_frame_inside_the_page_made()
    {
        var launched = _apps.AppWith(
            "app.whenReady().then(() => new BrowserWindow({ show: false }).loadFile(require('node:path').join(__dirname, 'outer.html')));"
        );
        File.WriteAllText(
            Path.Combine(launched.Directory, "outer.html"),
            "<title>Outer</title><iframe src=\"inner.html\"></iframe>"
        );
        File.WriteAllText(Path.Combine(launched.Directory, "inner.html"), "<title>Inner</title><h1>Inner</h1>");
        await launched.LaunchAsync();
        var shown = launched.Windows.Require().Page;
        async Task<string?> InnerHash() =>
            DomReads.Text(
                await shown.EvaluateInPageAsync(
                    "() => document.querySelector(\"iframe\").contentWindow.location.hash",
                    null
                )
            );
        await FrameLoadedAsync(launched, new Regex(@"inner\.html$"), "inner.html");
        // A fragment the frame goes to is an entry of the window's history the page's own document never sees.
        await shown.EvaluateInPageAsync(
            "() => { document.querySelector(\"iframe\").contentWindow.location.hash = \"two\"; }",
            null
        );
        await DomReads.PollUntilAsync(InnerHash, hash => hash == "#two");
        var surface = SurfaceOver(launched);
        await surface.BackAsync(Operation(5000));
        Assert.Equal("", await InnerHash());
    }

    [Fact]
    public async Task Ends_once_the_window_has_gone_back_to_an_entry_a_cross_origin_frame_in_its_own_renderer_made()
    {
        // The page is on 127.0.0.1 and its frame on localhost: another site, which Chromium puts in another renderer.
        var launched = _apps.AppWith(
            """
            const http = require('node:http');
            const serve = (html) => http.createServer((request, response) => { response.writeHead(200, { 'Content-Type': 'text/html', 'Cache-Control': 'no-store' }); response.end(html(request)); });
            const inner = serve(() => '<title>Inner</title><h1>Inner</h1>');
            inner.listen(0, '127.0.0.1', () => {
              const outer = serve(() => '<title>Outer</title><iframe src="http://localhost:' + inner.address().port + '/inner"></iframe>');
              outer.listen(0, '127.0.0.1', () => app.whenReady().then(() => new BrowserWindow({ show: false }).loadURL('http://127.0.0.1:' + outer.address().port + '/outer')));
            });
            """
        );
        await launched.LaunchAsync();
        var shown = launched.Windows.Require().Page;
        var browser = BrowserOf(launched);
        var root = browser.Root;
        await FrameLoadedAsync(launched, new Regex(@"^http://localhost:\d+/inner$"), "/inner");
        var frame = await FrameTargetAsync(root, _ => true)
            ?? throw new InvalidOperationException("the frame is not in a renderer of its own");
        var attached = await root.SendAsync("Target.attachToTarget", new { targetId = frame.TargetId, flatten = true });
        var inner = browser.Session(attached.GetProperty("sessionId").GetString()!);
        async Task<string?> InnerHash() => await EvaluateValueAsync(inner, "location.hash");
        // A fragment the frame goes to is an entry of the window's history that neither the page's document nor its renderer sees.
        await inner.SendAsync("Runtime.evaluate", new { expression = "location.hash = \"two\"" });
        await DomReads.PollUntilAsync(InnerHash, hash => hash == "#two");
        var surface = SurfaceOver(launched);
        await surface.BackAsync(Operation(5000));
        Assert.Equal("", await InnerHash());
        Assert.Matches(@"/outer$", shown.Url());
    }

    [Fact]
    public async Task Ends_once_the_window_has_gone_back_to_the_document_a_cross_origin_frame_in_its_own_renderer_showed_before()
    {
        // The page is on 127.0.0.1 and its frame on localhost: another site, which Chromium puts in another renderer.
        var launched = _apps.AppWith(
            """
            const http = require('node:http');
            const serve = (html) => http.createServer((request, response) => { response.writeHead(200, { 'Content-Type': 'text/html', 'Cache-Control': 'no-store' }); response.end(html(request)); });
            const inner = serve((request) => '<title>' + request.url + '</title><h1>' + request.url + '</h1>');
            inner.listen(0, '127.0.0.1', () => {
              const outer = serve(() => '<title>Outer</title><iframe src="http://localhost:' + inner.address().port + '/inner"></iframe>');
              outer.listen(0, '127.0.0.1', () => app.whenReady().then(() => new BrowserWindow({ show: false }).loadURL('http://127.0.0.1:' + outer.address().port + '/outer')));
            });
            """
        );
        await launched.LaunchAsync();
        var shown = launched.Windows.Require().Page;
        var root = BrowserOf(launched).Root;
        async Task<string> FrameUrl() => (await FrameTargetAsync(root, _ => true))?.Url ?? "";
        await FrameLoadedAsync(launched, new Regex(@"^http://localhost:\d+/inner$"), "/inner");
        // The frame goes to another document: an entry of the window's history that neither the page's document nor its renderer sees.
        var frame = await shown.EvaluateInPageAsync("() => document.querySelector(\"iframe\").src", null);
        await shown.EvaluateInPageAsync(
            "(url) => { document.querySelector(\"iframe\").src = url + \"2\"; }",
            DomReads.Text(frame)
        );
        await DomReads.PollUntilAsync(FrameUrl, url => Regex.IsMatch(url, @"/inner2$"));
        var surface = SurfaceOver(launched);
        await surface.BackAsync(Operation(5000));
        Assert.Matches(@"/inner$", await FrameUrl());
        Assert.Matches(@"/outer$", shown.Url());
    }

    [Fact]
    public async Task Ends_once_the_window_has_gone_back_to_an_entry_a_cross_origin_frame_inside_a_cross_origin_frame_made()
    {
        // The page and the innermost frame are on 127.0.0.1, the frame between them on localhost. The innermost frame's parent is in
        // another renderer, so DevTools gives it a target of its own, which only the session of the frame between them is told about.
        var launched = _apps.AppWith(
            """
            const http = require('node:http');
            const serve = (html) => http.createServer((request, response) => { response.writeHead(200, { 'Content-Type': 'text/html', 'Cache-Control': 'no-store' }); response.end(html(request)); });
            const deep = serve(() => '<title>Deep</title><h1>Deep</h1>');
            deep.listen(0, '127.0.0.1', () => {
              const middle = serve(() => '<title>Middle</title><iframe src="http://127.0.0.1:' + deep.address().port + '/deep"></iframe>');
              middle.listen(0, '127.0.0.1', () => {
                const outer = serve(() => '<title>Outer</title><iframe src="http://localhost:' + middle.address().port + '/middle"></iframe>');
                outer.listen(0, '127.0.0.1', () => app.whenReady().then(() => new BrowserWindow({ show: false }).loadURL('http://127.0.0.1:' + outer.address().port + '/outer')));
              });
            });
            """
        );
        await launched.LaunchAsync();
        var shown = launched.Windows.Require().Page;
        var browser = BrowserOf(launched);
        var root = browser.Root;
        await FrameLoadedAsync(launched, new Regex(@"\/deep$"), "/deep");
        var frame = await FrameTargetAsync(root, url => url.EndsWith("/deep", StringComparison.Ordinal))
            ?? throw new InvalidOperationException("the innermost frame is not in a renderer of its own");
        var attached = await root.SendAsync("Target.attachToTarget", new { targetId = frame.TargetId, flatten = true });
        var deep = browser.Session(attached.GetProperty("sessionId").GetString()!);
        async Task<string?> DeepHash() => await EvaluateValueAsync(deep, "location.hash");
        // A fragment the innermost frame goes to is an entry of the window's history that neither the page's session nor the middle frame's sees.
        await deep.SendAsync("Runtime.evaluate", new { expression = "location.hash = \"two\"" });
        await DomReads.PollUntilAsync(DeepHash, hash => hash == "#two");
        var surface = SurfaceOver(launched);
        await surface.BackAsync(Operation(5000));
        Assert.Equal("", await DeepHash());
        Assert.Matches(@"/outer$", shown.Url());
    }

    /// <summary>The frames after the main one, in the window's first page (upstream's <c>frameUrls</c>).</summary>
    private static async Task<string[]> FrameUrlsAsync(LaunchApp.Launched launched) =>
        await launched.App.EvaluateAsync(
            "({ BrowserWindow }) => BrowserWindow.getAllWindows()[0]?.webContents.mainFrame.framesInSubtree.slice(1).map((frame) => frame.url) ?? []",
            null
        )
            is JsonElement { ValueKind: JsonValueKind.Array } array
            ? [.. array.EnumerateArray().Select(item => item.GetString() ?? "")]
            : [];

    /// <summary>
    /// Runs <paramref name="script"/> in the frame of the app's first window whose URL ends with <paramref name="suffix"/>, and returns
    /// its value (upstream's <c>inFrame</c>).
    /// </summary>
    private static async Task<string?> InFrameAsync(LaunchApp.Launched launched, string suffix, string script) =>
        DomReads.Text(
            await launched.App.EvaluateAsync(
                "async ({ BrowserWindow }, arg) => await BrowserWindow.getAllWindows()[0]?.webContents.mainFrame.framesInSubtree.find((frame) => frame.url.endsWith(arg.suffix))?.executeJavaScript(arg.script)",
                new Dictionary<string, string> { ["suffix"] = suffix, ["script"] = script }
            )
        );

    /// <summary>
    /// Waits until the window's frames read as <paramref name="urls"/> and the frame whose URL ends with <paramref name="suffix"/> loaded
    /// its document: until then, a navigation of the frame replaces its history entry instead of adding one. A cross-site frame starts a
    /// renderer of its own, which a busy runner can take seconds to start (upstream's <c>frameLoaded</c>).
    /// </summary>
    private static async Task FrameLoadedAsync(LaunchApp.Launched launched, Regex urls, string suffix)
    {
        await DomReads.PollUntilAsync(
            async () =>
                (
                    Urls: string.Join(' ', await FrameUrlsAsync(launched)),
                    State: await InFrameAsync(launched, suffix, "document.readyState")
                ),
            seen => urls.IsMatch(seen.Urls) && seen.State == "complete",
            timeoutMs: 15_000
        );
    }

    /// <summary>Upstream's <c>Object.assign(surface, { app, windowList: windows, dialogs })</c>: a surface over the launched app's own parts.</summary>
    private static ElectronSurface SurfaceOver(LaunchApp.Launched launched) =>
        new(ElectronOptionsResolver.Resolve(null), launched.App, launched.Windows, launched.Dialogs);

    private static OperationContext Operation(int timeoutMs) =>
        new(OperationOrigin.Test)
        {
            Signal = CancellationToken.None,
            Timeout = TimeSpan.FromMilliseconds(timeoutMs),
            RunId = "run",
            AttemptId = "attempt",
        };

    /// <summary>Upstream's <c>(app as ...).app.process.browser</c>: the browser's DevTools connection, past the app's private state.</summary>
    private static CdpConnection BrowserOf(LaunchApp.Launched launched)
    {
        var running = typeof(AppProcess)
            .GetField("_app", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(launched.App)!;
        var process = running.GetType().GetProperty("Process")!.GetValue(running)!;
        return (CdpConnection)process.GetType().GetProperty("Browser")!.GetValue(process)!;
    }

    private static async Task<(string TargetId, string Url)?> FrameTargetAsync(
        CdpSession root,
        Func<string, bool> accept
    )
    {
        var targets = await root.SendAsync("Target.getTargets");
        foreach (var info in targets.GetProperty("targetInfos").EnumerateArray())
        {
            var url = info.GetProperty("url").GetString()!;
            if (info.GetProperty("type").GetString() == "iframe" && accept(url))
            {
                return (info.GetProperty("targetId").GetString()!, url);
            }
        }

        return null;
    }

    private static async Task<string?> EvaluateValueAsync(CdpSession session, string expression)
    {
        var response = await session.SendAsync("Runtime.evaluate", new { expression, returnByValue = true });
        return response.GetProperty("result").TryGetProperty("value", out var value) ? value.GetString() : null;
    }
}
