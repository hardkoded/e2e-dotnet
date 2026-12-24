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

    public async Task InitializeAsync() => _site = await TinySite.StartAsync(RespondAsync);

    public Task DisposeAsync()
    {
        _site.Dispose();
        return Task.CompletedTask;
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
                var page = WebEngine.SurfaceOf(session.Engine)!.Page();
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
            var page = WebEngine.SurfaceOf(session.Engine)!.Page();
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
                await WebEngine.SurfaceOf(session.Engine)!.Page().EvaluateAsync<string>("document.readyState")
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
            var page = WebEngine.SurfaceOf(session.Engine)!.Page();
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
            var page = WebEngine.SurfaceOf(session.Engine)!.Page();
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
                EngineHandle = EngineHandleAdapter.ToHandle(new WebEngine(headless: true)),
                BaseUrl = _site.Url,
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
        var page = WebEngine.SurfaceOf(engine)!.Page();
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
    public async Task Partial_Starts_a_drag_inside_the_source_and_then_moves_straight_to_the_target_so_no_cell_between_is_entered()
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
    public async Task Taps_a_custom_element_below_the_fold_whose_own_scrollIntoView_scrolls_only_its_list()
    {
        await using var own = await TabAsync("/own-scroll-into-view");
        await own.PerformAsync(await own.OnlyAsync("team-option"), new LocatorAction.Tap(), 3_000);

        Assert.Equal("Selected", await own.Page.InnerTextAsync("team-option"));
    }

    [Fact]
    public async Task Partial_Hover_throws_NODE_STALE_when_parent_hover_shifts_the_target_out_from_under_the_pointer_and_succeeds_on_retry_allows_disabled_targets_and_succeeds_when_its_own_move_covers_moves_or_remounts_the_target()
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

    private static LocatorExpression ByRole(string role, string name) =>
        LocatorExpression.ForRole(role, TextMatch.FromString(name), new RoleOptions());

    private static async Task<Tab> TabAsync(string path)
    {
        var site = await TinySite.StartAsync(context =>
        {
            var route = context.Request.Url!.AbsolutePath;
            if (route == "/signin-down")
            {
                context.Response.Abort();
                return Task.CompletedTask;
            }

            var other = "http://localhost:" + context.Request.Url.Port.ToString(CultureInfo.InvariantCulture);
            return TinySite.RespondAsync(context, Pages[route].Replace("OTHER_SITE", other, StringComparison.Ordinal));
        });
        IEngineSession? session = null;
        try
        {
            // The navigation that can fail runs once the session is owned here.
            session = await WebSemanticsTests.OpenAsync("about:blank", new WebEngineOptions { Headless = true });
            await session.OpenAsync(site.Url + path.TrimStart('/'), CancellationToken.None);
            return new Tab(site, session, WebEngine.SurfaceOf(session)!.Page());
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
        public IEngineSession Session { get; } = session;

        public IPage Page { get; } = page;

        public async ValueTask DisposeAsync()
        {
            try
            {
                await Session.DisposeAsync();
            }
            finally
            {
                site.Dispose();
            }
        }

        public Task NavigateAsync(string path) => Page.GotoAsync(site.Url + path.TrimStart('/'));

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

        public async Task DragAsync(string source, string target)
        {
            var from = await OnlyAsync(source);
            var to = await OnlyAsync(target);
            await PerformAsync(from, new LocatorAction.DragTo(to.Ref), 3_000);
        }
    }

    private static readonly Dictionary<string, string> Pages = new(StringComparer.Ordinal)
    {
        ["/plain"] = """
            <!doctype html><body><p>Plain</p></body>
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
    };
}
