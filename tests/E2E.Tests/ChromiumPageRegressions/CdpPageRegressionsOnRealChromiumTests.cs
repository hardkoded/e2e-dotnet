// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text.Json;
using E2E.Engine;
using E2E.Tests.AttemptSession;
using Microsoft.Playwright;
using Touch = E2E.Engine.WebTouch;

namespace E2E.Tests.ChromiumPageRegressions;

/// <summary>
/// <c>describe('CdpPage regressions on real Chromium')</c> of upstream's <c>packages/web/tests/unit/chromium-page.test.ts</c> on upstream
/// <c>main</c> (a later upstream test than <c>cd3ecba</c>): the ported <c>it</c> 'types with one delay per character, on and off the key layout',
/// run through the public web screen keyboard (<see cref="WebKeyboard"/>) because the port drives Chromium through Playwright and has no
/// direct-CDP page, and the ported <c>it</c> 'cancels a touch tap whose lift the browser refuses, and fails the tap', run through
/// <see cref="Touch"/> over a fake CDP session for the same reason. The other tests cover the web keyboard extension's delay validation,
/// step label, test budget and timeout (.NET-only: upstream has no <c>it</c> for them). The action, drag, fill and navigation regressions of
/// upstream's CDP engine run here through the web engine session; what Playwright does differently is left out (COMPATIBILITY.md, issue #4255). The directory is <c>ChromiumPageRegressions</c>
/// instead of upstream's file directory <c>ChromiumPage</c>, a .NET-only deviation: the namespace <c>E2E.Tests.ChromiumPage</c> would collide
/// with the port's <see cref="ChromiumPage"/> page fixture class.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class CdpPageRegressionsOnRealChromiumTests : IAsyncLifetime
{
    private const string Page = """<!doctype html><body><input id="t" autofocus></body>""";

    private TinySite _site = null!;

    public async Task InitializeAsync() => _site = await TinySite.StartAsync(RespondAsync, extraHosts: ["localhost"]);

    public Task DisposeAsync()
    {
        _site.Dispose();
        return Task.CompletedTask;
    }

    // Upstream's 'captures a page whose out-of-process frame crashed and fails locators into that frame at once, until it reloads', in part.
    // Playwright takes a crashed iframe for a crashed page and refuses every call on it, so the port cannot capture the page or keep its
    // other frames, and recovers on the page's reload instead of the frame's (COMPATIBILITY.md, issue #4771).
    [Fact]
    public async Task Fails_locators_into_a_crashed_out_of_process_frame_at_once_until_the_page_reloads()
    {
        await using var chrome = await RemoteChrome.LaunchAsync(["--site-per-process"]);
        await using var session = await new WebEngineAdapter(
            new WebEngineOptions
            {
                Headless = true,
                Connect = new WebConnectOptions { CdpEndpoint = _ => Task.FromResult<CdpTarget>(chrome.Endpoint) },
            }
        ).StartAsync(
            new EngineStartOptions { BaseUrl = _site.Url, ActionTimeout = TimeSpan.FromSeconds(5) },
            CancellationToken.None
        );
        await session.OpenAsync("/crashing-frame", CancellationToken.None);
        var field = WebLocators.FrameNode("iframe", WebLocators.SelectorNode("input"));
        Task<IReadOnlyList<SemanticNode>> FieldAsync() =>
            session.LocateAsync(field, TimeSpan.FromSeconds(5), CancellationToken.None);
        Assert.Single(await FieldAsync());

        var page = await WebEngineAdapter.EnsurePageAsync(session);
        var frame = Assert.Single(page.Frames, candidate => candidate != page.MainFrame);
        var devtools = await page.Context.NewCDPSessionAsync(frame);
        var crashed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        page.Crash += (_, _) => crashed.TrySetResult();
        _ = devtools.SendAsync("Page.crash").ContinueWith(static task => task.Exception, TaskScheduler.Default);
        await crashed.Task.WaitAsync(TimeSpan.FromSeconds(10));

        var failure = Assert.IsType<EngineException>(await Record.ExceptionAsync(FieldAsync));
        Assert.Equal(EngineErrorCodes.EngineFailure, failure.Code);
        Assert.False(failure.Retryable);
        Assert.Contains("crashed", failure.Message, StringComparison.Ordinal);

        await ((IBrowserSession)session).ReloadAsync(CancellationToken.None);
        Assert.Single(await FieldAsync());
    }

    [Fact]
    public async Task Types_with_one_delay_per_character_on_and_off_the_key_layout()
    {
        await AttemptAsync(async session =>
        {
            var keyboard = Assert.IsType<WebKeyboard>(session.Screen.Keyboard);
            var options = new WebTypeOptions { Delay = TimeSpan.FromMilliseconds(100) };
            async Task<TimeSpan> TimedAsync(string text)
            {
                await FocusEmptyAsync(session);
                var started = Stopwatch.GetTimestamp();
                await keyboard.TypeAsync(text, options);
                return Stopwatch.GetElapsedTime(started);
            }

            var ascii = await TimedAsync("abcd");
            var other = await TimedAsync("éüßø");
            Assert.Equal("éüßø", await ValueAsync(session));
            foreach (var elapsed in new[] { ascii, other })
            {
                Assert.True(
                    elapsed >= TimeSpan.FromMilliseconds(390),
                    $"typing took {elapsed.TotalMilliseconds}ms, under the 390ms a 100ms delay for four characters takes"
                );
                Assert.True(
                    elapsed < TimeSpan.FromMilliseconds(700),
                    $"typing took {elapsed.TotalMilliseconds}ms, over the 700ms a 100ms delay for four characters takes"
                );
            }
        });
    }

    [Fact]
    public async Task Refuses_a_negative_delay_before_any_step_or_engine_call()
    {
        await AttemptAsync(async session =>
        {
            var keyboard = Assert.IsType<WebKeyboard>(session.Screen.Keyboard);
            var before = session.StepRecords.Count;

            var error = await Assert.ThrowsAsync<TestException>(() =>
                keyboard.TypeAsync("abc", new WebTypeOptions { Delay = TimeSpan.FromMilliseconds(-1) })
            );

            Assert.Equal("INVALID_ARGUMENT", error.Code);
            Assert.Contains(
                "screen.keyboard.type({ delay }) takes a number of milliseconds",
                error.Message,
                StringComparison.Ordinal
            );
            Assert.Equal(before, session.StepRecords.Count);
        });
    }

    [Fact]
    public async Task Paced_typing_runs_on_the_test_budget_and_records_screen_keyboard_type_labelled_by_code_point()
    {
        await AttemptAsync(
            async session =>
            {
                var keyboard = Assert.IsType<WebKeyboard>(session.Screen.Keyboard);

                // Eight characters 200 ms apart take 1.6 s: more than the one-second action timeout, within the test's.
                await FocusEmptyAsync(session);
                await keyboard.TypeAsync("abcdefgh", new WebTypeOptions { Delay = TimeSpan.FromMilliseconds(200) });
                var paced = session.StepRecords.Last(step => step.Api == "screen.keyboard.type");
                Assert.Equal("abcdefgh", await ValueAsync(session));
                Assert.Equal(
                    ("screen.keyboard.type", "8 chars", StepStatus.Passed),
                    (paced.Api, paced.Label, paced.Status)
                );

                await FocusEmptyAsync(session);
                await keyboard.TypeAsync("a💡");
                var unpaced = session.StepRecords.Last(step => step.Api == "screen.keyboard.type");
                Assert.Equal("a💡", await ValueAsync(session));
                Assert.Equal(
                    ("screen.keyboard.type", "2 chars", StepStatus.Passed),
                    (unpaced.Api, unpaced.Label, unpaced.Status)
                );
            },
            actionTimeout: TimeSpan.FromSeconds(1)
        );
    }

    /// <summary>
    /// Paced typing cut off by its own timeout fails as a timeout, not a cancel: the step factory's input timeout
    /// (`ACTION_MAY_HAVE_COMMITTED`) or step timeout (`ACTION_FAILED`) wins, as in upstream's step factory.
    /// </summary>
    [Fact]
    public async Task A_paced_type_that_outlasts_its_timeout_fails_as_a_timeout_not_a_cancel()
    {
        await AttemptAsync(async session =>
        {
            var keyboard = Assert.IsType<WebKeyboard>(session.Screen.Keyboard);
            await FocusEmptyAsync(session);

            var error = await Assert.ThrowsAnyAsync<E2EException>(() =>
                keyboard.TypeAsync(
                    "abcdefgh",
                    new WebTypeOptions
                    {
                        Delay = TimeSpan.FromMilliseconds(200),
                        Timeout = TimeSpan.FromMilliseconds(300),
                    }
                )
            );

            Assert.Contains(error.Code, new[] { "ACTION_FAILED", "ACTION_MAY_HAVE_COMMITTED" });
            Assert.True(
                error.Message.Contains("keyboard.type timed out", StringComparison.Ordinal)
                    || error.Message.Contains("screen.keyboard.type exceeded its timeout", StringComparison.Ordinal),
                error.Message
            );
        });
    }

    [Fact]
    public async Task Cancels_a_touch_tap_whose_lift_the_browser_refuses_and_fails_the_tap()
    {
        var attempted = new List<string>();
        var delivered = new List<string>();
        var refused = new PlaywrightException("Input.dispatchTouchEvent: the lift was refused");
        var (session, sessionFake) = Fake<ICDPSession>.New();
        sessionFake.Members["SendAsync"] = args =>
        {
            var parameters = (Dictionary<string, object>)args[1]!;
            var type = (string)parameters["type"]!;
            attempted.Add(type);
            if (type == "touchEnd")
            {
                return Task.FromException<JsonElement?>(refused);
            }

            delivered.Add(type);
            return Task.FromResult<JsonElement?>(null);
        };
        var (context, contextFake) = Fake<IBrowserContext>.New();
        contextFake.Members["NewCDPSessionAsync"] = _ => Task.FromResult(session);
        var (page, pageFake) = Fake<IPage>.New();
        pageFake.Members["get_Context"] = _ => context;
        pageFake.Members["get_IsClosed"] = _ => false;

        var error = await Assert.ThrowsAsync<PlaywrightException>(() =>
            Touch.TapPointAsync(
                page,
                new Point(20, 20),
                1,
                new OperationBudget(TimeSpan.FromSeconds(5), "tap", CancellationToken.None),
                () => false
            )
        );

        Assert.Same(refused, error);
        Assert.Equal(new[] { "touchStart", "touchEnd", "touchCancel" }, attempted);
        Assert.Equal(new[] { "touchStart", "touchCancel" }, delivered);
    }

    [Fact]
    public async Task Ends_a_tap_whose_handler_goes_back_to_a_same_document_entry_or_routes_through_an_intercepted_navigation_while_the_page_still_loads()
    {
        foreach (
            var (path, taps, url) in new[]
            {
                ("/filters", new[] { "#open", "#close" }, "/filters"),
                ("/router", new[] { "a" }, "/router/report"),
            }
        )
        {
            await AttemptAsync(async session =>
            {
                var page = WebEngineAdapter.SurfaceOf(session.WebSession())!.Page();
                await page.GotoAsync(
                    _site.Url.TrimEnd('/') + path,
                    new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded }
                );
                foreach (var selector in taps)
                {
                    await session.Web().Locator(selector).TapAsync();
                }

                Assert.Equal(_site.Url.TrimEnd('/') + url, page.Url);
            });
        }
    }

    [Fact]
    public async Task Hovers_and_taps_a_button_inside_a_custom_element_whose_own_getAnimations_returns_keyframes_not_animations()
    {
        await AttemptAsync(async session =>
        {
            var page = WebEngineAdapter.SurfaceOf(session.WebSession())!.Page();
            await page.EvaluateAsync(
                "() => { customElements.define('product-viewer', class extends HTMLElement { getAnimations() { return { Spin: [] }; } }); document.body.innerHTML = '<product-viewer><button onclick=\"this.textContent = \\'Spinning\\'\">Spin</button></product-viewer>'; }"
            );
            var button = session.Screen.GetByRole("button");
            await button.HoverAsync();
            await button.TapAsync();
            Assert.Equal(
                "Spinning",
                await page.EvaluateAsync<string>("() => document.querySelector('button').textContent")
            );
        });
    }

    [Fact]
    public async Task Settles_networkidle_on_a_page_whose_load_event_never_fires()
    {
        await AttemptAsync(async session =>
        {
            await session
                .Web()
                .GotoAsync(
                    "/open-frame",
                    new GotoOptions { WaitUntil = GotoWaitUntil.NetworkIdle, Timeout = TimeSpan.FromSeconds(5) }
                );
            Assert.Equal(
                "interactive",
                await WebEngineAdapter
                    .SurfaceOf(session.WebSession())!
                    .Page()
                    .EvaluateAsync<string>("document.readyState")
            );
        });
    }

    [Fact]
    public async Task Keeps_the_networkidle_a_document_without_a_load_event_reached_when_a_hash_navigation_follows_an_open_request()
    {
        await AttemptAsync(async session =>
        {
            var options = new GotoOptions { WaitUntil = GotoWaitUntil.NetworkIdle, Timeout = TimeSpan.FromSeconds(5) };
            await session.Web().GotoAsync("/open-frame", options);
            var page = WebEngineAdapter.SurfaceOf(session.WebSession())!.Page();
            await page.EvaluateAsync("() => { fetch('/stream').then(response => response.body.getReader().read()); }");
            await session.Web().GotoAsync("/open-frame#shipments", options);
            Assert.Equal(_site.Url.TrimEnd('/') + "/open-frame#shipments", page.Url);
        });
    }

    [Fact]
    public async Task Keeps_the_networkidle_a_document_reached_when_a_hash_navigation_follows_an_open_request()
    {
        await AttemptAsync(async session =>
        {
            var page = WebEngineAdapter.SurfaceOf(session.WebSession())!.Page();
            await session.Web().GotoAsync("/plain");
            await page.WaitForLoadStateAsync(
                LoadState.NetworkIdle,
                new PageWaitForLoadStateOptions { Timeout = 5_000 }
            );
            await page.EvaluateAsync("() => { fetch('/stream').then(response => response.body.getReader().read()); }");
            await session
                .Web()
                .GotoAsync(
                    "/plain#shipments",
                    new GotoOptions { WaitUntil = GotoWaitUntil.NetworkIdle, Timeout = TimeSpan.FromSeconds(5) }
                );
            Assert.Equal(_site.Url.TrimEnd('/') + "/plain#shipments", page.Url);
            await page.EvaluateAsync(
                "() => new Promise((resolve) => { const frame = document.createElement('iframe'); frame.srcdoc = \"<script>fetch('/stream')</script>\"; frame.onload = resolve; document.body.append(frame); })"
            );
            // Upstream calls the bare page; a recorded step maps the engine's timeout onto ACTION_FAILED.
            session.BrowserCore.Steps = null;
            var error = await Assert.ThrowsAnyAsync<E2EException>(() =>
                session
                    .Web()
                    .GotoAsync(
                        "/plain#returns",
                        new GotoOptions { WaitUntil = GotoWaitUntil.NetworkIdle, Timeout = TimeSpan.FromSeconds(1) }
                    )
            );
            Assert.Equal("OPERATION_TIMEOUT", error.Code);
        });
    }

    private static async Task RespondAsync(HttpListenerContext context)
    {
        var path = context.Request.Url!.AbsolutePath;
        if (path == "/stream")
        {
            context.Response.SendChunked = true;
            await context.Response.OutputStream.WriteAsync("x"u8.ToArray());
            await context.Response.OutputStream.FlushAsync();
            return;
        }

        await TinySite.RespondAsync(
            context,
            path switch
            {
                "/plain" => "<!doctype html><body><p>Plain</p></body>",
                "/rtl-overflow" =>
                    """<!doctype html><html dir="rtl"><body style="margin:0;width:1200px;height:1200px;position:relative"><div id="left" style="position:absolute;left:-380px;top:20px;width:150px;height:60px;background:rgb(0,255,0)"></div><div id="right" style="position:absolute;right:0;top:200px;width:150px;height:60px;background:rgb(0,0,255)"></div></body></html>""",
                "/crashing-frame" =>
                    $"""<!doctype html><body style="margin:0"><iframe src="http://localhost:{context.Request.LocalEndPoint.Port}/frame-secret" style="display:block;width:300px;height:100px;border:0"></iframe></body>""",
                "/frame-secret" =>
                    """<!doctype html><body style="margin:0"><input type="password" value="hunter2" style="position:absolute;left:0;top:0;width:200px;height:50px;border:0;padding:0;background:red;color:red"></body>""",
                "/open-frame" =>
                    "<!doctype html><body><iframe></iframe><script>frames[0].document.open(); frames[0].document.write('<p>Invoice #42</p>');</script></body>",
                "/filters" =>
                    """<!doctype html><body><button id="open" onclick="history.pushState(null, '', '#filters')">Open filters</button><button id="close" onclick="history.back()">Close filters</button><img src="/stream" alt="Live feed"></body>""",
                _ when path.StartsWith("/router", StringComparison.Ordinal) => """
                  <!doctype html><body><a href="/router/report">Report</a><img src="/stream" alt="Live feed"><script>
                  navigation.addEventListener('navigate', (event) => {
                    if (event.canIntercept && !event.hashChange) event.intercept({ handler: () => new Promise(() => undefined) });
                  });
                </script></body>
                """,
                _ => Page,
            }
        );
    }

    private static Task FocusEmptyAsync(E2ESession session) =>
        session
            .Web()
            .EvaluateAsync<object>("() => { const t = document.querySelector('#t'); t.value = ''; t.focus(); }");

    private static async Task<string> ValueAsync(E2ESession session) =>
        await session.Web().EvaluateAsync<string>("document.querySelector('#t').value") ?? string.Empty;

    private async Task AttemptAsync(Func<E2ESession, Task> body, TimeSpan? actionTimeout = null)
    {
        await using var session = await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                Definition = EngineDefinitions.Of(WebEngine.Create(new WebEngineOptions { Headless = true })),
                BaseUrl = _site.Url,
                HookApp = HookApps.At(_site.Url),
                TestTitle = "web > WebKeyboard",
                AssertionTimeout = TimeSpan.FromSeconds(5),
                ActionTimeout = actionTimeout ?? TimeSpan.FromSeconds(10),
                StepTimeout = TimeSpan.FromSeconds(20),
                TestTimeout = TimeSpan.FromSeconds(30),
            }
        );
        await session.Screen.NavigateAsync("/");
        await body(session);
        session.Complete(null);
    }

    [Fact]
    public async Task Checks_and_selects_through_native_accessors_not_ones_the_page_defines_on_the_control()
    {
        await using var engine = await WebSemanticsTests.OpenAsync(
            "about:blank",
            new WebEngineOptions { Headless = true }
        );
        var page = WebEngineAdapter.SurfaceOf(engine)!.Page();
        await page.EvaluateAsync(
            """
            () => {
              customElements.define('digest-switch', class extends HTMLInputElement { get type() { return 'switch'; } }, { extends: 'input' });
              document.body.innerHTML = '<input type="checkbox" id="all"><input is="digest-switch" type="checkbox" id="digest"><select id="plan"><option>Basic</option><option id="pro" value="pro">Pro</option></select>';
              const all = document.querySelector('#all');
              all.indeterminate = true;
              const checked = Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'checked');
              Object.defineProperty(all, 'checked', { configurable: true, set: checked.set, get() { return this.indeterminate || checked.get.call(this); } });
              const index = Object.getOwnPropertyDescriptor(HTMLSelectElement.prototype, 'selectedIndex');
              window.indexWrites = 0;
              Object.defineProperty(document.querySelector('#plan'), 'selectedIndex', { configurable: true, get: index.get, set(i) { window.indexWrites++; index.set.call(this, i); } });
              Object.defineProperty(document.querySelector('#pro'), 'value', { configurable: true, get() { return { code: this.getAttribute('value') }; } });
            }
            """
        );
        async Task<SemanticNode> OnlyNodeAsync(string selector) =>
            Assert.Single(
                await engine.LocateAsync(
                    WebLocators.SelectorNode(selector),
                    TimeSpan.FromSeconds(5),
                    CancellationToken.None
                )
            );
        await engine.PerformAsync(await OnlyNodeAsync("#all"), new LocatorAction.Check(), CancellationToken.None);
        await engine.PerformAsync(await OnlyNodeAsync("#digest"), new LocatorAction.Check(), CancellationToken.None);
        await engine.PerformAsync(
            await OnlyNodeAsync("#plan"),
            new LocatorAction.Select(new SelectOption { Value = "pro" }),
            CancellationToken.None
        );
        Assert.Equal(
            "[true,true,1,0]",
            await page.EvaluateAsync<string>(
                """
                () => JSON.stringify([
                  Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'checked').get.call(document.querySelector('#all')),
                  document.querySelector('#digest').checked,
                  Object.getOwnPropertyDescriptor(HTMLSelectElement.prototype, 'selectedIndex').get.call(document.querySelector('#plan')),
                  window.indexWrites,
                ])
                """
            )
        );
    }

    [Fact]
    public async Task Refuses_to_check_the_text_inside_a_non_button_switch_as_Playwright_retargets_only_to_buttons_checkboxes_and_radios()
    {
        await using var own = await TabAsync("/plain");
        await own.SetBodyAsync(
            """<div role="switch" tabindex="0" aria-checked="false" onclick="this.setAttribute('aria-checked', 'true')"><span id="wifi">Wi-Fi</span></div>"""
        );
        var wifi = await own.OnlyAsync("#wifi");

        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            own.PerformAsync(wifi, new LocatorAction.Check(), 500)
        );

        Assert.Equal("NOT_ACTIONABLE", failure.Code);
        Assert.Contains("checkbox or radio", failure.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(
            "false",
            await own.Page.EvaluateAsync<string>(
                "() => document.querySelector('[role=switch]').getAttribute('aria-checked')"
            )
        );
    }

    [Fact]
    public async Task Leaves_a_checkbox_checked_that_the_app_checked_as_it_moved_away_from_the_pointer()
    {
        await using var own = await TabAsync("/checks-on-hover");
        await own.PerformAsync(await own.OnlyAsync("#box"), new LocatorAction.Check(), 2_000);

        Assert.True(await own.Page.IsCheckedAsync("#box"));
    }

    [Fact]
    public async Task Presses_the_row_a_re_sort_moved_away_from_a_pointer_that_rests_on_the_point_not_the_row_moved_under_it()
    {
        await using var own = await TabAsync("/resorts");
        await own.PerformAsync(await own.OnlyAsync("button >> nth=0"), new LocatorAction.Tap());
        var arsenal = await own.OnlyAsync(ByRole("button", "Bet Arsenal"));
        await own.Page.EvaluateAsync("() => { globalThis.armed = true; }");

        await own.PerformAsync(arsenal, new LocatorAction.Tap());

        Assert.Equal(["Bet Arsenal", "Bet Arsenal"], await own.Page.EvaluateAsync<string[]>("() => globalThis.hits"));
    }

    [Fact]
    public async Task Starts_a_drag_inside_the_source_and_then_moves_straight_to_the_target_so_no_cell_between_is_entered()
    {
        await using var own = await TabAsync("/swap-on-enter");
        await own.DragAsync("#a", "#c");
        Assert.Equal("CBA", await own.Page.EvaluateAsync<string>("() => document.querySelector('main').textContent"));

        await own.NavigateAsync("/swap-on-enter-below");
        await own.DragAsync("#cell0", "#cell15");
        Assert.Equal(
            "15,1,2,3,4,5,6,7,8,9,10,11,12,13,14,0,16,17,18,19,",
            await own.Page.EvaluateAsync<string>("() => document.querySelector('main').textContent")
        );

        await own.NavigateAsync("/swap-on-enter-below");
        await own.DragAsync("#cell5", "#cell15");
        Assert.Equal(
            "0,1,2,3,4,15,6,7,8,9,10,11,12,13,14,5,16,17,18,19,",
            await own.Page.EvaluateAsync<string>("() => document.querySelector('main').textContent")
        );

        await own.NavigateAsync("/sorts-past-threshold");
        await own.DragAsync("#draft", "#done");
        Assert.Equal("Done", await own.Page.EvaluateAsync<string>("() => document.querySelector('output').value"));
    }

    [Fact]
    public async Task Drags_a_pointer_dragTo_to_where_the_target_was_before_the_first_move_inside_the_source_moved_it()
    {
        await using var own = await TabAsync("/resize-column");
        await own.DragAsync("#grip", "#next");

        Assert.Equal(
            245,
            await own.Page.EvaluateAsync<double>("() => document.querySelector('#item').getBoundingClientRect().width")
        );
    }

    [Fact]
    public async Task Drops_at_the_unrounded_centre_of_a_target_so_an_odd_height_row_reads_the_drop_as_above_its_middle()
    {
        await using var own = await TabAsync("/odd-row-drop");
        await own.DragAsync("#card", "#row");

        Assert.Equal(
            "Before",
            await own.Page.EvaluateAsync<string>("() => document.querySelector('#row').textContent")
        );
    }

    [Theory]
    [InlineData("/disables-on-hover")]
    [InlineData("/disables-on-pointermove")]
    [InlineData("/disables-on-mousemove")]
    [InlineData("/flees-pointer")]
    public async Task Partial_Presses_nothing_on_a_button_that_keeps_refusing_the_pointer_as_it_enters(string route)
    {
        await using var own = await TabAsync(route);
        var button = await own.OnlyAsync(ByRole("button", "Save"));

        var error = await Assert.ThrowsAsync<EngineException>(() =>
            own.PerformAsync(button, new LocatorAction.Tap(), timeoutMs: 1_000)
        );

        Assert.Equal("NOT_ACTIONABLE", error.Code);
        Assert.Equal(0, await own.Page.EvaluateAsync<int>("globalThis.taps"));

        // Upstream reads the buttons its CDP mouse holds. Here the page reads them off the next move.
        await own.Page.EvaluateAsync(
            "() => addEventListener('mousemove', (event) => { globalThis.held = event.buttons; }, true)"
        );
        await own.Page.Mouse.MoveAsync(1, 1);
        Assert.Equal(0, await own.Page.EvaluateAsync<int>("globalThis.held"));
    }

    [Theory]
    [InlineData("tap", "")]
    [InlineData("doubleTap", "")]
    [InlineData("tap", "button:disabled { pointer-events: none }")]
    public async Task Presses_once_on_a_x_when_a_window_capture_pointerdown_handler_disables_the_button_for_the_press(
        string kind,
        string style
    )
    {
        await using var own = await TabAsync("/plain");
        await own.SetBodyAsync("<style>" + style + "</style><button>Place order</button>");
        await own.Page.EvaluateAsync(
            """
            () => {
              globalThis.orders = 0;
              window.addEventListener('pointerdown', (event) => {
                const button = event.target.closest('button');
                if (!button || button.disabled) return;
                globalThis.orders += 1;
                button.disabled = true;
                setTimeout(() => { button.disabled = false; }, 1_000);
              }, true);
            }
            """
        );
        var button = await own.OnlyAsync(ByRole("button", "Place order"));

        await own.PerformAsync(
            button,
            kind == "tap" ? new LocatorAction.Tap() : new LocatorAction.DoubleTap(),
            timeoutMs: 3_000
        );

        Assert.Equal(1, await own.Page.EvaluateAsync<int>("globalThis.orders"));
    }

    [Fact]
    public async Task Fills_an_editing_host_whose_focus_handler_moves_focus_to_an_editable_block_inside_it_but_not_to_a_non_editable_control_or_a_nested_field_inside_it()
    {
        await using var own = await TabAsync("/plain");
        await own.SetBodyAsync(
            """<input id="other"><div id="editor" contenteditable onfocus="line.focus()"><p id="line" tabindex="0">Draft</p></div><div id="widget" contenteditable onfocus="pick.focus()"><button id="pick" contenteditable="false">Pick</button>Draft</div><div id="embed" contenteditable onfocus="field.focus()">Draft<input id="field"></div>"""
        );
        Task<string> ReadAsync(string expression) => own.Page.EvaluateAsync<string>("() => String(" + expression + ")");
        async Task FocusOtherAsync() => await own.Page.EvaluateAsync("() => document.querySelector('#other').focus()");
        async Task RefusesAsync(string selector, string value)
        {
            var node = await own.OnlyAsync(selector);
            var error = await Assert.ThrowsAsync<EngineException>(() =>
                own.PerformAsync(node, new LocatorAction.Fill(value, false))
            );
            Assert.Equal("NOT_ACTIONABLE", error.Code);
        }

        await own.PerformAsync(await own.OnlyAsync("#editor"), new LocatorAction.Fill("New", false));
        Assert.Equal(
            "New,",
            await ReadAsync("[document.querySelector('#editor').textContent, document.querySelector('#other').value]")
        );

        await FocusOtherAsync();
        await RefusesAsync("#widget", "New");
        Assert.Equal("PickDraft", await ReadAsync("document.querySelector('#widget').textContent"));

        foreach (var value in new[] { "New", "" })
        {
            await FocusOtherAsync();
            await RefusesAsync("#embed", value);
        }

        Assert.Equal(
            "Draft,",
            await ReadAsync("[document.querySelector('#embed').textContent, document.querySelector('#field').value]")
        );
    }

    [Theory]
    [InlineData("/busy-on-hover", null)]
    [InlineData("/busy-on-hover-frame", "#f")]
    public async Task Still_taps_a_button_that_marks_itself_aria_disabled_as_the_pointer_enters(
        string route,
        string? frame
    )
    {
        await using var own = await TabAsync(route);
        var reserve = ByRole("button", "Reserve");
        await own.PerformAsync(
            await own.OnlyAsync(frame is null ? reserve : WebLocators.FrameNode(frame, reserve)),
            new LocatorAction.Tap()
        );

        Assert.Equal(1, await own.Page.EvaluateAsync<int>("() => globalThis.taps"));
    }

    // .NET-only: the port's keyboard.down is its own record of held keys, and its click presses modifiers on two paths.
    [Theory]
    [InlineData("/busy-on-hover", null)]
    [InlineData("/busy-on-hover-frame", "#f")]
    public async Task Keeps_a_modifier_the_caller_holds_down_after_a_tap_that_asks_for_it(string route, string? frame)
    {
        await using var own = await TabAsync(route);
        var reserve = ByRole("button", "Reserve");
        var button = await own.OnlyAsync(frame is null ? reserve : WebLocators.FrameNode(frame, reserve));
        await ((IBrowserSession)own.Session).KeyboardDownAsync("Shift", CancellationToken.None);
        await own.PerformAsync(button, new LocatorAction.Tap([KeyModifier.Shift]));
        // The tap can leave the focus in the frame, which then gets the key.
        foreach (var each in own.Page.Frames)
        {
            await each.EvaluateAsync(
                "() => addEventListener('keydown', (event) => { (top ?? window).shift = event.shiftKey; })"
            );
        }

        await own.Page.Keyboard.PressAsync("a");

        Assert.True(await own.Page.EvaluateAsync<bool>("() => globalThis.shift === true"));
    }

    [Theory]
    [InlineData("visible", false)]
    [InlineData("hidden", false)]
    [InlineData("visible", true)]
    [InlineData("hidden", true)]
    public async Task Scrolls_only_the_page_to_a_tap_target_below_the_viewport_that_already_fits_in_its_smooth_scrolling_list(
        string overflow,
        bool touchscreen
    )
    {
        await using var own = await TabAsync("/plain", touchscreen);
        await own.Page.SetViewportSizeAsync(800, 600);
        await own.SetBodyAsync(
            "<style>body{margin:0;height:2400px} section{margin-top:600px;height:220px;overflow:auto;scroll-behavior:smooth} button{margin-top:150px;height:50px}</style><section><div style=\"height:1200px;overflow:"
                + overflow
                + "\"><button id=\"target\" onclick=\"this.dataset.at = [this.closest(&quot;section&quot;).scrollTop, scrollY]\">Buy</button></div></section>"
        );
        await own.PerformAsync(await own.OnlyAsync("#target"), new LocatorAction.Tap(), 2_000);

        Assert.Equal(
            "0,475",
            await own.Page.EvaluateAsync<string>("() => document.querySelector('#target').dataset.at")
        );
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Scrolls_a_scaled_outer_pane_by_its_own_pixels_to_a_tap_target_that_already_fits_in_its_smooth_scrolling_list(
        bool touchscreen
    )
    {
        await using var own = await TabAsync("/plain", touchscreen);
        await own.Page.SetViewportSizeAsync(800, 600);
        await own.SetBodyAsync(
            """<style>body{margin:0} #pane{height:250px;overflow:auto;transform:scale(2);transform-origin:0 0} section{margin-top:600px;height:220px;overflow:auto;scroll-behavior:smooth} button{margin-top:150px;height:50px}</style><div id="pane"><div style="height:2000px"><section><div style="height:1200px"><button id="target" onclick="this.dataset.at = [this.closest(&quot;section&quot;).scrollTop, this.closest(&quot;#pane&quot;).scrollTop]">Buy</button></div></section></div></div>"""
        );
        await own.PerformAsync(await own.OnlyAsync("#target"), new LocatorAction.Tap(), 2_000);

        Assert.Equal(
            "0,650",
            await own.Page.EvaluateAsync<string>("() => document.querySelector('#target').dataset.at")
        );
    }

    [Theory]
    [InlineData(
        "html{overflow:hidden;height:100%} body{height:100%;overflow:auto} main{padding-top:600px}",
        "0,1225",
        false
    )]
    [InlineData("main{position:fixed;top:0;height:1000px}", "425,0", false)]
    [InlineData(
        "html{overflow:hidden;height:100%} body{height:100%;overflow:auto} main{padding-top:600px}",
        "0,1225",
        true
    )]
    [InlineData("main{position:fixed;top:0;height:1000px}", "425,0", true)]
    public async Task Keeps_a_tap_target_that_fits_in_its_smooth_scrolling_list_in_view_inside(
        string layout,
        string at,
        bool touchscreen
    )
    {
        await using var own = await TabAsync("/plain", touchscreen);
        await own.Page.SetViewportSizeAsync(800, 600);
        await own.SetBodyAsync(
            "<style>body{margin:0} "
                + layout
                + " section{height:1000px;overflow:auto;scroll-behavior:smooth} button{margin-top:900px;height:50px}</style><main><section><div style=\"height:2000px\"><button id=\"target\" onclick=\"this.dataset.at = [this.closest(&quot;section&quot;).scrollTop, document.body.scrollTop]\">Buy</button></div></section></main><div style=\"height:1500px\"></div>"
        );
        await own.PerformAsync(await own.OnlyAsync("#target"), new LocatorAction.Tap(), 2_000);

        Assert.Equal(at, await own.Page.EvaluateAsync<string>("() => document.querySelector('#target').dataset.at"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Taps_an_item_in_an_overflow_hidden_group_hidden_in_a_scrolling_menu_on_a_smooth_scrolling_page_without_scrolling_the_page(
        bool touchscreen
    )
    {
        await using var own = await TabAsync("/plain", touchscreen);
        await own.SetBodyAsync(
            """<style>html{scroll-behavior:smooth} body{margin:0;height:2000px} #menu{position:absolute;top:380px;left:20px;width:260px;height:160px;overflow:auto} .group{overflow:hidden;margin:8px} .group button{display:block;height:40px}</style><output>none</output><div id="menu"><div class="group"><button>Alice</button><button>Bob</button><button>Carol</button></div><div class="group"><button>Dave</button><button>Erin</button><button id="frank">Frank</button></div></div>"""
        );
        await own.Page.EvaluateAsync(
            "() => { const menu = document.querySelector('#menu'); addEventListener('scroll', () => { menu.hidden = true; }); menu.onclick = (event) => { document.querySelector('output').textContent = event.target.textContent; }; }"
        );
        await own.PerformAsync(await own.OnlyAsync("#frank"), new LocatorAction.Tap(), 2_000);

        Assert.Equal(
            "Frank,0,104",
            await own.Page.EvaluateAsync<string>(
                "() => String([document.querySelector('output').textContent, scrollY, document.querySelector('#menu').scrollTop])"
            )
        );
    }

    [Theory]
    [InlineData(
        """<div id="pop" style="position:fixed;top:300px;left:20px"><button>Archive</button></div>""",
        false,
        false
    )]
    [InlineData("""<dialog id="pop"><button>Archive</button></dialog>""", true, false)]
    [InlineData(
        """<div id="pop" style="position:fixed;top:300px;left:20px"><button>Archive</button></div>""",
        false,
        true
    )]
    [InlineData("""<dialog id="pop"><button>Archive</button></dialog>""", true, true)]
    public async Task Taps_x_inside_a_scrolling_list_on_a_smooth_scrolling_page_without_scrolling_the_list(
        string pop,
        bool modal,
        bool touchscreen
    )
    {
        await using var own = await TabAsync("/plain", touchscreen);
        await own.SetBodyAsync(
            "<style>html{scroll-behavior:smooth} body{margin:0;height:2000px} #list{height:120px;overflow:auto}</style><output>none</output><div id=\"list\"><div style=\"height:600px\">Row "
                + pop
                + "</div></div>"
        );
        await own.Page.EvaluateAsync(
            "(modal) => { const pop = document.querySelector('#pop'); if (modal) pop.showModal(); document.querySelector('#list').onscroll = () => { pop.hidden = true; }; pop.onclick = (event) => { document.querySelector('output').textContent = event.target.textContent; }; }",
            modal
        );
        await own.PerformAsync(await own.OnlyAsync("#pop button"), new LocatorAction.Tap(), 2_000);

        Assert.Equal(
            "Archive,0,0",
            await own.Page.EvaluateAsync<string>(
                "() => String([document.querySelector('output').textContent, scrollY, document.querySelector('#list').scrollTop])"
            )
        );
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Centres_a_target_hidden_under_the_scroll_padding_of_a_smooth_scrolling_pane_before_a_tap_as_DOM_scrollIntoViewIfNeeded_does(
        bool touchscreen
    )
    {
        await using var own = await TabAsync("/plain", touchscreen);
        await own.SetBodyAsync(
            """<style>body{margin:0}</style><section style="height:240px;overflow:auto;scroll-behavior:smooth;scroll-padding-bottom:120px"><div style="height:160px">Orders</div><button id="details" style="display:block;height:48px" onclick="this.dataset.top = String(this.getBoundingClientRect().top)">Details</button><div style="height:500px">History</div></section>"""
        );
        await own.PerformAsync(await own.OnlyAsync("#details"), new LocatorAction.Tap(), 2_000);

        Assert.Equal(
            "36",
            await own.Page.EvaluateAsync<string>("() => document.querySelector('#details').dataset.top")
        );
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Centers_a_fixed_button_in_the_smooth_scrolling_transformed_pane_that_clips_it_before_a_tap(
        bool touchscreen
    )
    {
        await using var own = await TabAsync("/plain", touchscreen);
        await own.SetBodyAsync(
            """<style>body{margin:0}</style><section style="height:240px;overflow:auto;transform:translateZ(0);scroll-behavior:smooth"><button id="details" style="position:fixed;top:510px;height:48px" onclick="this.dataset.top = String(this.getBoundingClientRect().top)">Details</button><div style="height:1200px">Orders</div></section>"""
        );
        await own.PerformAsync(await own.OnlyAsync("#details"), new LocatorAction.Tap(), 2_000);

        Assert.Equal(
            "96",
            await own.Page.EvaluateAsync<string>("() => document.querySelector('#details').dataset.top")
        );
    }

    [Fact]
    public async Task Taps_the_middle_of_the_drawn_shape_of_an_element_under_perspective_inside_an_iframe_not_of_its_box()
    {
        await using var own = await TabAsync("/perspective-card-frame");
        await own.PerformAsync(
            await own.OnlyAsync(WebLocators.FrameNode("#card-frame", WebLocators.SelectorNode("#card"))),
            new LocatorAction.Tap()
        );

        var inner = Assert.Single(own.Page.Frames, frame => frame != own.Page.MainFrame);
        Assert.Equal("Gate 18", await inner.EvaluateAsync<string>("() => document.querySelector('#card').dataset.hit"));
    }

    [Theory]
    [InlineData("transform:rotate(20deg)")]
    [InlineData("transform:scale(2, 1)")]
    [InlineData("zoom:1.5")]
    public async Task Taps_a_rotated_element_inside_an_iframe_drawn_with(string style)
    {
        await using var own = await TabAsync("/turned-button-frame");
        await own.Page.EvaluateAsync(
            "(style) => { document.querySelector('#f').style.cssText += ';' + style; }",
            style
        );
        await own.PerformAsync(
            await own.OnlyAsync(WebLocators.FrameNode("#f", WebLocators.SelectorNode("#b"))),
            new LocatorAction.Tap()
        );

        var inner = Assert.Single(own.Page.Frames, frame => frame != own.Page.MainFrame);
        Assert.Equal("Clicked", await inner.EvaluateAsync<string>("() => document.querySelector('#b').textContent"));
    }

    [Fact]
    public async Task Drops_at_the_centre_rounded_to_hundredths_so_a_pointer_list_reads_a_fractional_height_row_as_above_its_middle()
    {
        await using var own = await TabAsync("/fractional-row-drop");
        await own.DragAsync("#card", "#row");

        Assert.Equal("Before", await own.Page.EvaluateAsync<string>("() => document.querySelector('output').value"));
    }

    [Theory]
    [InlineData("/lane-remounts-on-press")]
    [InlineData("/lane-remounts-on-dragstart")]
    [InlineData("/lane-returns-after-press")]
    [InlineData("/lane-hides-then-remounts-after-press")]
    public async Task Drops_on_the_one_element_the_target_locator_names_after_x_replaced_it(string path)
    {
        await using var own = await TabAsync(path);
        await own.DragAsync("#card", "#lane");

        Assert.Equal(
            "Assigned dispatch",
            await own.Page.EvaluateAsync<string>("() => document.querySelector('#lane').textContent")
        );
    }

    [Fact]
    public async Task Drops_nothing_on_a_cover_the_drags_first_move_put_over_the_frame_of_the_target()
    {
        await using var own = await TabAsync("/frame-covered-on-dragenter");
        await own.Page.FrameLocator("#f").Locator("#dinner").WaitForAsync();
        var source = await own.OnlyAsync("#src");
        var target = await own.OnlyAsync(WebLocators.FrameNode("#f", WebLocators.SelectorNode("#dinner")));
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            own.PerformAsync(source, new LocatorAction.DragTo(target.Ref), 1_500)
        );

        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", failure.Code);
        Assert.Null(
            await own.Page.EvaluateAsync<string?>("() => document.querySelector('#scrim').dataset.dropped ?? null")
        );
        var inner = Assert.Single(own.Page.Frames, frame => frame != own.Page.MainFrame);
        Assert.Equal(
            ["Lunch", "Dinner"],
            await inner.EvaluateAsync<string[]>(
                "() => [...document.querySelectorAll('div')].map((slot) => slot.textContent)"
            )
        );
    }

    [Fact]
    public async Task Presses_nothing_on_the_source_of_a_drag_whose_drop_target_stays_covered()
    {
        await using var own = await TabAsync("/blocked-drop");
        var source = await own.OnlyAsync("#card");
        var target = await own.OnlyAsync("#lane");
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            own.PerformAsync(source, new LocatorAction.DragTo(target.Ref), 900)
        );

        Assert.Equal("NOT_ACTIONABLE", failure.Code);
        Assert.Empty(await own.Page.EvaluateAsync<string[]>("() => globalThis.sourceEvents"));
        Assert.Equal(0, await own.PressedButtonsAsync());
    }

    [Fact]
    public async Task Drops_on_a_target_that_pressing_the_source_shows_but_moves_nothing_to_show_one_that_only_the_drags_start_shows()
    {
        await using var own = await TabAsync("/drop-shows-on-press");
        await own.DragAsync("#card", "#archive");
        Assert.Equal(
            "Soup",
            await own.Page.EvaluateAsync<string>("() => document.querySelector('#archive').textContent")
        );

        await own.NavigateAsync("/drop-shows-on-dragstart");
        var card = await own.OnlyAsync("#card");
        var archive = await own.OnlyAsync("#archive");
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            own.PerformAsync(card, new LocatorAction.DragTo(archive.Ref), 900)
        );

        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", failure.Code);
        Assert.Equal(0, await own.PressedButtonsAsync());
        Assert.True(await own.Page.EvaluateAsync<bool>("() => document.querySelector('#archive').hidden"));
    }

    [Fact]
    public async Task Drags_a_source_marked_aria_disabled_since_a_drag_does_not_need_its_source_enabled()
    {
        await using var own = await TabAsync("/locked-card");
        await own.DragAsync("#card", "#done");

        Assert.Equal(
            "Locked",
            await own.Page.EvaluateAsync<string>("() => document.querySelector('#done').textContent")
        );
    }

    [Fact]
    public async Task Releases_a_given_up_press_without_a_click_a_drag_whose_press_covers_the_drop_target_or_a_long_press_cut_short()
    {
        await using var own = await TabAsync("/drop-locks-on-press");
        var source = await own.OnlyAsync("#card");
        var target = await own.OnlyAsync("#lane");
        var dragFailure = await Assert.ThrowsAsync<EngineException>(() =>
            own.PerformAsync(source, new LocatorAction.DragTo(target.Ref), 900)
        );

        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", dragFailure.Code);
        Assert.Equal(0, await own.PressedButtonsAsync());
        Assert.Equal(["mousedown"], await own.Page.EvaluateAsync<string[]>("() => globalThis.sourceEvents"));

        await own.Page.EvaluateAsync("() => { globalThis.sourceEvents = []; }");
        var pressFailure = await Assert.ThrowsAsync<EngineException>(() =>
            own.PerformAsync(source, new LocatorAction.LongPress(TimeSpan.FromSeconds(5)), 900)
        );

        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", pressFailure.Code);
        Assert.Equal(0, await own.PressedButtonsAsync());
        Assert.Equal(["mousedown"], await own.Page.EvaluateAsync<string[]>("() => globalThis.sourceEvents"));
    }

    // No upstream `it`: a long press at a point, held and released through Playwright.
    [Fact]
    public async Task Releases_a_long_press_at_a_point_cut_short_without_a_click()
    {
        await using var own = await TabAsync("/drop-locks-on-press");

        var failure = await Assert.ThrowsAsync<EngineException>(async () =>
            await own.Session.PerformAtAsync(
                await CardCentreAsync(own),
                new PointerAction.LongPress(TimeSpan.FromSeconds(5)),
                OperationContext.Test with
                {
                    Timeout = TimeSpan.FromMilliseconds(900),
                },
                CancellationToken.None
            )
        );

        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", failure.Code);
        Assert.Equal(0, await own.PressedButtonsAsync());
        Assert.Equal(["mousedown"], await own.Page.EvaluateAsync<string[]>("() => globalThis.sourceEvents"));
    }

    // No upstream `it`: Playwright's click takes no cancellation token, so the port releases its press itself.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Releases_a_long_press_the_caller_cancels_at_once_without_a_click(bool atPoint)
    {
        await using var own = await TabAsync("/drop-locks-on-press");
        var card = await own.OnlyAsync("#card");
        await own.Page.EvaluateAsync(
            "() => addEventListener('mouseup', () => { globalThis.released = true; }, { capture: true, once: true })"
        );
        using var caller = new CancellationTokenSource();
        var hold = TimeSpan.FromSeconds(20);
        var press = atPoint
            ? own.Session.PerformAtAsync(
                await CardCentreAsync(own),
                new PointerAction.LongPress(hold),
                OperationContext.Test with
                {
                    Timeout = TimeSpan.FromSeconds(30),
                },
                caller.Token
            )
            : own.Session.PerformAsync(
                card,
                new LocatorAction.LongPress(hold),
                OperationContext.Test with
                {
                    Timeout = TimeSpan.FromSeconds(30),
                },
                caller.Token
            );
        await own.Page.WaitForFunctionAsync("() => globalThis.sourceEvents.includes('mousedown')");

        await caller.CancelAsync();

        var failure = await Assert.ThrowsAsync<EngineException>(() => press);
        Assert.IsAssignableFrom<OperationCanceledException>(failure.InnerException);
        await own.Page.WaitForFunctionAsync(
            "() => globalThis.released === true",
            null,
            new PageWaitForFunctionOptions { Timeout = 5_000 }
        );
        Assert.DoesNotContain("click", await own.Page.EvaluateAsync<string[]>("() => globalThis.sourceEvents"));
    }

    // No upstream `it`: a cancel before the button goes down leaves nothing that presses later.
    [Fact]
    public async Task Presses_nothing_after_a_long_press_the_caller_cancels_before_its_target_can_take_it()
    {
        await using var own = await TabAsync("/drop-locks-on-press");
        var card = await own.OnlyAsync("#card");
        await own.Page.EvaluateAsync("() => { document.querySelector('#card').disabled = true; }");
        using var caller = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));

        await Assert.ThrowsAsync<EngineException>(() =>
            own.Session.PerformAsync(
                card,
                new LocatorAction.LongPress(),
                OperationContext.Test with
                {
                    Timeout = TimeSpan.FromSeconds(30),
                },
                caller.Token
            )
        );

        await own.Page.EvaluateAsync("() => { document.querySelector('#card').disabled = false; }");
        await Task.Delay(1_000);
        Assert.Empty(await own.Page.EvaluateAsync<string[]>("() => globalThis.sourceEvents"));
    }

    private static async Task<Point> CardCentreAsync(Tab own)
    {
        var box = Assert.IsType<ElementHandleBoundingBoxResult>(
            await (await own.Page.QuerySelectorAsync("#card"))!.BoundingBoxAsync()
        );
        return new Point(box.X + (box.Width / 2), box.Y + (box.Height / 2));
    }

    [Fact]
    public async Task Ends_a_drag_whose_drop_failed_through_the_target_when_the_source_left_the_document()
    {
        await using var own = await TabAsync("/drag-loses-both");
        var source = await own.OnlyAsync("#src");
        var target = await own.OnlyAsync("#dst");
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            own.PerformAsync(source, new LocatorAction.DragTo(target.Ref), 1_500)
        );

        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", failure.Code);
        await own.Page.WaitForFunctionAsync("() => globalThis.ended === 1");
    }

    [Fact]
    public async Task Cancels_an_HTML_drag_on_Escape_so_the_release_drops_nothing_and_types_Escape_once_no_drag_is_held()
    {
        await using var own = await TabAsync("/drag-escape");
        await own.Page.Mouse.MoveAsync(30, 30);
        await own.Page.Mouse.DownAsync();
        await own.Page.Mouse.MoveAsync(30, 110);
        await own.Page.Mouse.MoveAsync(40, 110);
        await own.Page.Keyboard.PressAsync("Escape");
        await own.Page.WaitForFunctionAsync("() => globalThis.events.length > 0");
        Assert.Equal(["dragend"], await own.EvaluateAsync<string[]>("() => globalThis.events") ?? []);
        await own.Page.Mouse.UpAsync();
        await own.Page.Keyboard.PressAsync("Escape");
        Assert.Equal(["dragend", "Escape"], await own.EvaluateAsync<string[]>("() => globalThis.events") ?? []);
    }

    /// <summary>
    /// .NET-only: upstream's failed-drag tests check what an HTML5 drag did not drop through a cover that showed after its dragenter, where
    /// Playwright sends no drop without a move onto the cover. This puts the drop target under the first move and fails after it, as a
    /// Playwright drop on the pressed source would otherwise commit the drag.
    /// </summary>
    [Fact]
    public async Task Cancels_an_active_HTML5_drag_when_dragTo_fails_after_the_press_so_nothing_drops()
    {
        await using var own = await TabAsync("/drag-source-drop-on-failure");
        var source = await own.OnlyAsync("#src");
        var target = await own.OnlyAsync("#dst");
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            own.PerformAsync(source, new LocatorAction.DragTo(target.Ref), 1_500)
        );

        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", failure.Code);
        Assert.Null(
            await own.Page.EvaluateAsync<string?>("() => document.querySelector('#src').dataset.dropped ?? null")
        );
    }

    [Fact]
    public async Task Taps_a_card_button_before_the_overlay_that_the_card_mounts_in_the_next_script_after_the_pointer_enters()
    {
        await using var own = await TabAsync("/deferred-overlay");
        await own.PerformAsync(await own.OnlyAsync(ByRole("button", "Blue jacket")), new LocatorAction.Tap(), 2_000);

        Assert.Equal(1, await own.Page.EvaluateAsync<int>("() => globalThis.taps"));
    }

    [Fact]
    public async Task Partial_Fills_an_editing_host_whose_aria_readonly_has_no_role_to_apply_to_and_a_writable_cell_in_a_read_only_grid_and_refuses_a_read_only_textbox_or_grid_cell()
    {
        await using var own = await TabAsync("/plain");
        await own.SetBodyAsync(
            """<div id="note" contenteditable="true" aria-readonly="true">Existing</div><div id="box" role="textbox" contenteditable="true" aria-readonly="true">Locked</div><table role="grid"><tr><td id="cell" contenteditable="true" aria-readonly="true">Fixed</td></tr></table><div role="grid" contenteditable="true" aria-readonly="true"><div role="row"><div role="gridcell" id="open" aria-readonly="false">Draft</div></div></div>"""
        );
        foreach (var selector in new[] { "#note", "#open" })
        {
            await own.PerformAsync(await own.OnlyAsync(selector), new LocatorAction.Fill("Revised"));
        }

        foreach (var selector in new[] { "#box", "#cell" })
        {
            var node = await own.OnlyAsync(selector);
            var failure = await Assert.ThrowsAsync<EngineException>(() =>
                own.PerformAsync(node, new LocatorAction.Fill("Revised"), 300)
            );
            Assert.Equal("NOT_ACTIONABLE", failure.Code);
        }

        Assert.Equal(
            ["Revised", "Revised", "Locked", "Fixed"],
            await own.Page.EvaluateAsync<string[]>(
                "() => ['#note', '#open', '#box', '#cell'].map((selector) => document.querySelector(selector).textContent)"
            )
        );
    }

    [Fact]
    public async Task Uploads_clears_selects_and_fills_a_date_with_change_events_on_a_page_that_declares_its_own_File_DataTransfer_and_Event_classes()
    {
        await using var own = await TabAsync("/model-classes");
        await own.PerformAsync(
            await own.OnlyAsync("#u"),
            new LocatorAction.SetInputFilePayloads([new FilePayload("june.csv", "text/csv", "id"u8.ToArray())])
        );
        Assert.Equal(
            "june.csv",
            await own.Page.EvaluateAsync<string>("() => document.querySelector('#u').files[0].name")
        );
        await own.PerformAsync(await own.OnlyAsync("#u"), new LocatorAction.SetInputFilePayloads([]));
        Assert.Equal(0, await own.Page.EvaluateAsync<int>("() => document.querySelector('#u').files.length"));
        await own.PerformAsync(await own.OnlyAsync("#s"), new LocatorAction.Select("Monday"));
        await own.PerformAsync(await own.OnlyAsync("#d"), new LocatorAction.Fill("2027-01-04"));
        Assert.Equal(
            "Monday 2027-01-04",
            await own.Page.EvaluateAsync<string>(
                "() => document.querySelector('#s').value + ' ' + document.querySelector('#d').value"
            )
        );
        Assert.Equal(["u", "u", "s", "d"], await own.Page.EvaluateAsync<string[]>("() => globalThis.changed"));
    }

    // Partial: upstream spies on its CDP transport to assert DOM.setFileInputFiles is never sent; Playwright drives CDP in the port.
    [Fact]
    public async Task Partial_Carries_the_files_of_a_browser_on_another_machine_in_the_call_never_as_paths()
    {
        await using var remote = await RemoteChrome.LaunchAsync();
        var directory = Directory.CreateTempSubdirectory("e2e-upload-");
        try
        {
            var file = Path.Combine(directory.FullName, "notes.txt");
            await File.WriteAllTextAsync(file, "carried");
            await using var own = await TabAsync("/upload", remoteEndpoint: remote.Endpoint);
            var input = await own.OnlyAsync("#u");
            await own.PerformAsync(input, new LocatorAction.SetInputFiles([file]));
            Assert.Equal(
                ["notes.txt", "text/plain", "carried"],
                await own.Page.EvaluateAsync<string[]>(
                    "(async () => { const [file] = document.querySelector('#u').files; return [file.name, file.type, await file.text()]; })()"
                )
            );
            var missing = await Assert.ThrowsAsync<TestException>(() =>
                own.PerformAsync(input, new LocatorAction.SetInputFiles(["/no/such/file"]))
            );
            Assert.Equal("INVALID_ARGUMENT", missing.Code);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    // Upstream's it.each %s is 'on this machine' (false) and 'on another machine' (true).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Uploads_a_directory_with_its_relative_paths_to_a_browser_though_the_change_handler_stops_the_event(
        bool remote
    )
    {
        var directory = Directory.CreateTempSubdirectory("e2e-upload-");
        RemoteChrome? chrome = null;
        try
        {
            chrome = remote ? await RemoteChrome.LaunchAsync() : null;
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "team.csv"), "ID");
            await using var own = await TabAsync("/directory-upload", remoteEndpoint: chrome?.Endpoint);
            await own.PerformAsync(await own.OnlyAsync("#d"), new LocatorAction.SetInputFiles([directory.FullName]));
            Assert.Equal(
                [directory.Name + "/team.csv", "team.csv"],
                await own.Page.EvaluateAsync<string[]>("() => globalThis.imported")
            );
        }
        finally
        {
            if (chrome is not null)
            {
                await chrome.DisposeAsync();
            }

            directory.Delete(recursive: true);
        }
    }

    // Upstream's it.each adds the page's action for %s: 'deleted' and 'stubbed'.
    [Theory]
    [InlineData("delete Reflect.defineProperty")]
    [InlineData("Reflect.defineProperty = () => true")]
    public async Task Uploads_a_directory_with_its_relative_paths_to_a_browser_on_another_machine_after_the_page_deleted_or_stubbed_Reflect_defineProperty(
        string pageScript
    )
    {
        await using var remote = await RemoteChrome.LaunchAsync();
        var directory = Directory.CreateTempSubdirectory("e2e-upload-");
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "team.csv"), "ID");
            await using var own = await TabAsync("/directory-upload", remoteEndpoint: remote.Endpoint);
            await own.Page.EvaluateAsync("() => { " + pageScript + "; }");
            await own.PerformAsync(await own.OnlyAsync("#d"), new LocatorAction.SetInputFiles([directory.FullName]));
            Assert.Equal(
                [directory.Name + "/team.csv", "team.csv"],
                await own.Page.EvaluateAsync<string[]>("() => globalThis.imported")
            );
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    // Upstream's it.each rows, here by the moment each change makes: another file before the relative paths are set, another file
    // before the events fire, and the input cleared before the events fire.
    [Theory]
    [InlineData("before-swap", "before relative paths were set", "b.csv|")]
    [InlineData("after-swap", "before events were dispatched", "b.csv|")]
    [InlineData("after-clear", "before events were dispatched", "")]
    public async Task Fails_a_directory_upload_without_a_path_or_events_when_the_page_changes_it(
        string change,
        string reason,
        string left
    )
    {
        await using var remote = await RemoteChrome.LaunchAsync();
        var directory = Directory.CreateTempSubdirectory("e2e-upload-");
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "a.csv"), "ID");
            await using var own = await TabAsync("/directory-upload", remoteEndpoint: remote.Endpoint);
            await own.Page.EvaluateAsync(
                """
                (change) => {
                  const input = document.querySelector('#d');
                  globalThis.fired = [];
                  for (const type of ['input', 'change']) {
                    document.addEventListener(type, (event) => { if (event.target === input) fired.push(type); }, true);
                  }
                  const swap = () => {
                    const transfer = new DataTransfer();
                    transfer.items.add(new File(['ID'], 'b.csv', { type: 'text/csv' }));
                    Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'files').set.call(input, transfer.files);
                  };
                  if (change === 'before-swap') {
                    const getter = Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'files').get;
                    let swapped = false;
                    Object.defineProperty(input, 'files', {
                      configurable: true,
                      get() {
                        if (!swapped) { swapped = true; swap(); }
                        return getter.call(this);
                      },
                    });
                  } else {
                    const define = Reflect.defineProperty;
                    Reflect.defineProperty = (target, property, descriptor) => {
                      const done = define(target, property, descriptor);
                      if (property === 'webkitRelativePath') {
                        if (change === 'after-swap') swap();
                        else input.value = '';
                      }
                      return done;
                    };
                  }
                }
                """,
                change
            );
            var input = await own.OnlyAsync("#d");
            var error = await Assert.ThrowsAsync<EngineException>(() =>
                own.PerformAsync(input, new LocatorAction.SetInputFiles([directory.FullName]))
            );
            Assert.Equal("NODE_STALE", error.Code);
            Assert.Contains(reason, error.Message, StringComparison.Ordinal);
            Assert.Empty(await own.Page.EvaluateAsync<string[]>("() => globalThis.fired"));
            var remaining = await own.Page.EvaluateAsync<string[]>(
                "() => [...document.querySelector('#d').files].map((file) => file.name + '|' + file.webkitRelativePath)"
            );
            Assert.Equal(left == "" ? [] : [left], remaining);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task Refuses_a_file_past_the_remote_upload_limit_by_its_size_before_reading_it()
    {
        await using var remote = await RemoteChrome.LaunchAsync();
        var directory = Directory.CreateTempSubdirectory("e2e-upload-");
        try
        {
            var file = Path.Combine(directory.FullName, "huge.bin");
            await using (var stream = new FileStream(file, FileMode.Create, FileAccess.Write, FileShare.ReadWrite))
            {
                stream.SetLength(3L * 1024 * 1024 * 1024);
            }

            await using var own = await TabAsync("/upload", remoteEndpoint: remote.Endpoint);
            var input = await own.OnlyAsync("#u");
            var error = await Assert.ThrowsAsync<TestException>(() =>
                own.PerformAsync(input, new LocatorAction.SetInputFiles([file]))
            );
            Assert.Equal("INVALID_ARGUMENT", error.Code);
            Assert.Contains("larger than the 50 MB", error.Message, StringComparison.Ordinal);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task Partial_Rejects_navigate_when_the_committed_document_body_fails_to_decode()
    {
        // Upstream then reads showsErrorPage(), which the port's page has no counterpart of.
        await using var own = await TabAsync("/plain");
        var target = new Uri(new Uri(own.Page.Url), "/bad-gzip").AbsoluteUri;
        var error = await Assert.ThrowsAsync<TestException>(() =>
            ((IBrowserSession)own.Session).GotoAsync(
                target,
                GotoWaitUntil.Load,
                TimeSpan.FromSeconds(10),
                CancellationToken.None
            )
        );
        Assert.Contains("net::ERR_CONTENT_DECODING_FAILED at " + target, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Partial_Resolves_reload_and_back_to_a_page_that_loads_and_then_fails_its_own_script_redirect()
    {
        // Upstream then reads chrome-error://chromewebdata/. The port's page may still report the URL that failed.
        const string Error = "/signin-down";
        await using var reloaded = await TabAsync("/expiring");
        await using var traversed = await TabAsync("/expiring");
        await reloaded.Page.EvaluateAsync("() => { sessionStorage.expired = '1'; }");
        await ((IBrowserSession)reloaded.Session).ReloadAsync(CancellationToken.None);
        await reloaded.WaitForUrlAsync(Error);

        await traversed.NavigateAsync("/plain");
        await traversed.Page.EvaluateAsync("() => { sessionStorage.expired = '1'; }");
        await traversed.Session.BackAsync(CancellationToken.None);
        await traversed.WaitForUrlAsync(Error);
    }

    [Fact]
    public async Task Scrolls_a_whole_textarea_below_the_fold_into_view_when_it_fills_it()
    {
        await using var own = await TabAsync("/plain");
        await own.SetBodyAsync(
            """<div style="height:1500px"></div><textarea id="ta" rows="6"></textarea><div style="height:1500px"></div>"""
        );
        await own.PerformAsync(await own.OnlyAsync("#ta"), new LocatorAction.Fill("first\nsecond\nthird"));

        Assert.Equal("first\nsecond\nthird", await own.Page.InputValueAsync("#ta"));
        Assert.True(
            await own.Page.EvaluateAsync<bool>(
                "() => { const box = document.querySelector('#ta').getBoundingClientRect(); return box.top >= 0 && box.bottom <= innerHeight; }"
            )
        );
    }

    [Fact]
    public async Task Fills_from_the_selection_a_synchronous_focus_handler_leaves_as_it_selects_the_contents_before_it_focuses()
    {
        await using var own = await TabAsync("/plain");
        await own.Page.EvaluateAsync(
            """
            () => {
              document.body.innerHTML = '<input id="promo" value="SAVE10"><textarea id="note">old</textarea>';
              document.querySelector('#promo').addEventListener('focus', (event) => event.target.setSelectionRange(6, 6));
              const note = document.querySelector('#note');
              note.addEventListener('focus', () => {
                if (note.selectionStart === note.selectionEnd) note.setSelectionRange(note.value.length, note.value.length);
              });
            }
            """
        );
        await own.PerformAsync(await own.OnlyAsync("#promo"), new LocatorAction.Fill("NEW"));
        await own.PerformAsync(await own.OnlyAsync("#note"), new LocatorAction.Fill("new"));

        Assert.Equal("SAVE10NEW", await own.Page.InputValueAsync("#promo"));
        Assert.Equal("new", await own.Page.InputValueAsync("#note"));
    }

    [Theory]
    [InlineData("100%")]
    [InlineData("320px")]
    public async Task Taps_an_item_x_wide_hidden_in_a_scrolling_menu_without_scrolling_the_page_which_closes_the_menu(
        string width
    )
    {
        await using var own = await TabAsync("/reviewers");
        await own.Page.EvaluateAsync(
            "(width) => { for (const item of document.querySelectorAll('#menu > button')) item.style.width = width; }",
            width
        );
        await own.PerformAsync(await own.OnlyAsync("#menu > :nth-child(45)"), new LocatorAction.Tap(), 2_000);

        Assert.Equal("reviewer-45", await own.Page.InnerTextAsync("#picked"));
        Assert.Equal(0, await own.Page.EvaluateAsync<double>("() => scrollY"));
    }

    [Theory]
    [InlineData("a label", """<label for="alerts">Send alerts</label><input type="checkbox" id="alerts" disabled>""")]
    [InlineData(
        "a switch label",
        """<label role="switch" aria-checked="false"><input type="checkbox" id="alerts" disabled hidden>Send alerts</label>"""
    )]
    public async Task Partial_Waits_for_the_disabled_control_of_a_tapped_label_before_it_taps(
        string kind,
        string markup
    )
    {
        _ = kind;
        await using var own = await TabAsync("/plain");
        await own.SetBodyAsync(markup);
        var tapped = own.PerformAsync(await own.OnlyAsync("label"), new LocatorAction.Tap());
        await Task.Delay(300);
        Assert.False(tapped.IsCompleted);
        await own.Page.EvaluateAsync("() => { document.querySelector('#alerts').disabled = false; }");
        await tapped;

        Assert.True(await own.Page.IsCheckedAsync("#alerts"));
    }

    [Theory]
    [InlineData(
        "a select",
        "<input disabled id=\"plan\" placeholder=\"Loading plans...\">",
        "select",
        "<select id=\"plan\"><option>Free</option><option>Pro</option></select>"
    )]
    [InlineData(
        "a text field",
        "<input disabled id=\"plan\" type=\"button\" value=\"Loading plans...\">",
        "fill",
        "<input id=\"plan\">"
    )]
    public async Task Waits_on_a_disabled_placeholder_that_stands_in_for_x_until_the_app_replaces_it(
        string stands,
        string placeholder,
        string kind,
        string replacement
    )
    {
        _ = stands;
        await using var own = await TabAsync("/plain");
        await own.SetBodyAsync($"<label>Plan {placeholder}</label>");
        LocatorAction action = kind == "select" ? new LocatorAction.Select("Pro") : new LocatorAction.Fill("Pro");
        var acted = own.PerformAsync(await own.OnlyAsync("#plan"), action);
        await Task.Delay(300);
        Assert.False(acted.IsCompleted);
        await own.Page.EvaluateAsync("(html) => { document.querySelector('#plan').outerHTML = html; }", replacement);

        var failure = await Assert.ThrowsAsync<EngineException>(() => acted);
        Assert.Equal("NODE_STALE", failure.Code);
        Assert.True(failure.Retryable);
    }

    [Fact]
    public async Task Presses_the_exact_centre_of_a_box_at_fractional_coordinates_in_the_page_and_in_a_frame()
    {
        await using var own = await TabAsync("/seek-bar");
        await own.Page.FrameLocator("#f").Locator("#track").WaitForAsync();
        await own.PerformAsync(await own.OnlyAsync("#track"), new LocatorAction.Tap(), 2_000);
        Assert.Equal("110.5", await own.Page.EvaluateAsync<string>("() => document.querySelector('#track').dataset.x"));
        var framed = await own.OnlyAsync(WebLocators.FrameNode("#f", WebLocators.SelectorNode("#track")));
        await own.PerformAsync(framed, new LocatorAction.Tap(), 2_000);
        Assert.Equal(
            "110.5",
            await own.Page.EvaluateAsync<string>(
                "() => document.querySelector('#f').contentDocument.querySelector('#track').dataset.x"
            )
        );
    }

    [Fact]
    public async Task Taps_the_middle_of_the_drawn_shape_of_a_fully_visible_element_under_perspective_not_of_its_box()
    {
        await using var own = await TabAsync("/perspective-card");
        await own.PerformAsync(await own.OnlyAsync("#card"), new LocatorAction.Tap());

        Assert.Equal(
            "Gate 18",
            await own.Page.EvaluateAsync<string>("() => document.querySelector('#card').dataset.hit")
        );
    }

    [Fact]
    public async Task Scrolls_a_partly_visible_or_scroll_padded_target_only_as_far_as_DOM_scrollIntoViewIfNeeded_before_a_tap_also_on_a_smooth_scrolling_page()
    {
        await using var own = await TabAsync("/plain");
        (string Style, string Top, int From, double Expected)[] cases =
        [
            ("body{margin:0;height:3000px}", "innerHeight - 80", 0, 16),
            ("html{scroll-padding-top:120px} body{margin:0;height:3000px}", "900", 810, 780),
            ("html{scroll-behavior:smooth} body{margin:0;height:3000px}", "innerHeight - 80", 0, 16),
        ];
        var results = new List<double>();
        foreach (var (style, top, from, _) in cases)
        {
            await own.Page.EvaluateAsync(
                $"() => {{ document.body.innerHTML = '<style>{style}</style><button id=\"target\" style=\"position:absolute;left:20px;width:200px;height:96px\" onclick=\"this.dataset.scrollY = String(scrollY)\">Go</button>'; document.querySelector('#target').style.top = ({top}) + 'px'; scrollTo({{ top: {from}, behavior: 'instant' }}); }}"
            );
            await own.PerformAsync(await own.OnlyAsync("#target"), new LocatorAction.Tap(), 2_000);
            results.Add(
                await own.Page.EvaluateAsync<double>("() => Number(document.querySelector('#target').dataset.scrollY)")
            );
        }

        Assert.Equal(cases.Select(each => each.Expected), results);
    }

    [Fact]
    public async Task Taps_a_button_below_the_fold_in_a_rotateY_card_that_skips_its_content_with_contentVisibility_auto()
    {
        await using var own = await TabAsync("/plain");
        await own.Page.EvaluateAsync(
            """
            () => {
              document.body.innerHTML = '<div id="pane" style="overflow:auto;width:420px;height:360px;perspective:900px"></div><p id="out"></p>';
              for (let i = 1; i < 7; i++) pane.innerHTML += '<article style="height:220px;margin:16px;padding:12px;transform:rotateY(50deg);content-visibility:auto"><h3>Deal ' + i + '</h3><button onclick="out.textContent = this.textContent">Order ' + i + '</button></article>';
            }
            """
        );
        await own.PerformAsync(await own.OnlyAsync(ByRole("button", "Order 3")), new LocatorAction.Tap(), 3_000);
        Assert.Equal("Order 3", await own.Page.InnerTextAsync("#out"));
    }

    [Fact]
    public async Task Taps_a_custom_element_below_the_fold_whose_own_scrollIntoView_scrolls_only_its_list()
    {
        await using var own = await TabAsync("/own-scroll-into-view");
        await own.PerformAsync(await own.OnlyAsync("team-option"), new LocatorAction.Tap(), 3_000);

        Assert.Equal("Selected", await own.Page.InnerTextAsync("team-option"));
    }

    [Fact]
    public async Task Hover_follows_a_target_that_parent_hover_shifts_out_from_under_the_pointer_allows_disabled_targets_and_succeeds_when_its_own_move_covers_moves_or_remounts_the_target()
    {
        await using var own = await TabAsync("/plain");
        await own.SetBodyAsync(
            """
            <style>
              #row { display: flex; justify-content: flex-end; width: 240px; }
              #reveal { display: none; width: 120px; height: 40px; }
              #row:hover #reveal { display: inline-block; }
              #target { width: 80px; height: 40px; }
            </style>
            <div id="row">
              <button id="target">Target</button>
              <button id="reveal">Reveal</button>
            </div>
            <button id="off" disabled style="width:80px;height:40px">Disabled</button>
            <button id="tipped" onmousemove="document.querySelector('#tip').hidden = false" style="position:absolute;left:300px;top:200px;width:140px;height:48px">Route options</button>
            <div id="tip" hidden style="position:absolute;left:300px;top:200px;width:140px;height:48px;background:#9e9">Open dispatch menu</div>
            """
        );
        var before = await own.Page.EvaluateAsync<double[]>(
            "() => { const r = document.querySelector('#target').getBoundingClientRect(); return [Math.round(r.left + r.width / 2), Math.round(r.top + r.height / 2)]; }"
        );
        await own.PerformAsync(await own.OnlyAsync("#target"), new LocatorAction.Hover());
        Assert.Equal(
            "reveal",
            await own.Page.EvaluateAsync<string>("([x, y]) => document.elementFromPoint(x, y)?.id", before)
        );
        Assert.True(await own.Page.EvaluateAsync<bool>("() => document.querySelector('#target').matches(':hover')"));

        await own.PerformAsync(await own.OnlyAsync("#off"), new LocatorAction.Hover());
        Assert.True(await own.Page.EvaluateAsync<bool>("() => document.querySelector('#off').matches(':hover')"));

        await own.PerformAsync(await own.OnlyAsync("#tipped"), new LocatorAction.Hover(), 3_000);
        Assert.False(await own.Page.EvaluateAsync<bool>("() => document.querySelector('#tip').hidden"));

        await own.Page.EvaluateAsync(
            """() => document.body.insertAdjacentHTML('beforeend', '<button id="launcher" onmousemove="this.style.marginLeft = \'250px\'; document.querySelector(\'#drawer\').hidden = false" style="position:absolute;left:500px;top:200px;width:100px;height:40px">Menu</button><aside id="drawer" hidden style="position:fixed;inset:0;background:white">Settings</aside>')"""
        );
        await own.PerformAsync(await own.OnlyAsync("#launcher"), new LocatorAction.Hover(), 3_000);
        Assert.False(await own.Page.EvaluateAsync<bool>("() => document.querySelector('#drawer').hidden"));
        await own.Page.EvaluateAsync("() => document.querySelector('#drawer').remove()");

        await own.Page.EvaluateAsync(
            """
            () => {
              document.body.insertAdjacentHTML('beforeend', '<button id="remounts" style="position:absolute;left:300px;top:300px;width:140px;height:44px">Task actions</button><div id="remount-tip" hidden style="position:absolute;left:294px;top:290px;width:160px;height:64px;background:#9e9">Reassign</div>');
              const button = document.querySelector('#remounts');
              button.addEventListener('pointerenter', () => {
                button.replaceWith(button.cloneNode(true));
                document.querySelector('#remount-tip').hidden = false;
              }, { once: true });
            }
            """
        );
        await own.PerformAsync(await own.OnlyAsync("#remounts"), new LocatorAction.Hover(), 3_000);
        Assert.False(await own.Page.EvaluateAsync<bool>("() => document.querySelector('#remount-tip').hidden"));

        await own.Page.EvaluateAsync(
            """
            () => {
              document.body.insertAdjacentHTML('beforeend', '<label id="notify" style="position:absolute;left:300px;top:400px;width:140px;height:44px"><input id="notify-box" type="checkbox" style="position:absolute;width:1px;height:1px;margin:-1px;overflow:hidden;clip:rect(0,0,0,0)">Notify me</label><div id="notify-tip" hidden style="position:absolute;left:294px;top:390px;width:160px;height:64px;background:#9e9">Sends a daily digest</div>');
              document.querySelector('#notify').addEventListener('pointerenter', () => {
                const box = document.querySelector('#notify-box');
                box.replaceWith(box.cloneNode(true));
                document.querySelector('#notify-tip').hidden = false;
              }, { once: true });
            }
            """
        );
        await own.PerformAsync(await own.OnlyAsync("#notify-box"), new LocatorAction.Hover(), 3_000);
        Assert.False(await own.Page.EvaluateAsync<bool>("() => document.querySelector('#notify-tip').hidden"));
    }

    [Fact]
    public async Task Hover_follows_a_target_whose_frame_parent_hover_moves()
    {
        await using var own = await TabAsync("/frame-shifts-on-hover");
        await own.Page.FrameLocator("#f").Locator("#b").WaitForAsync();
        var button = await own.OnlyAsync(WebLocators.FrameNode("#f", WebLocators.SelectorNode("#b")));
        await own.PerformAsync(button, new LocatorAction.Hover());

        Assert.True(
            await own.Page.EvaluateAsync<bool>(
                "() => document.querySelector('#f').contentDocument.querySelector('#b').matches(':hover')"
            )
        );
    }

    [Theory]
    [InlineData("tap", "click", "/slow-to-draw-frame", "page")]
    [InlineData("longPress", "mousedown", "/slow-to-draw-frame", "page")]
    [InlineData("hover", "pointerenter", "/slow-to-draw-frame", "page")]
    [InlineData("tap", "click", "/slow-to-draw-player", "player that briefly shows controls")]
    public async Task Sends_a_x_to_a_cross_site_frame_the_browser_is_still_drawing_on_a_y(
        string kind,
        string @event,
        string route,
        string page
    )
    {
        _ = page;
        await using var own = await TabAsync(route);
        await own.Page.FrameLocator("#far").GetByRole(AriaRole.Button, new() { Name = "Pay" }).WaitForAsync();
        var button = await own.OnlyAsync(WebLocators.FrameNode("#far", ByRole("button", "Pay")));
        LocatorAction action = kind switch
        {
            "tap" => new LocatorAction.Tap(),
            "longPress" => new LocatorAction.LongPress(TimeSpan.FromMilliseconds(50)),
            _ => new LocatorAction.Hover(),
        };
        await own.PerformAsync(button, action);

        Assert.Contains(
            @event,
            await own.Page.FrameLocator("#far").Locator("body").EvaluateAsync<string[]>("() => globalThis.seen")
        );
    }

    [Fact]
    public async Task Keeps_a_scrolled_multiple_select_where_it_is_when_selecting_an_option_out_of_view_as_Playwright_does()
    {
        await using var own = await TabAsync("/plain");
        await own.Page.EvaluateAsync(
            """
            () => {
              document.body.innerHTML = '<select id="top" multiple size="4">' + ['Basil', 'Bacon', 'Corn', 'Feta', 'Ham', 'Kale', 'Olives', 'Onion', 'Pepper', 'Tuna'].map((name) => '<option' + (name === 'Tuna' ? ' selected' : '') + '>' + name + '</option>').join('') + '</select>';
              const top = document.querySelector('#top');
              top.scrollTop = top.scrollHeight;
              window.scrolledTo = top.scrollTop;
            }
            """
        );
        await own.PerformAsync(await own.OnlyAsync("#top"), new LocatorAction.Select("Basil"));
        var before = await own.Page.EvaluateAsync<double>("() => window.scrolledTo");

        Assert.True(before > 0);
        Assert.Equal(before, await own.Page.EvaluateAsync<double>("() => document.querySelector('#top').scrollTop"));
        Assert.Equal(
            ["Basil"],
            await own.Page.EvaluateAsync<string[]>(
                "() => [...document.querySelector('#top').selectedOptions].map((option) => option.label)"
            )
        );
    }

    [Fact]
    public async Task Fills_a_textarea_whose_page_defined_value_getter_hides_part_of_its_text_replacing_all_of_the_text()
    {
        await using var own = await TabAsync("/plain");
        await own.Page.EvaluateAsync(
            """
            () => {
              document.body.innerHTML = '<textarea id="tel">123-456</textarea>';
              const { get, set } = Object.getOwnPropertyDescriptor(HTMLTextAreaElement.prototype, 'value');
              Object.defineProperty(document.querySelector('#tel'), 'value', { configurable: true, set, get() { return get.call(this).replace(/\D/g, ''); } });
            }
            """
        );
        await own.PerformAsync(await own.OnlyAsync("#tel"), new LocatorAction.Fill("555"));

        Assert.Equal(
            "555",
            await own.Page.EvaluateAsync<string>(
                "() => Object.getOwnPropertyDescriptor(HTMLTextAreaElement.prototype, 'value').get.call(document.querySelector('#tel'))"
            )
        );
    }

    [Fact]
    public async Task Runs_the_change_handler_of_a_select_and_a_file_input_and_the_focus_and_blur_handlers_of_an_editor_with_user_activation_as_a_persons_input_does()
    {
        var directory = Directory.CreateTempSubdirectory("e2e-upload-").FullName;
        try
        {
            var file = Path.Combine(directory, "photo.png");
            await File.WriteAllTextAsync(file, "x");
            (string Selector, LocatorAction Action, string? Setup)[] choices =
            [
                ("#mode", new LocatorAction.Select("Fullscreen"), null),
                (
                    "#file",
                    new LocatorAction.SetInputFilePayloads([
                        new FilePayload("clip.webm", "video/webm", "x"u8.ToArray()),
                    ]),
                    null
                ),
                ("#file", new LocatorAction.SetInputFiles([file]), null),
                ("#file", new LocatorAction.SetInputFilePayloads([]), null),
                ("#draft", new LocatorAction.Focus(), null),
                ("#draft", new LocatorAction.Press("End"), null),
                ("#draft", new LocatorAction.Fill("Note"), null),
                ("#draft", new LocatorAction.Blur(), "() => document.querySelector('#draft').focus()"),
            ];
            foreach (var (selector, action, setup) in choices)
            {
                await using var own = await TabAsync("/activation");
                if (setup is not null)
                {
                    await own.Page.EvaluateAsync(setup);
                }

                await own.PerformAsync(await own.OnlyAsync(selector), action);
                Assert.True(
                    await own.Page.EvaluateAsync<bool?>("() => globalThis.active") == true,
                    action.GetType().Name + " " + selector
                );
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Taps_a_row_of_a_scrolling_pane_that_shows_it_below_the_bottom_edge_of_the_window()
    {
        await using var own = await TabAsync("/pane-below-window");
        await own.PerformAsync(await own.OnlyAsync("#r19"), new LocatorAction.Tap(), 3_000);

        Assert.Equal(
            "Opened",
            await own.Page.EvaluateAsync<string>("() => document.querySelector('#r19').textContent")
        );
    }

    [Fact]
    public async Task Hovers_and_taps_a_still_inline_link_whose_leading_icon_bounces()
    {
        await using var own = await TabAsync("/plain");
        await own.SetBodyAsync(
            """<style>@keyframes bounce { to { transform: translateY(4px) } }</style><a id="more" href="#more"><span style="display:inline-block;animation:bounce 0.4s linear infinite alternate">↓</span> Learn more</a>"""
        );
        var link = await own.OnlyAsync("#more");
        await own.PerformAsync(link, new LocatorAction.Hover(), 2_000);
        await own.PerformAsync(link, new LocatorAction.Tap(), 2_000);

        Assert.Equal("#more", await own.Page.EvaluateAsync<string>("() => location.hash"));
    }

    [Fact]
    public async Task Taps_the_chat_message_it_scrolled_to_before_the_list_loads_older_messages_in_its_scroll_handler()
    {
        await using var own = await TabAsync("/plain");
        await own.Page.EvaluateAsync(
            """
            () => {
              document.body.innerHTML = '<div id="list" style="height:400px;overflow-y:auto"></div><p id="out"></p>';
              let oldest = 41;
              const render = () => { list.innerHTML = Array.from({ length: 61 - oldest }, (_, i) => '<div class="msg" style="height:40px">message ' + (oldest + i) + '</div>').join(''); };
              list.onclick = (event) => { out.textContent = 'opened ' + event.target.textContent; };
              render();
              list.scrollTop = list.scrollHeight;
              const loadOlder = () => {
                if (list.scrollTop > 40 || oldest === 1) return;
                const height = list.scrollHeight, top = list.scrollTop;
                oldest -= 20;
                render();
                list.scrollTop = top + list.scrollHeight - height;
              };
              list.onscroll = () => requestAnimationFrame(() => requestAnimationFrame(loadOlder));
            }
            """
        );
        var first = (
            await own.Session.LocateAsync(
                WebLocators.SelectorNode(".msg"),
                TimeSpan.FromSeconds(5),
                CancellationToken.None
            )
        )[0];
        await own.PerformAsync(first, new LocatorAction.Tap(), 2_000);

        Assert.Equal("opened message 41", await own.Page.EvaluateAsync<string>("() => out.textContent"));
    }

    [Theory]
    [InlineData("/rotated-clipped")]
    [InlineData("/motion-path-clipped")]
    public async Task Taps_the_visible_part_of_the_rotated_button_on_x_that_the_viewport_clips(string url)
    {
        await using var own = await TabAsync(url);
        await own.PerformAsync(await own.OnlyAsync(ByRole("button", "Release")), new LocatorAction.Tap());

        Assert.Equal(
            "Clicked",
            await own.Page.EvaluateAsync<string>("() => document.querySelector('button').textContent")
        );
    }

    [Fact]
    public async Task Hovers_the_dropped_row_after_a_dragTo_whose_drop_re_renders_the_list()
    {
        await using var own = await TabAsync("/reorders-on-drop");
        await own.DragAsync("#A", "#D");

        Assert.Equal(
            "BCDAE A",
            await own.Page.EvaluateAsync<string>(
                "() => [...document.querySelectorAll('li')].map((li) => li.id).join('') + ' ' + document.querySelector('li:hover')?.id"
            )
        );
    }

    [Fact]
    public async Task First_moves_a_pointer_dragTo_straight_into_a_target_below_the_viewport_not_along_the_unscrolled_axis_then_moves_again_inside_it()
    {
        await using var own = await TabAsync("/axis-lock-below");

        foreach (
            var (selector, operation) in new[]
            {
                ("#task", "Reschedule"),
                ("#photo", "Reschedule"),
                ("#note", "Reorder"),
            }
        )
        {
            await own.Page.EvaluateAsync("() => scrollTo(0, 0)");
            await own.DragAsync(selector, "#slot");
            Assert.Equal(
                $"{operation} slot",
                await own.Page.EvaluateAsync<string>("() => document.querySelector('output').value")
            );
        }
    }

    [Fact]
    public async Task Taps_and_hovers_a_row_below_the_fold_on_a_page_that_turns_off_pointer_events_while_it_scrolls()
    {
        await using var own = await TabAsync("/scroll-lock");
        await own.PerformAsync(await own.OnlyAsync("#plan-30"), new LocatorAction.Tap(), 5_000);
        var plan = await own.OnlyAsync("#plan-45");
        await own.PerformAsync(plan, new LocatorAction.Hover(), 5_000);

        var waited = System.Diagnostics.Stopwatch.StartNew();
        string[] state;
        do
        {
            await own.PerformAsync(plan, new LocatorAction.Hover(), 5_000);
            state = await own.Page.EvaluateAsync<string[]>(
                "() => [document.querySelector('#out').textContent, document.querySelector('#plan-45').dataset.hovered ?? '']"
            );
        } while (state[1] != "yes" && waited.Elapsed < TimeSpan.FromSeconds(10));

        Assert.Equal(["picked 30", "yes"], state);
    }

    [Fact]
    public async Task Hover_during_a_manual_HTML5_drag_moves_the_pointer_once_onto_a_target_its_dragstart_hides_or_shifts_as_Playwright_does()
    {
        await using var own = await TabAsync("/plain");
        await own.Page.EvaluateAsync(
            """
            () => {
              document.body.innerHTML = '<div id="card" draggable="true" style="width:300px;height:40px">Write report</div><section id="done" style="width:300px;height:200px;margin-top:20px"><p id="empty" style="margin:80px 0 0">No tasks yet</p></section><output id="o"></output>';
              const [card, done, empty, o] = ['#card', '#done', '#empty', '#o'].map((id) => document.querySelector(id));
              card.ondragstart = (event) => { event.dataTransfer.setData('text', 'card'); setTimeout(() => { empty.hidden = true; }, 0); };
              done.ondragover = (event) => event.preventDefault();
              done.ondrop = (event) => { event.preventDefault(); done.append(card); o.value = 'moved to done'; };
            }
            """
        );
        var card = await own.OnlyAsync("#card");
        var empty = await own.OnlyAsync("#empty");
        await own.PerformAsync(card, new LocatorAction.Hover());
        await own.Page.Mouse.DownAsync();
        await own.PerformAsync(empty, new LocatorAction.Hover(), 3_000);
        await own.Page.Mouse.UpAsync();
        Assert.Equal("moved to done", await own.Page.EvaluateAsync<string>("() => document.querySelector('#o').value"));

        await own.Page.EvaluateAsync(
            """
            () => {
              document.body.innerHTML = '<style>li { height: 40px; width: 300px }</style><ul id="list" style="list-style:none;margin:0;padding:0"><li id="A" draggable="true">A</li><li id="B">B</li><li id="C">C</li><li id="D">D</li><li id="E">E</li></ul><output id="o"></output>';
              const [list, a, o] = ['#list', '#A', '#o'].map((id) => document.querySelector(id));
              a.ondragstart = (event) => { event.dataTransfer.setData('text', 'A'); setTimeout(() => { a.style.display = 'none'; }, 0); };
              list.ondragover = (event) => event.preventDefault();
              list.ondrop = (event) => { event.preventDefault(); event.target.before(a); a.style.display = ''; o.value = [...list.children].map((x) => x.id).join(''); };
            }
            """
        );
        var a = await own.OnlyAsync("#A");
        var d = await own.OnlyAsync("#D");
        await own.PerformAsync(a, new LocatorAction.Hover());
        await own.Page.Mouse.DownAsync();
        await own.PerformAsync(d, new LocatorAction.Hover(), 3_000);
        await own.Page.Mouse.UpAsync();
        Assert.Equal("BCDAE", await own.Page.EvaluateAsync<string>("() => document.querySelector('#o').value"));
    }

    [Fact]
    public async Task Checks_visibility_on_the_matched_label_not_the_select_it_names_before_selecting()
    {
        await using var own = await TabAsync("/plain");
        await own.SetBodyAsync(
            """<label id="plan-label" for="plan">Plan</label><select id="plan" hidden><option>Basic</option><option>Pro</option></select><label id="size-label" for="size" hidden>Size</label><select id="size"><option>Small</option><option>Large</option></select>"""
        );
        await own.PerformAsync(await own.OnlyAsync("#plan-label"), new LocatorAction.Select("Pro"));
        Assert.Equal("Pro", await own.Page.EvaluateAsync<string>("() => document.querySelector('#plan').value"));
        var label = await own.OnlyAsync("#size-label");
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            own.PerformAsync(label, new LocatorAction.Select("Large"), 300)
        );
        Assert.Equal("NOT_ACTIONABLE", failure.Code);
        Assert.Contains("not visible", failure.Message, StringComparison.Ordinal);
        Assert.Equal("Small", await own.Page.EvaluateAsync<string>("() => document.querySelector('#size').value"));
    }

    [Fact]
    public async Task Taps_a_badge_that_keeps_bouncing_inside_a_still_button_as_Playwright_checks_the_button_for_stability()
    {
        await using var own = await TabAsync("/plain");
        await own.Page.EvaluateAsync(
            """
            () => {
              document.body.innerHTML = `
                <style>
                  @keyframes bounce { from { transform: translateY(-6px); } to { transform: translateY(6px); } }
                  #cart { display: inline-block; animation: bounce 0.6s linear infinite alternate; }
                </style>
                <button style="width:180px;height:56px" onclick="globalThis.opened = true"><span id="cart">Cart (2)</span></button>
              `;
              globalThis.opened = false;
            }
            """
        );
        await own.PerformAsync(await own.OnlyAsync("#cart"), new LocatorAction.Tap(), 3_000);

        Assert.True(await own.Page.EvaluateAsync<bool>("() => globalThis.opened"));
    }

    [Fact]
    public async Task Taps_a_radio_its_own_label_covers_and_refuses_a_text_input_its_floating_label_covers_or_a_contenteditable_its_role_button_cards_button_covers()
    {
        await using var own = await TabAsync("/plain");
        await own.SetBodyAsync(
            """<label style="position:relative;display:inline-block"><input id="pro" type="radio" style="position:absolute;inset:0;margin:0;width:100%;height:100%;opacity:0"><span style="position:relative;display:inline-block;padding:8px;background:#fff">Pro</span></label><div style="position:relative;width:240px;height:42px"><input id="search" style="box-sizing:border-box;width:100%;height:100%"><label for="search" style="position:absolute;top:8px;left:8px;right:8px;background:#fff">Find an asset</label></div><div role="button" tabindex="0" style="position:relative;width:240px"><div contenteditable id="title" style="height:48px">Shipment</div><button style="position:absolute;inset:0" onclick="window.removed=true">Remove</button></div>"""
        );
        await own.PerformAsync(await own.OnlyAsync("#pro"), new LocatorAction.Tap(), 2_000);
        Assert.True(await own.Page.IsCheckedAsync("#pro"));
        foreach (var (selector, cover) in new[] { ("#search", "label"), ("#title", "button") })
        {
            var node = await own.OnlyAsync(selector);
            var failure = await Assert.ThrowsAsync<EngineException>(() =>
                own.PerformAsync(node, new LocatorAction.Tap(), 500)
            );
            Assert.Equal("NOT_ACTIONABLE", failure.Code);
            Assert.Contains(
                $"another element ({cover}) would receive the click",
                failure.Message,
                StringComparison.Ordinal
            );
        }

        Assert.False(
            await own.Page.EvaluateAsync<bool>("() => document.activeElement === document.querySelector('#search')")
        );
        Assert.False(await own.Page.EvaluateAsync<bool>("() => window.removed === true"));
    }

    [Fact]
    public async Task ScrollTo_waits_for_hidden_containers_retains_the_container_across_row_unmount_and_settles_at_mandatory_snap_points()
    {
        await using var own = await TabAsync("/plain");
        await own.Page.EvaluateAsync(
            """
            () => {
              document.body.innerHTML = `
                <div style="height:2000px"></div>
                <div id="hidden-pane" style="display:none;height:200px;overflow-y:auto"><div style="height:900px"></div></div>
                <div id="virt" style="height:200px;overflow-y:auto"><p id="row" style="height:40px;margin:0">Row</p><div style="height:900px"></div></div>
                <div id="snap" style="width:300px;overflow-x:auto;display:flex;scroll-snap-type:x mandatory">
                  <div style="min-width:300px;height:60px;scroll-snap-align:start">A</div>
                  <div style="min-width:300px;height:60px;scroll-snap-align:start">B</div>
                  <div style="min-width:300px;height:60px;scroll-snap-align:start">C</div>
                  <div style="min-width:100px;height:60px">Tail</div>
                </div>`;
              setTimeout(() => { document.querySelector('#hidden-pane').style.display = 'block'; }, 120);
              let batches = 0;
              const virt = document.querySelector('#virt');
              virt.addEventListener('scroll', () => {
                if (batches < 2 && virt.scrollTop + virt.clientHeight >= virt.scrollHeight - 1) {
                  batches += 1;
                  document.querySelector('#row')?.remove();
                  virt.insertAdjacentHTML('beforeend', '<div style="height:400px"></div>');
                }
              });
            }
            """
        );
        await own.PerformAsync(await own.OnlyAsync("#hidden-pane"), new LocatorAction.ScrollTo(ScrollEdge.Bottom));
        await own.PerformAsync(await own.OnlyAsync("#row"), new LocatorAction.ScrollTo(ScrollEdge.Bottom));
        await own.PerformAsync(await own.OnlyAsync("#snap"), new LocatorAction.ScrollTo(ScrollEdge.Right), 2_000);
        Assert.Equal(
            ["0", "700", "true", "true"],
            await own.Page.EvaluateAsync<string[]>(
                "() => [window.scrollY, document.querySelector('#hidden-pane').scrollTop, document.querySelector('#virt').scrollTop === document.querySelector('#virt').scrollHeight - document.querySelector('#virt').clientHeight, document.querySelector('#snap').scrollLeft >= 600].map(String)"
            )
        );

        await own.Page.EvaluateAsync(
            """
            () => {
              document.body.innerHTML = '<div id="sh-pane" style="height:150px;overflow-y:auto"><x-pane id="sh-host" style="display:contents"></x-pane><div style="height:700px"></div></div>';
              document.querySelector('#sh-host').attachShadow({ mode: 'open' }).innerHTML = '<div style="height:40px">Shadow item</div>';
            }
            """
        );
        await own.PerformAsync(await own.OnlyAsync("#sh-host"), new LocatorAction.ScrollTo(ScrollEdge.Bottom), 2_000);
        Assert.True(await own.Page.EvaluateAsync<double>("() => document.querySelector('#sh-pane').scrollTop") > 500);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task Hovers_and_long_presses_an_offscreen_display_contents_control_whose_first_child_is_zero_sized(
        bool longPress,
        bool framed
    )
    {
        await using var own = await TabAsync("/plain");
        const string body =
            """<main style="height:100px;overflow:auto"><button id="zero-overflow" style="display:contents" onmouseover="this.dataset.over='yes'" onclick="this.dataset.hit='yes'"><span style="display:block;width:0;height:0;white-space:nowrap">Click</span><span style="display:block;margin-top:900px;height:32px">Far</span></button></main>""";
        var selector = WebLocators.SelectorNode("#zero-overflow");
        if (framed)
        {
            await own.Page.EvaluateAsync(
                """
                (html) => new Promise((resolve) => {
                  const frame = document.createElement('iframe');
                  frame.id = 'child';
                  frame.srcdoc = html;
                  frame.onload = () => resolve(true);
                  document.body.replaceChildren(frame);
                })
                """,
                body
            );
            selector = WebLocators.FrameNode("#child", selector);
        }
        else
        {
            await own.SetBodyAsync(body);
        }

        await own.PerformAsync(
            await own.OnlyAsync(selector),
            longPress ? new LocatorAction.LongPress() : new LocatorAction.Hover(),
            2_000
        );
        Assert.Equal(
            "yes",
            await (framed ? own.Page.Frames[1] : own.Page.MainFrame).EvaluateAsync<string>(
                $"() => document.querySelector('#zero-overflow').dataset.{(longPress ? "hit" : "over")}"
            )
        );
    }

    [Fact]
    public async Task Waits_for_a_display_contents_shadow_host_to_draw_before_it_scrolls()
    {
        await using var own = await TabAsync("/plain");
        await own.SetBodyAsync(
            """<div id="pane" style="height:150px;overflow-y:auto"><div id="host" style="display:contents"></div><div style="height:700px"></div></div>"""
        );
        await own.Page.EvaluateAsync(
            "() => { const root = document.querySelector('#host').attachShadow({ mode: 'open' }); setTimeout(() => { root.innerHTML = '<div style=\"height:40px\">Late</div>'; }, 500); }"
        );
        await own.PerformAsync(await own.OnlyAsync("#host"), new LocatorAction.ScrollTo(ScrollEdge.Bottom), 3_000);
        Assert.True(await own.Page.EvaluateAsync<double>("() => document.querySelector('#pane').scrollTop") > 500);
    }

    [Fact]
    public async Task Does_not_long_press_a_layer_shown_over_a_display_contents_control_as_the_pointer_arrives()
    {
        await using var own = await TabAsync("/plain");
        await own.SetBodyAsync(
            """<button id="covered" style="display:contents" onclick="window.pressed=true"><span style="display:block;height:40px">Press</span></button><div id="cover" style="display:none;position:fixed;inset:0"></div>"""
        );
        await own.Page.EvaluateAsync(
            "() => document.querySelector('#covered').addEventListener('mouseover', () => { document.querySelector('#cover').style.display = 'block'; })"
        );
        var node = await own.OnlyAsync("#covered");
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            own.PerformAsync(node, new LocatorAction.LongPress(), 2_000)
        );
        Assert.Equal("NODE_STALE", failure.Code);
        Assert.False(await own.Page.EvaluateAsync<bool>("() => window.pressed === true"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Auto_scrolls_and_taps_display_contents_controls_with_boxed_children_offscreen_text_or_mixed_visible_text_and_offscreen_children(
        bool touchscreen
    )
    {
        await using var own = await TabAsync("/plain", touchscreen);
        async Task TapAsync(string selector) =>
            await own.PerformAsync(await own.OnlyAsync(selector), new LocatorAction.Tap(), 2_000);
        await own.SetBodyAsync(
            """
            <main id="m1" style="height:100px;overflow:auto"><section style="height:1200px"></section><button id="exp" style="display:contents" onclick="this.dataset.hit='yes'"><span style="width:0;height:0;display:inline-block"></span><span style="display:block;height:32px">Export</span></button></main>
            <main id="m2" style="height:100px;overflow:auto"><button id="mix" style="display:contents" onclick="this.dataset.hit='mix'">Visible text<span style="display:block;margin-top:900px;height:32px">Far</span></button></main>
            <main id="m3" style="height:100px;overflow:auto"><section style="height:1200px"></section><button id="txt" style="display:contents" onclick="this.dataset.hit='txt'">Text only</button></main>
            <main id="m4" style="height:100px;overflow:auto;zoom:2"><section style="height:600px"></section><button id="ztxt" style="display:contents" onclick="this.dataset.hit='ztxt'">Zoomed text</button></main>
            <main id="m5" style="height:100px;overflow:hidden;transform:scale(2);transform-origin:top left"><section style="height:600px"></section><button id="stxt" style="display:contents" onclick="this.dataset.hit='stxt'">Scaled hidden</button><section style="height:600px"></section></main>
            """
        );
        await TapAsync("#exp");
        await TapAsync("#mix");
        await TapAsync("#txt");
        await TapAsync("#ztxt");
        await TapAsync("#stxt");
        Assert.Equal(
            ["yes", "mix", "0", "txt", "ztxt", "stxt"],
            await own.Page.EvaluateAsync<string[]>(
                "() => [document.querySelector('#exp').dataset.hit, document.querySelector('#mix').dataset.hit, String(document.querySelector('#m2').scrollTop), document.querySelector('#txt').dataset.hit, document.querySelector('#ztxt').dataset.hit, document.querySelector('#stxt').dataset.hit]"
            )
        );

        await own.SetBodyAsync(
            """<div style="height:535px"></div><button id="sticky-btn" style="display:contents" onclick="this.dataset.hit='sticky'">Behind footer</button><div style="height:1000px"></div><footer style="position:fixed;bottom:0;left:0;right:0;height:120px;background:#ccc">Footer</footer>"""
        );
        await TapAsync("#sticky-btn");
        Assert.Equal(
            "sticky",
            await own.Page.EvaluateAsync<string>("() => document.querySelector('#sticky-btn').dataset.hit")
        );

        await own.SetBodyAsync(
            """<main style="height:100px;overflow:auto"><button id="zero-overflow" style="display:contents" onclick="this.dataset.hit='zero'"><span style="display:block;width:0;height:0;white-space:nowrap">Click</span><span style="display:block;margin-top:900px;height:32px">Far</span></button></main><main style="height:100px;overflow:auto"><button id="contents-overflow" style="display:contents" onclick="this.dataset.hit='co'"><span style="display:contents;overflow:hidden">Click</span><span style="display:block;margin-top:900px;height:32px">Far</span></button></main>"""
        );
        await TapAsync("#zero-overflow");
        await TapAsync("#contents-overflow");
        Assert.Equal(
            ["zero", "co"],
            await own.Page.EvaluateAsync<string[]>(
                "() => [document.querySelector('#zero-overflow').dataset.hit, document.querySelector('#contents-overflow').dataset.hit]"
            )
        );

        await own.Page.EvaluateAsync(
            """
            () => {
              document.body.innerHTML = '<main style="height:100px;overflow:auto"><div id="slot-host"></div></main>';
              const root = document.querySelector('#slot-host').attachShadow({ mode: 'open' });
              root.innerHTML = '<button id="slot-fb" style="display:contents" onclick="window.slotFbHit=true"><slot>Fallback</slot><span style="display:block;margin-top:900px;height:32px">Far</span></button>';
              window.slotFbHit = false;
            }
            """
        );
        await TapAsync("#slot-fb");
        Assert.True(await own.Page.EvaluateAsync<bool>("() => window.slotFbHit"));

        await own.Page.EvaluateAsync(
            """
            () => {
              document.body.innerHTML = '<x-empty-host id="dc-sh" style="display:contents"></x-empty-host><div id="dc-inner-host"></div><x-slot-host id="dc-mixed" style="display:contents"><span>Slotted offscreen</span></x-slot-host>';
              window.dcHits = [];
              const r1 = document.querySelector('#dc-sh').attachShadow({ mode: 'open' });
              r1.innerHTML = '<button style="padding:10px" onclick="window.dcHits.push(\'sh\')">Shadow only</button>';
              const r2 = document.querySelector('#dc-inner-host').attachShadow({ mode: 'open' });
              r2.innerHTML = '<button id="dc-shadow-text" style="display:contents" onclick="window.dcHits.push(\'text\')">Direct shadow text</button>';
              const r3 = document.querySelector('#dc-mixed').attachShadow({ mode: 'open' });
              r3.innerHTML = '<button style="display:block;padding:10px" onclick="window.dcHits.push(\'mixed\')">First shadow</button><div style="margin-top:2000px"><slot></slot></div>';
            }
            """
        );
        await TapAsync("#dc-sh");
        await TapAsync("#dc-shadow-text");
        await TapAsync("#dc-mixed");
        Assert.Equal(["sh", "text", "mixed"], await own.Page.EvaluateAsync<string[]>("() => window.dcHits"));

        await own.Page.EvaluateAsync(
            """
            () => {
              document.body.innerHTML =
                '<x-hid-host id="dc-hid" style="display:contents"><button style="padding:10px" onclick="window.dcExtra.push(\'slot\')">Visible slot</button></x-hid-host>'
                + '<div style="margin-top:2000px;height:60px;translate:0 0"><div style="position:fixed;inset:0"><button id="dc-fixed-tr" style="display:contents" onclick="window.dcExtra.push(\'fixed-tr\')">Fixed in translate</button></div></div>';
              window.dcExtra = [];
              const r = document.querySelector('#dc-hid').attachShadow({ mode: 'open' });
              r.innerHTML = '<div style="visibility:hidden;width:120px;height:40px">Hidden</div><slot></slot>';
            }
            """
        );
        await TapAsync("#dc-hid");
        await TapAsync("#dc-fixed-tr");
        Assert.Equal(["slot", "fixed-tr"], await own.Page.EvaluateAsync<string[]>("() => window.dcExtra"));

        await own.SetBodyAsync(
            """<div style="display:grid"><a id="dc-hidden-row" href="#details" style="display:contents;visibility:hidden"><span>Private details</span><span style="visibility:visible">Order 42</span></a></div>"""
        );
        await TapAsync("#dc-hidden-row");
        Assert.Equal("#details", await own.Page.EvaluateAsync<string>("() => location.hash"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Taps_and_hovers_shadow_DOM_controls_with_slotted_light_DOM_text_while_still_rejecting_shadow_overlays(
        bool touchscreen
    )
    {
        await using var own = await TabAsync("/plain", touchscreen);
        await own.Page.EvaluateAsync(
            """
            () => {
              document.body.innerHTML = '<x-btn id="open">Save open</x-btn><x-btn id="closed">Save closed</x-btn><x-blk id="blocked">Blocked</x-blk>';
              window.hits = [];
              const attach = (el, mode, blocked) => {
                const root = el.attachShadow({ mode });
                root.innerHTML = blocked
                  ? '<div style="position:relative;display:inline-block"><button style="padding:10px"><slot></slot></button><div class="cover" style="position:absolute;inset:0"></div></div>'
                  : '<button style="padding:10px"><slot></slot></button>';
                root.querySelector('button').addEventListener('click', () => window.hits.push(el.id));
              };
              attach(document.querySelector('#open'), 'open', false);
              attach(document.querySelector('#closed'), 'closed', false);
              attach(document.querySelector('#blocked'), 'open', true);
            }
            """
        );
        var open = await own.OnlyAsync(ByRole("button", "Save open"));
        var closed = await own.OnlyAsync(ByRole("button", "Save closed"));
        var blocked = await own.OnlyAsync(ByRole("button", "Blocked"));
        await own.PerformAsync(open, new LocatorAction.Hover());
        await own.PerformAsync(open, new LocatorAction.Tap());
        await own.PerformAsync(closed, new LocatorAction.Tap());
        Assert.Equal(["open", "closed"], await own.Page.EvaluateAsync<string[]>("() => window.hits"));
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            own.PerformAsync(blocked, new LocatorAction.Tap(), 300)
        );
        Assert.Equal("NOT_ACTIONABLE", failure.Code);
        Assert.Contains("another element (div) would receive the click", failure.Message, StringComparison.Ordinal);

        await own.Page.EvaluateAsync(
            """
            () => {
              document.body.innerHTML = '<div id="wrap" style="padding:20px"><x-a id="bare" style="display:contents">Click me</x-a></div>';
              window.bareHits = 0;
              const bare = document.querySelector('#bare');
              bare.attachShadow({ mode: 'open' }).innerHTML = '<slot></slot>';
              bare.addEventListener('click', () => { window.bareHits += 1; });
            }
            """
        );
        var bare = await own.OnlyAsync("#bare");
        await own.PerformAsync(bare, new LocatorAction.Hover());
        await own.PerformAsync(bare, new LocatorAction.Tap());
        Assert.Equal(1, await own.Page.EvaluateAsync<int>("() => window.bareHits"));
    }

    [Fact]
    public async Task Completes_HTML5_dragTo_when_the_drop_target_sits_across_vertical_or_horizontal_scroll_boundaries()
    {
        await using var own = await TabAsync("/plain");
        await own.Page.EvaluateAsync(
            """
            () => {
              document.body.innerHTML = `
                <div id="v-card" draggable="true" style="width:140px;height:60px">Card V</div>
                <div id="v-done" style="margin-top:150vh;width:240px;height:140px">Waiting</div>
                <div id="board" style="display:flex;overflow-x:auto;width:300px;margin-top:40px">
                  <div style="min-width:280px"><div id="h-card" draggable="true" style="width:120px;height:60px">Card H</div></div>
                  <div style="min-width:500px"></div>
                  <div id="h-done" style="min-width:240px;height:120px">Waiting H</div>
                </div>`;
              const wire = (srcId, dstId, payload) => {
                const src = document.querySelector(srcId);
                const dst = document.querySelector(dstId);
                src.ondragstart = (e) => e.dataTransfer.setData('text/plain', payload);
                dst.ondragover = (e) => e.preventDefault();
                dst.ondrop = (e) => { e.preventDefault(); dst.textContent = e.dataTransfer.getData('text/plain'); };
              };
              wire('#v-card', '#v-done', 'dropped-v');
              wire('#h-card', '#h-done', 'dropped-h');
            }
            """
        );
        await own.DragAsync("#v-card", "#v-done");
        await own.DragAsync("#h-card", "#h-done");
        Assert.Equal(
            ["dropped-v", "dropped-h"],
            await own.Page.EvaluateAsync<string[]>(
                "() => [document.querySelector('#v-done').textContent, document.querySelector('#h-done').textContent]"
            )
        );

        await own.Page.EvaluateAsync(
            """
            () => {
              document.body.innerHTML = '<div id="rail" style="display:flex;overflow-x:auto;width:300px"><div id="p-src" style="min-width:100px;height:60px">Src</div><div style="min-width:150px"></div><div id="p-dst" style="min-width:120px;height:60px">Dst</div></div>';
              window.axis = null;
              let down = null;
              document.querySelector('#p-src').addEventListener('pointerdown', (e) => { down = { x: e.clientX, y: e.clientY }; });
              window.addEventListener('pointermove', (e) => {
                if (!down || window.axis) return;
                const dx = Math.abs(e.clientX - down.x), dy = Math.abs(e.clientY - down.y);
                if (dx >= 5 || dy >= 5) window.axis = dx >= dy ? 'x' : 'y';
              });
            }
            """
        );
        await own.DragAsync("#p-src", "#p-dst");
        Assert.Equal("x", await own.Page.EvaluateAsync<string>("() => window.axis"));

        await own.Page.EvaluateAsync(
            """
            () => new Promise((resolve) => {
              document.body.innerHTML = '<div id="cf-src" style="width:100px;height:60px">Src</div><div style="height:200px"></div><iframe id="cf-frame" style="width:200px;height:120px;border:0" srcdoc="<div id=cf-dst style=&quot;width:100px;height:60px&quot;>Dst</div>"></iframe>';
              window.cfAxis = null;
              let down = null;
              document.querySelector('#cf-src').addEventListener('pointerdown', (e) => { down = { x: e.clientX, y: e.clientY }; });
              window.addEventListener('pointermove', (e) => {
                if (!down || window.cfAxis) return;
                const dx = Math.abs(e.clientX - down.x), dy = Math.abs(e.clientY - down.y);
                if (dx >= 5 || dy >= 5) window.cfAxis = dx >= dy ? 'x' : 'y';
              });
              const frame = document.querySelector('#cf-frame');
              if (frame.contentDocument?.querySelector('#cf-dst')) resolve(true);
              else frame.addEventListener('load', () => resolve(true), { once: true });
            })
            """
        );
        await own.DragAsync(
            WebLocators.SelectorNode("#cf-src"),
            WebLocators.FrameNode("#cf-frame", WebLocators.SelectorNode("#cf-dst"))
        );
        Assert.Equal("y", await own.Page.EvaluateAsync<string>("() => window.cfAxis"));

        await own.Page.EvaluateAsync(
            """
            () => {
              document.body.innerHTML = '<div id="dc-src" style="position:fixed;left:8px;top:8px;width:100px;height:40px">Src</div><div id="dc-dst" style="display:contents"><div style="position:fixed;left:8px;top:248px;width:100px;height:40px">Dst</div></div>';
              window.dcAxis = null;
              let down = null;
              document.querySelector('#dc-src').addEventListener('pointerdown', (e) => { down = { x: e.clientX, y: e.clientY }; });
              window.addEventListener('pointermove', (e) => {
                if (!down || window.dcAxis) return;
                const dx = Math.abs(e.clientX - down.x), dy = Math.abs(e.clientY - down.y);
                if (dx >= 5 || dy >= 5) window.dcAxis = dx >= dy ? 'x' : 'y';
              });
            }
            """
        );
        await own.DragAsync("#dc-src", "#dc-dst");
        Assert.Equal("y", await own.Page.EvaluateAsync<string>("() => window.dcAxis"));

        await own.Page.EvaluateAsync(
            """
            () => new Promise((resolve) => {
              document.body.innerHTML = '<iframe id="sf-frame" style="width:300px;height:1400px;border:0" srcdoc="<div id=s draggable=true style=&quot;width:120px;height:50px&quot;>Src</div><div style=&quot;height:1000px&quot;></div><div id=d style=&quot;width:180px;height:80px&quot;>Wait</div><script>s.ondragstart=(e)=>e.dataTransfer.setData(&quot;text/plain&quot;,&quot;dropped-iframe&quot;);d.ondragover=(e)=>e.preventDefault();d.ondrop=(e)=>{e.preventDefault();d.textContent=e.dataTransfer.getData(&quot;text/plain&quot;);};</script>"></iframe>';
              const frame = document.querySelector('#sf-frame');
              if (frame.contentDocument?.querySelector('#d')) resolve(true);
              else frame.addEventListener('load', () => resolve(true), { once: true });
            })
            """
        );
        await own.DragAsync(
            WebLocators.FrameNode("#sf-frame", WebLocators.SelectorNode("#s")),
            WebLocators.FrameNode("#sf-frame", WebLocators.SelectorNode("#d"))
        );
        Assert.Equal(
            "dropped-iframe",
            await own.Page.EvaluateAsync<string>(
                "() => document.querySelector('#sf-frame').contentDocument.querySelector('#d').textContent"
            )
        );

        await own.Page.EvaluateAsync(
            """
            () => {
              document.body.innerHTML = '<div id="rm-src" draggable="true" style="width:100px;height:40px">Src</div><div id="rm-dst" style="width:100px;height:40px;margin-top:40px">Dst</div>';
              window.rmDragStarted = false;
              document.querySelector('#rm-src').addEventListener('mousedown', () => document.querySelector('#rm-dst')?.remove());
              document.querySelector('#rm-src').addEventListener('dragstart', () => { window.rmDragStarted = true; });
            }
            """
        );
        var from = await own.OnlyAsync("#rm-src");
        var to = await own.OnlyAsync("#rm-dst");
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            own.PerformAsync(from, new LocatorAction.DragTo(to.Ref), 2_000)
        );
        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", failure.Code);
        Assert.False(await own.Page.EvaluateAsync<bool>("() => window.rmDragStarted"));
    }

    [Fact]
    public async Task Checks_a_native_option_by_its_aria_checked_as_its_implicit_option_role_allows()
    {
        await using var own = await TabAsync("/plain");
        await own.SetBodyAsync(
            """<select multiple onchange="this.options[0].ariaChecked = String(this.options[0].selected)"><option aria-checked="false">Blue</option><option>Red</option></select>"""
        );
        await own.PerformAsync(await own.OnlyAsync(ByRole("option", "Blue")), new LocatorAction.Check());

        Assert.True(await own.Page.EvaluateAsync<bool>("() => document.querySelector('option').selected"));
        Assert.Equal(
            "true",
            await own.Page.EvaluateAsync<string>("() => document.querySelector('option').ariaChecked")
        );
    }

    [Fact]
    public async Task Partial_Fills_a_display_contents_editing_host_that_cannot_take_focus_in_a_frame_or_a_focusable_container_too_but_never_into_a_field_that_keeps_focus_and_refuses_to_clear_it_with_a_Delete_that_would_reach_nothing()
    {
        await using var own = await TabAsync("/plain");
        await own.Page.EvaluateAsync(
            """
            () => new Promise((resolve) => {
              document.body.innerHTML = '<main style="display:grid"><input id="other"><div id="draft" contenteditable style="display:contents"><p>Old</p></div></main><div id="box" role="dialog" tabindex="-1"><input id="near"><div id="boxed" contenteditable style="display:contents"><p>Old</p></div></div><iframe id="f" srcdoc="<main style=&quot;display:grid&quot;><div id=draft contenteditable style=&quot;display:contents&quot;><p>Old</p></div></main>"></iframe>';
              document.querySelector('#other').focus();
              const frame = document.querySelector('#f');
              if (frame.contentDocument?.querySelector('#draft')) resolve(true);
              else frame.addEventListener('load', () => resolve(true), { once: true });
            })
            """
        );
        const string Draft =
            "() => [document.querySelector('#draft').innerHTML, document.querySelector('#other').value]";
        const string Boxed =
            "() => [document.querySelector('#boxed').innerHTML, document.querySelector('#near').value, document.querySelector('#other').value]";
        var draft = await own.OnlyAsync("#draft");
        await own.PerformAsync(draft, new LocatorAction.Fill("New"));
        Assert.Equal(["<p>New</p>", ""], await own.Page.EvaluateAsync<string[]>(Draft));
        var boxed = await own.OnlyAsync("#boxed");
        await own.PerformAsync(boxed, new LocatorAction.Fill("New"));
        Assert.Equal(["<p>New</p>", "", ""], await own.Page.EvaluateAsync<string[]>(Boxed));
    }

    private static readonly string SlowBackdrop = string.Concat(
        Enumerable.Repeat(
            "<div style=\"position:absolute;z-index:-1;inset:0;filter:blur(40px);background:conic-gradient(red,blue)\"></div>",
            40
        )
    );

    // Upstream's 'drops a touch dragTo on a drop target $shown'.
    [Theory]
    [InlineData("below the viewport and a fixed bottom bar")]
    [InlineData("below the viewport, under a fixed top bar")]
    [InlineData("partly on screen, too tall to show whole with the source")]
    [InlineData("partly scrolled off the top, from a source just above a fixed bottom bar")]
    public async Task Drops_a_touch_dragTo_on_a_drop_target(string shown)
    {
        await using var own = await TabAsync("/plain", touchscreen: true);
        var height = await own.Page.EvaluateAsync<int>("() => innerHeight");
        var (scrolled, card, archive, archiveHeight, bar) = shown switch
        {
            "below the viewport and a fixed bottom bar" => (0, (height / 2) - 60, height + 30, 60, "bottom"),
            "below the viewport, under a fixed top bar" => (0, height / 2, height + 40, 60, "top"),
            "partly on screen, too tall to show whole with the source" => (
                1,
                height + 20,
                (2 * height) - 40,
                200,
                "none"
            ),
            _ => (1, (2 * height) - 130, height - 100, 150, "bottom"),
        };
        var nav =
            bar == "none"
                ? ""
                : $"<nav style=\"position:fixed;left:0;right:0;{bar}:0;height:60px;background:#ccc\"></nav>";
        await own.Page.EvaluateAsync(
            """
            ([html, height, scrolled]) => {
              document.body.style.height = `${height * 4}px`;
              document.body.insertAdjacentHTML('beforeend', html);
              const archive = document.querySelector('#archive');
              addEventListener('pointerup', (event) => { if (document.elementFromPoint(event.clientX, event.clientY) === archive) archive.textContent = 'Soup'; });
              scrollTo(0, scrolled * height);
            }
            """,
            new object[]
            {
                $"<div id=\"card\" style=\"position:absolute;top:{card}px;width:120px;height:60px;touch-action:none\">Soup</div><div id=\"archive\" style=\"position:absolute;top:{archive}px;left:300px;width:120px;height:{archiveHeight}px\">Archive</div>{nav}",
                height,
                scrolled,
            }
        );
        var source = await own.OnlyAsync("#card");
        var target = await own.OnlyAsync("#archive");
        await own.PerformAsync(source, new LocatorAction.DragTo(target.Ref), 3_000);
        Assert.Equal(
            "Soup",
            await own.Page.EvaluateAsync<string>("() => document.querySelector('#archive').textContent")
        );
    }

    [Fact]
    public async Task Drops_through_a_hint_the_drags_start_shows_over_a_target_that_was_clear_before_the_press()
    {
        await using var own = await TabAsync("/hint-on-dragstart");
        await own.DragAsync("#card", "#row");

        Assert.Equal(
            "Moved",
            await own.Page.EvaluateAsync<string>("() => document.querySelector('#result').textContent")
        );
    }

    [Fact]
    public async Task Uploads_to_and_selects_by_label_on_customized_built_ins_that_override_files_and_label()
    {
        await using var own = await TabAsync("/plain");
        await own.Page.EvaluateAsync(
            """
            () => {
              customElements.define('cv-picker', class extends HTMLInputElement {
                get files() { return [...super.files]; }
              }, { extends: 'input' });
              customElements.define('locale-option', class extends HTMLOptionElement {
                get label() { return 'Deutsch'; }
              }, { extends: 'option' });
              window.receipts = [];
              document.body.innerHTML = '<input id="cv" is="cv-picker" type="file" onchange="receipts.push(this.files.map((f) => f.name).join(\',\') || \'No file\')"><select id="lang"><option>French</option><option is="locale-option" value="de">German</option></select>';
            }
            """
        );
        var cv = await own.OnlyAsync("#cv");
        await own.PerformAsync(
            cv,
            new LocatorAction.SetInputFilePayloads([new FilePayload("cv.txt", "text/plain", "CV"u8.ToArray())])
        );
        await own.PerformAsync(cv, new LocatorAction.SetInputFilePayloads([]));
        await own.PerformAsync(
            await own.OnlyAsync("#lang"),
            new LocatorAction.Select(new SelectOption { Label = "German" })
        );

        Assert.Equal(["cv.txt", "No file"], await own.Page.EvaluateAsync<string[]>("() => window.receipts"));
        Assert.Equal("de", await own.Page.EvaluateAsync<string>("() => document.querySelector('#lang').value"));
    }

    [Fact]
    public async Task Taps_and_drops_onto_an_svg_bar_narrower_than_a_pixel_in_the_page_and_in_a_frame_that_moves_by_a_fraction_of_a_pixel_during_the_drag()
    {
        await using var own = await TabAsync("/subpixel-bars");
        await own.Page.WaitForFunctionAsync(
            "() => document.querySelector('#f').contentDocument?.querySelector('#bar') != null"
        );
        var bar = await own.OnlyAsync("#bar");
        await own.PerformAsync(bar, new LocatorAction.Tap(), 2_000);
        await own.PerformAsync(await own.OnlyAsync("#src"), new LocatorAction.DragTo(bar.Ref), 5_000);
        Assert.Equal(["click", "drop"], await own.Page.EvaluateAsync<string[]>("() => globalThis.hits"));
        var framed = await own.OnlyAsync(WebLocators.FrameNode("#f", WebLocators.SelectorNode("#bar")));
        await own.PerformAsync(framed, new LocatorAction.Tap(), 2_000);
        Assert.Equal(
            "yes",
            await own.Page.EvaluateAsync<string>(
                "() => document.querySelector('#f').contentDocument.querySelector('#bar').dataset.clicked"
            )
        );
        await own.Page.EvaluateAsync("() => { globalThis.shift = true; }");
        await own.PerformAsync(await own.OnlyAsync("#src"), new LocatorAction.DragTo(framed.Ref), 5_000);
        Assert.Equal(
            "yes",
            await own.Page.EvaluateAsync<string>(
                "() => document.querySelector('#f').contentDocument.querySelector('#bar').dataset.dropped"
            )
        );
    }

    [Fact]
    public async Task Fills_a_date_input_whose_focus_handler_opens_a_modal_calendar_as_Playwright_does()
    {
        await using var own = await TabAsync("/plain");
        await own.Page.EvaluateAsync(
            """
            () => {
              document.body.innerHTML = '<input id="in" type="date"><dialog><button>Today</button></dialog><output id="out">None</output>';
              document.querySelector('#in').addEventListener('focus', () => document.querySelector('dialog').showModal());
              document.querySelector('#in').addEventListener('change', (event) => { document.querySelector('#out').textContent = event.target.value; });
            }
            """
        );
        await own.PerformAsync(await own.OnlyAsync("#in"), new LocatorAction.Fill("2026-04-12"));

        Assert.Equal(
            ["2026-04-12", "2026-04-12", "true"],
            await own.Page.EvaluateAsync<string[]>(
                "() => [document.querySelector('#in').value, document.querySelector('#out').textContent, String(document.querySelector('dialog').open)]"
            )
        );
    }

    [Theory]
    [InlineData("div", "zoom:1.25", "")]
    [InlineData("div", "rotate:5deg", "")]
    [InlineData("div", "height:30px;overflow:clip;overflow-clip-margin:20px", "")]
    [InlineData("span", "", "")]
    [InlineData("div", "height:33.33px", "height:100%")]
    [InlineData("div", "zoom:1.3;height:33.33px", "height:100%")]
    [InlineData("div", "transform:translate3d(4px,6px,0);zoom:1.5", "")]
    [InlineData("div", "transform:translate(4px,6px);height:33.33px", "height:100%")]
    public async Task Taps_a_fully_visible_button_inside_an_overflow_hidden_menu_without_scrolling_the_page(
        string tag,
        string style,
        string button
    )
    {
        await using var own = await TabAsync("/plain");
        await own.SetBodyAsync(
            $"<style>body{{margin:0;height:1800px;padding-top:500px}}#menu{{margin-left:120px;width:280px;height:100px;overflow:hidden;border:1px solid}}button{{display:block;width:120px;height:40px}}</style><{tag} id=\"menu\" style=\"{style}\"><button id=\"save\" style=\"{button}\" onclick=\"this.dataset.scrollY = String(scrollY)\">Save</button></{tag}>"
        );
        await own.PerformAsync(await own.OnlyAsync("#save"), new LocatorAction.Tap(), 2_000);

        Assert.Equal(
            "0",
            await own.Page.EvaluateAsync<string>("() => document.querySelector('#save').dataset.scrollY")
        );
    }

    /// <summary>
    /// Partial: upstream waits for the first readiness check by spying on its CDP page's in-page call and asserts the reason it answers. The
    /// port has no such call, so it waits half a second and asserts only that the action reaches the new control.
    /// </summary>
    [Theory]
    [InlineData("fill", """<input id="en" disabled><input id="fr" hidden>""", "fr.value", "Jo")]
    [InlineData(
        "check",
        """<input type="checkbox" id="en" disabled><input type="checkbox" id="fr" hidden>""",
        "String(fr.checked)",
        "true"
    )]
    [InlineData(
        "select",
        """<select id="en" disabled><option>A</option><option>B</option></select><select id="fr" hidden><option>A</option><option>B</option></select>""",
        "fr.value",
        "B"
    )]
    [InlineData(
        "upload",
        """<input type="file" id="en" disabled><input type="file" id="fr" hidden>""",
        "String(fr.files.length)",
        "1"
    )]
    public async Task Partial_An_action_on_a_label_acts_on_the_control_the_app_points_the_label_at_while_it_waits(
        string kind,
        string controls,
        string read,
        string result
    )
    {
        await using var own = await TabAsync("/plain");
        await own.SetBodyAsync("<label for=\"en\">Title</label>" + controls);
        var label = await own.OnlyAsync("label");
        LocatorAction action = kind switch
        {
            "fill" => new LocatorAction.Fill("Jo"),
            "check" => new LocatorAction.Check(),
            "upload" => new LocatorAction.SetInputFilePayloads([
                new FilePayload("note.txt", "text/plain", "n"u8.ToArray()),
            ]),
            _ => new LocatorAction.Select("B"),
        };
        var acted = own.PerformAsync(label, action);
        await Task.Delay(500);
        Assert.False(acted.IsCompleted);
        await own.Page.EvaluateAsync(
            "() => { en.hidden = true; fr.hidden = false; document.querySelector('label').htmlFor = 'fr'; }"
        );
        await acted;

        Assert.Equal(result, await own.Page.EvaluateAsync<string>("() => " + read));
    }

    /// <summary>Partial for the same reason as the label theory above.</summary>
    [Fact]
    public async Task Partial_Fails_check_on_a_label_as_not_a_checkbox_once_the_app_removes_the_disabled_control_it_waits_on()
    {
        await using var own = await TabAsync("/plain");
        await own.SetBodyAsync("""<label for="en">Title</label><input type="checkbox" id="en" disabled>""");
        var label = await own.OnlyAsync("label");
        var acted = own.PerformAsync(label, new LocatorAction.Check());
        await Task.Delay(500);
        Assert.False(acted.IsCompleted);
        await own.Page.EvaluateAsync("() => en.remove()");
        var failure = await Assert.ThrowsAsync<EngineException>(() => acted);

        Assert.Equal("NOT_ACTIONABLE", failure.Code);
        Assert.Contains("Not a checkbox or radio button", failure.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(
        """<label id="consent"><input id="tos" type="checkbox"> I agree to the <a href="#terms">Terms of Service and Privacy Policy</a></label>"""
    )]
    [InlineData(
        """<label id="consent"><input id="tos" type="checkbox" style="position:absolute;width:1px;height:1px;margin:-1px;overflow:hidden;clip:rect(0,0,0,0)"> Remember me</label>"""
    )]
    [InlineData(
        """<label id="consent"><a href="#terms" style="float:right">Terms</a><input id="tos" type="checkbox"> I agree</label>"""
    )]
    [InlineData(
        """<label id="consent"><span style="display:inline-block;width:48px;height:48px;visibility:hidden"></span><input id="tos" type="checkbox"> Remember me</label>"""
    )]
    public async Task Taps_and_unchecks_a_consent_label(string html)
    {
        await using var own = await TabAsync("/plain");
        await own.SetBodyAsync(html);
        var consent = await own.OnlyAsync("#consent");
        const string State = "() => [location.hash, String(document.querySelector('#tos').checked)]";
        await own.PerformAsync(consent, new LocatorAction.Tap());
        Assert.Equal(["", "true"], await own.Page.EvaluateAsync<string[]>(State));
        await own.PerformAsync(consent, new LocatorAction.Uncheck());
        Assert.Equal(["", "false"], await own.Page.EvaluateAsync<string[]>(State));
    }

    [Fact]
    public async Task Taps_a_fixed_inline_link_at_its_visible_text_when_its_leading_icon_is_clipped_offscreen()
    {
        await using var own = await TabAsync("/plain");
        await own.SetBodyAsync(
            """<div style="position:fixed;top:0;left:-40px;white-space:nowrap"><a id="more" href="#more"><span style="display:inline-block;width:30px;height:16px"></span> Read more</a></div>"""
        );
        await own.PerformAsync(await own.OnlyAsync("#more"), new LocatorAction.Tap(), 2_000);

        Assert.Equal("#more", await own.Page.EvaluateAsync<string>("() => location.hash"));
    }

    [Fact]
    public async Task Fills_clears_and_types_by_the_native_type_and_read_only_state_not_getters_the_page_defines_on_the_field()
    {
        await using var own = await TabAsync("/plain");
        await own.Page.EvaluateAsync(
            """
            () => {
              document.body.innerHTML = '<input id="amount" value="10"><input id="open" value="old"><textarea id="note">old</textarea><input id="locked" readonly value="kept"><textarea id="terms" readonly>kept</textarea>';
              const define = (selector, name, value) => Object.defineProperty(document.querySelector(selector), name, { configurable: true, get: () => value });
              define('#amount', 'type', 'currency');
              define('#open', 'readOnly', true);
              define('#note', 'readOnly', true);
              define('#locked', 'readOnly', false);
              define('#terms', 'readOnly', false);
            }
            """
        );
        await own.PerformAsync(await own.OnlyAsync("#amount"), new LocatorAction.Fill("42"));
        await own.PerformAsync(await own.OnlyAsync("#open"), new LocatorAction.Fill("new"));
        await own.PerformAsync(await own.OnlyAsync("#note"), new LocatorAction.Clear());
        foreach (
            var (selector, action) in new (string, LocatorAction)[]
            {
                ("#locked", new LocatorAction.Fill("new")),
                ("#terms", new LocatorAction.Clear()),
            }
        )
        {
            var node = await own.OnlyAsync(selector);
            // Upstream's message says "read-only"; Playwright says the element is not editable.
            var refused = await Assert.ThrowsAsync<EngineException>(() => own.PerformAsync(node, action, 300));
            Assert.Equal("NOT_ACTIONABLE", refused.Code);
            Assert.Contains("element is not editable", refused.Message, StringComparison.Ordinal);
        }

        await own.Page.EvaluateAsync("() => document.querySelector('#locked').focus()");
        var typed = await Assert.ThrowsAsync<EngineException>(() =>
            own.Session.TypeTextAsync("new", replace: false, CancellationToken.None)
        );
        Assert.Equal("NOT_ACTIONABLE", typed.Code);

        Assert.Equal(
            ["42", "new", "", "kept", "kept"],
            await own.Page.EvaluateAsync<string[]>(
                "() => ['#amount', '#open', '#note', '#locked', '#terms'].map((selector) => document.querySelector(selector).value)"
            )
        );
    }

    // Upstream's 'locates, fills, taps, and captures on a page whose library overrides globals and prototypes: %s' (e2e-inc/e2e#3954):
    // the reader and the selector engines run in the engine's isolated world on Chromium, so Prototype 1.7.3's replaced window.Element
    // and MooTools' replaced globals no longer break them.
    [Theory]
    [InlineData("/prototype-1.7.3")]
    [InlineData("/mootools")]
    public async Task Locates_fills_taps_and_captures_on_a_page_whose_library_overrides_globals_and_prototypes(
        string path
    )
    {
        await using var own = await TabAsync(path);
        var note = await own.OnlyAsync(ByRole("textbox", "Note"));
        await own.PerformAsync(note, new LocatorAction.Fill("ship it"));
        var save = await own.OnlyAsync(ByRole("button", "Save"));
        await own.PerformAsync(save, new LocatorAction.Tap());
        Assert.Equal(
            "ship itSaved",
            await own.EvaluateAsync<string>(
                "document.querySelector(\"#note\").value + document.querySelector(\"button\").textContent"
            )
        );
        Assert.True((await own.Session.ScreenshotAsync(CancellationToken.None)).Png.Length > 0);
    }

    // Upstream's 'reaches a closed shadow root after going back and after document.open(), and leaves the page nothing to read it by'.
    [Fact]
    public async Task Reaches_a_closed_shadow_root_after_going_back_and_after_document_open_and_leaves_the_page_nothing_to_read_it_by()
    {
        await using var own = await TabAsync("/closed-button");
        Assert.Single(
            await own.Session.LocateAsync(ByRole("button", "Pay"), TimeSpan.FromSeconds(10), CancellationToken.None)
        );
        await own.Page.GotoAsync(own.Site.Url + "number");
        await own.Session.BackAsync(CancellationToken.None);
        Assert.Single(
            await own.Session.LocateAsync(ByRole("button", "Pay"), TimeSpan.FromSeconds(10), CancellationToken.None)
        );
        await own.EvaluateAsync<string?>(
            """
            () => {
              document.open();
              document.write('<div id="host"></div>');
              document.close();
              document.querySelector('#host').attachShadow({ mode: 'closed' }).innerHTML = '<button>Rewritten</button>';
              return null;
            }
            """
        );
        var rewritten = await own.OnlyAsync(ByRole("button", "Rewritten"));
        await own.PerformAsync(rewritten, new LocatorAction.Tap());
        var exposedSymbols = await own.EvaluateAsync<string[]>(
            """
            () => [globalThis, document.querySelector('#host')]
              .flatMap((value) => Object.getOwnPropertySymbols(value)).map((symbol) => String(symbol)).filter((name) => name.includes('e2e'))
            """
        ) ?? [];
        Assert.True(exposedSymbols.Length == 0, string.Join(", ", exposedSymbols));
    }

    // Upstream's 'waits for an element that requestAnimationFrame moves on a clock installed on a page as it loaded' and
    // 'waits for an element that requestAnimationFrame moves on a clock installed on a page whose library replaced Event'.
    [Theory]
    [InlineData("as it loaded", "")]
    [InlineData("whose library replaced Event", "window.Event = function () {}")]
    public async Task Waits_for_an_element_that_requestAnimationFrame_moves_on_a_clock_installed_on_a_page(
        string when,
        string library
    )
    {
        Assert.NotEmpty(when);
        await using var own = await TabAsync("/slides-in");
        if (library.Length > 0)
        {
            await own.EvaluateAsync<string?>($"() => {{ {library}; return null; }}");
        }

        await own.Browser.ClockAsync(new ClockCall(ClockMethod.Install, 1_706_860_800_000), CancellationToken.None);
        var apply = await own.OnlyAsync("#apply");
        await own.EvaluateAsync<string?>("() => { globalThis.slide(); return null; }");
        await own.PerformAsync(apply, new LocatorAction.Tap());
        Assert.Equal(300, await own.EvaluateAsync<double>("globalThis.appliedAt"));
    }

    // Upstream's 'reads the dialog opened from inside another showModal() as the one on top'.
    [Fact]
    public async Task Reads_the_dialog_opened_from_inside_another_showModal_as_the_one_on_top()
    {
        await using var own = await TabAsync("/nested-modals");
        var tree = JsonSerializer.Serialize((await own.Session.ObserveAsync(CancellationToken.None)).Roots);
        Assert.Contains("Inner", tree);
        Assert.DoesNotContain("Outer", tree);
    }

    // Upstream's 'reads inline text as an action while the page keeps a handler in its onclick property'.
    [Fact]
    public async Task Reads_inline_text_as_an_action_while_the_page_keeps_a_handler_in_its_onclick_property()
    {
        await using var own = await TabAsync("/onclick-property");
        async Task<string> Tree() =>
            JsonSerializer.Serialize((await own.Session.ObserveAsync(CancellationToken.None)).Roots);
        Assert.Contains("\"resend\"", await Tree());
        await own.Page.EvaluateAsync("() => { document.querySelector('#wired').onclick = null; }");
        var cleared = await Tree();
        Assert.Contains("Or resend the code", cleared);
        Assert.DoesNotContain("\"resend\"", cleared);
        await own.Page.EvaluateAsync(
            "() => { const wired = document.querySelector('#wired'); wired.setAttribute('onclick', ''); wired.onclick = () => {}; wired.removeAttribute('onclick'); }"
        );
        Assert.DoesNotContain("\"resend\"", await Tree());
    }

    // Upstream's 'hands the page no element of a closed shadow root as it looks for onclick handlers, and still finds them'.
    [Fact]
    public async Task Hands_the_page_no_element_of_a_closed_shadow_root_as_it_looks_for_onclick_handlers_and_still_finds_them()
    {
        await using var own = await TabAsync("/onclick-property");
        async Task<string> Tree() =>
            JsonSerializer.Serialize((await own.Session.ObserveAsync(CancellationToken.None)).Roots);
        await own.Page.EvaluateAsync(
            """
            () => {
              globalThis.handed = [];
              const take = (target) => handed.push(target?.getRootNode?.().querySelector?.('input')?.value ?? String(target));
              const native = Object.getOwnPropertyDescriptor(HTMLElement.prototype, 'onclick');
              Object.defineProperty(HTMLElement, Symbol.hasInstance, { value: (target) => take(target) > 0 });
              Object.defineProperty(HTMLElement.prototype, 'onclick', { ...native, get() { take(this); return native.get.call(this); } });
              const host = document.createElement('div');
              document.body.append(host);
              const root = host.attachShadow({ mode: 'closed' });
              root.innerHTML = '<input type="password" value="secret"><p>Read <span>terms</span> or <span id="help">ask us</span></p>';
              root.querySelector('#help').onclick = () => {};
            }
            """
        );
        var wired = await Tree();
        Assert.Contains("\"resend\"", wired);
        Assert.Contains("\"ask us\"", wired);
        Assert.Contains("terms", wired);
        Assert.DoesNotContain("\"terms\"", wired);
        await own.Page.EvaluateAsync(
            "() => { const wired = document.querySelector('#wired'); wired.setAttribute('onclick', ''); wired.removeAttribute('onclick'); }"
        );
        Assert.DoesNotContain("\"resend\"", await Tree());
        Assert.Empty(await own.Page.EvaluateAsync<string[]>("() => globalThis.handed"));
    }

    // Upstream's 'focuses and presses the field that the focus() of a custom element focuses, with attributes "%s"'.
    [Theory]
    [InlineData("")]
    [InlineData("tabindex=\"0\"")]
    public async Task Focuses_and_presses_the_field_that_the_focus_of_a_custom_element_focuses(string attributes)
    {
        await using var own = await TabAsync("/plain");
        await own.EvaluateAsync<string?>(
            $$"""
            () => {
              customElements.define('my-field', class extends HTMLElement {
                constructor() {
                  super();
                  this.attachShadow({ mode: 'open' }).innerHTML = '<input>';
                }
                focus() {
                  this.shadowRoot.querySelector('input').focus();
                }
              });
              document.body.innerHTML = '<my-field {{attributes}}></my-field><input id="other">';
              document.querySelector('#other').focus();
              return null;
            }
            """
        );
        var field = await own.OnlyAsync("my-field");
        await own.PerformAsync(field, new LocatorAction.Focus());
        Assert.Equal(
            "input",
            await own.EvaluateAsync<string>("document.querySelector('my-field').shadowRoot.activeElement?.localName")
        );
        await own.EvaluateAsync<string?>("() => { document.querySelector('#other').focus(); return null; }");
        await own.PerformAsync(field, new LocatorAction.Press("a"));
        Assert.Equal(
            "a",
            await own.EvaluateAsync<string>(
                "document.querySelector('my-field').shadowRoot.querySelector('input').value"
            )
        );
    }

    // Upstream's 'focuses the field that the focus() of a customized built-in element focuses'.
    [Fact]
    public async Task Focuses_the_field_that_the_focus_of_a_customized_built_in_element_focuses()
    {
        await using var own = await TabAsync("/plain");
        await own.EvaluateAsync<string?>(
            """
            () => {
              customElements.define('my-button', class extends HTMLButtonElement {
                focus() {
                  document.querySelector('#field').focus();
                }
              }, { extends: 'button' });
              document.body.innerHTML = '<button is="my-button">Search</button><input id="field">';
              return null;
            }
            """
        );
        await own.PerformAsync(await own.OnlyAsync("button"), new LocatorAction.Focus());
        Assert.Equal("field", await own.EvaluateAsync<string>("document.activeElement.id"));
    }

    // Upstream's 'focuses and presses the field that the focus() of a customized built-in made with createElement focuses'.
    [Fact]
    public async Task Focuses_and_presses_the_field_that_the_focus_of_a_customized_built_in_made_with_createElement_focuses()
    {
        await using var own = await TabAsync("/plain");
        await own.EvaluateAsync<string?>(
            """
            () => {
              customElements.define('proxy-button', class extends HTMLButtonElement {
                focus() {
                  this.querySelector('input').focus();
                }
              }, { extends: 'button' });
              const button = document.createElement('button', { is: 'proxy-button' });
              button.innerHTML = '<input id="inner">';
              document.body.replaceChildren(button, Object.assign(document.createElement('input'), { id: 'other' }));
              document.querySelector('#other').focus();
              return null;
            }
            """
        );
        Assert.False(await own.EvaluateAsync<bool>("document.querySelector('button').hasAttribute('is')"));
        var button = await own.OnlyAsync("button");
        await own.PerformAsync(button, new LocatorAction.Focus());
        Assert.Equal("inner", await own.EvaluateAsync<string>("document.activeElement.id"));
        await own.EvaluateAsync<string?>("() => { document.querySelector('#other').focus(); return null; }");
        await own.PerformAsync(button, new LocatorAction.Press("a"));
        Assert.Equal("a", await own.EvaluateAsync<string>("document.querySelector('#inner').value"));
    }

    [Theory]
    [InlineData("tap")]
    [InlineData("doubleTap")]
    public async Task Does_not_repeat_a_x_whose_first_press_landed_in_a_frame_the_button_uncovered(string kind)
    {
        await using var own = await TabAsync("/uncovers-frame");
        var button = await own.OnlyAsync(ByRole("button", "Save"));

        var error = await Assert.ThrowsAsync<EngineException>(() =>
            own.PerformAsync(button, kind == "tap" ? new LocatorAction.Tap() : new LocatorAction.DoubleTap())
        );

        Assert.Equal(EngineErrorCodes.ActionMayHaveCommitted, error.Code);
        Assert.Equal(1, await own.Page.EvaluateAsync<int>("globalThis.taps"));
    }

    [Theory]
    [InlineData("doubleTap", 2)]
    [InlineData("multiTap", 3)]
    public async Task Sends_every_press_of_a_kind_before_the_page_answers_the_first_press(string kind, int count)
    {
        await using var own = await TabAsync("/counts-presses");
        var photo = await own.OnlyAsync(ByRole("button", "Photo 3"));
        var presses = PressInputs.Of(own.Page);
        var sent = new List<string>();
        var allSent = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        // Upstream spies on its CDP session's Input.dispatchMouseEvent and records what was sent before the first answer. The port's
        // Playwright mouse is the transport, so the seam starts each press input as the click hands it over and lets the click go on
        // only once all were started: a click that awaited one before handing over the next would never reach the count.
        presses.Input = (type, send) =>
        {
            if (type == "mouseMoved")
            {
                return send();
            }

            sent.Add(type);
            var answered = send();
            if (sent.Count == 2 * count)
            {
                allSent.SetResult();
            }

            return AnsweredAfterAllAsync(answered);

            async Task AnsweredAfterAllAsync(Task send)
            {
                await allSent.Task;
                await send;
            }
        };

        await own.PerformAsync(
            photo,
            kind == "multiTap" ? new LocatorAction.MultiTap(count) : new LocatorAction.DoubleTap()
        );

        var expected = Enumerable.Range(0, count).SelectMany(_ => new[] { "mousePressed", "mouseReleased" }).ToArray();
        Assert.Equal(expected, sent);
        Assert.Equal($"{count} on Photo 3", await own.Page.EvaluateAsync<string>("() => out.textContent"));
    }

    [Theory]
    [InlineData("before")]
    [InlineData("while")]
    public async Task Does_not_repeat_a_tap_that_landed_in_a_frame_when_another_tap_sent_x_the_first_was_prepared_was_blocked(
        string sent
    )
    {
        await using var own = await TabAsync("/uncovers-frame");
        var button = await own.OnlyAsync(ByRole("button", "Save"));
        var presses = PressInputs.Of(own.Page);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var guarded = false;
        Task? other = null;

        // Upstream holds the other tap's input on its CDP session until the first tap's guard runs. The first tap's send follows its
        // guard, so the seam releases the other there.
        presses.Send = async send =>
        {
            if (!guarded && (sent == "before" ? other is not null : true))
            {
                guarded = true;
                release.SetResult();
                await (other ??= presses.ClickAsync(own.Page, new Point(500, 500)));
            }
            else
            {
                await release.Task;
            }

            await send();
        };
        if (sent == "before")
        {
            other = presses.ClickAsync(own.Page, new Point(500, 500));
        }

        var error = await Assert.ThrowsAsync<EngineException>(() => own.PerformAsync(button, new LocatorAction.Tap()));

        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", error.Code);
        Assert.Equal(1, await own.Page.EvaluateAsync<int>("globalThis.taps"));
    }

    [Theory]
    [InlineData("a tap the page never got", "/flees-pointer", "Save", "tap", "NOT_ACTIONABLE", 0, false)]
    [InlineData("a tap that landed", "/flees-pointer", "Other", "tap", "ACTION_MAY_HAVE_COMMITTED", 1, false)]
    [InlineData(
        "a double tap whose first press landed in a frame",
        "/uncovers-frame",
        "Save",
        "doubleTap",
        "ACTION_MAY_HAVE_COMMITTED",
        1,
        false
    )]
    [InlineData(
        "a tap that landed in a frame as another tap was blocked",
        "/uncovers-frame",
        "Save",
        "tap",
        "ACTION_MAY_HAVE_COMMITTED",
        1,
        true
    )]
    public async Task Reports_a_press_as_its_code_when_its_timeout_ends_in_the_wait_after_it(
        string press,
        string route,
        string name,
        string kind,
        string code,
        int taps,
        bool another
    )
    {
        await using var own = await TabAsync(route);
        var button = await own.OnlyAsync(ByRole("button", name));
        var presses = PressInputs.Of(own.Page);
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var waiting = false;

        // Upstream holds the wait after the press with a CDP transport spy and moves fake timers past the timeout. Here the send
        // is held, after the press, until the operation gives up on it.
        presses.Send = async send =>
        {
            await send();
            if (waiting)
            {
                return;
            }

            waiting = true;
            if (another)
            {
                await presses.ClickAsync(own.Page, new Point(500, 500));
            }

            await held.Task;
        };

        try
        {
            var error = await Assert.ThrowsAsync<EngineException>(() =>
                own.PerformAsync(
                    button,
                    kind == "tap" ? new LocatorAction.Tap() : new LocatorAction.DoubleTap(),
                    timeoutMs: 2_000
                )
            );

            Assert.True(error.Code == code, press + ": " + error.Message);
            Assert.Equal(taps, await own.Page.EvaluateAsync<int>("globalThis.taps"));
        }
        finally
        {
            held.SetResult();
        }
    }

    // Upstream's 'times out a frame chain whose frame the deadline left unread, never calling the frame missing, and captures past that busy
    // frame', in part: Playwright's screenshot waits for a busy frame of another process, so the port cannot capture past it. The test posts
    // the message that starts the frame's long task, which upstream's frame read posts itself.
    [Fact]
    public async Task Partial_times_out_a_frame_chain_whose_frame_the_deadline_left_unread_never_calling_the_frame_missing()
    {
        await using var own = await TabAsync("/busy-frame");
        await own.Page.Frames.Single(frame => frame != own.Page.MainFrame).WaitForLoadStateAsync();
        await own.Page.EvaluateAsync("() => document.querySelector('#busy').contentWindow.postMessage('busy', '*')");

        var error = await Assert.ThrowsAsync<EngineException>(() =>
            own.Session.LocateAsync(
                WebLocators.FrameNode("#busy", WebLocators.SelectorNode("p")),
                TimeSpan.FromMilliseconds(500),
                CancellationToken.None
            )
        );
        Assert.Equal(EngineErrorCodes.OperationTimeout, error.Code);
    }

    [Fact]
    public async Task Places_node_rects_where_they_are_in_a_whole_page_capture_of_a_right_to_left_page_that_overflows_to_the_left_scrolled_by_a_fraction_of_a_CSS_pixel_on_a_150_percent_display_with_an_odd_viewport_width_captures_the_part_of_that_page_the_viewport_shows_and_leaves_a_page_that_does_not_overflow_where_it_is()
    {
        await using var session = await WebSemanticsTests.OpenAsync(
            _site.Url + "rtl-overflow",
            new WebEngineOptions
            {
                Headless = true,
                Viewport = new WebViewport(801, 600),
                DeviceScaleFactor = 1.5,
            }
        );
        var page = WebEngineAdapter.SurfaceOf(session)!.Page();
        await page.EvaluateAsync("() => scrollTo(0, 101)");
        async Task<Observation> ObserveAsync(bool fullPage) =>
            await session.ObserveAsync(
                new ObserveOptions { Pixels = true, FullPage = fullPage },
                TimeSpan.FromSeconds(10),
                CancellationToken.None
            );
        async Task<BoundingBox> RectAsync(string selector) =>
            Assert
                .Single(
                    await session.LocateAsync(
                        WebLocators.SelectorNode(selector),
                        TimeSpan.FromSeconds(5),
                        CancellationToken.None
                    )
                )
                .Rect!;
        static (byte, byte, byte) PixelAt(EngineScreenshot shot, int x, int y)
        {
            var image = E2E.Internal.ImageOps.DecodePng(shot.Png);
            var at = ((y * image.Width) + x) * 4;
            return (image.Data[at], image.Data[at + 1], image.Data[at + 2]);
        }

        var whole = (await ObserveAsync(true)).Pixels!;
        var rect = await RectAsync("#left");
        Assert.Equal(0, rect.X + whole.Scroll!.Value.X, 3d);
        Assert.Equal(20, rect.Y + whole.Scroll.Value.Y, 3d);
        Assert.Equal(((byte)0, (byte)255, (byte)0), PixelAt(whole, 75, 50));

        var shown = await RectAsync("#right");
        var viewport = (await ObserveAsync(false)).Pixels!;
        Assert.Equal(
            ((byte)0, (byte)0, (byte)255),
            PixelAt(viewport, (int)(shown.X + (shown.Width / 2)), (int)(shown.Y + (shown.Height / 2)))
        );

        await session.OpenAsync(_site.Url + "typing", CancellationToken.None);
        Assert.Equal(new Point(0, 0), (await ObserveAsync(true)).Pixels!.Scroll);
    }

    private static LocatorExpression ByRole(string role, string name) =>
        LocatorExpression.ForRole(role, TextMatch.FromString(name), new RoleOptions());

    private static async Task<Tab> TabAsync(string path, bool touchscreen = false, string? remoteEndpoint = null)
    {
        var site = await TinySite.StartAsync(
            context =>
            {
                var route = context.Request.Url!.AbsolutePath;
                if (route == "/signin-down")
                {
                    context.Response.Abort();
                    return Task.CompletedTask;
                }

                if (route == "/bad-gzip")
                {
                    context.Response.ContentType = "text/html";
                    context.Response.AddHeader("content-encoding", "gzip");
                    context.Response.Close("not a gzip stream"u8.ToArray(), willBlock: false);
                    return Task.CompletedTask;
                }

                var other = "http://localhost:" + context.Request.Url.Port.ToString(CultureInfo.InvariantCulture);
                return TinySite.RespondAsync(
                    context,
                    Pages[route].Replace("OTHER_SITE", other, StringComparison.Ordinal)
                );
            },
            extraHosts: ["localhost"]
        );
        IEngineSession? session = null;
        try
        {
            var target = site.Url + path.TrimStart('/');
            var options = new WebEngineOptions
            {
                Headless = true,
                Touchscreen = touchscreen,
                Connect = remoteEndpoint is null
                    ? null
                    : new WebConnectOptions { CdpEndpoint = _ => Task.FromResult<CdpTarget>(remoteEndpoint) },
            };
            // The navigation that can fail runs once the session is owned here.
            session = await WebSemanticsTests.OpenAsync(remoteEndpoint is null ? "about:blank" : target, options);
            if (remoteEndpoint is null)
            {
                await session.OpenAsync(target, CancellationToken.None);
            }

            return new Tab(site, session, WebEngineAdapter.SurfaceOf(session)!.Page());
        }
        catch
        {
            try
            {
                if (session is not null)
                {
                    await session.DisposeAsync();
                }
            }
            finally
            {
                site.Dispose();
            }

            throw;
        }
    }

    private sealed class Tab(TinySite site, IEngineSession session, IPage page) : IAsyncDisposable
    {
        public TinySite Site { get; } = site;

        public IEngineSession Session { get; } = session;

        public IPage Page { get; } = page;

        public IBrowserSession Browser => (IBrowserSession)E2E.Engine.EngineSession.Unwrap(Session)!;

        public async ValueTask DisposeAsync()
        {
            try
            {
                await Session.DisposeAsync();
            }
            finally
            {
                Site.Dispose();
            }
        }

        /// <summary>Evaluates through the engine, so a page whose replaced built-ins break Playwright's own main-world script still answers.</summary>
        public async Task<T?> EvaluateAsync<T>(string expression) =>
            await Browser.EvaluateAsync(expression, null, hasArg: false, CancellationToken.None) is { } answer
                ? answer.Deserialize<T>(E2E.Internal.JsonDefaults.Options)
                : default;

        /// <summary>
        /// The mouse buttons the page sees held on the next move: 0 once every press was released (upstream reads <c>mouse.pressed()</c>).
        /// </summary>
        public async Task<int> PressedButtonsAsync()
        {
            var deadline = DateTime.UtcNow.AddSeconds(5);
            var held = await ReadPressedButtonsAsync();
            while (held != 0 && DateTime.UtcNow < deadline)
            {
                await Task.Delay(50);
                held = await ReadPressedButtonsAsync();
            }

            return held;
        }

        private async Task<int> ReadPressedButtonsAsync()
        {
            await Page.EvaluateAsync(
                "() => { globalThis.heldButtons = -1; addEventListener('mousemove', (event) => { globalThis.heldButtons = event.buttons; }, { capture: true, once: true }); }"
            );
            await Page.Mouse.MoveAsync(5, 5);
            await Page.WaitForFunctionAsync("() => globalThis.heldButtons >= 0");
            return await Page.EvaluateAsync<int>("() => globalThis.heldButtons");
        }

        public Task NavigateAsync(string path) => Page.GotoAsync(Site.Url + path.TrimStart('/'));

        public async Task WaitForUrlAsync(string suffix)
        {
            var deadline = DateTime.UtcNow.AddSeconds(10);
            bool Failed() =>
                Page.Url.EndsWith(suffix, StringComparison.Ordinal) || Page.Url == "chrome-error://chromewebdata/";
            while (!Failed() && DateTime.UtcNow < deadline)
            {
                await Task.Delay(50);
            }

            Assert.True(Failed(), Page.Url);
        }

        public Task SetBodyAsync(string html) =>
            Page.EvaluateAsync("(html) => { document.body.innerHTML = html; }", html);

        public Task<SemanticNode> OnlyAsync(string selector) => OnlyAsync(WebLocators.SelectorNode(selector));

        public async Task<SemanticNode> OnlyAsync(LocatorExpression expression) =>
            Assert.Single(await Session.LocateAsync(expression, TimeSpan.FromSeconds(5), CancellationToken.None));

        public Task PerformAsync(SemanticNode node, LocatorAction action, int timeoutMs = 5_000) =>
            Session.PerformAsync(
                node,
                action,
                OperationContext.Test with
                {
                    Timeout = TimeSpan.FromMilliseconds(timeoutMs),
                },
                CancellationToken.None
            );

        public Task DragAsync(string source, string target) =>
            DragAsync(WebLocators.SelectorNode(source), WebLocators.SelectorNode(target));

        public async Task DragAsync(LocatorExpression source, LocatorExpression target)
        {
            var from = await OnlyAsync(source);
            var to = await OnlyAsync(target);
            await PerformAsync(from, new LocatorAction.DragTo(to.Ref), 3_000);
        }
    }

    private static readonly Dictionary<string, string> Pages = new(StringComparer.Ordinal)
    {
        ["/busy-frame"] = """<!doctype html><body><iframe id="busy" src="OTHER_SITE/busy-inner"></iframe></body>""",
        ["/busy-inner"] = """
            <!doctype html><body><p>Status: pending</p><script>addEventListener('message', () => {
              const end = Date.now() + 10_000;
              while (Date.now() < end);
            });</script></body>
            """,
        ["/plain"] = """
            <!doctype html><body><p>Plain</p></body>
            """,
        ["/blocked-drop"] = """
            <!doctype html><body><style>#card, #lane, #lock { position: absolute; top: 60px; width: 120px; height: 60px } #lane, #lock { left: 300px } #lock { background: #ffed96 }</style>
                <button id="card" draggable="true" ondragstart="event.dataTransfer.setData('text/plain', 'dispatch')">Open dispatch</button><div id="lane">Assigned</div><div id="lock">Lane locked</div><script>
                globalThis.sourceEvents = [];
                for (const type of ['mousedown', 'mouseup', 'click']) document.querySelector('#card').addEventListener(type, () => globalThis.sourceEvents.push(type));
              </script></body>
            """,
        ["/drop-locks-on-press"] = """
            <!doctype html><body><style>#card, #lane, #lock { position: absolute; top: 60px; width: 120px; height: 60px } #lane, #lock { left: 300px } #lock { background: #ffed96 }</style>
                <button id="card" draggable="true" ondragstart="event.dataTransfer.setData('text/plain', 'dispatch')">Open dispatch</button><div id="lane">Assigned</div><div id="lock" hidden>Lane locked</div><script>
                globalThis.sourceEvents = [];
                const card = document.querySelector('#card');
                card.addEventListener('pointerdown', () => { document.querySelector('#lock').hidden = false; });
                for (const type of ['mousedown', 'mouseup', 'click']) card.addEventListener(type, () => globalThis.sourceEvents.push(type));
              </script></body>
            """,
        ["/drop-shows-on-press"] = """
            <!doctype html><body><style>#card, #archive { position: absolute; top: 60px; width: 120px; height: 60px } #archive { left: 300px }</style>
                <div id="card" draggable="true">Soup</div><div id="archive" hidden>Archive</div><script>
                const archive = document.querySelector('#archive');
                const card = document.querySelector('#card');
                card.addEventListener('pointerdown', () => { archive.hidden = false; });
                card.addEventListener('dragstart', (event) => event.dataTransfer.setData('text/plain', 'Soup'));
                archive.addEventListener('dragover', (event) => event.preventDefault());
                archive.addEventListener('drop', (event) => { event.preventDefault(); archive.textContent = event.dataTransfer.getData('text/plain'); });
              </script></body>
            """,
        ["/drop-shows-on-dragstart"] = """
            <!doctype html><body><style>#card, #archive { position: absolute; top: 60px; width: 120px; height: 60px } #archive { left: 300px }</style>
                <div id="card" draggable="true">Soup</div><div id="archive" hidden>Archive</div><script>
                const archive = document.querySelector('#archive');
                const card = document.querySelector('#card');
                card.addEventListener('dragstart', () => { archive.hidden = false; });
                card.addEventListener('dragstart', (event) => event.dataTransfer.setData('text/plain', 'Soup'));
                archive.addEventListener('dragover', (event) => event.preventDefault());
                archive.addEventListener('drop', (event) => { event.preventDefault(); archive.textContent = event.dataTransfer.getData('text/plain'); });
              </script></body>
            """,
        ["/locked-card"] = """
            <!doctype html><body><style>#card, #done { position: absolute; top: 60px; width: 120px; height: 60px } #done { left: 300px }</style>
                <div id="card" role="button" aria-disabled="true" draggable="true">Locked</div><div id="done">Done</div><script>
                const done = document.querySelector('#done');
                document.querySelector('#card').addEventListener('dragstart', (event) => event.dataTransfer.setData('text/plain', 'Locked'));
                done.addEventListener('dragover', (event) => event.preventDefault());
                done.addEventListener('drop', (event) => { event.preventDefault(); done.textContent = event.dataTransfer.getData('text/plain'); });
              </script></body>
            """,
        ["/drag-loses-both"] = """
            <!doctype html><body><div id="src" draggable="true" style="width:60px;height:30px;background:#ccc">Drag</div><div id="dst" ondragover="event.preventDefault()" style="width:60px;height:30px;background:#eee">Drop</div><script>
                globalThis.ended = 0;
                const src = document.querySelector('#src');
                src.addEventListener('dragend', () => { globalThis.ended += 1; });
                src.addEventListener('dragstart', () => { src.remove(); document.querySelector('#dst').style.display = 'none'; });
              </script></body>
            """,
        ["/drag-escape"] = """
            <!doctype html><body style="margin:0"><style>div { width: 200px; height: 80px }</style><div id="clip" draggable="true">Clip</div><div id="track">Timeline</div><script>
                globalThis.events = [];
                const clip = document.querySelector('#clip');
                const track = document.querySelector('#track');
                clip.addEventListener('dragstart', (event) => event.dataTransfer.setData('text/plain', 'clip'));
                clip.addEventListener('dragend', () => globalThis.events.push('dragend'));
                track.addEventListener('dragover', (event) => event.preventDefault());
                track.addEventListener('drop', (event) => { event.preventDefault(); globalThis.events.push('drop'); });
                addEventListener('keydown', (event) => globalThis.events.push(event.key));
              </script></body>
            """,
        ["/drag-source-drop-on-failure"] = """
            <!doctype html><body style="margin:0"><div id="src" draggable="true" style="width:140px;height:60px;background:#ccc" ondragover="event.preventDefault()" ondrop="event.preventDefault(); this.dataset.dropped = 'yes'">Pasta</div><div id="dst" style="width:140px;height:60px;background:#eee" ondragover="event.preventDefault()">Drop</div><script>
                const src = document.querySelector('#src');
                const dst = document.querySelector('#dst');
                src.addEventListener('dragstart', (event) => { event.dataTransfer.setData('text/plain', 'Pasta'); dst.remove(); });
              </script></body>
            """,
        ["/frame-covered-on-dragenter"] = """
            <!doctype html><body style="margin:0"><div id="src" draggable="true" style="width:100px;padding:20px">Pasta</div>
                <iframe id="f" style="position:absolute;left:300px;top:20px;border:0;width:180px;height:200px" srcdoc="<body style='margin:0' ondragover='event.preventDefault()' ondrop=&quot;event.preventDefault(); event.target.textContent = event.dataTransfer.getData('text/plain')&quot;><div id='lunch' style='height:100px'>Lunch</div><div id='dinner' style='height:100px'>Dinner</div></body>"></iframe>
                <div id="scrim" hidden style="position:fixed;inset:0;background:#0003" ondragover="event.preventDefault()" ondrop="event.preventDefault(); this.dataset.dropped = 'yes'">Drop to upload</div><script>
                document.querySelector('#src').addEventListener('dragstart', (event) => event.dataTransfer.setData('text/plain', 'Pasta'));
                document.addEventListener('dragenter', () => { document.querySelector('#scrim').hidden = false; });
              </script></body>
            """,
        ["/frame-shifts-on-hover"] = """
            <!doctype html><body style="margin:0"><style>#row { display: flex; justify-content: flex-end; width: 400px } #reveal { display: none; width: 120px; height: 60px } #row:hover #reveal { display: block }</style>
                <div id="row"><iframe id="f" srcdoc="<body style='margin:0'><button id='b' style='width:80px;height:40px'>Target</button></body>" style="width:100px;height:60px;border:0"></iframe><div id="reveal">Reveal</div></div></body>
            """,
        ["/slow-to-draw-frame"] =
            "<!doctype html><body style=\"margin:0\"><iframe id=\"far\" src=\"OTHER_SITE/records-input\" style=\"width:400px;height:300px;border:0\"></iframe>"
            + SlowBackdrop
            + "</body>",
        ["/slow-to-draw-player"] =
            """
                <!doctype html><body style="margin:0"><iframe id="far" src="OTHER_SITE/records-input" style="width:400px;height:300px;border:0"></iframe><div id="controls" style="display:none;position:absolute;inset:0">Controls</div><script>
                    document.querySelector('#far').onpointerenter = () => { controls.style.display = 'block'; setTimeout(() => { controls.style.display = 'none'; }, 40); };
                  </script>
                """
            + SlowBackdrop
            + "</body>",
        ["/records-input"] = """
            <body><script>globalThis.seen = [];</script><button onpointerenter="seen.push('pointerenter')" onmousedown="seen.push('mousedown')" onclick="seen.push('click')">Pay</button></body>
            """,
        ["/activation"] = """
            <!doctype html><body><select id="mode"><option>Inline</option><option>Fullscreen</option></select><input id="file" type="file"><div id="draft" contenteditable>Draft</div><script>
                globalThis.active = null;
                for (const control of document.querySelectorAll('select, input')) control.addEventListener('change', () => { globalThis.active = navigator.userActivation.isActive; });
                for (const type of ['focus', 'blur']) document.querySelector('#draft').addEventListener(type, () => { globalThis.active = navigator.userActivation.isActive; });
              </script></body>
            """,
        ["/pane-below-window"] = """
            <!doctype html><style>body { margin: 0 } .shell { position: fixed; inset: 0 } header { height: 64px } main { height: 100vh; overflow: auto } main button { display: block; height: 30px; margin: 0 }</style><div class="shell"><header>Rooms</header><main></main></div><script>for (let i = 0; i < 60; i++) { const b = document.createElement('button'); b.id = 'r' + i; b.textContent = 'Room ' + i; b.onclick = () => { b.textContent = 'Opened'; }; document.querySelector('main').append(b); }</script>
            """,
        ["/rotated-clipped"] = """
            <!doctype html><body style="margin:0"><button style="position:fixed;left:-64px;top:90px;width:160px;height:26px;transform:rotate(45deg);transform-origin:left center" onclick="this.textContent = 'Clicked'">Release</button></body>
            """,
        ["/motion-path-clipped"] = """
            <!doctype html><body><button style="position:fixed;top:0;left:0;offset-path:path('M0 320 L100 420');offset-distance:10%;width:200px;height:44px" onclick="this.textContent = 'Clicked'">Release</button></body>
            """,
        ["/axis-lock-below"] = """
            <!doctype html><body style="margin:0;height:3000px"><div id="task" style="position:absolute;left:20px;top:20px;width:120px;height:80px">Report</div><img id="photo" src="data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' width='120' height='80'/%3E" style="position:absolute;left:20px;top:120px;-webkit-user-drag:none"><div id="note" style="position:absolute;left:600px;top:700px;width:120px;height:80px">Memo</div><div id="slot" style="position:absolute;left:600px;top:1600px;width:120px;height:80px">Friday</div><output></output><script>
                addEventListener('pointerdown', (down) => {
                  let axis = '';
                  let over = 'nothing';
                  onpointermove = (event) => {
                    const dx = Math.abs(event.clientX - down.clientX), dy = Math.abs(event.clientY - down.clientY);
                    if (axis === '') {
                      if (Math.max(dx, dy) >= 8) axis = dx > dy ? 'Reschedule' : 'Reorder';
                      return;
                    }
                    over = document.elementFromPoint(event.clientX, event.clientY)?.id ?? 'nothing';
                  };
                  onpointerup = () => { document.querySelector('output').value = axis + ' ' + over; };
                });
              </script></body>
            """,
        ["/sorts-past-threshold"] = """
            <!doctype html><body><style>li { height: 48px; user-select: none }</style><ul><li id="draft">Draft</li><li>Review</li><li id="done">Done</li></ul><output></output><script>
                let start = null;
                let active = false;
                let over = null;
                document.querySelector('ul').addEventListener('pointerdown', (event) => { start = { x: event.clientX, y: event.clientY }; over = event.target; });
                document.addEventListener('pointermove', (event) => {
                  if (start === null) return;
                  if (!active) {
                    active = Math.hypot(event.clientX - start.x, event.clientY - start.y) > 8;
                    return;
                  }
                  over = document.elementFromPoint(event.clientX, event.clientY);
                });
                document.addEventListener('pointerup', () => {
                  document.querySelector('output').value = active ? over.textContent : 'not dragged';
                  start = null;
                });
              </script></body>
            """,
        ["/reorders-on-drop"] = """
            <!doctype html><body style="margin:0"><style>ul { margin: 0; padding: 0 } li { height: 40px; width: 300px; list-style: none }</style><ul id="list"></ul><script>
                let items = ['A', 'B', 'C', 'D', 'E'];
                let dragged;
                const list = document.querySelector('#list');
                const render = () => { list.innerHTML = items.map((item) => `<li draggable="true" id="${item}">Task ${item}</li>`).join(''); };
                list.addEventListener('dragstart', (event) => { dragged = event.target.id; event.dataTransfer.setData('text/plain', dragged); });
                list.addEventListener('dragover', (event) => event.preventDefault());
                list.addEventListener('drop', (event) => {
                  event.preventDefault();
                  const target = event.target.closest('li').id;
                  items = items.filter((item) => item !== dragged);
                  items.splice(items.indexOf(target) + 1, 0, dragged);
                  render();
                });
                render();
              </script></body>
            """,
        ["/scroll-lock"] =
            "<!doctype html><style>.scrolling li { pointer-events: none } li { height: 40px }</style><body><ul id=\"list\">"
            + string.Concat(
                Enumerable
                    .Range(0, 60)
                    .Select(index =>
                        $"<li><button id=\"plan-{index}\" onmouseenter=\"this.dataset.hovered = 'yes'\" onclick=\"document.querySelector('#out').textContent = 'picked {index}'\">Plan {index}</button></li>"
                    )
            )
            + """
                </ul><output id="out"></output>
                    <script>
                      let timer;
                      addEventListener('scroll', () => {
                        document.body.classList.add('scrolling');
                        clearTimeout(timer);
                        timer = setTimeout(() => document.body.classList.remove('scrolling'), 150);
                      });
                    </script>
                  </body>
                """,
        ["/uncovers-frame"] = """
            <!doctype html><body style="margin:0"><style>iframe, button { position: absolute; left: 0; top: 0; width: 200px; height: 60px; border: 0 }</style>
                <iframe srcdoc="<body style='margin:0'><button style='width:200px;height:60px' onmousedown='parent.taps += 1; frameElement.remove()'>Delete</button></body>"></iframe>
                <button onclick="globalThis.taps += 1" onpointerenter="this.style.left = '300px'">Save</button><script>globalThis.taps = 0;</script></body>
            """,
        ["/disables-on-hover"] = """
            <!doctype html><body><button onclick="globalThis.taps += 1" onpointerenter="this.disabled = true">Save</button><script>globalThis.taps = 0;</script></body>
            """,
        ["/disables-on-pointermove"] = """
            <!doctype html><body><button onclick="globalThis.taps += 1" onpointermove="event.stopPropagation(); this.disabled = true" onmousemove="event.stopPropagation()">Save</button><script>globalThis.taps = 0;</script></body>
            """,
        ["/disables-on-mousemove"] = """
            <!doctype html><body onmousemove="document.querySelector('button').disabled = true"><button onclick="globalThis.taps += 1">Save</button><script>globalThis.taps = 0;</script></body>
            """,
        ["/flees-pointer"] = """
            <!doctype html><body><button onclick="globalThis.taps += 1" onpointerenter="this.style.marginLeft = this.style.marginLeft === '' ? '300px' : ''">Save</button><button onclick="globalThis.taps += 1">Other</button><script>globalThis.taps = 0;</script></body>
            """,
        ["/counts-presses"] = """
            <!doctype html><body style="margin:0"><style>button { display: block; width: 200px; height: 60px }</style>
                <button>Photo 1</button><button>Photo 2</button><button>Photo 3</button><output id="out"></output>
                <script>addEventListener('click', (event) => { if (event.detail > 1) out.textContent = event.detail + ' on ' + event.target.textContent; });</script>
              </body>
            """,
        ["/checks-on-hover"] = """
            <!doctype html><body><input id="box" type="checkbox" aria-label="Agree" onpointerenter="this.checked = true; this.style.marginLeft = '300px'"></body>
            """,
        ["/resorts"] = """
            <!doctype html><body style="margin:0"><ul id="rows" style="list-style:none;margin:0;padding:0"><li><button style="width:160px;height:40px">Bet Arsenal</button></li><li><button style="width:160px;height:40px">Bet Spurs</button></li></ul><script>
                globalThis.hits = [];
                document.addEventListener('click', (event) => hits.push(event.target.textContent));
                const hitTest = Document.prototype.elementFromPoint;
                document.elementFromPoint = function (x, y) {
                  if (globalThis.armed) {
                    globalThis.armed = false;
                    queueMicrotask(() => rows.append(rows.firstElementChild));
                  }
                  return hitTest.call(this, x, y);
                };
              </script></body>
            """,
        ["/swap-on-enter"] = """
            <!doctype html><body><style>main { display: flex; user-select: none } main > div { width: 100px; height: 60px }</style><main><div id="a">A</div><div>B</div><div id="c">C</div></main><script>
                const row = document.querySelector('main');
                let seat = null;
                row.addEventListener('pointerdown', (event) => { seat = event.target; });
                row.addEventListener('pointermove', (event) => {
                  if (seat === null || seat === event.target) return;
                  [seat.textContent, event.target.textContent] = [event.target.textContent, seat.textContent];
                  seat = event.target;
                });
                row.addEventListener('pointerup', () => { seat = null; });
              </script></body>
            """,
        ["/swap-on-enter-below"] = """
            <!doctype html><body style="margin:0"><style>main > div { height: 100px; user-select: none }</style><main></main><script>
                const column = document.querySelector('main');
                for (let index = 0; index < 20; index += 1) column.insertAdjacentHTML('beforeend', '<div id="cell' + index + '">' + index + ',</div>');
                let seat = null;
                column.addEventListener('pointerdown', (event) => { seat = event.target; });
                column.addEventListener('pointermove', (event) => {
                  if (seat === null || seat === event.target || event.target === column) return;
                  [seat.textContent, event.target.textContent] = [event.target.textContent, seat.textContent];
                  seat = event.target;
                });
                column.addEventListener('pointerup', () => { seat = null; });
              </script></body>
            """,
        ["/resize-column"] = """
            <!doctype html><body><style>header { display: flex } header > div { width: 120px; position: relative } i { position: absolute; right: 0; top: 0; height: 100%; width: 6px } #grip { width: 16px }</style><header><div id="item">Item<i id="grip"></i></div><div>Qty<i id="next"></i></div></header><script>
                const grip = document.querySelector('#grip');
                const item = document.querySelector('#item');
                grip.addEventListener('pointerdown', (down) => {
                  const width = item.offsetWidth;
                  grip.setPointerCapture(down.pointerId);
                  grip.onpointermove = (event) => { item.style.width = width + event.clientX - down.clientX + 'px'; };
                  grip.onpointerup = () => { grip.onpointermove = null; };
                });
              </script></body>
            """,
        ["/odd-row-drop"] = """
            <!doctype html><body><div id="card" draggable="true" style="height:30px">Draft</div><div id="row" style="height:45px">Review</div><script>
                const row = document.querySelector('#row');
                document.querySelector('#card').addEventListener('dragstart', (event) => event.dataTransfer.setData('text/plain', 'Draft'));
                row.addEventListener('dragover', (event) => event.preventDefault());
                row.addEventListener('drop', (event) => {
                  const box = row.getBoundingClientRect();
                  row.textContent = event.clientY < box.top + box.height / 2 ? 'Before' : 'After';
                });
              </script></body>
            """,
        ["/deferred-overlay"] = """
            <!doctype html><body><div id="card" style="position:relative;width:200px;height:120px"><button onclick="globalThis.taps += 1" style="width:100%;height:100%">Blue jacket</button></div><script>
                globalThis.taps = 0;
                let entered = false;
                card.addEventListener('mouseenter', () => { entered = true; });
                const hitTest = Document.prototype.elementFromPoint;
                document.elementFromPoint = function (x, y) {
                  if (entered && window.event === undefined && card.childElementCount === 1) card.insertAdjacentHTML('beforeend', '<div style="position:absolute;inset:30% 0 0 0;background:#000a">Quick view</div>');
                  return hitTest.call(this, x, y);
                };
              </script></body>
            """,
        ["/expiring"] = """
            <!doctype html><body><h1>Account</h1><script>if (sessionStorage.expired) location.replace('/signin-down');</script></body>
            """,
        ["/seek-bar"] = """
            <!doctype html><body style="margin:0"><div id="track" style="position:absolute;left:10.25px;top:20px;width:200.5px;height:20px"></div>
                <iframe id="f" style="position:absolute;left:5.25px;top:60.5px;width:300px;height:80px;border:0" srcdoc="<body style='margin:0'><div id='track' style='position:absolute;left:10.25px;top:20px;width:200.5px;height:20px' onpointerdown='this.dataset.x = event.clientX'></div></body>"></iframe>
                <script>track.addEventListener('pointerdown', (event) => { track.dataset.x = event.clientX; });</script></body>
            """,
        ["/perspective-card"] = """
            <!doctype html><body><div id="card" style="margin:180px 300px;width:380px;line-height:24px;transform:perspective(600px) rotateY(45deg) rotateZ(-10deg)" onclick="this.dataset.hit = event.target.textContent">
                <div>Boarding pass</div><div>Seoul to Paris</div><div>Flight 52</div><div>Terminal 1</div><div>Gate 18</div><div>Seat 24A</div><div>Group 2</div><div>Boarding 09:00</div><div>Departure 09:30</div>
              </div></body>
            """,
        ["/upload"] = """<!doctype html><body><input id="u" type="file"></body>""",
        ["/directory-upload"] = """
            <!doctype html><body><input id="d" type="file" webkitdirectory onchange="event.stopImmediatePropagation(); globalThis.imported = [this.files[0].webkitRelativePath, this.files[0].name]"></body>
            """,
        ["/model-classes"] = """
            <!doctype html><body><input id="u" type="file"><select id="s"><option>Choose</option><option>Monday</option></select><input id="d" type="date"><script>
                class File { constructor(id, name) { this.id = id; this.name = name; } }
                class DataTransfer { constructor(from, to) { this.from = from; this.to = to; } }
                class Event { constructor(day) { this.day = day; } }
                globalThis.changed = [];
                for (const control of document.querySelectorAll('input, select')) control.addEventListener('change', () => globalThis.changed.push(control.id));
              </script></body>
            """,
        ["/own-scroll-into-view"] = """
            <!doctype html><body><div style="position:relative;margin-top:1000px;overflow:auto;height:160px"><div style="height:500px">Teams</div><team-option style="display:block" onclick="this.textContent = 'Selected'">Sales</team-option></div><script>customElements.define('team-option', class extends HTMLElement { scrollIntoView() { this.parentElement.scrollTop = this.offsetTop; } });</script></body>
            """,
        ["/lane-remounts-on-press"] = """
            <!doctype html><body><style>#card, #lane { position: absolute; top: 60px; width: 120px; height: 60px; background: #ccc } #lane { left: 300px }</style>
                <div id="card" draggable="true">Dispatch</div><div id="lane">Assigned</div><script>
                const card = document.querySelector('#card');
                card.addEventListener('dragstart', (event) => event.dataTransfer.setData('text/plain', 'Assigned dispatch'));
                card.addEventListener('mousedown', () => {
                  const lane = document.querySelector('#lane');
                  const fresh = lane.cloneNode(true);
                  fresh.addEventListener('dragover', (event) => event.preventDefault());
                  fresh.addEventListener('drop', (event) => { event.preventDefault(); fresh.textContent = event.dataTransfer.getData('text/plain'); });
                  lane.replaceWith(fresh);
                });
              </script></body>
            """,
        ["/lane-remounts-on-dragstart"] = """
            <!doctype html><body><style>#card, #lane { position: absolute; top: 60px; width: 120px; height: 60px; background: #ccc } #lane { left: 300px }</style>
                <div id="card" draggable="true">Dispatch</div><div id="lane">Assigned</div><script>
                const card = document.querySelector('#card');
                card.addEventListener('dragstart', (event) => event.dataTransfer.setData('text/plain', 'Assigned dispatch'));
                card.addEventListener('dragstart', () => {
                  const lane = document.querySelector('#lane');
                  const fresh = lane.cloneNode(true);
                  fresh.addEventListener('dragover', (event) => event.preventDefault());
                  fresh.addEventListener('drop', (event) => { event.preventDefault(); fresh.textContent = event.dataTransfer.getData('text/plain'); });
                  lane.replaceWith(fresh);
                });
              </script></body>
            """,
        ["/lane-returns-after-press"] = """
            <!doctype html><body><style>#card, #lane { position: absolute; top: 60px; width: 120px; height: 60px; background: #ccc } #lane { left: 300px }</style>
                <div id="card" draggable="true">Dispatch</div><div id="lane">Assigned</div><script>
                const card = document.querySelector('#card');
                card.addEventListener('dragstart', (event) => event.dataTransfer.setData('text/plain', 'Assigned dispatch'));
                card.addEventListener('mousedown', () => {
                  const lane = document.querySelector('#lane');
                  const fresh = lane.cloneNode(true);
                  fresh.addEventListener('dragover', (event) => event.preventDefault());
                  fresh.addEventListener('drop', (event) => { event.preventDefault(); fresh.textContent = event.dataTransfer.getData('text/plain'); });
                  lane.remove(); setTimeout(() => document.body.append(fresh), 250);
                });
              </script></body>
            """,
        ["/lane-hides-then-remounts-after-press"] = """
            <!doctype html><body><style>#card, #lane { position: absolute; top: 60px; width: 120px; height: 60px; background: #ccc } #lane { left: 300px }</style>
                <div id="card" draggable="true">Dispatch</div><div id="lane">Assigned</div><script>
                const card = document.querySelector('#card');
                card.addEventListener('dragstart', (event) => event.dataTransfer.setData('text/plain', 'Assigned dispatch'));
                card.addEventListener('mousedown', () => {
                  const lane = document.querySelector('#lane');
                  const fresh = lane.cloneNode(true);
                  fresh.addEventListener('dragover', (event) => event.preventDefault());
                  fresh.addEventListener('drop', (event) => { event.preventDefault(); fresh.textContent = event.dataTransfer.getData('text/plain'); });
                  lane.style.visibility = 'hidden'; setTimeout(() => lane.replaceWith(fresh), 250);
                });
              </script></body>
            """,
        ["/hint-on-dragstart"] = """
            <!doctype html><body><style>section { position: relative; height: 120px } aside { position: absolute; inset: 0; display: none }</style>
                <div id="card" draggable="true" ondragstart="hint.style.display = 'block'">Docs</div>
                <section ondragover="event.preventDefault()" ondrop="event.preventDefault(); result.textContent = 'Moved'"><div id="row">Review</div><aside id="hint">Move to Review</aside></section>
                <output id="result">Ready</output></body>
            """,
        ["/subpixel-bars"] = """
            <!doctype html><body style="margin:0"><div id="src" draggable="true" style="width:60px;height:30px;background:#ccc">Drag</div>
                <svg width="600" height="140" style="display:block"><rect id="bar" x="40.2" y="10" width="0.6" height="120"/></svg>
                <iframe id="f" style="display:block;width:300px;height:160px;border:0" srcdoc="<body style='margin:0'><svg width='200' height='140'><rect id='bar' x='40.2' y='10' width='0.6' height='120' onclick=&quot;this.dataset.clicked = 'yes'&quot; ondragover=&quot;event.preventDefault()&quot; ondrop=&quot;event.preventDefault(); this.dataset.dropped = 'yes'&quot;/></svg></body>"></iframe><script>
                globalThis.hits = [];
                src.addEventListener('dragstart', (event) => {
                  event.dataTransfer.setData('text/plain', 'x');
                  if (globalThis.shift) f.style.marginLeft = '0.35px';
                });
                bar.addEventListener('click', () => hits.push('click'));
                bar.addEventListener('dragover', (event) => event.preventDefault());
                bar.addEventListener('drop', (event) => { event.preventDefault(); hits.push('drop'); });
              </script></body>
            """,
        ["/busy-on-hover"] = """
            <!doctype html><body><button onclick="globalThis.taps += 1" onpointerenter="this.setAttribute('aria-disabled', 'true')">Reserve</button><script>globalThis.taps = 0;</script></body>
            """,
        ["/busy-on-hover-frame"] = """
            <!doctype html><body><iframe id="f" srcdoc="<button onclick='parent.taps += 1' onpointerenter=&quot;this.setAttribute('aria-disabled', 'true')&quot;>Reserve</button>"></iframe><script>globalThis.taps = 0;</script></body>
            """,
        ["/perspective-card-frame"] = """
            <!doctype html><body style="margin:0"><iframe id="card-frame" src="/perspective-card" style="display:block;width:760px;height:480px;border:0"></iframe></body>
            """,
        ["/turned-button"] = """
            <!doctype html><body style="margin:0"><button id="b" style="margin:120px;width:160px;height:40px;transform:rotate(25deg)" onclick="this.textContent = 'Clicked'">Go</button></body>
            """,
        ["/turned-button-frame"] = """
            <!doctype html><body style="margin:0"><iframe id="f" src="/turned-button" style="display:block;margin:100px;width:420px;height:300px;border:0"></iframe></body>
            """,
        ["/fractional-row-drop"] = """
            <!doctype html><body><div id="card" style="height:2.4rem">Write notes</div><div id="row" style="height:2.4rem">Send email</div><output></output><script>
                const row = document.querySelector('#row');
                row.addEventListener('pointerup', (event) => {
                  const box = row.getBoundingClientRect();
                  document.querySelector('output').value = event.clientY < box.top + box.height / 2 ? 'Before' : 'After';
                });
              </script></body>
            """,
        ["/reviewers"] = """
            <!doctype html><body style="margin:0">
              <div style="margin:200px 20px 0;width:260px;position:relative">
                <div id="menu" role="menu" style="position:absolute;top:32px;left:0;width:260px;max-height:240px;overflow:auto"></div>
              </div>
              <output id="picked">none</output>
              <div style="height:3000px"></div>
              <script>
                for (let index = 0; index < 60; index += 1) menu.insertAdjacentHTML('beforeend', `<button role="menuitem" style="display:block;width:100%;padding:6px 10px" onclick="document.querySelector('#picked').textContent = this.textContent">reviewer-${index + 1}</button>`);
                addEventListener('scroll', () => { document.querySelector('#menu').hidden = true; });
              </script>
            </body>
            """,
        ["/prototype-1.7.3"] = """
            <!doctype html><body><script>
              function $A(iterable) { if (!iterable) return []; if (iterable.toArray) return iterable.toArray(); const out = []; for (let i = 0; i < (iterable.length || 0); i++) out[i] = iterable[i]; return out; }
              Array.from = $A;
              Object.assign(Array.prototype, {
                toArray() { return this.slice(0); },
                entries() { return this.slice(0); },
                find(match) { for (let i = 0; i < this.length; i++) if (match(this[i], i)) return this[i]; },
                reduce() { return this.length > 1 ? this : this[0]; },
                toJSON() { return '[' + this.map((item) => Object.toJSON(item)).join(', ') + ']'; },
              });
              Object.toJSON = (value) => JSON.stringify(String(value));
              String.prototype.toJSON = function () { return '"' + this + '"'; };
              document.getElementsByClassName = () => [];
              const NativeElement = window.Element;
              window.Element = function (tagName) { return document.createElement(tagName); };
              Object.assign(window.Element, NativeElement);
              Object.assign(HTMLElement.prototype, {
                remove() { this.parentNode.removeChild(this); return this; },
                setStyle() { return this; },
                select(css) { return $A(this.querySelectorAll(css)); },
                visible() { return this.style.display !== 'none'; },
              });
            </script><label>Note <input id="note"></label><input type="password" value="hunter2"><button onclick="this.textContent = 'Saved'">Save</button></body>
            """,
        ["/mootools"] = """
            <!doctype html><body><script>
              Array.from = (item) => item == null ? [] : Array.isArray(item) ? item : [item];
              Array.prototype.erase = function (item) { for (let i = this.length; i--;) if (this[i] === item) this.splice(i, 1); return this; };
              Array.prototype.append = function (items) { this.push.apply(this, items); return this; };
              Function.prototype.bind = function (that, args) { const self = this; return function () { return self.apply(that, args || arguments); }; };
              window.Element = window.Document = window.Event = function (tag) { return typeof tag === 'string' ? document.createElement(tag) : tag; };
              window.Element.prototype = HTMLElement.prototype;
              Object.assign(HTMLElement.prototype, {
                get(name) { return this.getAttribute(name); },
                set(name, value) { this.setAttribute(name, value); return this; },
                contains() { return false; },
                getComputedStyle() { return null; },
                match() { return true; },
              });
            </script><label>Note <input id="note"></label><input type="password" value="hunter2"><button onclick="this.textContent = 'Saved'">Save</button></body>
            """,
        ["/closed-button"] = """
            <!doctype html><body><div id="host"></div><script>
              document.querySelector('#host').attachShadow({ mode: 'closed' }).innerHTML = '<button onclick="this.textContent = &quot;Paid&quot;">Pay</button>';
            </script></body>
            """,
        ["/number"] = """
            <!doctype html><body><p>Number</p></body>
            """,
        ["/slides-in"] = """
            <!doctype html><body><button id="apply" style="position:fixed;left:0;top:100px;width:100px;height:40px" onclick="globalThis.appliedAt = this.getBoundingClientRect().left">Apply</button><script>
              globalThis.slide = () => {
                const started = performance.now();
                const step = () => {
                  const progress = Math.min(1, (performance.now() - started) / 600);
                  document.querySelector('#apply').style.left = 300 * progress + 'px';
                  if (progress < 1) requestAnimationFrame(step);
                };
                requestAnimationFrame(step);
              };
            </script></body>
            """,
        ["/nested-modals"] = """
            <!doctype html><style>dialog { pointer-events: none } dialog::backdrop { display: none }</style><body><dialog id="inner"><button>Inner</button></dialog><dialog id="outer"><button autofocus>Outer</button></dialog><script>
              const [inner, outer] = document.querySelectorAll('dialog');
              outer.querySelector('button').addEventListener('focus', () => { if (!inner.open) inner.showModal(); });
              outer.showModal();
              document.activeElement.blur();
            </script></body>
            """,
        ["/onclick-property"] = """
            <!doctype html><body><p>Or <span id="wired">resend</span> the code</p><script>
              document.querySelector('#wired').onclick = () => {};
            </script></body>
            """,
    };
}
