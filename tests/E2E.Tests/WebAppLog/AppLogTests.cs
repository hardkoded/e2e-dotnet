// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using E2E.Engine;

namespace E2E.Tests.WebAppLog;

/// <summary>
/// Upstream's <c>describe('app log')</c> (<c>packages/web/tests/integration/app-log.test.ts</c>; <c>tests/unit/app-log.test.ts</c> is
/// <c>AppLog/</c>): what a page does on its own during an attempt reaches the harness as one line each, from a real browser: console
/// output, exceptions nothing caught, requests that failed, responses with an error status, and where the page went. A console echo of
/// a failed load, a request the page abandoned, and a navigation the engine made itself are left out, so each event is one line.
/// Each action and <c>open</c> hands the harness the screen it left, and the attempt says which browser it ran on.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed partial class AppLogTests
{
    private const string Page = """
        <!doctype html><html><body><h1>Todos</h1><script>
          console.log('ready');
          console.warn('deprecated prop');
          console.error('failed to load todos');
          fetch('/api/todos');
          fetch('/api/missing');
          fetch('/api/reset').catch(() => undefined);
          setTimeout(() => { throw new RangeError('render loop exceeded'); }, 0);
        </script></body></html>
        """;

    private const string Moving = """
        <!doctype html><html><body><h1>Moving</h1><button onclick="this.textContent = 'Counted'">Count</button><script>
          const frame = document.createElement('iframe');
          frame.name = 'pay';
          frame.src = '/embed';
          document.body.append(frame);
          setTimeout(() => { location.href = '/next'; }, 1000);
        </script></body></html>
        """;

    /// <summary>The pages a navigation lands on, each naming its own path; served from here, never from the request.</summary>
    private static readonly Dictionary<string, string> Landings = new[] { "/next", "/tab", "/embed" }.ToDictionary(
        landing => landing,
        landing =>
            $"<!doctype html><h1>{landing}</h1>{(landing == "/next" ? "<button onclick=\"window.open('/tab', '_blank')\">Help</button>" : "")}"
    );

    private static Task<TinySite> StartSiteAsync() =>
        TinySite.StartAsync(async context =>
        {
            var path = context.Request.Url!.AbsolutePath;
            if (path == "/api/todos")
            {
                context.Response.StatusCode = 500;
                context.Response.StatusDescription = "Internal Server Error";
                context.Response.ContentType = "application/json";
                context.Response.Close(Encoding.UTF8.GetBytes("{}"), willBlock: false);
            }
            else if (path == "/")
            {
                await TinySite.RespondAsync(context, Page);
            }
            else if (path == "/moving")
            {
                await TinySite.RespondAsync(context, Moving);
            }
            else if (Landings.TryGetValue(path, out var landing))
            {
                await TinySite.RespondAsync(context, landing);
            }
            else
            {
                context.Response.StatusCode = 404;
                context.Response.StatusDescription = "Not Found";
                context.Response.Close();
            }
        });

    [Fact]
    public async Task Reports_console_output_uncaught_exceptions_and_error_responses_one_line_each()
    {
        using var site = await StartSiteAsync();
        var url = site.Url.TrimEnd('/');
        var entries = new ConcurrentQueue<AppLogEntry>();
        var requests = new ConcurrentQueue<EngineEvent.Network>();
        await using var session = await new WebEngineAdapter(headless: true).StartAsync(
            new EngineStartOptions
            {
                BaseUrl = site.Url,
                AppLog = entries.Enqueue,
                OnEvent = engineEvent =>
                {
                    if (engineEvent is EngineEvent.Network request)
                    {
                        requests.Enqueue(request);
                    }
                },
            },
            CancellationToken.None
        );

        // Upstream's server destroys the socket of /api/reset. An HttpListener cannot, so a route aborts the request instead.
        await ((IBrowserSession)session).RouteAsync(
            address => address.EndsWith("/api/reset", StringComparison.Ordinal),
            route => route.AbortAsync(),
            CancellationToken.None
        );
        await session.OpenAsync(site.Url, CancellationToken.None);
        await WaitUntilAsync(() => entries.Count + requests.Count >= 7);

        // A request the page abandoned, the echo of a failed load, and the missing icon add nothing: seven lines, no more.
        await Task.Delay(300);
        var logged = entries.ToArray();
        var network = requests.ToArray();
        Assert.Equal(7, logged.Length + network.Length);
        Assert.Contains(logged, entry =>
            entry
            == new AppLogEntry(
                AppLogSource.Console,
                AppLogLevel.Info,
                "ready",
                Location: new LogLocation($"{url}/", 2, 11),
                ScreenId: "tab-1",
                FirstScreen: true
            )
        );
        Assert.Contains(logged, entry =>
            entry
            == new AppLogEntry(
                AppLogSource.Console,
                AppLogLevel.Warning,
                "deprecated prop",
                Location: new LogLocation($"{url}/", 3, 11),
                ScreenId: "tab-1",
                FirstScreen: true
            )
        );
        Assert.Contains(logged, entry =>
            entry
            == new AppLogEntry(
                AppLogSource.Console,
                AppLogLevel.Error,
                "failed to load todos",
                Location: new LogLocation($"{url}/", 4, 11),
                ScreenId: "tab-1",
                FirstScreen: true
            )
        );
        Assert.Contains(network, entry =>
            entry
                is {
                    Method: "GET",
                    Status: 500,
                    StatusText: "Internal Server Error",
                    ResourceType: "fetch",
                    ContentType: "application/json",
                    DurationMs: not null,
                    StartedAt: not null
                }
            && entry.Url == $"{url}/api/todos"
        );
        Assert.Contains(network, entry =>
            entry
                is {
                    Method: "GET",
                    Status: 404,
                    StatusText: "Not Found",
                    ResourceType: "fetch",
                    DurationMs: not null,
                    StartedAt: not null
                }
            && entry.Url == $"{url}/api/missing"
        );
        Assert.Contains(logged, entry =>
            entry
                is {
                    Source: AppLogSource.Error,
                    Level: AppLogLevel.Error,
                    ScreenId: "tab-1",
                    FirstScreen: true,
                    Error: { Name: "RangeError", Message: "render loop exceeded" } error
                }
            && error.Stack.Contains("RangeError: render loop exceeded", StringComparison.Ordinal)
            && entry.Text.StartsWith("RangeError: render loop exceeded", StringComparison.Ordinal)
        );
        Assert.Contains(network, entry =>
            entry.Url == $"{url}/api/reset"
            && entry is { Method: "GET", ResourceType: "fetch", DurationMs: not null, StartedAt: not null }
            && entry.Error!.StartsWith("net::ERR_", StringComparison.Ordinal)
        );
        Assert.DoesNotContain(network, entry => entry.ResponseBody is not null);
        Assert.DoesNotContain(logged, entry =>
            entry.Text.StartsWith("Failed to load resource", StringComparison.Ordinal)
        );
    }

    [Fact]
    public async Task Tells_where_the_page_went_apart_from_its_own_navigations_the_screen_each_action_left_and_the_browser()
    {
        using var site = await StartSiteAsync();
        var url = site.Url.TrimEnd('/');
        var went = new ConcurrentQueue<string>();
        var screens = new ConcurrentQueue<Observation>();
        var facts = new ConcurrentQueue<IReadOnlyDictionary<string, string>>();
        await using var session = await new WebEngineAdapter(headless: true).StartAsync(
            new EngineStartOptions
            {
                BaseUrl = site.Url,
                AppLog = _ => { },
                Navigation = went.Enqueue,
                Screen = screens.Enqueue,
                Environment = facts.Enqueue,
            },
            CancellationToken.None
        );

        await session.OpenAsync($"{url}/moving", CancellationToken.None);

        var opened = Assert.Single(screens);
        Assert.Equal("/moving", opened.Route);

        // The screen is the trace's, never published: a ref from the observation acts after it, twice.
        var observed = await session.ObserveAsync(CancellationToken.None);
        var count = observed.Roots.SelectMany(Flatten).First(node => node.Role == "button");
        await session.PerformAsync(count, new LocatorAction.Tap(), CancellationToken.None);
        await session.PerformAsync(count, new LocatorAction.Tap(), CancellationToken.None);
        Assert.Equal(3, screens.Count);

        await WaitUntilAsync(() => went.Contains($"navigated to {url}/next"));
        Assert.Contains($"navigated to {url}/next", went);
        var help = (await session.ObserveAsync(CancellationToken.None))
            .Roots.SelectMany(Flatten)
            .First(node => node.Role == "button");
        await session.PerformAsync(help, new LocatorAction.Tap(), CancellationToken.None);
        await WaitUntilAsync(() => went.Contains($"the app opened a new tab at {url}/tab"));
        Assert.Contains($"the app opened a new tab at {url}/tab", went);
        Assert.Contains($"frame \"pay\" loaded {url}/embed", went);
        Assert.DoesNotContain(went, line => line.Contains("/moving", StringComparison.Ordinal));

        // The tab's first document is told by its opening.
        Assert.DoesNotContain(went, line =>
            line.Contains("navigated to", StringComparison.Ordinal) && line.EndsWith("/tab", StringComparison.Ordinal)
        );
        await WaitUntilAsync(() => !facts.IsEmpty);
        var told = Assert.Single(facts);
        Assert.Matches(ChromiumVersion(), told["browser"]);
        Assert.Contains("Chrome/", told["user agent"], StringComparison.Ordinal);
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition() && DateTime.UtcNow < deadline)
        {
            await Task.Delay(25);
        }
    }

    private static IEnumerable<SemanticNode> Flatten(SemanticNode node) =>
        [node, .. node.Children!.SelectMany(Flatten)];

    [GeneratedRegex(@"^chromium \d+\.")]
    private static partial Regex ChromiumVersion();
}
