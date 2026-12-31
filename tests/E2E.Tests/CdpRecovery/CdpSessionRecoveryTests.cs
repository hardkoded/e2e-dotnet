// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Reflection;
using System.Text.Json;
using E2E.Engine;
using E2E.Internal;
using Microsoft.Playwright;

namespace E2E.Tests.CdpRecovery;

/// <summary>Real CDP transport drops preserve only the dedicated persistent context, never a replacement.</summary>
[Collection(BrowserCollection.Name)]
public sealed class CdpSessionRecoveryTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task Keeps_the_exact_page_document_state_storage_viewport_routes_and_dialog_handlers()
    {
        using var app = await FixtureApp.StartAsync();
        await using var remote = await RemoteChrome.LaunchAsync();
        var provisioned = 0;
        var reconnected = 0;
        var session = await StartAsync(
            app,
            new WebConnectOptions
            {
                CdpEndpoint = _ =>
                {
                    provisioned++;
                    return Task.FromResult<CdpTarget>(remote.Endpoint);
                },
                ReconnectEndpoint = _ =>
                {
                    reconnected++;
                    return Task.FromResult<CdpTarget>(remote.Endpoint);
                },
            }
        );
        var live = WebEngineAdapter.SurfaceOf(session)!;
        try
        {
            var original = live.Page();
            await original.SetViewportSizeAsync(800, 600);
            await original.EvaluateAsync(
                """
                () => {
                  sessionStorage.setItem('attempt', 'kept');
                  localStorage.setItem('login', 'kept');
                  document.cookie = 'session=kept';
                  document.querySelector('input[name=user]').value = 'unsaved';
                }
                """
            );
            var stale = Find(await session.ObserveAsync(None), node => node.Role == "heading");

            // Another tab at the same URL makes URL-based selection ambiguous.
            var other = await live.Context().NewPageAsync();
            await other.GotoAsync(original.Url);
            await other.Locator("h1").EvaluateAsync("node => { node.textContent = 'Wrong tab'; }");

            await ((IBrowserSession)session).RouteAsync(
                global::E2E.Internal.UrlGlob.UrlPattern("**/kept-route", () => "http://x.test/").Matches,
                route => route.FulfillAsync(new RouteFulfillResponse { Status = 200, Body = "route kept" }),
                None
            );
            await ((IBrowserSession)session).OnDialogAsync(DialogHandler.Accept, None);
            await original.Context.Browser!.CloseAsync();

            Assert.Equal(
                "Login",
                await EvaluateAsync<string>(session, "() => document.querySelector('h1').textContent")
            );
            var recovered = live.Page();
            Assert.NotSame(original, recovered);
            Assert.Equal("unsaved", await recovered.Locator("input[name=user]").InputValueAsync());
            Assert.Equal(
                ["kept", "kept", "session=kept"],
                await recovered.EvaluateAsync<string[]>(
                    "() => [sessionStorage.getItem('attempt'), localStorage.getItem('login'), document.cookie]"
                )
            );
            Assert.Equal(800, recovered.ViewportSize!.Width);
            Assert.Equal(600, recovered.ViewportSize!.Height);
            Assert.Equal(
                "route kept",
                await recovered.EvaluateAsync<string>("async () => (await fetch('/kept-route')).text()")
            );
            Assert.True(await recovered.EvaluateAsync<bool>("() => confirm('Handler survived?')"));
            Assert.Equal(
                "NODE_STALE",
                (
                    await Assert.ThrowsAsync<EngineException>(() =>
                        session.PerformAsync(stale, new LocatorAction.Tap(), None)
                    )
                ).Code
            );
            Assert.Equal(
                "NODE_STALE",
                (
                    await Assert.ThrowsAsync<EngineException>(() =>
                        session.SwipeAsync(
                            new LocatorAction.Swipe(ScrollDirection.Down, 0.5, TimeSpan.FromMilliseconds(400)),
                            CancellationToken.None
                        )
                    )
                ).Code
            );
            Assert.Equal(
                "NODE_STALE",
                (
                    await Assert.ThrowsAsync<EngineException>(() =>
                        session.PerformAtAsync(new Point(1, 1), new PointerAction.Tap(), None)
                    )
                ).Code
            );
            // A locate after the recovery stores a ref the page answers now, so an action on it needs no observation (upstream's perform
            // requires one only for the pointer and keyboard paths).
            var fresh = Assert.Single(
                await session.LocateAsync(
                    LocatorExpression.ForRole("heading", "Login", new RoleOptions()),
                    TimeSpan.FromSeconds(10),
                    None
                )
            );
            await session.PerformAsync(fresh, new LocatorAction.Hover(), None);
            await session.ObserveAsync(None);
            await session.PerformAtAsync(new Point(1, 1), new PointerAction.Tap(), None);
            Assert.Equal(1, provisioned);
            Assert.Equal(1, reconnected);
        }
        finally
        {
            var browser = live.Context().Browser!;
            await session.DisposeAsync();
            Assert.False(browser.IsConnected);
            Assert.True(remote.Running);
        }
    }

    [Fact]
    public async Task Observes_a_recovered_page_that_loaded_before_the_drop_without_waiting_for_its_load_again()
    {
        using var app = await FixtureApp.StartAsync();
        await using var remote = await RemoteChrome.LaunchAsync();
        await using var session = await StartAsync(app, Fixed(remote));

        await WebEngineAdapter.SurfaceOf(session)!.Context().Browser!.CloseAsync();
        var heading = LocatorExpression.ForRole("heading", "Login", new RoleOptions());
        Assert.Equal("Login", Assert.Single(await session.LocateAsync(heading, TimeSpan.FromSeconds(10), None)).Name);
        // Less than the 5 s an observation gives a document to reach DOMContentLoaded, which the recovered one already has.
        var observed = await session.ObserveAsync(TimeSpan.FromSeconds(4), CancellationToken.None);
        Assert.Equal(app.Url + "login", observed.Location);
    }

    [Fact]
    public async Task Identifies_the_persistent_browser_by_its_own_endpoint_after_reconnect_too()
    {
        using var app = await FixtureApp.StartAsync();
        await using var remote = await RemoteChrome.LaunchAsync();
        var reported = await BrowserInfo.BrowserIdentityOverCdpTests.RemoteVersionAsync(remote);
        var dials = new List<IBrowser>();
        var engine = new WebEngineAdapter(new WebEngineOptions { Connect = Fixed(remote) })
        {
            ConnectCdp = async (playwright, target, timeout, cancellationToken) =>
            {
                var browser = await BrowserConnection.ConnectCdpAsync(playwright, target, timeout, cancellationToken);
                var spied = VersionSpy.Wrap(browser);
                lock (dials)
                {
                    dials.Add(spied);
                }

                return spied;
            },
        };
        await using var session = await StartAsync(app, engine);

        // One fixture, as a test body keeps it across the reconnect.
        var fixture = BrowserInfo.BrowserInfoHarness.FixtureOf(session, app.Url, None);
        Assert.Equal((BrowserName.Chromium, reported), (fixture.Name, fixture.Version));
        var dropped = WebEngineAdapter.SurfaceOf(session)!.Context().Browser!;
        await dropped.CloseAsync();
        Assert.Equal("Login", await EvaluateAsync<string>(session, "() => document.querySelector('h1').textContent"));

        // Both connections reach the same Chrome, so the value cannot tell them apart: the replacement has to be the one asked.
        Assert.NotSame(dropped, WebEngineAdapter.SurfaceOf(session)!.Context().Browser);
        IBrowser spy;
        lock (dials)
        {
            Assert.Equal(2, dials.Count);
            spy = dials[1];
        }

        var before = VersionSpy.Reads(spy);
        Assert.Equal((BrowserName.Chromium, reported), (fixture.Name, fixture.Version));
        Assert.True(VersionSpy.Reads(spy) > before);
    }

    /// <summary>Counts the <c>Version</c> reads of a Playwright browser, the seam upstream's <c>vi.spyOn(browser, 'version')</c> gives.</summary>
    private class VersionSpy : DispatchProxy
    {
        private IBrowser _target = null!;
        private int _reads;

        public static IBrowser Wrap(IBrowser browser)
        {
            var proxy = Create<IBrowser, VersionSpy>();
            ((VersionSpy)(object)proxy)._target = browser;
            return proxy;
        }

        public static int Reads(IBrowser browser) => Volatile.Read(ref ((VersionSpy)(object)browser)._reads);

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            if (targetMethod!.Name == "get_" + nameof(IBrowser.Version))
            {
                Interlocked.Increment(ref _reads);
            }

            try
            {
                return targetMethod.Invoke(_target, args);
            }
            catch (TargetInvocationException error) when (error.InnerException is not null)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error.InnerException).Throw();
                throw;
            }
        }
    }

    [Fact]
    public async Task Emulates_the_configured_and_requested_media_on_the_persistent_page_after_reconnect_too()
    {
        using var app = await FixtureApp.StartAsync();
        await using var remote = await RemoteChrome.LaunchAsync();
        await using var session = await StartAsync(
            app,
            new WebEngineAdapter(new WebEngineOptions { Connect = Fixed(remote), ColorScheme = WebColorScheme.Dark })
        );
        Task<string?> Media() =>
            EvaluateAsync<string>(
                session,
                "() => `${matchMedia('(prefers-color-scheme: dark)').matches} ${matchMedia('(prefers-reduced-motion: reduce)').matches}`"
            );
        await ((IBrowserSession)session).EmulateMediaAsync(
            new WebMedia { ReducedMotion = WebReducedMotion.Reduce },
            None
        );
        Assert.Equal("true true", await Media());
        var live = WebEngineAdapter.SurfaceOf(session)!;
        var popup = await live.Context()
            .RunAndWaitForPageAsync(() => live.Page().EvaluateAsync("() => { window.open('/'); }"));
        await popup.WaitForLoadStateAsync();
        Assert.True(await popup.EvaluateAsync<bool>("() => matchMedia('(prefers-reduced-motion: reduce)').matches"));
        await live.Context().Browser!.CloseAsync();
        Assert.Equal("Login", await EvaluateAsync<string>(session, "() => document.querySelector('h1').textContent"));
        Assert.Equal("true true", await Media());

        // The app's own tab outlives the transport, and the new one emulates on it again.
        var reopened = WebEngineAdapter
            .SurfaceOf(session)!
            .Context()
            .Pages.Single(page => page.Url.EndsWith('/') && page != WebEngineAdapter.SurfaceOf(session)!.Page());
        Assert.True(await reopened.EvaluateAsync<bool>("() => matchMedia('(prefers-reduced-motion: reduce)').matches"));
    }

    [Fact]
    public async Task Keeps_the_browser_offline_after_reconnect_and_puts_it_back_online_when_the_test_does()
    {
        using var app = await FixtureApp.StartAsync();
        await using var remote = await RemoteChrome.LaunchAsync();
        await using var session = await StartAsync(app, Fixed(remote));
        async Task<bool> Answered() =>
            await EvaluateAsync<bool>(
                session,
                "() => fetch('/form', { cache: 'no-store' }).then((response) => response.ok, () => false)"
            )
                is true;
        var browser = BrowserInfo.BrowserInfoHarness.FixtureOf(session, app.Url, None);
        await browser.SetNetworkAsync(WebNetworkState.Offline);
        Assert.False(await Answered());
        await WebEngineAdapter.SurfaceOf(session)!.Context().Browser!.CloseAsync();
        Assert.Equal("Login", await EvaluateAsync<string>(session, "() => document.querySelector('h1').textContent"));
        Assert.False(await Answered());
        await browser.SetNetworkAsync(WebNetworkState.Online);
        Assert.True(await Answered());
        // The host's browser outlives an attempt that ended offline, and is online again without it.
        await browser.SetNetworkAsync(WebNetworkState.Offline);
        await session.DisposeAsync();
        using (var playwright = await Playwright.CreateAsync())
        {
            var direct = await playwright.Chromium.ConnectOverCDPAsync(remote.Endpoint);
            try
            {
                var page = direct
                    .Contexts[0]
                    .Pages.FirstOrDefault(open => open.Url.EndsWith("/login", StringComparison.Ordinal));
                Assert.NotNull(page);
                Assert.True(
                    await page.EvaluateAsync<bool>(
                        "() => fetch('/form', { cache: 'no-store' }).then((response) => response.ok, () => false)"
                    )
                );
            }
            finally
            {
                await direct.CloseAsync();
            }
        }
    }

    [Fact]
    public async Task Runs_configured_and_test_init_scripts_once_per_document_after_reconnect_too()
    {
        using var app = await FixtureApp.StartAsync();
        await using var remote = await RemoteChrome.LaunchAsync();
        await using var session = await StartAsync(
            app,
            new WebEngineAdapter(
                new WebEngineOptions
                {
                    Connect = Fixed(remote),
                    InitScripts = ["(window.trail ??= []).push('config');"],
                }
            )
        );
        Task<string[]?> Trail() => EvaluateAsync<string[]>(session, "() => window.trail ?? null");
        Assert.Equal<string[]>(["config"], await Trail());
        var test = await WebInitScript
            .FromFunction("() => { (window.trail ??= []).push('test'); }")
            .ReadAsync(
                null,
                Directory.GetCurrentDirectory(),
                (message, cause) => new InvalidOperationException(message, cause),
                None
            );
        await ((IBrowserSession)session).AddInitScriptAsync(test, None);
        await session.OpenAsync(app.Url + "login", None);
        Assert.Equal<string[]>(["config", "test"], await Trail());

        await WebEngineAdapter.SurfaceOf(session)!.Context().Browser!.CloseAsync();
        await session.OpenAsync(app.Url + "login", None);
        Assert.Equal<string[]>(["config", "test"], await Trail());
    }

    [Fact]
    public async Task Reports_each_console_message_and_error_once_across_a_reconnect_from_the_same_screen()
    {
        using var app = await FixtureApp.StartAsync();
        await using var remote = await RemoteChrome.LaunchAsync();
        var reported = new ConcurrentQueue<AppLogEntry>();
        await using var session = await StartAsync(
            app,
            new WebEngineAdapter(
                new WebEngineOptions
                {
                    Connect = new WebConnectOptions
                    {
                        CdpEndpoint = _ => Task.FromResult<CdpTarget>(remote.Endpoint),
                        ReconnectEndpoint = _ => Task.FromResult<CdpTarget>(remote.Endpoint),
                    },
                }
            ),
            appLog: reported.Enqueue
        );
        var fixture = WebEngineAdapter.SurfaceOf(session)!.Page();
        IReadOnlyList<string> Texts() =>
            [
                .. reported
                    .Where(entry =>
                        (entry.Source == AppLogSource.Console && entry.Level != AppLogLevel.Debug)
                        || entry.Source == AppLogSource.Error
                    )
                    .Select(entry => entry.Source == AppLogSource.Error ? entry.Error?.Message ?? "" : entry.Text)
                    .Order(StringComparer.Ordinal),
            ];
        async Task AssertTextsAsync(string[] expected)
        {
            var value = Texts();
            for (var tries = 0; !value.SequenceEqual(expected) && tries < 50; tries++)
            {
                await Task.Delay(100);
                value = Texts();
            }

            Assert.Equal(expected, value);
        }

        await session.OpenAsync(app.Url + "page-errors", None);
        await fixture.EvaluateAsync("() => { console.log('before'); return null; }");
        await AssertTextsAsync(["before", "rejected", "thrown"]);

        await WebEngineAdapter.SurfaceOf(session)!.Context().Browser!.CloseAsync();
        await EvaluateAsync<string>(session, "() => { console.log('after'); return 'ok'; }");

        // Chrome replays the document's earlier entries to the new CDP client, before the one logged after it.
        await AssertTextsAsync(["after", "before", "rejected", "thrown"]);
        var events = reported
            .Where(entry =>
                (entry.Source == AppLogSource.Console && entry.Level != AppLogLevel.Debug)
                || entry.Source == AppLogSource.Error
            )
            .ToList();
        var first = events[0];
        Assert.Matches(@"^tab-\d+$", first.ScreenId ?? "");
        Assert.All(events, entry => Assert.Equal((first.ScreenId, true), (entry.ScreenId, entry.FirstScreen)));
    }

    [Fact]
    public async Task Fails_an_uncertain_click_without_reconnecting_or_dispatching_it_twice()
    {
        using var app = await FixtureApp.StartAsync();
        await using var remote = await RemoteChrome.LaunchAsync();
        var reconnected = 0;
        await using var session = await StartAsync(
            app,
            new WebConnectOptions
            {
                CdpEndpoint = _ => Task.FromResult<CdpTarget>(remote.Endpoint),
                ReconnectEndpoint = _ =>
                {
                    reconnected++;
                    return Task.FromResult<CdpTarget>(remote.Endpoint);
                },
            }
        );
        var page = WebEngineAdapter.SurfaceOf(session)!.Page();
        await page.EvaluateAsync(
            """
            () => {
              sessionStorage.setItem('clicks', '0');
              const button = document.createElement('button');
              button.textContent = 'Purchase';
              button.addEventListener('click', () => {
                sessionStorage.setItem('clicks', String(Number(sessionStorage.getItem('clicks')) + 1));
                // Pause after the mutation so the transport disappears before click completion.
                debugger;
              });
              document.body.append(button);
            }
            """
        );
        var debuggerSession = await page.Context.NewCDPSessionAsync(page);
        await debuggerSession.SendAsync("Debugger.enable");
        debuggerSession.Event("Debugger.paused").OnEvent += (_, _) => _ = page.Context.Browser!.CloseAsync();
        var button = Find(await session.ObserveAsync(None), node => node.Role == "button" && node.Name == "Purchase");
        var error = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(button, new LocatorAction.Tap(), None)
        );
        Assert.False(error.Retryable);
        Assert.Equal(0, reconnected);
        await session.ObserveAsync(None);
        Assert.Equal(
            "1",
            await WebEngineAdapter
                .SurfaceOf(session)!
                .Page()
                .EvaluateAsync<string>("() => sessionStorage.getItem('clicks')")
        );
        Assert.Equal(1, reconnected);
    }

    [Fact]
    public async Task Rejects_a_different_browser_and_never_falls_back_to_the_provisioning_resolver()
    {
        using var app = await FixtureApp.StartAsync();
        await using var remote = await RemoteChrome.LaunchAsync();
        await using var replacement = await RemoteChrome.LaunchAsync();
        var provisioned = 0;
        await using var session = await StartAsync(
            app,
            new WebConnectOptions
            {
                CdpEndpoint = _ =>
                {
                    provisioned++;
                    return Task.FromResult<CdpTarget>(remote.Endpoint);
                },
                ReconnectEndpoint = _ => Task.FromResult<CdpTarget>(replacement.Endpoint),
            }
        );
        await WebEngineAdapter.SurfaceOf(session)!.Context().Browser!.CloseAsync();
        Assert.Contains(
            "different browser",
            (await Assert.ThrowsAsync<EngineException>(() => session.ObserveAsync(None))).Message,
            StringComparison.Ordinal
        );
        Assert.Contains(
            "different browser",
            (await Assert.ThrowsAsync<EngineException>(() => session.ObserveAsync(None))).Message,
            StringComparison.Ordinal
        );
        Assert.Equal(1, provisioned);
        Assert.True(replacement.Running);
    }

    [Fact]
    public async Task Rejects_a_missing_active_target_even_when_another_tab_has_the_same_url()
    {
        using var app = await FixtureApp.StartAsync();
        await using var remote = await RemoteChrome.LaunchAsync();
        await using var session = await StartAsync(app, Fixed(remote));
        var page = WebEngineAdapter.SurfaceOf(session)!.Page();
        var other = await page.Context.NewPageAsync();
        await other.GotoAsync(page.Url);
        await page.CloseAsync();
        await page.Context.Browser!.CloseAsync();
        Assert.Contains(
            "original page no longer exists",
            (await Assert.ThrowsAsync<EngineException>(() => session.ObserveAsync(None))).Message,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Keeps_each_screen_its_id_and_the_first_one_across_a_reconnect_and_asks_each_tab_for_new_evidence()
    {
        using var app = await FixtureApp.StartAsync();
        await using var remote = await RemoteChrome.LaunchAsync();
        await using var session = await StartAsync(app, Fixed(remote));
        var browser = new Browser(
            E2E.Engine.EngineSession.Unwrap(session) as IBrowserSession,
            "web",
            app.Url,
            Directory.GetCurrentDirectory(),
            TimeSpan.FromSeconds(30),
            TimeSpan.FromSeconds(1),
            () => None,
            () => { },
            new SoftFailures()
        );
        static OperationContext On(string screen) => OperationContext.Test with { Screen = screen };
        var heading = LocatorExpression.ForRole("heading", null, new RoleOptions { Exact = true });
        await browser.EvaluateAsync<object>(
            $"void window.open({JsonSerializer.Serialize(app.Url + "login")}, '_blank')"
        );
        await PollAsync(
            async () =>
                (await session.ScreensAsync(OperationContext.Test, None)).Count.ToString(
                    System.Globalization.CultureInfo.InvariantCulture
                ),
            "2"
        );
        var blank = await session.OpenScreenAsync(OperationContext.Test, None);
        var before = await session.ScreensAsync(OperationContext.Test, None);
        Assert.Equal(
            [(true, true), (false, false), (false, false)],
            before.Select(screen => (screen.Active, screen.First))
        );
        var popup = before[1];
        var onFirst = (
            await session.LocateAsync(heading, TimeSpan.FromSeconds(10), On(OperationContext.FirstScreen), None)
        )[0];
        var onPopup = (await session.LocateAsync(heading, TimeSpan.FromSeconds(10), On(popup.Id), None))[0];
        await session.ObserveAsync(On(popup.Id), None);

        await WebEngineAdapter.SurfaceOf(session)!.Context().Browser!.CloseAsync();
        Assert.Equal(before, await session.ScreensAsync(OperationContext.Test, None));
        Assert.Equal(
            "NODE_STALE",
            (
                await Assert.ThrowsAsync<EngineException>(() =>
                    session.PerformAsync(onFirst, new LocatorAction.Tap(), On(OperationContext.FirstScreen), None)
                )
            ).Code
        );
        Assert.Equal(
            "NODE_STALE",
            (
                await Assert.ThrowsAsync<EngineException>(() =>
                    session.PerformAsync(onPopup, new LocatorAction.Tap(), On(popup.Id), None)
                )
            ).Code
        );

        // Evidence is each tab's own: observing the first tab says nothing of the popup.
        await session.ObserveAsync(On(OperationContext.FirstScreen), None);
        await session.PressAsync("Tab", On(OperationContext.FirstScreen), None);
        Assert.Equal(
            "NODE_STALE",
            (await Assert.ThrowsAsync<EngineException>(() => session.PressAsync("Tab", On(popup.Id), None))).Code
        );
        await session.ObserveAsync(On(popup.Id), None);
        await session.PressAsync("Tab", On(popup.Id), None);
        Assert.NotEmpty(await session.LocateAsync(heading, TimeSpan.FromSeconds(10), On(popup.Id), None));
        Assert.Equal("about:blank", (await session.ObserveAsync(On(blank.Id), None)).Location);
        Assert.Equal(
            [true, false, false],
            (await session.ScreensAsync(OperationContext.Test, None)).Select(screen => screen.Active)
        );
    }

    [Fact]
    public async Task Bounds_a_hung_reconnect_resolver_and_propagates_cancellation_to_it()
    {
        using var app = await FixtureApp.StartAsync();
        await using var remote = await RemoteChrome.LaunchAsync();
        CancellationToken? signal = null;
        await using var session = await StartAsync(
            app,
            new WebConnectOptions
            {
                CdpEndpoint = _ => Task.FromResult<CdpTarget>(remote.Endpoint),
                ReconnectEndpoint = abort =>
                {
                    signal = abort;
                    return new TaskCompletionSource<CdpTarget>().Task;
                },
            },
            TimeSpan.FromSeconds(2)
        );
        await WebEngineAdapter.SurfaceOf(session)!.Context().Browser!.CloseAsync();
        Assert.Equal(
            "OPERATION_TIMEOUT",
            (await Assert.ThrowsAsync<EngineException>(() => session.ObserveAsync(None))).Code
        );
        Assert.True(signal?.IsCancellationRequested);
    }

    [Fact]
    public async Task Provisions_a_fresh_browser_for_each_attempt_and_refuses_accidental_reuse()
    {
        using var app = await FixtureApp.StartAsync();
        var hosts = new List<RemoteChrome>();
        var provisioned = 0;
        var reuse = false;
        var engine = new WebEngineAdapter(
            new WebEngineOptions
            {
                Connect = new WebConnectOptions
                {
                    CdpEndpoint = async _ =>
                    {
                        provisioned++;
                        if (!reuse)
                        {
                            hosts.Add(await RemoteChrome.LaunchAsync());
                        }

                        return hosts[^1].Endpoint;
                    },
                    ReconnectEndpoint = _ => Task.FromResult<CdpTarget>(hosts[^1].Endpoint),
                },
            }
        );
        try
        {
            await using (var first = await StartAsync(app, engine))
            {
                await EvaluateAsync<JsonElement?>(first, "() => { localStorage.setItem('attempt', 'a1'); }");
            }

            await using (var second = await StartAsync(app, engine))
            {
                Assert.Null(await EvaluateAsync<string?>(second, "() => localStorage.getItem('attempt')"));
                Assert.Equal(2, provisioned);
            }

            reuse = true;
            var error = await Assert.ThrowsAsync<EngineException>(() => StartAsync(app, engine));
            Assert.Contains("reused a browser", error.Message, StringComparison.Ordinal);
        }
        finally
        {
            foreach (var host in hosts)
            {
                await host.DisposeAsync();
            }
        }
    }

    [Fact]
    public async Task Refuses_a_second_live_handle_while_reconnectEndpoint_is_configured_and_opens_one_again_once_the_first_closed()
    {
        using var app = await FixtureApp.StartAsync();
        var hosts = new List<RemoteChrome>();
        var engine = new WebEngineAdapter(
            new WebEngineOptions
            {
                Connect = new WebConnectOptions
                {
                    // Each attempt provisions a fresh browser, as the persistent mode requires.
                    CdpEndpoint = async _ =>
                    {
                        hosts.Add(await RemoteChrome.LaunchAsync());
                        return hosts[^1].Endpoint;
                    },
                    ReconnectEndpoint = _ => Task.FromResult<CdpTarget>(hosts[^1].Endpoint),
                },
            }
        );
        try
        {
            var first = await StartAsync(app, engine);
            try
            {
                // Two at once, as `context.create()` asks: `reconnectEndpoint(signal)` could not tell which browser dropped.
                var error = await Assert.ThrowsAsync<EngineException>(() => StartAsync(app, engine));
                Assert.Equal("UNSUPPORTED_CAPABILITY", error.Code);
                Assert.Contains("reconnectEndpoint", error.Message, StringComparison.Ordinal);
            }
            finally
            {
                await first.DisposeAsync();
            }

            await using var again = await StartAsync(app, engine);
        }
        finally
        {
            foreach (var host in hosts)
            {
                await host.DisposeAsync();
            }
        }
    }

    [Fact]
    public async Task Shares_recovery_between_concurrent_operations_while_a_cancelled_waiter_dispatches_nothing()
    {
        using var app = await FixtureApp.StartAsync();
        await using var remote = await RemoteChrome.LaunchAsync();
        var endpoint = new TaskCompletionSource<CdpTarget>(TaskCreationOptions.RunContinuationsAsynchronously);
        var requested = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var reconnected = 0;
        await using var session = await StartAsync(
            app,
            new WebConnectOptions
            {
                CdpEndpoint = _ => Task.FromResult<CdpTarget>(remote.Endpoint),
                ReconnectEndpoint = _ =>
                {
                    reconnected++;
                    requested.TrySetResult();
                    return endpoint.Task;
                },
            }
        );
        await WebEngineAdapter.SurfaceOf(session)!.Context().Browser!.CloseAsync();
        var first = EvaluateAsync<string>(session, "() => document.querySelector('h1').textContent");
        await requested.Task;
        using var controller = new CancellationTokenSource();
        var cancelled = session.OpenAsync(app.Url + "form", controller.Token);
        await controller.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelled);
        endpoint.SetResult(remote.Endpoint);
        Assert.Equal("Login", await first);
        Assert.Equal(app.Url + "login", WebEngineAdapter.SurfaceOf(session)!.Page().Url);
        Assert.Equal(1, reconnected);
    }

    [Fact]
    public async Task Counts_reconnect_time_against_the_operation_budget()
    {
        await using var remote = await RemoteChrome.LaunchAsync();
        // The operation budget reads a clock the test moves: the reconnect takes 300 ms of it, and the page script, which never ends on
        // its own, gets the 800 ms that pass once it has started. Real waits would let a loaded runner spend the whole 1 s before the script runs.
        var clock = new Microsoft.Extensions.Time.Testing.FakeTimeProvider();
        var connect = new WebConnectOptions
        {
            CdpEndpoint = _ => Task.FromResult<CdpTarget>(remote.Endpoint),
            ReconnectEndpoint = _ =>
            {
                clock.Advance(TimeSpan.FromMilliseconds(300));
                return Task.FromResult<CdpTarget>(remote.Endpoint);
            },
        };
        // The page is about:blank: the test measures the budget, and a page served over the network is a navigation a loaded runner can abort.
        await using var session = await StartAsync(
            "about:blank",
            "about:blank",
            new WebEngineAdapter(new WebEngineOptions { Connect = connect }) { Clock = clock },
            TimeSpan.FromSeconds(1)
        );
        var live = WebEngineAdapter.SurfaceOf(session)!;
        await live.Context().Browser!.CloseAsync();
        var evaluating = Assert.ThrowsAsync<EngineException>(() =>
            EvaluateAsync<string>(
                session,
                """
                () => {
                  document.body.dataset['started'] = 'true';
                  return new Promise(() => { });
                }
                """
            )
        );
        using var give = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        while (!evaluating.IsCompleted && await StartedAsync(live) != "true")
        {
            await Task.Delay(10, give.Token);
        }

        clock.Advance(TimeSpan.FromMilliseconds(800));
        var error = await evaluating;
        Assert.Equal("OPERATION_TIMEOUT", error.Code);
        Assert.Equal(
            "true",
            await WebEngineAdapter.SurfaceOf(session)!.Page().GetAttributeAsync("body", "data-started")
        );
    }

    /// <summary>The page's <c>data-started</c>, or null while the page is the one that was closed and the session has not yet swapped it for the reconnected one.</summary>
    private static async Task<string?> StartedAsync(LiveSurface live)
    {
        try
        {
            return await live.Page().GetAttributeAsync("body", "data-started");
        }
        catch (PlaywrightException)
        {
            return null;
        }
    }

    [Fact]
    public async Task Recovers_before_arming_a_download_waiter_and_runs_its_trigger_once()
    {
        using var app = await FixtureApp.StartAsync();
        await using var remote = await RemoteChrome.LaunchAsync();
        var artifactsDir = Directory.CreateTempSubdirectory("e2e-cdp-download-").FullName;
        try
        {
            var engine = new WebEngineAdapter(new WebEngineOptions { Connect = Fixed(remote) });
            var session = await engine.StartAsync(
                new EngineStartOptions
                {
                    BaseUrl = app.Url,
                    ArtifactsDir = artifactsDir,
                    ActionTimeout = TimeSpan.FromSeconds(10),
                },
                None
            );
            try
            {
                await session.OpenAsync(app.Url + "login", None);
                var live = WebEngineAdapter.SurfaceOf(session)!;
                await live.Page()
                    .EvaluateAsync(
                        """
                        () => {
                          const link = document.createElement('a');
                          link.href = URL.createObjectURL(new Blob(['download kept']));
                          link.download = 'kept.txt';
                          link.id = 'download';
                          link.textContent = 'Download';
                          document.body.append(link);
                        }
                        """
                    );
                await live.Context().Browser!.CloseAsync();
                var triggered = 0;
                var download = await ((IBrowserSession)session).WaitForDownloadAsync(
                    async () =>
                    {
                        triggered++;
                        await live.Page().Locator("#download").ClickAsync();
                    },
                    TimeSpan.FromSeconds(10),
                    None
                );
                Assert.Equal(1, triggered);
                Assert.Equal("download kept", await File.ReadAllTextAsync(Path.Combine(artifactsDir, download.Path)));
                var failure = new InvalidOperationException("test trigger failed");
                var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    ((IBrowserSession)session).WaitForDownloadAsync(() => throw failure, TimeSpan.FromSeconds(10), None)
                );
                Assert.Same(failure, thrown);
            }
            finally
            {
                await session.DisposeAsync();
            }
        }
        finally
        {
            Directory.Delete(artifactsDir, recursive: true);
        }
    }

    [Fact]
    public async Task Allows_direct_test_code_mouse_input_using_current_geometry_while_observation_derived_taps_stay_stale()
    {
        using var app = await FixtureApp.StartAsync();
        await using var remote = await RemoteChrome.LaunchAsync();
        var reconnected = 0;
        await using var session = await StartAsync(
            app,
            new WebConnectOptions
            {
                CdpEndpoint = _ => Task.FromResult<CdpTarget>(remote.Endpoint),
                ReconnectEndpoint = _ =>
                {
                    reconnected++;
                    return Task.FromResult<CdpTarget>(remote.Endpoint);
                },
            }
        );
        var browser = (IBrowserSession)session;
        var original = WebEngineAdapter.SurfaceOf(session)!.Page();
        await original.EvaluateAsync(
            """
            () => {
              const button = document.createElement('button');
              button.id = 'pointer-target';
              button.textContent = 'Count';
              button.style.cssText = 'position:fixed;left:20px;top:200px;width:120px;height:50px';
              button.addEventListener('click', () => {
                document.body.dataset['clicks'] = String(Number(document.body.dataset['clicks'] ?? 0) + 1);
              });
              document.addEventListener('wheel', (event) => {
                document.body.dataset['wheel'] = String(event.deltaY);
                event.preventDefault();
              }, { passive: false });
              document.body.append(button);
            }
            """
        );
        await session.ObserveAsync(None);
        await original.Locator("#pointer-target").EvaluateAsync("button => { button.style.left = '260px'; }");
        await original.Context.Browser!.CloseAsync();

        var point = (
            await EvaluateAsync<JsonElement>(
                session,
                """
                () => {
                  const bounds = document.querySelector('#pointer-target').getBoundingClientRect();
                  return { x: bounds.left + bounds.width / 2, y: bounds.top + bounds.height / 2 };
                }
                """
            )
        )!;
        var x = point.GetProperty("x").GetSingle();
        var y = point.GetProperty("y").GetSingle();
        Assert.Equal(320, x);
        Assert.Equal(1, reconnected);
        var shown = WebEngineAdapter.PageMembersOf(session)!;
        await shown.TabMouseMoveAsync(x, y, OperationContext.Test, None);
        await shown.TabMouseDownAsync(OperationContext.Test, None);
        await shown.TabMouseUpAsync(OperationContext.Test, None);
        await shown.TabMouseWheelAsync(0, 25, OperationContext.Test, None);
        var wheel = await PollAsync(
            () => EvaluateAsync<string?>(session, "() => document.body.dataset['wheel'] ?? null"),
            "25"
        );
        Assert.Equal("25", wheel);
        Assert.Equal("1", await EvaluateAsync<string?>(session, "() => document.body.dataset['clicks'] ?? null"));

        Assert.Equal(
            "NODE_STALE",
            (
                await Assert.ThrowsAsync<EngineException>(() =>
                    session.PerformAtAsync(new Point(x, y), new PointerAction.Tap(), None)
                )
            ).Code
        );
        await session.ObserveAsync(None);
        await session.PerformAtAsync(new Point(x, y), new PointerAction.Tap(), None);
        Assert.Equal("2", await EvaluateAsync<string?>(session, "() => document.body.dataset['clicks'] ?? null"));
    }

    [Fact]
    public async Task Requires_new_evidence_for_focused_engine_keyboard_input_after_recovery_while_direct_test_input_remains_available()
    {
        using var app = await FixtureApp.StartAsync();
        await using var remote = await RemoteChrome.LaunchAsync();
        await using var session = await StartAsync(app, Fixed(remote));
        var browser = (IBrowserSession)session;
        var page = WebEngineAdapter.SurfaceOf(session)!.Page();
        await page.EvaluateAsync(
            """
            () => {
              const field = document.createElement('input');
              field.id = 'keyboard-target';
              field.value = 'original';
              field.addEventListener('keydown', (event) => {
                if (event.key === 'Enter') document.body.dataset['enters'] = String(Number(document.body.dataset['enters'] ?? 0) + 1);
              });
              document.body.append(field);
              field.focus();
              field.setSelectionRange(field.value.length, field.value.length);
            }
            """
        );
        await session.ObserveAsync(None);
        await page.Context.Browser!.CloseAsync();
        Assert.Equal(
            "NODE_STALE",
            (await Assert.ThrowsAsync<EngineException>(() => session.PressAsync("Enter", None))).Code
        );
        Task<string?> Value() =>
            EvaluateAsync<string?>(session, "() => document.querySelector('#keyboard-target').value");
        Task<string?> Enters() => EvaluateAsync<string?>(session, "() => document.body.dataset['enters'] ?? '0'");
        Assert.Equal("original", await Value());
        Assert.Equal("0", await Enters());
        await browser.KeyboardTypeAsync(" direct", None);
        await browser.KeyboardPressAsync("Enter", None);
        Assert.Equal("original direct", await Value());
        Assert.Equal("1", await Enters());
        Assert.Equal(
            "NODE_STALE",
            (await Assert.ThrowsAsync<EngineException>(() => session.PressAsync("Enter", None))).Code
        );
        await session.ObserveAsync(None);
        await session.PressAsync("Enter", None);
        Assert.Equal("2", await Enters());
    }

    [Fact]
    public async Task Rejects_an_observation_that_finishes_during_recovery_and_still_requires_new_evidence()
    {
        using var app = await FixtureApp.StartAsync();
        await using var remote = await RemoteChrome.LaunchAsync();
        var resumePixels = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cleanupStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var pixelsStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var endpoint = new TaskCompletionSource<CdpTarget>(TaskCreationOptions.RunContinuationsAsynchronously);
        var requested = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var engine = new WebEngineAdapter(
            new WebEngineOptions
            {
                Connect = new WebConnectOptions
                {
                    CdpEndpoint = _ => Task.FromResult<CdpTarget>(remote.Endpoint),
                    ReconnectEndpoint = _ =>
                    {
                        requested.TrySetResult();
                        return endpoint.Task;
                    },
                },
            }
        )
        {
            // Upstream's interceptDocumentReads: the read's own handle tells when the capture started releasing what it read.
            ReadFrame = async (_, reader, arguments) =>
                new ObservationTests.DocumentReads.CountingHandle(
                    await reader.EvaluateHandleAsync(DocumentReader.ReadExpression, arguments),
                    () => cleanupStarted.TrySetResult()
                ),
            CapturePage = async (page, options) =>
            {
                var pixels = await page.ScreenshotAsync(options);
                pixelsStarted.TrySetResult();
                await resumePixels.Task;
                return pixels;
            },
        };
        await using var session = await StartAsync(app, engine);
        var page = WebEngineAdapter.SurfaceOf(session)!.Page();
        var heading = LocatorExpression.ForRole("heading", null, new RoleOptions { Exact = true });
        try
        {
            var oldObservation = session.ObserveAsync(
                new ObserveOptions { Pixels = true },
                TimeSpan.FromSeconds(10),
                None
            );
            await Task.WhenAll(cleanupStarted.Task, pixelsStarted.Task).WaitAsync(TimeSpan.FromSeconds(30));
            await page.Context.Browser!.CloseAsync();
            var recovery = session.LocateAsync(heading, TimeSpan.FromSeconds(10), None);
            await requested.Task.WaitAsync(TimeSpan.FromSeconds(30));
            resumePixels.TrySetResult();
            Assert.Equal(
                EngineErrorCodes.NodeStale,
                (await Assert.ThrowsAsync<EngineException>(() => oldObservation)).Code
            );
            endpoint.TrySetResult(remote.Endpoint);
            await recovery;
            Assert.Equal(
                EngineErrorCodes.NodeStale,
                (
                    await Assert.ThrowsAsync<EngineException>(() =>
                        session.PerformAtAsync(new Point(20, 20), new PointerAction.Tap(), None)
                    )
                ).Code
            );
            await session.ObserveAsync(None);
            await session.PerformAtAsync(new Point(20, 20), new PointerAction.Tap(), None);
        }
        finally
        {
            resumePixels.TrySetResult();
            endpoint.TrySetResult(remote.Endpoint);
        }
    }

    [Fact]
    public async Task Refuses_recovery_when_disconnected_navigation_lost_the_closed_root_tracking_hook()
    {
        using var app = await FixtureApp.StartAsync();
        await using var remote = await RemoteChrome.LaunchAsync();
        await using var session = await StartAsync(app, Fixed(remote));
        await WebEngineAdapter.SurfaceOf(session)!.Context().Browser!.CloseAsync();
        using (var playwright = await Playwright.CreateAsync())
        {
            var hostControl = await playwright.Chromium.ConnectOverCDPAsync(remote.Endpoint);
            try
            {
                var page = hostControl
                    .Contexts[0]
                    .Pages.First(candidate => candidate.Url.EndsWith("/login", StringComparison.Ordinal));
                await page.GotoAsync(app.Url + "form");
                var tracked = await page.EvaluateAsync<bool>(
                    """
                    () => {
                      const shadowHost = document.createElement('div');
                      document.body.append(shadowHost);
                      const root = shadowHost.attachShadow({ mode: 'closed' });
                      root.innerHTML = '<input type="password" value="private">';
                      return Object.prototype.hasOwnProperty.call(globalThis, Symbol.for('e2e.closedShadowRoots'));
                    }
                    """
                );
                Assert.False(tracked);
                Assert.Equal(1, await page.Locator("body").CountAsync());
            }
            finally
            {
                await hostControl.CloseAsync();
            }
        }

        Assert.Equal(
            "ENGINE_FAILURE",
            (await Assert.ThrowsAsync<EngineException>(() => session.ObserveAsync(None))).Code
        );
    }

    [Fact]
    public async Task Reads_password_fields_in_light_and_closed_shadow_DOM_and_captures_the_page_before_and_after_reconnect()
    {
        using var app = await FixtureApp.StartAsync();
        await using var remote = await RemoteChrome.LaunchAsync();
        await using var session = await StartAsync(app, Fixed(remote));
        await WebEngineAdapter
            .SurfaceOf(session)!
            .Page()
            .EvaluateAsync(
                """
                () => {
                  // A polyfill that replaces the global must not hide the record the init script made.
                  Reflect.set(globalThis, 'WeakMap', Map);
                  document.body.innerHTML = '';
                  document.body.style.background = 'blue';
                  const field = document.createElement('input');
                  field.type = 'password';
                  field.value = 'private';
                  field.style.cssText = 'position:fixed;left:20px;top:20px;width:180px;height:40px;border:0;background:red;color:red';
                  document.body.append(field);
                  const shadowHost = document.createElement('div');
                  document.body.append(shadowHost);
                  const root = shadowHost.attachShadow({ mode: 'closed' });
                  const hiddenField = field.cloneNode(true);
                  hiddenField.style.top = '80px';
                  root.append(hiddenField);
                }
                """
            );
        foreach (var reconnect in new[] { false, true })
        {
            if (reconnect)
            {
                await WebEngineAdapter.SurfaceOf(session)!.Context().Browser!.CloseAsync();
            }

            var observation = await session.ObserveAsync(None);
            Assert.Equal(2, WebSemanticsTests.Flatten(observation.Roots).Count(node => node.States?.Secure == true));
            var snapshot = await session.ScreenshotAsync(None);
            var image = ImageOps.DecodePng(snapshot.Png);
            Assert.Equal([255, 0, 0, 255], PixelAt(image, 150, 40));
            Assert.Equal([255, 0, 0, 255], PixelAt(image, 150, 100));
            Assert.Equal([0, 0, 255, 255], PixelAt(image, 300, 160));
        }
    }

    private static byte[] PixelAt(RgbaImage image, int x, int y)
    {
        var at = ((y * image.Width) + x) * 4;
        return image.Data[at..(at + 4)];
    }

    private static WebConnectOptions Fixed(RemoteChrome remote) =>
        new()
        {
            CdpEndpoint = _ => Task.FromResult<CdpTarget>(remote.Endpoint),
            ReconnectEndpoint = _ => Task.FromResult<CdpTarget>(remote.Endpoint),
        };

    /// <summary>Starts the engine's attempt against a host-provisioned browser and opens <c>/login</c>.</summary>
    private static Task<IEngineSession> StartAsync(
        TinySite app,
        WebConnectOptions connect,
        TimeSpan? actionTimeout = null,
        Action<AppLogEntry>? appLog = null
    )
    {
        return StartAsync(app, new WebEngineAdapter(new WebEngineOptions { Connect = connect }), actionTimeout, appLog);
    }

    private static Task<IEngineSession> StartAsync(
        TinySite app,
        WebEngineAdapter engine,
        TimeSpan? actionTimeout = null,
        Action<AppLogEntry>? appLog = null
    ) => StartAsync(app.Url, app.Url + "login", engine, actionTimeout, appLog);

    /// <summary>Starts the engine's attempt at <paramref name="baseUrl"/> and opens <paramref name="loginUrl"/>; a page that is not served over the network cannot be aborted by a loaded runner.</summary>
    [SlopwatchSuppress(
        "SW003",
        "The retry loop deliberately ignores OPERATION_TIMEOUT for a cold browser until the third attempt"
    )]
    private static async Task<IEngineSession> StartAsync(
        string baseUrl,
        string loginUrl,
        WebEngineAdapter engine,
        TimeSpan? actionTimeout = null,
        Action<AppLogEntry>? appLog = null
    )
    {
        var session = await engine.StartAsync(
            new EngineStartOptions
            {
                BaseUrl = baseUrl,
                ActionTimeout = actionTimeout ?? TimeSpan.FromSeconds(10),
                AppLog = appLog,
            },
            None
        );
        try
        {
            // Upstream opens /login under its own 10 s operation and gives only the operation under test the short budget. The session here
            // has one budget, so a short one also bounds this first navigation, and a cold Chrome on a loaded runner can outlast it. A second
            // try finds the page warm and the app's responses cached.
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    await session.OpenAsync(loginUrl, None);
                    break;
                }
                catch (EngineException failure)
                    when (actionTimeout is not null && failure.Code == "OPERATION_TIMEOUT" && attempt < 3) { }
            }

            return session;
        }
        catch
        {
            await session.DisposeAsync();
            throw;
        }
    }

    private static async Task<T?> EvaluateAsync<T>(IEngineSession session, string expression)
    {
        var result = await ((IBrowserSession)session).EvaluateAsync(expression, null, hasArg: false, None);
        return result is { } element ? element.Deserialize<T>() : default;
    }

    private static async Task<string?> PollAsync(Func<Task<string?>> read, string expected)
    {
        var value = await read();
        for (var tries = 0; value != expected && tries < 50; tries++)
        {
            await Task.Delay(100);
            value = await read();
        }

        return value;
    }

    private static SemanticNode Find(Observation observation, Func<SemanticNode, bool> predicate) =>
        Flatten(observation.Roots).First(predicate);

    private static IEnumerable<SemanticNode> Flatten(IEnumerable<SemanticNode> nodes)
    {
        foreach (var node in nodes)
        {
            yield return node;
            foreach (var child in Flatten(node.Children ?? []))
            {
                yield return child;
            }
        }
    }
}
