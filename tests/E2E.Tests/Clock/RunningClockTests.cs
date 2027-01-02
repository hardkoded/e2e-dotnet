// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;
using Microsoft.Playwright;

namespace E2E.Tests.Clock;

/// <summary>
/// Upstream's frame-channel tests of <c>describe('running clock')</c> (<c>packages/web/tests/unit/clock.test.ts</c>, e2e-inc/e2e#3954).
/// The port runs Playwright's clock rather than upstream's in-page <c>clockControl</c> (which it ships only as the fallback,
/// <see cref="ClockScript"/>), so these run the same cases through the
/// engine's main-world listener: while the clock runs, a <c>:frame</c> request is answered with one clock frame and dispatched back as
/// <c>:framed</c>, even when the page replaced <c>Event</c> or <c>Event.prototype.preventDefault</c>; a <c>:cancel</c> drops the
/// pending frame. Upstream's test of its native alarm ordering is not ported.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class RunningClockTests(ChromiumPage chromium) : IClassFixture<ChromiumPage>
{
    private static readonly string Channel = JsonSerializer.Serialize(DocumentScripts.FrameChannel);
    private static readonly DateTime T0 = new DateTime(2024, 2, 2, 8, 0, 0, DateTimeKind.Utc);

    // The listener runs first, as its init script does, and the page then replaces the built-ins it can reach. The native names are
    // kept in the helper so the test can still ask and listen after the page breaks the globals.
    private static readonly string Capture = $$"""
        (() => {
          const channel = {{Channel}};
          const EventClass = Event;
          const nativePerformance = performance;
          const { addEventListener, dispatchEvent } = EventTarget.prototype;
          const { preventDefault } = EventClass.prototype;
          const helper = {
            nativeEvent: EventClass,
            preventDefault,
            listen: (kind, listener) => Reflect.apply(addEventListener, nativePerformance, [channel + ":" + kind, listener]),
            dispatch: (event) => Reflect.apply(dispatchEvent, nativePerformance, [event]),
          };
          globalThis.__frameTest = helper;
          return helper;
        })()
        """;

    private async Task<IPage> PageAsync()
    {
        var page = await chromium.NewPageAsync();
        await page.EvaluateAsync(DocumentScripts.FrameChannelListener);
        await page.EvaluateAsync(Capture);
        return page;
    }

    [Fact]
    public async Task Answers_a_frame_request_with_one_timer_after_the_page_replaced_preventDefault_and_leaves_none_once_the_request_is_cancelled()
    {
        var page = await PageAsync();
        try
        {
            await page.Context.Clock.InstallAsync(new ClockInstallOptions { TimeDate = T0 });
            var result = await page.EvaluateAsync<string>(
                $$"""
                (() => {
                  const channel = {{Channel}};
                  const helper = globalThis.__frameTest;
                  const request = () => helper.dispatch(new helper.nativeEvent(channel + ":frame", { cancelable: true }));
                  let scheduled = 0;
                  let pending = null;
                  globalThis.requestAnimationFrame = (callback) => { scheduled += 1; pending = callback; return scheduled; };
                  globalThis.cancelAnimationFrame = () => { pending = null; };
                  // The page breaks the two things a listener reaching through globals would lose.
                  Event.prototype.preventDefault = () => {};
                  performance.addEventListener = () => {};
                  let framed = 0;
                  helper.listen("framed", () => { framed += 1; });
                  const first = request();
                  const second = request();
                  const oneFrame = scheduled;
                  pending?.();
                  const afterFirst = framed;
                  // A request left pending and then cancelled must let the next request schedule a frame again.
                  scheduled = 0;
                  const cancelled = request();
                  helper.dispatch(new helper.nativeEvent(channel + ":cancel"));
                  scheduled = 0;
                  request();
                  const afterCancel = scheduled;
                  pending?.();
                  return JSON.stringify({ first, second, oneFrame, afterFirst, cancelled, afterCancel, framed });
                })()
                """
            );
            Assert.Equal(
                """{"first":false,"second":false,"oneFrame":1,"afterFirst":1,"cancelled":false,"afterCancel":1,"framed":2}""",
                result
            );
        }
        finally
        {
            await page.CloseAsync();
        }
    }

    [Fact]
    public async Task Answers_a_frame_request_when_a_library_had_replaced_Event_with_its_own_preventDefault_before_the_clock_was_installed()
    {
        var page = await PageAsync();
        try
        {
            // A library replaces Event, with its own preventDefault, before the clock is installed.
            await page.EvaluateAsync(
                """
                (() => {
                  window.Event = function () {};
                  Event.prototype.preventDefault = function () { this.event.preventDefault(); };
                })()
                """
            );
            await page.Context.Clock.InstallAsync(new ClockInstallOptions { TimeDate = T0 });
            var result = await page.EvaluateAsync<string>(
                $$"""
                (() => {
                  const channel = {{Channel}};
                  const helper = globalThis.__frameTest;
                  const state = { scheduled: 0, pending: null, framed: 0 };
                  globalThis.requestAnimationFrame = (callback) => { state.scheduled += 1; state.pending = callback; return state.scheduled; };
                  helper.listen("framed", () => { state.framed += 1; });
                  const heard = helper.dispatch(new helper.nativeEvent(channel + ":frame", { cancelable: true }));
                  state.pending?.();
                  return JSON.stringify({ heard, scheduled: state.scheduled, framed: state.framed });
                })()
                """
            );
            Assert.Equal("""{"heard":false,"scheduled":1,"framed":1}""", result);
        }
        finally
        {
            await page.CloseAsync();
        }
    }

    [Theory]
    [InlineData("replaced performance with a plain object", "globalThis.performance = { now: () => 0 };")]
    [InlineData("deleted EventTarget", "delete globalThis.EventTarget;")]
    public async Task Partial_Installs_at_the_asked_time_after_the_page(string when, string pageScript)
    {
        Assert.NotEmpty(when);
        using var site = await TinySite.StartAsync("<!doctype html><body><p>Page</p></body>");
        await using var session = await new WebEngineAdapter(headless: true).StartAsync(
            new EngineStartOptions { BaseUrl = site.Url, ActionTimeout = TimeSpan.FromSeconds(30) },
            CancellationToken.None
        );
        var browser = new Browser(
            E2E.Engine.EngineSession.Unwrap(session) as IBrowserSession,
            "web",
            site.Url,
            Directory.GetCurrentDirectory(),
            TimeSpan.FromSeconds(30),
            TimeSpan.FromSeconds(1),
            () => CancellationToken.None,
            () => { },
            new SoftFailures()
        );
        await session.OpenAsync(
            site.Url,
            OperationContext.Test with
            {
                Timeout = TimeSpan.FromSeconds(30),
            },
            CancellationToken.None
        );
        var page = WebEngineAdapter.SurfaceOf(session)!.Page();
        await page.EvaluateAsync($"() => {{ {pageScript} }}");
        await browser.Clock.InstallAsync(new BrowserClockInstallOptions { Time = 1_000L });
        // The clock runs in real time after install, and the read crosses a browser roundtrip, where upstream's vm test reads
        // in the same tick; a few milliseconds above 1_000 is the asked time plus that roundtrip.
        var now = await page.EvaluateAsync<double>("() => Date.now()");
        Assert.InRange(now, 1_000, 1_100);
    }

    /// <summary>.NET-only: the port's engine world falls back to the utility world's own frame when no clock runs.</summary>
    [Fact]
    public async Task Leaves_a_frame_request_alone_while_no_clock_runs()
    {
        var page = await PageAsync();
        try
        {
            var heard = await page.EvaluateAsync<bool>(
                $$"""
                (() => {
                  const event = new Event({{Channel}} + ":frame", { cancelable: true });
                  return performance.dispatchEvent(event);
                })()
                """
            );
            Assert.True(heard);
        }
        finally
        {
            await page.CloseAsync();
        }
    }

    // Upstream runs `clockControl` in a Node `vm` context; here a `with` block over a plain object stands in for it.
    [Fact]
    public async Task Keeps_time_and_timers_past_page_wrappers_of_performance_now_and_mark_and_on_the_document_a_popup_loads_into_the_window_of_its_first_blank_document()
    {
        var page = await chromium.NewPageAsync();
        try
        {
            // Bounded: a clock that loses its message channel never settles runFor.
            var running = page.EvaluateAsync<string>(
                """
                async (source) => {
                  let real = 1100;
                  class PagePerformance extends EventTarget {
                    #origin;
                    constructor(origin) { super(); this.#origin = origin; }
                    get timeOrigin() { return this.#origin; }
                    now() { return real - this.#origin; }
                    mark(name, options) { return { name, startTime: options?.startTime }; }
                  }
                  let current = new PagePerformance(1000);
                  const channels = [];
                  const context = {
                    AbortController, AbortSignal, Date, DOMException, Error, Event, EventTarget, Intl, Map, Math, Number, Object, Promise, Proxy, Reflect, String, Symbol,
                    MessageChannel: class extends MessageChannel { constructor() { super(); channels.push(this); } },
                    document: {},
                    get performance() { return current; },
                    setTimeout: window.setTimeout.bind(window),
                    clearTimeout: window.clearTimeout.bind(window),
                    requestAnimationFrame: () => 0,
                    cancelAnimationFrame: () => undefined,
                  };
                  context.window = context;
                  context.globalThis = context;
                  const run = new Function("context", "code", "with (context) { return eval(code); }");
                  const evaluate = (code) => run(context, code);
                  evaluate(`
                    const nativeNow = performance.now.bind(performance);
                    performance.now = () => nativeNow();
                    performance.mark = function (...args) { return Object.getPrototypeOf(performance).mark.apply(this, args); };
                  `);
                  evaluate(`(${source})({ method: "install", ms: 5000 });`);
                  real = 1150;
                  const read = () => evaluate("[Date.now(), performance.now()]");
                  const seen = [read(), evaluate(`performance.mark("opened").startTime`)];
                  context.document = {};
                  current = new PagePerformance(1040);
                  channels[0].port1.close();
                  real = 1200;
                  seen.push(read());
                  evaluate(`globalThis.reminder = "scheduled"; setTimeout(() => { reminder = "due"; }, 1000);`);
                  await evaluate("__pwClock.controller.runFor(2000)");
                  seen.push([context.reminder, read()]);
                  return JSON.stringify(seen);
                }
                """,
                ClockScript.Control
            );

            var result = await running.WaitAsync(TimeSpan.FromSeconds(30));
            Assert.Equal("""[[5050,50],50,[5100,100],["due",[7100,2100]]]""", result);
        }
        finally
        {
            await page.CloseAsync();
        }
    }
}
