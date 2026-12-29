// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using E2E.Engine;
using LifecycleApp = E2E.Tests.Lifecycle.FixtureApp;

namespace E2E.Tests.SilentBrowser;

/// <summary>
/// .NET-only (no upstream `it`): upstream runs each of these calls inside <c>surface.guard</c>, so a browser that stops answering
/// ends it at the action timeout with <c>OPERATION_TIMEOUT</c> (issue #4694).
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class CallsToASilentBrowserTests
{
    private static readonly TimeSpan Budget = TimeSpan.FromSeconds(2);

    [Theory]
    [InlineData("cookies")]
    [InlineData("setCookies")]
    [InlineData("clearCookies")]
    [InlineData("addInitScript")]
    [InlineData("route")]
    [InlineData("unroute")]
    public async Task Ends_the_call_at_the_action_timeout(string call)
    {
        using var app = await LifecycleApp.StartAsync();
        await using var remote = await RemoteChrome.LaunchAsync();
        using var relay = new CdpRelay(remote.Endpoint);
        var engine = new WebEngineAdapter(
            new WebEngineOptions
            {
                Connect = new WebConnectOptions { CdpEndpoint = _ => Task.FromResult<CdpTarget>(relay.Endpoint) },
            }
        );
        await using var session = await engine.StartAsync(
            new EngineStartOptions { BaseUrl = app.Url, ActionTimeout = Budget },
            CancellationToken.None
        );
        await session.OpenAsync(app.Url, CancellationToken.None);
        var browser = (IBrowserSession)E2E.Engine.EngineSession.Unwrap(session);
        Func<IBrowserRoute, Task> handler = route => route.FallbackAsync();
        if (call == "unroute")
        {
            await browser.RouteAsync(_ => true, handler, CancellationToken.None);
        }

        relay.Silence();
        var started = Stopwatch.StartNew();
        var running = call switch
        {
            "cookies" => browser.GetCookiesAsync(null, CancellationToken.None),
            "setCookies" => browser.SetCookiesAsync(
                [
                    new BrowserCookie
                    {
                        Name = "a",
                        Value = "b",
                        Url = app.Url,
                    },
                ],
                CancellationToken.None
            ),
            "clearCookies" => browser.ClearCookiesAsync(null, CancellationToken.None),
            "addInitScript" => browser.AddInitScriptAsync("window.seeded = true", CancellationToken.None),
            "route" => browser.RouteAsync(_ => true, handler, CancellationToken.None),
            _ => browser.UnrouteAsync(handler, CancellationToken.None),
        };

        var settled = await Task.WhenAny(running, Task.Delay(Budget * 3));
        var elapsed = started.Elapsed;
        relay.Resume();

        Assert.True(settled == running, $"{call} still pending {(Budget * 3).TotalSeconds}s into a 2s budget");
        var error = await Assert.ThrowsAsync<EngineException>(() => running);
        Assert.Equal(EngineErrorCodes.OperationTimeout, error.Code);
        Assert.Equal(call + " timed out", error.Message);
        Assert.True(elapsed >= Budget - TimeSpan.FromMilliseconds(100), $"{call} failed after {elapsed}");
    }

    // .NET-only (no upstream `it`): upstream gives every call of a launched context the launch's timeout; the handle
    // `WebEngine.Create` opens has to start its web session on it (issue #4780).
    [Theory]
    [InlineData("cookies")]
    [InlineData("clearCookies")]
    [InlineData("addInitScript")]
    public async Task Ends_a_launched_context_call_at_the_launch_timeout(string call)
    {
        using var app = await LifecycleApp.StartAsync();
        await using var remote = await RemoteChrome.LaunchAsync();
        using var relay = new CdpRelay(remote.Endpoint);
        var engine = WebEngine.Create(
            new WebEngineOptions
            {
                Connect = new WebConnectOptions { CdpEndpoint = _ => Task.FromResult<CdpTarget>(relay.Endpoint) },
            }
        );
        await using var context = (WebContext)
            await Launch.LaunchAsync(
                engine,
                new LaunchOptions
                {
                    App = new LaunchApp { Url = app.Url },
                    Timeout = Budget,
                }
            );
        await context.App.OpenAsync();

        relay.Silence();
        var running = call switch
        {
            "cookies" => context.CookiesAsync(),
            "clearCookies" => context.ClearCookiesAsync(),
            _ => context.AddInitScriptAsync("window.seeded = true"),
        };

        var settled = await Task.WhenAny(running, Task.Delay(Budget * 3));
        relay.Resume();

        Assert.True(settled == running, $"{call} still pending {(Budget * 3).TotalSeconds}s into a 2s budget");
        var error = await Assert.ThrowsAnyAsync<E2EException>(() => running);
        // A launched context reports an engine's timeout as the test failure it is, as upstream's `translateEngineError` does.
        Assert.Equal("ACTION_FAILED", error.Code);
        Assert.Contains("timed out in context." + call, error.Message, StringComparison.Ordinal);
    }

    // .NET-only (no upstream `it`): upstream's surface keeps a route whose registration timed out, so unrouteAll still removes it
    // once the browser takes it late.
    [Fact]
    public async Task Unroutes_a_route_the_browser_took_after_its_call_timed_out()
    {
        using var app = await LifecycleApp.StartAsync();
        await using var remote = await RemoteChrome.LaunchAsync();
        using var relay = new CdpRelay(remote.Endpoint);
        var engine = new WebEngineAdapter(
            new WebEngineOptions
            {
                Connect = new WebConnectOptions { CdpEndpoint = _ => Task.FromResult<CdpTarget>(relay.Endpoint) },
            }
        );
        await using var session = await engine.StartAsync(
            new EngineStartOptions { BaseUrl = app.Url, ActionTimeout = Budget },
            CancellationToken.None
        );
        await session.OpenAsync(app.Url, CancellationToken.None);
        var browser = new Browser(
            E2E.Engine.EngineSession.Unwrap(session) as IBrowserSession,
            "web",
            app.Url,
            Directory.GetCurrentDirectory(),
            Budget,
            Budget,
            () => CancellationToken.None,
            () => { },
            new SoftFailures()
        );
        var handled = 0;

        relay.Silence();
        var error = await Assert.ThrowsAsync<EngineException>(() => browser.RouteAsync("**", route =>
            {
                Interlocked.Increment(ref handled);
                return route.FallbackAsync();
            }));
        relay.Resume();
        await browser.UnrouteAllAsync();
        await browser.ReloadAsync();

        Assert.Equal(EngineErrorCodes.OperationTimeout, error.Code);
        Assert.Equal(0, handled);
    }

    // .NET-only (no upstream `it`): upstream runs unrouteAll inside one `surface.guard`, so every route it removes shares one
    // action timeout.
    [Fact]
    public async Task Ends_unrouting_several_routes_at_one_action_timeout()
    {
        using var app = await LifecycleApp.StartAsync();
        await using var remote = await RemoteChrome.LaunchAsync();
        using var relay = new CdpRelay(remote.Endpoint);
        var engine = new WebEngineAdapter(
            new WebEngineOptions
            {
                Connect = new WebConnectOptions { CdpEndpoint = _ => Task.FromResult<CdpTarget>(relay.Endpoint) },
            }
        );
        await using var session = await engine.StartAsync(
            new EngineStartOptions { BaseUrl = app.Url, ActionTimeout = Budget },
            CancellationToken.None
        );
        await session.OpenAsync(app.Url, CancellationToken.None);
        var browser = new Browser(
            E2E.Engine.EngineSession.Unwrap(session) as IBrowserSession,
            "web",
            app.Url,
            Directory.GetCurrentDirectory(),
            Budget,
            Budget,
            () => CancellationToken.None,
            () => { },
            new SoftFailures()
        );
        await browser.RouteAsync("**/one", route => route.FallbackAsync());
        await browser.RouteAsync("**/two", route => route.FallbackAsync());

        relay.Silence();
        var error = await Assert.ThrowsAsync<EngineException>(() => browser.UnrouteAllAsync());
        relay.Resume();

        Assert.Equal(EngineErrorCodes.OperationTimeout, error.Code);
        Assert.Equal("unrouteAll timed out", error.Message);
    }
}
