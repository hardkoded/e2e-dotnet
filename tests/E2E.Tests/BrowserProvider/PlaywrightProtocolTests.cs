// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using static E2E.Tests.BrowserProvider.WebProviderHarness;

namespace E2E.Tests.BrowserProvider;

/// <summary>
/// A lease whose <see cref="BrowserLease.Protocol"/> is <see cref="BrowserProtocol.Playwright"/>: the engine dials it with
/// Playwright's own protocol and opens the browser context itself. .NET-only: upstream's lease always carries a CDP endpoint.
/// The real tests use a local Playwright server as the grid.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class PlaywrightProtocolTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    private const string Probe = """
        <!doctype html>
        <html><head><title>Probe</title></head>
        <body><h1></h1><script>
        document.querySelector('h1').textContent = [
          navigator.language,
          Intl.DateTimeFormat().resolvedOptions().timeZone,
          matchMedia('(prefers-color-scheme: dark)').matches,
          innerWidth,
          innerHeight,
        ].join('|');
        </script></body></html>
        """;

    private static BrowserLease Lease(string id, string endpoint) =>
        new()
        {
            Id = id,
            CdpEndpoint = endpoint,
            Protocol = BrowserProtocol.Playwright,
        };

    private static async Task<string?> HeadingAsync(IEngineSession session) =>
        WebSemanticsTests.Flatten((await session.ObserveAsync(None)).Roots).First(node => node.Role == "heading").Name;

    /// <summary>Returns once a read of the session fails, which is when its browser connection has seen the grid go.</summary>
    private static async Task WaitUntilDroppedAsync(IEngineSession session)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (!timeout.IsCancellationRequested)
        {
            try
            {
                await session.ObserveAsync(timeout.Token);
            }
            catch (Exception) when (!timeout.IsCancellationRequested)
            {
                return;
            }
            catch (Exception)
            {
                break;
            }

            await Task.Delay(50, CancellationToken.None);
        }

        throw new TimeoutException("the engine never noticed the grid drop the session");
    }

    [Fact]
    public async Task Connects_with_the_playwright_protocol_opens_its_own_context_with_the_engines_options_and_closes_the_connection_at_the_end()
    {
        using var app = await TinySite.StartAsync(Probe);
        await using var grid = await RemotePlaywrightServer.StartAsync();
        var cloud = new ToyCloud { OnAcquire = (request, token) => Task.FromResult(Lease("session-1", grid.Endpoint)) };
        var engine = WebEngine.Create(
            new WebEngineOptions
            {
                Browser = cloud,
                Locale = "de-DE",
                TimezoneId = "Asia/Tokyo",
                ColorScheme = WebColorScheme.Dark,
                Viewport = new WebViewport(412, 300),
            }
        );
        var prepared = await engine.Prepare!(PrepareOptions(1));
        var worker = await StartAsync(engine, prepared.Workers![0]);
        try
        {
            var handle = await worker.Open(new EngineOpenOptions { ActionTimeout = TimeSpan.FromSeconds(30) });
            var session = SessionOf(handle);
            await session.OpenAsync(app.Url, None);
            Assert.Equal("de-DE|Asia/Tokyo|true|412|300", await HeadingAsync(session));
            await CloseAsync(handle);
        }
        finally
        {
            try
            {
                await DisposeAsync(worker);
            }
            finally
            {
                await prepared.Dispose!(new EngineDisposeOptions());
            }
        }

        // The lease goes back, and the grid itself is the provider's to end, not the engine's.
        Assert.Equal(["session-1"], cloud.ReleasedIds);
        Assert.True(grid.Running);
    }

    [Fact]
    public async Task Replaces_a_dropped_playwright_browser_with_a_new_lease_at_the_next_attempt()
    {
        using var app = await TinySite.StartAsync(Probe);
        var grids = new List<RemotePlaywrightServer>();
        Prepared? preparation = null;
        EngineWorker? worker = null;
        var finished = false;
        try
        {
            var cloud = new ToyCloud
            {
                OnAcquire = async (request, token) =>
                {
                    var grid = await RemotePlaywrightServer.StartAsync();
                    grids.Add(grid);
                    return Lease($"session-{grids.Count}", grid.Endpoint);
                },
            };
            var engine = WebEngine.Create(
                new WebEngineOptions
                {
                    Browser = cloud,
                    Locale = "fr-FR",
                    Viewport = new WebViewport(412, 300),
                }
            );
            var lines = new List<string>();
            preparation = new Prepared(engine, await engine.Prepare!(PrepareOptions(1, lines.Add)), lines);
            worker = await StartedAsync(preparation);
            var options = new EngineOpenOptions { AttemptId = "a", ActionTimeout = TimeSpan.FromSeconds(30) };

            // The grid drops the session while the handle rides it.
            var first = await worker.Open(options);
            var session = SessionOf(first);
            await session.OpenAsync(app.Url, None);
            await grids[0].KillAsync();

            // The engine's connection learns of the drop on its own time. A close that beats it counts the browser as still
            // held, and the worker would dial the dead grid again instead of leasing a new one (ECONNREFUSED).
            await WaitUntilDroppedAsync(session);
            await CloseAsync(first).WaitAsync(TimeSpan.FromSeconds(30));
            Assert.Single(grids);

            var second = await worker.Open(options);
            await SessionOf(second).OpenAsync(app.Url, None);
            Assert.StartsWith("fr-FR|", await HeadingAsync(SessionOf(second)), StringComparison.Ordinal);
            await CloseAsync(second);

            Assert.Equal(2, grids.Count);
            await DisposeAsync(worker);
            finished = true;
            await preparation.DisposeAsync();
            Assert.Equal(["session-2", "session-1"], cloud.ReleasedIds);
        }
        finally
        {
            // A failure above must still release the driver, the worker's lease and the grids. The worker's dispose closes its handles.
            try
            {
                if (!finished && worker is not null)
                {
                    await DisposeAsync(worker)
                        .WaitAsync(TimeSpan.FromSeconds(30))
                        .ConfigureAwait(
                            ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext
                        );
                }
            }
            finally
            {
                try
                {
                    if (!finished && preparation is not null)
                    {
                        await preparation
                            .DisposeAsync()
                            .WaitAsync(TimeSpan.FromSeconds(30))
                            .ConfigureAwait(
                                ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext
                            );
                    }
                }
                finally
                {
                    foreach (var grid in grids)
                    {
                        await grid.DisposeAsync();
                    }
                }
            }
        }
    }

    [Fact]
    public async Task Dials_a_playwright_lease_with_connect_and_a_cdp_lease_with_connect_over_cdp()
    {
        var cloud = new ToyCloud
        {
            OnAcquire = (request, token) =>
                Task.FromResult(
                    request.Slot == 0
                        ? Lease("pw", "wss://grid.example/pw")
                        : new BrowserLease { Id = "cdp", CdpEndpoint = "wss://grid.example/cdp" }
                ),
        };
        var dialer = new Dialer();
        var preparation = await PreparedAsync(cloud, 2, dialer);

        // The protocol reaches the workers in what prepare handed them.
        Assert.Equal(
            [("pw", BrowserProtocol.Playwright), ("cdp", BrowserProtocol.Cdp)],
            preparation.Result.Workers!.Select(data => (data.Lease!.Id, data.Lease.Protocol))
        );

        foreach (var slot in new[] { 0, 1 })
        {
            var worker = await StartedAsync(preparation, slot);
            await RunAttemptAsync(worker, "a" + slot);
            await DisposeAsync(worker);
        }

        Assert.Equal(["wss://grid.example/pw"], dialer.PlaywrightEndpoints);
        Assert.Equal(["wss://grid.example/cdp"], dialer.Endpoints);
        await preparation.DisposeAsync();
    }

    [Fact]
    public async Task Refuses_a_playwright_lease_in_attempt_scope_and_gives_it_back_because_that_connection_cannot_be_reattached()
    {
        var cloud = new ToyCloud(BrowserProviderScope.Attempt)
        {
            OnAcquire = (request, token) => Task.FromResult(Lease("pw", "wss://grid.example/pw")),
        };
        var dialer = new Dialer();
        var preparation = await PreparedAsync(cloud, 1, dialer);
        var worker = await StartedAsync(preparation);

        var error = await Assert.ThrowsAsync<EngineException>(() => OpenedAsync(worker, "a1"));

        Assert.Contains("cannot be reattached after a drop", error.Message, StringComparison.Ordinal);
        Assert.Equal(["pw"], cloud.ReleasedIds);
        Assert.Empty(dialer.PlaywrightEndpoints);
    }

    [Fact]
    public async Task Refuses_a_playwright_lease_that_names_a_reconnect_endpoint()
    {
        var cloud = new ToyCloud
        {
            OnAcquire = (request, token) =>
                Task.FromResult(
                    new BrowserLease
                    {
                        Id = "pw",
                        CdpEndpoint = "wss://grid.example/pw",
                        ReconnectEndpoint = "wss://grid.example/again",
                        Protocol = BrowserProtocol.Playwright,
                    }
                ),
        };

        var error = await Assert.ThrowsAnyAsync<Exception>(() => PreparedAsync(cloud, 1));

        Assert.Contains("returned a lease without an id and a cdpEndpoint", error.Message, StringComparison.Ordinal);
    }
}
