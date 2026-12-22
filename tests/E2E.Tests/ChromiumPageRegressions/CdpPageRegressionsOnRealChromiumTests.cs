// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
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
/// step label, test budget and timeout (.NET-only: upstream has no <c>it</c> for them). The directory is <c>ChromiumPageRegressions</c>
/// instead of upstream's file directory <c>ChromiumPage</c>, a .NET-only deviation: the namespace <c>E2E.Tests.ChromiumPage</c> would collide
/// with the port's <see cref="ChromiumPage"/> page fixture class.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class CdpPageRegressionsOnRealChromiumTests : IAsyncLifetime
{
    private const string Page = """<!doctype html><body><input id="t" autofocus></body>""";

    private TinySite _site = null!;

    public async Task InitializeAsync() => _site = await TinySite.StartAsync(Page);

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
              document.body.innerHTML = '<input type="checkbox" id="all"><select id="plan"><option>Basic</option><option id="pro" value="pro">Pro</option></select>';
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
        await engine.PerformAsync(
            await OnlyNodeAsync("#plan"),
            new LocatorAction.Select(new SelectOption { Value = "pro" }),
            CancellationToken.None
        );
        Assert.Equal(
            "[true,1,0]",
            await page.EvaluateAsync<string>(
                """
                () => JSON.stringify([
                  Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'checked').get.call(document.querySelector('#all')),
                  Object.getOwnPropertyDescriptor(HTMLSelectElement.prototype, 'selectedIndex').get.call(document.querySelector('#plan')),
                  window.indexWrites,
                ])
                """
            )
        );
    }
}
