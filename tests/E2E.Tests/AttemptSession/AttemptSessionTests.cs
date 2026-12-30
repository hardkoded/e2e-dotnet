// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;
using Microsoft.Extensions.Time.Testing;
using Microsoft.Playwright;

namespace E2E.Tests.AttemptSession;

/// <summary>An attempt owns pending connections and rejects work from retired generations.</summary>
public sealed class AttemptSessionTests
{
    private const string Url = "http://app.test/";

    private static readonly CancellationToken None = CancellationToken.None;

    // Context ids are refused once any attempt in the process rode them, so each test has its own.
    private readonly string _run = Guid.NewGuid().ToString("N");
    private readonly List<IBrowser> _connections = [];
    private readonly List<TimeSpan> _dialTimeouts = [];
    private int _connects;

    [Fact]
    public async Task Detaches_an_unresolved_identity_before_its_response_arrives_and_cannot_overwrite_the_next_attempt()
    {
        var response = new TaskCompletionSource<JsonElement?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var old = Remote("old", response.Task);
        var current = Remote("current");
        _connections.AddRange([old.Browser, current.Browser]);
        using var cancel = new CancellationTokenSource();
        var starting = Engine().StartAsync(Start(), cancel.Token);
        await PollAsync(() => old.SendCalls == 1);
        await cancel.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => starting);
        Assert.True(old.CloseCalls >= 1);
        await using var next = await Engine().StartAsync(Start(), None);
        response.SetResult(FakeRemote.Json("""{"browserContextIds":[],"defaultBrowserContextId":"old"}"""));
        await PollAsync(() => old.CloseCalls > 1);
        Assert.Same(current.Context, WebEngineAdapter.SurfaceOf(next)!.Context());
    }

    /// <summary>A page target that closes when told, as a tab the app or a test closes; <paramref name="openerId"/> makes it one the app opened (upstream's <c>closable</c>).</summary>
    private static (FakeTarget Target, Action Close) Closable(string id, string? openerId = null)
    {
        var target = FakeTarget.Create(
            id,
            openerId is null
                ? null
                : Task.FromResult<JsonElement?>(
                    FakeRemote.Json($$$"""{"targetInfo":{"targetId":"{{{id}}}","openerId":"{{{openerId}}}"}}""")
                )
        );
        var closing = new List<EventHandler<IPage>>();
        target.PageFake.Members["get_Url"] = _ => "http://app/" + id;
        target.PageFake.Members["add_Close"] = args =>
        {
            closing.Add((EventHandler<IPage>)args[0]!);
            return null;
        };
        return (target, () =>
        {
            target.Closed = true;
            foreach (var listener in closing.ToArray())
            {
                listener(null, target.Page);
            }
        });
    }

    [Fact]
    public async Task Never_makes_a_tab_the_app_opened_the_first_one_whichever_of_its_joining_and_the_last_tab_closing_came_first()
    {
        foreach (var order in new[] { "joined, then closed", "closed, then joined" })
        {
            // A context id is refused once any attempt rode it, so each order has its own.
            var current = Remote("current " + order);
            var (first, closeFirst) = Closable("first");
            current.Pages.Add(first.Page);
            _connections.Add(current.Browser);
            await using var owner = await Engine().StartAsync(Start(), None);
            await owner.OpenAsync(Url, None);
            var tabs = WebEngineAdapter.TabsOf(owner);
            Assert.Same(first.Page, tabs.Named(OperationContext.FirstScreen).Page);
            var (popup, _) = Closable("popup", "first");
            if (order == "joined, then closed")
            {
                current.Popup(popup.Page);
                await PollAsync(() => tabs.Open.Count == 2);
            }

            closeFirst();
            await WebEngineAdapter.TabsSettledAsync(owner);
            if (order == "closed, then joined")
            {
                Assert.Empty(tabs.Open);
                current.Popup(popup.Page);
                await PollAsync(() => tabs.Open.Count == 1);
            }

            var joined = Assert.Single(tabs.Open);
            Assert.Same(popup.Page, joined.Page);
            Assert.False(tabs.IsFirst(joined), order);
            var closed = Assert.Throws<TestException>(() => tabs.Named(OperationContext.FirstScreen));
            Assert.Equal("ACTION_FAILED", closed.Code);
            Assert.Equal(
                "the first screen, the one `screen` stays on, has closed; context.screens() lists the open ones",
                closed.Message
            );
        }
    }

    [Fact]
    public async Task Leaves_the_persistent_page_at_the_window_size_under_viewport_null()
    {
        var current = Remote("current");
        _connections.Add(current.Browser);
        var active = FakeTarget.Create("page");
        current.Pages.Add(active.Page);
        await using var owner = await Engine(followWindow: true).StartAsync(Start(), None);
        await owner.OpenAsync(Url, None);
        Assert.Empty(active.ViewportCalls);
    }

    [Fact]
    public async Task Serves_the_first_page_from_the_persistent_browsers_own_tab_on_a_fresh_document_and_opens_a_new_tab_after_it_closed()
    {
        var current = Remote("current");
        var initial = FakeTarget.Create("initial");
        var opened = FakeTarget.Create("opened");
        current.Pages.Add(initial.Page);
        var newPage = 0;
        current.ContextFake.Members["NewPageAsync"] = _ =>
        {
            newPage++;
            return Task.FromResult(opened.Page);
        };
        _connections.Add(current.Browser);
        await using var owner = await Engine().StartAsync(Start(), None);
        await owner.OpenAsync(Url, None);
        Assert.Same(initial.Page, WebEngineAdapter.SurfaceOf(owner)!.Page());
        Assert.Equal("about:blank", initial.Gotos[0].Url);
        Assert.Equal(0, newPage);
        initial.Closed = true;
        await owner.OpenAsync(Url, None);
        Assert.Same(opened.Page, WebEngineAdapter.SurfaceOf(owner)!.Page());
        Assert.Equal(1, newPage);
    }

    [Fact]
    public async Task Opens_a_new_tab_when_the_persistent_browsers_own_tab_does_not_reach_about_blank_in_time()
    {
        var current = Remote("current");
        var initial = FakeTarget.Create("initial");
        var opened = FakeTarget.Create("opened");
        initial.PageFake.Members["GotoAsync"] = args =>
        {
            initial.Gotos.Add(((string)args[0]!, ((PageGotoOptions?)args[1])?.Timeout));
            return Task.FromException<IResponse?>(new PlaywrightException("Timeout 10000ms exceeded."));
        };
        current.Pages.Add(initial.Page);
        var newPage = 0;
        current.ContextFake.Members["NewPageAsync"] = _ =>
        {
            newPage++;
            return Task.FromResult(opened.Page);
        };
        _connections.Add(current.Browser);
        await using var owner = await Engine().StartAsync(Start(), None);

        // The navigation is bounded by upstream's attach timeout (10 s), never the configured action timeout (1 s).
        Assert.Same(opened.Page, await WebEngineAdapter.EnsurePageAsync(owner));
        Assert.Equal(1, newPage);
        Assert.Equal(("about:blank", 10_000f), Assert.Single(initial.Gotos));
        // The failed navigation did not take the tab, so it stays left out for good.
        Assert.True(WebEngineAdapter.IsLeftOut(owner, initial.Page));
    }

    [Fact]
    public async Task Leaves_the_persistent_tab_on_its_earlier_document_until_the_attempts_first_page_opens()
    {
        var current = Remote("current");
        var initial = FakeTarget.Create("initial");
        var calls = new List<string>();
        initial.PageFake.Members["GotoAsync"] = args =>
        {
            calls.Add($"goto {args[0]}");
            return Task.FromResult<IResponse?>(null);
        };
        current.Pages.Add(initial.Page);
        var recorded = false;
        current.ContextFake.Members["AddInitScriptAsync"] = _ =>
        {
            if (!recorded)
            {
                recorded = true;
                calls.Add("configure");
            }

            return Task.FromResult(FakeRemote.Registration);
        };
        _connections.Add(current.Browser);
        await using var owner = await Engine().StartAsync(Start(), None);
        await WebEngineAdapter.EnsurePageAsync(owner);
        Assert.Equal(["configure", "goto about:blank"], calls);
    }

    [Fact]
    public async Task Opens_a_fresh_page_instead_of_adopting_a_second_tab_that_kept_its_earlier_document_if_the_initial_tab_closes()
    {
        var current = Remote("current");
        var first = FakeTarget.Create("first");
        var second = FakeTarget.Create("second");
        var fresh = FakeTarget.Create("fresh");
        var firstClosed = false;
        var secondCalls = new List<string>();
        first.PageFake.Members["get_IsClosed"] = _ => firstClosed;
        second.PageFake.Members["GotoAsync"] = args =>
        {
            secondCalls.Add($"goto {args[0]}");
            return Task.FromResult<IResponse?>(null);
        };
        current.Pages.Add(first.Page);
        current.Pages.Add(second.Page);
        _connections.Add(current.Browser);
        await using var owner = await Engine().StartAsync(Start(), None);
        firstClosed = true;
        current.Pages.Add(fresh.Page);
        Assert.Same(fresh.Page, await WebEngineAdapter.EnsurePageAsync(owner));
        Assert.Empty(secondCalls);
    }

    [Fact]
    public async Task Leaves_the_tabs_documents_alone_when_it_reconnects()
    {
        var original = Remote("current");
        var recovered = Remote("current");
        var tab = FakeTarget.Create("tab");
        var calls = new List<string>();
        tab.PageFake.Members["GotoAsync"] = args =>
        {
            calls.Add($"goto {args[0]}");
            return Task.FromResult<IResponse?>(null);
        };
        recovered.Pages.Add(tab.Page);
        _connections.Add(original.Browser);
        _connections.Add(recovered.Browser);
        var originalConfigured = false;
        original.ContextFake.Members["AddInitScriptAsync"] = _ =>
        {
            if (!originalConfigured)
            {
                originalConfigured = true;
                calls.Add("configure");
            }

            return Task.FromResult(FakeRemote.Registration);
        };
        var recoveredConfigured = false;
        recovered.ContextFake.Members["AddInitScriptAsync"] = _ =>
        {
            if (!recoveredConfigured)
            {
                recoveredConfigured = true;
                calls.Add("configure");
            }

            return Task.FromResult(FakeRemote.Registration);
        };
        await using var owner = await Engine().StartAsync(Start(), None);
        original.Disconnect();
        await owner.ScreensAsync(OperationContext.Test, None);
        Assert.Same(recovered.Browser, WebEngineAdapter.SurfaceOf(owner)!.Context().Browser);
        Assert.Equal(["configure", "configure"], calls);
    }

    [Fact]
    public async Task Leaves_out_a_popup_of_another_clients_tab_that_the_browser_lists_before_its_opener_when_it_reconnects()
    {
        var original = Remote("current");
        var recovered = Remote("current");
        var (popup, _) = Closable("popup", "other");
        var (other, _) = Closable("other");
        recovered.Pages.Add(popup.Page);
        recovered.Pages.Add(other.Page);
        _connections.Add(original.Browser);
        _connections.Add(recovered.Browser);
        await using var owner = await Engine().StartAsync(Start(), None);
        original.Disconnect();
        await owner.ScreensAsync(OperationContext.Test, None);
        Assert.True(WebEngineAdapter.IsLeftOut(owner, popup.Page));
        Assert.True(WebEngineAdapter.IsLeftOut(owner, other.Page));
    }

    [Fact]
    public async Task Discards_a_replacement_first_tab_when_its_open_times_out_during_preparation()
    {
        var current = Remote("current");
        var (first, closeFirst) = Closable("first");
        current.Pages.Add(first.Page);
        _connections.Add(current.Browser);
        await using var owner = await Engine().StartAsync(Start(), None);
        await WebEngineAdapter.EnsurePageAsync(owner);
        var (popup, _) = Closable("popup", "first");
        current.Popup(popup.Page);
        var tabs = WebEngineAdapter.TabsOf(owner);
        await PollAsync(() => tabs.Open.Count == 2);
        closeFirst();
        await WebEngineAdapter.TabsSettledAsync(owner);
        Assert.Same(popup.Page, WebEngineAdapter.SurfaceOf(owner)!.Page());

        var (replacement, closeReplacement) = Closable("replacement");
        using var controller = new CancellationTokenSource();
        var closes = 0;
        replacement.PageFake.Members["CloseAsync"] = _ =>
        {
            Interlocked.Increment(ref closes);
            closeReplacement();
            return Task.CompletedTask;
        };
        replacement.PageFake.Members["SetViewportSizeAsync"] = _ =>
        {
            controller.Cancel();
            return Task.CompletedTask;
        };
        current.Pages.Add(replacement.Page);
        var video = new OpenedPages();
        WebEngineAdapter.SetVideo(owner, video);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            WebEngineAdapter.EnsurePageAsync(owner, true, controller.Token)
        );
        Assert.DoesNotContain(replacement.Page, video.Opened);
        Assert.Equal(1, closes);
        Assert.Same(popup.Page, Assert.Single(tabs.Open).Page);
        Assert.Same(popup.Page, WebEngineAdapter.SurfaceOf(owner)!.Page());
    }

    /// <summary>A recording that notes the pages it was told opened.</summary>
    private sealed class OpenedPages : IAttemptVideo
    {
        public List<IPage> Opened { get; } = [];

        public Task ArmAsync(IPage? page, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task PageOpenedAsync(IPage page)
        {
            Opened.Add(page);
            return Task.CompletedTask;
        }

        public Task PageClosingAsync() => Task.CompletedTask;

        public Task PageClosedAsync() => Task.CompletedTask;

        public Task<IReadOnlyList<VideoSegment>> StopAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<VideoSegment>>([]);

        public Task AbandonAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    [Fact]
    public async Task Shares_one_pending_page_between_concurrent_first_page_operations()
    {
        var current = Remote("current");
        var opened = FakeTarget.Create("opened");
        var pending = new TaskCompletionSource<IPage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var newPage = 0;
        current.ContextFake.Members["NewPageAsync"] = _ =>
        {
            newPage++;
            return pending.Task;
        };
        _connections.Add(current.Browser);
        await using var owner = await Engine().StartAsync(Start(), None);
        var opening = Task.WhenAll(owner.OpenAsync(Url, None), owner.OpenAsync(Url, None));
        await PollAsync(() => newPage == 1);
        pending.SetResult(opened.Page);
        await opening;
        Assert.Equal(1, newPage);
        Assert.Same(opened.Page, WebEngineAdapter.SurfaceOf(owner)!.Page());
    }

    [Fact]
    public async Task Opens_a_new_tab_in_an_ordinary_context_whatever_pages_the_browser_already_shows()
    {
        var existing = FakeTarget.Create("existing").Page;
        var opened = FakeTarget.Create("opened").Page;
        var newPage = 0;
        var (context, contextFake) = Fake<IBrowserContext>.New();
        contextFake.Members["get_Pages"] = _ => (IReadOnlyList<IPage>)[existing];
        contextFake.Members["NewPageAsync"] = _ =>
        {
            newPage++;
            return Task.FromResult(opened);
        };
        contextFake.Members["AddInitScriptAsync"] = _ => Task.FromResult(FakeRemote.Registration);
        contextFake.Members["add_Page"] = _ => null;
        contextFake.Members["CloseAsync"] = _ => Task.CompletedTask;
        var (browser, browserFake) = Fake<IBrowser>.New();
        browserFake.Members["NewContextAsync"] = _ => Task.FromResult(context);
        browserFake.Members["CloseAsync"] = _ => Task.CompletedTask;
        _connections.Add(browser);
        var engine = new WebEngineAdapter(
            new WebEngineOptions
            {
                Viewport = new WebViewport(320, 200),
                Connect = new WebConnectOptions { CdpEndpoint = _ => Task.FromResult<CdpTarget>("provisioned") },
            }
        )
        {
            CreatePlaywright = FakeRemote.Playwright,
            ConnectCdp = ConnectAsync,
            RegisterCdpSelectors = (_, _, _) => Task.CompletedTask,
            Clock = new FakeTimeProvider(),
        };
        await using var owner = await engine.StartAsync(Start(), None);
        await owner.OpenAsync(Url, None);
        Assert.Same(opened, WebEngineAdapter.SurfaceOf(owner)!.Page());
        Assert.Equal(1, newPage);
    }

    [Fact]
    public async Task Refuses_a_viewport_that_is_not_whole_pixels_keeps_a_copy_of_the_one_it_accepts_and_resizes_an_open_page()
    {
        var current = Remote("current");
        _connections.Add(current.Browser);
        var active = FakeTarget.Create("page");
        current.Pages.Add(active.Page);
        await using var owner = await Engine(followWindow: true).StartAsync(Start(), None);
        var browser = (IBrowserSession)owner;

        // Not ported: 390.5x600. A fractional pixel cannot be passed as an int.
        var refused = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            browser.SetViewportAsync(390, -1, None)
        );
        Assert.Contains("whole, non-negative pixels, got 390x-1", refused.Message, StringComparison.Ordinal);
        Assert.Empty(active.ViewportCalls);
        await browser.SetViewportAsync(390, 600, None);
        Assert.Empty(active.ViewportCalls);
        await owner.OpenAsync(Url, None);
        Assert.NotEmpty(active.ViewportCalls);
        Assert.All(active.ViewportCalls, call => Assert.Equal((390, 600), call));
        await browser.SetViewportAsync(800, 600, None);
        Assert.Equal((800, 600), active.ViewportCalls[^1]);
    }

    // .NET-only (no upstream `it`): Playwright's setViewportSize has no timeout, so the engine bounds it, invalidates the
    // abandoned write and releases its gate for a later viewport change.
    [Fact]
    public async Task Times_out_a_viewport_write_that_never_answers_without_holding_the_next_one()
    {
        var current = Remote("current");
        _connections.Add(current.Browser);
        var active = FakeTarget.Create("page");
        current.Pages.Add(active.Page);
        await using var owner = await Engine(followWindow: true).StartAsync(Start(), None);
        var browser = (IBrowserSession)owner;
        await owner.OpenAsync(Url, None);
        var never = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        active.PageFake.Members["SetViewportSizeAsync"] = _ => never.Task;

        var first = await Assert
            .ThrowsAsync<EngineException>(() => browser.SetViewportAsync(800, 600, None))
            .WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal("OPERATION_TIMEOUT", first.Code);
        var second = await Assert
            .ThrowsAsync<EngineException>(() => browser.SetViewportAsync(1024, 768, None))
            .WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal("OPERATION_TIMEOUT", second.Code);
    }

    // .NET-only (no upstream `it`): a late completion of an abandoned Playwright viewport write can leave its metrics
    // cache stale, so the engine reapplies the current viewport and corrects the window once it settles.
    [Fact]
    public async Task Recovers_the_latest_viewport_when_an_abandoned_write_completes_late()
    {
        var current = Remote("current");
        _connections.Add(current.Browser);
        var active = FakeTarget.Create("page");
        current.Pages.Add(active.Page);
        await using var owner = await Engine(followWindow: true).StartAsync(Start(), None);
        var browser = (IBrowserSession)owner;
        await owner.OpenAsync(Url, None);

        var state = new object();
        var first = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var viewport = new PageViewportSizeResult { Width = 320, Height = 200 };
        (int Width, int Height) cache = (320, 200);
        var windowWidth = 320;
        var windowHeight = 200;
        var calls = 0;
        active.SessionFake.Members["SendAsync"] = args =>
        {
            switch ((string)args[0]!)
            {
                case "Browser.getVersion":
                    return Task.FromResult<JsonElement?>(FakeRemote.Json("""{"userAgent":"HeadlessChrome/1"}"""));
                case "Browser.getWindowForTarget":
                    lock (state)
                    {
                        return Task.FromResult<JsonElement?>(
                            FakeRemote.Json(
                                JsonSerializer.Serialize(
                                    new { windowId = 1, bounds = new { width = windowWidth, height = windowHeight } }
                                )
                            )
                        );
                    }
                case "Browser.setWindowBounds":
                    var parameters = (Dictionary<string, object>)args[1]!;
                    var bounds = (Dictionary<string, object>)parameters["bounds"]!;
                    lock (state)
                    {
                        windowWidth = (int)bounds["width"]!;
                        windowHeight = (int)bounds["height"]!;
                    }

                    return Task.FromResult<JsonElement?>(FakeRemote.Json("{}"));
                default:
                    return Task.FromResult<JsonElement?>(FakeRemote.Json("{}"));
            }
        };
        active.PageFake.Members["get_ViewportSize"] = _ => viewport;
        active.PageFake.Members["SetViewportSizeAsync"] = args =>
        {
            var width = (int)args[0]!;
            var height = (int)args[1]!;
            var call = Interlocked.Increment(ref calls);
            lock (state)
            {
                active.ViewportCalls.Add((width, height));
                viewport = new PageViewportSizeResult { Width = width, Height = height };
                if (cache == (width, height))
                {
                    return Task.CompletedTask;
                }

                windowWidth = width;
                windowHeight = height + 87;
            }

            if (call == 1)
            {
                return first.Task.ContinueWith(
                    _ =>
                    {
                        lock (state)
                        {
                            cache = (width, height);
                        }
                    },
                    CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default
                );
            }

            lock (state)
            {
                cache = (width, height);
            }

            return Task.CompletedTask;
        };
        var (handle, handleFake) = Fake<IJSHandle>.New();
        handleFake.Members["EvaluateAsync"] = _ => Task.FromResult<JsonElement?>(null);
        handleFake.Members["DisposeAsync"] = _ => ValueTask.CompletedTask;
        active.PageFake.Members["EvaluateHandleAsync"] = _ => Task.FromResult(handle);

        var timedOut = await Assert
            .ThrowsAsync<EngineException>(() => browser.SetViewportAsync(800, 600, None))
            .WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal("OPERATION_TIMEOUT", timedOut.Code);

        await browser.SetViewportAsync(1024, 768, None);
        lock (state)
        {
            Assert.Equal(1024, viewport.Width);
            Assert.Equal(768, viewport.Height);
            Assert.Equal((1024, 768), (windowWidth, windowHeight));
        }

        first.SetResult();
        await PollAsync(() =>
        {
            lock (state)
            {
                return cache == (1024, 768) && windowWidth == 1024 && windowHeight == 768;
            }
        });
        lock (state)
        {
            Assert.Equal((1024, 768), cache);
            Assert.Equal((1024, 768), (viewport.Width, viewport.Height));
            Assert.Equal((1024, 768), (windowWidth, windowHeight));
        }
    }

    [Fact]
    public async Task Reads_a_failed_navigation_as_offline_only_while_a_test_holds_a_connected_browser_with_an_open_page_offline()
    {
        var current = Remote("current");
        var initial = FakeTarget.Create("initial");
        current.Pages.Add(initial.Page);
        _connections.Add(current.Browser);
        await using var owner = await Engine().StartAsync(Start(), None);
        await WebEngineAdapter.EnsurePageAsync(owner);
        Assert.False(WebEngineAdapter.NavigatedOffline(owner));
        await ((IBrowserSession)owner).SetOfflineAsync(true, None);
        Assert.True(current.OfflineCalls[^1]);
        Assert.True(WebEngineAdapter.NavigatedOffline(owner));
        // A page that closed or a browser that dropped failed the navigation itself.
        initial.Closed = true;
        Assert.False(WebEngineAdapter.NavigatedOffline(owner));
        initial.Closed = false;
        current.Disconnect();
        Assert.False(WebEngineAdapter.NavigatedOffline(owner));
    }

    [Fact]
    public async Task Emulates_the_configured_media_on_each_page_it_opens_and_merges_a_change_into_it_for_the_rest_of_the_attempt()
    {
        var current = Remote("current");
        var initial = FakeTarget.Create("initial");
        var opened = FakeTarget.Create("opened");
        current.Pages.Add(initial.Page);
        current.ContextFake.Members["NewPageAsync"] = _ => Task.FromResult(opened.Page);
        _connections.Add(current.Browser);
        await using var owner = await Engine(colorScheme: WebColorScheme.Dark).StartAsync(Start(), None);
        await owner.OpenAsync(Url, None);
        Assert.Equal([(ColorScheme.Dark, null)], initial.Emulated);
        var browser = (IBrowserSession)owner;
        await browser.EmulateMediaAsync(new WebMedia { ReducedMotion = WebReducedMotion.Reduce }, None);
        Assert.Equal((ColorScheme.Dark, ReducedMotion.Reduce), initial.Emulated[^1]);
        await browser.EmulateMediaAsync(new WebMedia { ColorScheme = WebColorScheme.Light }, None);
        initial.Closed = true;
        await owner.OpenAsync(Url, None);
        Assert.Equal([(ColorScheme.Light, ReducedMotion.Reduce)], opened.Emulated);
    }

    [Fact]
    public async Task Emulates_the_attempts_media_on_a_tab_the_app_opens_itself_as_it_appears_and_when_a_test_changes_it()
    {
        var current = Remote("current");
        var initial = FakeTarget.Create("initial");
        current.Pages.Add(initial.Page);
        _connections.Add(current.Browser);
        await using var owner = await Engine(colorScheme: WebColorScheme.Dark).StartAsync(Start(), None);
        await owner.OpenAsync(Url, None);
        var popup = FakeTarget.Create("popup");
        current.Popup(popup.Page);
        Assert.Equal([(ColorScheme.Dark, null)], popup.Emulated);
        await ((IBrowserSession)owner).EmulateMediaAsync(
            new WebMedia { ReducedMotion = WebReducedMotion.Reduce },
            None
        );
        Assert.Equal((ColorScheme.Dark, ReducedMotion.Reduce), initial.Emulated[^1]);
        Assert.Equal((ColorScheme.Dark, ReducedMotion.Reduce), popup.Emulated[^1]);
    }

    [Fact]
    public async Task Ignores_a_tab_the_app_closes_while_the_media_reaches_it_and_reports_one_still_open()
    {
        var current = Remote("current");
        var initial = FakeTarget.Create("initial");
        current.Pages.Add(initial.Page);
        _connections.Add(current.Browser);
        await using var owner = await Engine(colorScheme: WebColorScheme.Dark).StartAsync(Start(), None);
        await owner.OpenAsync(Url, None);
        var browser = (IBrowserSession)owner;
        var closing = FakeTarget.Create("closing");
        closing.PageFake.Members["EmulateMediaAsync"] = _ =>
        {
            closing.Closed = true;
            throw new PlaywrightException("Target page, context or browser has been closed");
        };
        current.Pages.Add(closing.Page);
        await browser.EmulateMediaAsync(new WebMedia { ReducedMotion = WebReducedMotion.Reduce }, None);
        var broken = FakeTarget.Create("broken");
        broken.PageFake.Members["EmulateMediaAsync"] = _ => throw new PlaywrightException("Protocol error");
        current.Pages.Add(broken.Page);
        var error = await Assert.ThrowsAsync<EngineException>(() =>
            browser.EmulateMediaAsync(new WebMedia { ColorScheme = WebColorScheme.Light }, None)
        );
        Assert.Contains("Protocol error", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Keeps_both_concurrent_media_changes_when_the_first_call_finishes_last()
    {
        var current = Remote("current");
        var active = FakeTarget.Create("page");
        var applied = new List<(ColorScheme? ColorScheme, ReducedMotion? ReducedMotion)>();
        var firstResponse = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;

        // The first call settles last, as a slow protocol round trip would.
        active.PageFake.Members["EmulateMediaAsync"] = args =>
        {
            var options = (PageEmulateMediaOptions)args[0]!;
            return ++calls == 1
                ? firstResponse.Task.ContinueWith(
                    _ => applied.Add((options.ColorScheme, options.ReducedMotion)),
                    TaskScheduler.Default
                )
                : Task.Run(() => applied.Add((options.ColorScheme, options.ReducedMotion)));
        };
        current.Pages.Add(active.Page);
        _connections.Add(current.Browser);
        await using var owner = await Engine().StartAsync(Start(), None);
        await owner.OpenAsync(Url, None);
        var browser = (IBrowserSession)owner;
        var first = browser.EmulateMediaAsync(new WebMedia { ColorScheme = WebColorScheme.Dark }, None);
        await browser.EmulateMediaAsync(new WebMedia { ReducedMotion = WebReducedMotion.Reduce }, None);
        firstResponse.SetResult();
        await first;
        Assert.Contains((ColorScheme.Dark, ReducedMotion.Reduce), applied);
        var opened = FakeTarget.Create("opened");
        current.ContextFake.Members["NewPageAsync"] = _ => Task.FromResult(opened.Page);
        active.Closed = true;
        await owner.OpenAsync(Url, None);
        Assert.Equal([(ColorScheme.Dark, ReducedMotion.Reduce)], opened.Emulated);
    }

    [Fact]
    public async Task Leaves_the_browsers_own_media_alone_when_none_is_configured_or_requested()
    {
        var current = Remote("current");
        var active = FakeTarget.Create("page");
        current.Pages.Add(active.Page);
        _connections.Add(current.Browser);
        await using var owner = await Engine().StartAsync(Start(), None);
        await owner.OpenAsync(Url, None);
        Assert.Empty(active.Emulated);
    }

    [Fact]
    public async Task Does_not_attach_an_endpoint_that_resolves_after_disposal()
    {
        var endpoint = new TaskCompletionSource<CdpTarget>(TaskCreationOptions.RunContinuationsAsynchronously);
        var provisioned = 0;
        using var cancel = new CancellationTokenSource();
        var starting = Engine(provision: _ =>
            {
                provisioned++;
                return endpoint.Task;
            })
            .StartAsync(Start(), cancel.Token);
        await PollAsync(() => provisioned == 1);
        await cancel.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => starting);
        endpoint.SetResult("late");
        await Task.Delay(10);
        Assert.Equal(0, _connects);
    }

    [Fact]
    public async Task Keeps_a_late_old_page_identity_out_of_the_next_attempt()
    {
        var old = Remote("old");
        var current = Remote("current");
        _connections.AddRange([old.Browser, current.Browser]);
        var first = await Engine().StartAsync(Start(), None);
        var response = new TaskCompletionSource<JsonElement?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var delayed = FakeTarget.Create("old-page", response.Task);
        old.Pages.Add(delayed.Page);
        var opening = first.OpenAsync(Url, None);
        await PollAsync(() => delayed.SendCalls == 1);
        await first.DisposeAsync();
        await using var next = await Engine().StartAsync(Start(), None);
        var active = FakeTarget.Create("current-page");
        current.Pages.Add(active.Page);
        await next.OpenAsync(Url, None);
        response.SetResult(FakeRemote.Json("""{"targetInfo":{"targetId":"old-page"}}"""));
        Assert.Equal("NODE_STALE", (await Assert.ThrowsAsync<EngineException>(() => opening)).Code);
        Assert.Same(active.Page, WebEngineAdapter.SurfaceOf(next)!.Page());
    }

    [Fact]
    public async Task Does_not_publish_an_attachment_until_configuration_succeeds()
    {
        var configure = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var browser = Remote("current");
        browser.ContextFake.Members["AddInitScriptAsync"] = _ =>
            configure.Task.ContinueWith(_ => FakeRemote.Registration, TaskScheduler.Default);
        _connections.Add(browser.Browser);
        var starting = Engine().StartAsync(Start(), None);
        await PollAsync(() => browser.SendCalls == 1);
        Assert.False(starting.IsCompleted);
        configure.SetResult();
        await using var first = await starting;
        Assert.Same(browser.Context, WebEngineAdapter.SurfaceOf(first)!.Context());
    }

    [Theory]
    [InlineData("timeout")]
    [InlineData("cancel")]
    public async Task Distinguishes_recovery_and_prevents_dispatch(string reason)
    {
        var browser = Remote("current");
        var page = FakeTarget.Create("page");
        browser.Pages.Add(page.Page);
        _connections.Add(browser.Browser);
        CancellationToken? resolverToken = null;
        var clock = new FakeTimeProvider();
        var requested = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var engine = Engine(clock: clock, reconnect: token =>
        {
            resolverToken = token;
            requested.TrySetResult();
            return new TaskCompletionSource<CdpTarget>().Task;
        });
        await using var first = await engine.StartAsync(
            Start(TimeSpan.FromMilliseconds(reason == "timeout" ? 30 : 1_000)),
            None
        );
        browser.Disconnect();
        using var caller = new CancellationTokenSource();
        var code = reason == "timeout" ? "OPERATION_TIMEOUT" : "CANCELLED";
        var result = first.OpenAsync(Url, caller.Token);
        await requested.Task;
        if (reason == "cancel")
        {
            await caller.CancelAsync();

            // The port reports a caller's own cancellation as OperationCanceledException.
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => result);
        }
        else
        {
            // The deadline timer starts before the resolver runs, so this fires it.
            clock.Advance(TimeSpan.FromMilliseconds(30));
            Assert.Equal(code, (await Assert.ThrowsAsync<EngineException>(() => result)).Code);
        }

        Assert.Equal(reason == "cancel", caller.IsCancellationRequested);
        Assert.True(resolverToken?.IsCancellationRequested);
        Assert.Empty(page.Gotos);
        Assert.Equal(code, (await Assert.ThrowsAsync<EngineException>(() => first.OpenAsync(Url, None))).Code);
    }

    [Fact]
    public async Task Refuses_a_remote_that_cannot_expose_its_persistent_context_identity()
    {
        var unsupported = FakeRemote.Create();
        _connections.Add(unsupported.Browser);
        var error = await Assert.ThrowsAsync<EngineException>(() => Engine().StartAsync(Start(), None));
        Assert.Contains("context identity is unavailable", error.Message, StringComparison.Ordinal);
        Assert.True(unsupported.CloseCalls > 0);
    }

    [Fact]
    public async Task Propagates_the_recovery_owner_cancellation_to_another_waiting_operation()
    {
        var browser = Remote("current");
        var page = FakeTarget.Create("page");
        browser.Pages.Add(page.Page);
        _connections.Add(browser.Browser);
        var requested = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var first = await Engine(reconnect: _ =>
            {
                requested.TrySetResult();
                return new TaskCompletionSource<CdpTarget>().Task;
            })
            .StartAsync(Start(), None);
        browser.Disconnect();
        using var controller = new CancellationTokenSource();
        var owner = first.OpenAsync(Url, controller.Token);
        await requested.Task;
        var waiter = first.OpenAsync(Url, None);
        await controller.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => owner);
        Assert.Equal("CANCELLED", (await Assert.ThrowsAsync<EngineException>(() => waiter)).Code);
        Assert.Empty(page.Gotos);
    }

    [Fact]
    public async Task Fails_recovery_without_reconnecting_once_the_attempt_moved_the_page_clock()
    {
        var browser = Remote("current");
        var page = FakeTarget.Create("page");
        browser.Pages.Add(page.Page);
        _connections.Add(browser.Browser);
        var reconnected = 0;
        await using var first = await Engine(reconnect: _ =>
            {
                reconnected++;
                return Task.FromResult<CdpTarget>("existing");
            })
            .StartAsync(Start(), None);
        var clock = new Browser(
            E2E.Engine.EngineSession.Unwrap(first) as IBrowserSession,
            "web",
            Url,
            Directory.GetCurrentDirectory(),
            TimeSpan.FromSeconds(1),
            TimeSpan.FromSeconds(1),
            () => CancellationToken.None,
            () => { },
            new SoftFailures()
        ).Clock;
        await clock.RunForAsync(1);
        browser.Disconnect();
        const string Message = "CDP recovery failed: the page clock cannot be carried across a reconnect";
        var failure = await Assert.ThrowsAsync<EngineException>(() => first.OpenAsync(Url, None));
        Assert.Equal(("ENGINE_FAILURE", Message), (failure.Code, failure.Message));

        // The failed recovery is the attempt's state: the next operation gets the same error, still without reconnecting.
        var again = await Assert.ThrowsAsync<EngineException>(() => first.OpenAsync(Url, None));
        Assert.Equal(("ENGINE_FAILURE", Message), (again.Code, again.Message));
        Assert.Equal(0, reconnected);
        Assert.Equal(1, _connects);
        Assert.Empty(page.Gotos);
    }

    [Fact]
    public async Task Subtracts_endpoint_resolution_from_both_the_CDP_dial_and_dispatched_operation_budgets()
    {
        var original = Remote("current");
        var recovered = Remote("current");
        var page = FakeTarget.Create("page");
        original.Pages.Add(page.Page);
        recovered.Pages.Add(page.Page);
        _connections.AddRange([original.Browser, recovered.Browser]);
        var clock = new FakeTimeProvider();
        await using var first = await Engine(clock: clock, reconnect: _ =>
            {
                clock.Advance(TimeSpan.FromMilliseconds(40));
                return Task.FromResult<CdpTarget>("existing");
            })
            .StartAsync(Start(TimeSpan.FromMilliseconds(200)), None);
        await first.OpenAsync(Url, None);
        original.Disconnect();
        // A read, as upstream dispatches; a navigation takes its whole budget and would not show the lead.
        float? dispatched = null;
        page.PageFake.Members["ScreenshotAsync"] = args =>
        {
            dispatched = ((PageScreenshotOptions)args[0]!).Timeout;
            return Task.FromResult(Array.Empty<byte>());
        };
        await first.ScreenshotBlobAsync(null, OperationContext.Test, None);
        Assert.Equal(160, _dialTimeouts[1].TotalMilliseconds);

        // 160 ms left, less Playwright's timeout lead: half of a budget this short.
        Assert.Equal(80, dispatched);
    }

    [Fact]
    public async Task Keeps_late_recording_completion_confined_to_the_attempt_that_started_it()
    {
        var directory = Directory.CreateTempSubdirectory("e2e-attempt-recorder-").FullName;
        var old = Remote("old");
        var current = Remote("current");
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var firstTarget = FakeTarget.Create("old-page");
        var nextTarget = FakeTarget.Create("next-page");
        var nextStops = 0;
        firstTarget.PageFake.Members["get_ViewportSize"] = _ => new PageViewportSizeResult
        {
            Width = 320,
            Height = 200,
        };
        nextTarget.PageFake.Members["get_ViewportSize"] = _ => new PageViewportSizeResult { Width = 320, Height = 200 };
        var (firstScreencast, firstScreencastFake) = Fake<IScreencast>.New();
        firstTarget.PageFake.Members["get_Screencast"] = _ => firstScreencast;
        firstScreencastFake.Members["StartAsync"] = args =>
        {
            var options = (ScreencastStartOptions)args[0]!;
            File.WriteAllText(options.Path!, "old");
            options.OnFrame?.Invoke(new ScreencastFrame());
            started.TrySetResult();
            return resume.Task.ContinueWith(_ => FakeRemote.Registration, TaskScheduler.Default);
        };
        firstScreencastFake.Members["StopAsync"] = _ => Task.CompletedTask;
        var (nextScreencast, nextScreencastFake) = Fake<IScreencast>.New();
        nextTarget.PageFake.Members["get_Screencast"] = _ => nextScreencast;
        nextScreencastFake.Members["StartAsync"] = args =>
        {
            var options = (ScreencastStartOptions)args[0]!;
            File.WriteAllText(options.Path!, "next");
            options.OnFrame?.Invoke(new ScreencastFrame());
            return Task.FromResult(FakeRemote.Registration);
        };
        nextScreencastFake.Members["StopAsync"] = _ =>
        {
            Interlocked.Increment(ref nextStops);
            return Task.CompletedTask;
        };
        old.Pages.Add(firstTarget.Page);
        current.Pages.Add(nextTarget.Page);
        _connections.AddRange([old.Browser, current.Browser]);
        IEngineSession? first = null;
        IEngineSession? next = null;
        try
        {
            first = await Engine().StartAsync(Start(artifactsDir: Path.Combine(directory, "old")), None);
            await WebEngineAdapter.EnsurePageAsync(first);
            var oldRecording = first.StartVideoAsync(None);
            await started.Task.WaitAsync(TimeSpan.FromSeconds(30), None);
            await first.DisposeAsync();
            next = await Engine().StartAsync(Start(artifactsDir: Path.Combine(directory, "next")), None);
            await next.StartVideoAsync(None);
            await WebEngineAdapter.EnsurePageAsync(next);
            resume.SetResult();
            await oldRecording;
            await first.StopVideoAsync(None);
            Assert.Equal(0, nextStops);
            var segments = await next.StopVideoAsync(None);
            var recorded = Assert.IsType<VideoFile>(Assert.Single(segments));
            Assert.Equal("next", System.Text.Encoding.UTF8.GetString(await recorded.Data.ToArrayAsync(None)));
            Assert.Equal(1, nextStops);
        }
        finally
        {
            resume.TrySetResult();
            if (next is not null)
            {
                await next.DisposeAsync();
            }

            if (first is not null)
            {
                await first.DisposeAsync();
            }

            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    private FakeRemote Remote(string identity, Task<JsonElement?>? response = null) =>
        FakeRemote.Create(identity + "-" + _run, response);

    private static EngineStartOptions Start(TimeSpan? actionTimeout = null, string? artifactsDir = null) =>
        new()
        {
            BaseUrl = Url,
            ActionTimeout = actionTimeout ?? TimeSpan.FromSeconds(1),
            ArtifactsDir = artifactsDir,
        };

    private static async Task PollAsync(Func<bool> condition)
    {
        for (var tries = 0; !condition() && tries < 200; tries++)
        {
            await Task.Delay(10);
        }

        Assert.True(condition());
    }

    /// <summary>
    /// Creates a separate owner whose engine remembers the remote contexts its attempts used. <paramref name="followWindow"/> is <c>viewport: null</c>.
    /// Time moves only when a test advances <paramref name="clock"/>, so a budget never runs out because the machine is slow.
    /// </summary>
    private WebEngineAdapter Engine(
        bool followWindow = false,
        WebColorScheme? colorScheme = null,
        Func<CancellationToken, Task<CdpTarget>>? provision = null,
        Func<CancellationToken, Task<CdpTarget>>? reconnect = null,
        TimeProvider? clock = null
    )
    {
        return new WebEngineAdapter(
            new WebEngineOptions
            {
                Viewport = followWindow ? null : new WebViewport(320, 200),
                ColorScheme = colorScheme,
                Connect = new WebConnectOptions
                {
                    CdpEndpoint = provision ?? (_ => Task.FromResult<CdpTarget>("provisioned")),
                    ReconnectEndpoint = reconnect ?? (_ => Task.FromResult<CdpTarget>("existing")),
                },
            }
        )
        {
            CreatePlaywright = FakeRemote.Playwright,
            ConnectCdp = ConnectAsync,
            RegisterCdpSelectors = (_, _, _) => Task.CompletedTask,
            Clock = clock ?? new FakeTimeProvider(),
        };
    }

    /// <summary>Hands out the queued remote browsers in order, the last one to every later dial.</summary>
    private Task<IBrowser> ConnectAsync(
        IPlaywright playwright,
        CdpTarget target,
        TimeSpan timeout,
        CancellationToken cancellationToken
    )
    {
        lock (_connections)
        {
            _dialTimeouts.Add(timeout);
            var index = Math.Min(_connects++, _connections.Count - 1);
            return Task.FromResult(_connections[index]);
        }
    }
}
