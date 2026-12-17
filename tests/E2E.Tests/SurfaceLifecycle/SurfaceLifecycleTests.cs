// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.AttemptSession;
using E2E.Tests.Dialogs;
using Microsoft.Extensions.Time.Testing;
using Microsoft.Playwright;

namespace E2E.Tests.SurfaceLifecycle;

/// <summary>
/// Tests of <c>surface-lifecycle.test.ts</c> outside any <c>describe</c>: the origin-scoping test, the typing and character-press
/// checkpoint tests and the late handler failure test (an ordinary context over a fake page, as upstream's mocked Playwright surface).
/// Not ported: "opens no session for an attempt the runner gave up on while its basic-auth password resolved" (its origin-scoped
/// credential assertion needs a mocked Playwright surface). Partial: the port has no <c>init</c>; the engine refuses at
/// <c>StartAsync</c>, which has the app's base URL where upstream's <c>init</c> has <c>app.origin</c>. Partial: the
/// "keeps a late %s failure on the handle that registered it" test, its <c>dialog</c> case only (the <c>route</c> case needs a
/// route handler over a fake browser).
/// </summary>
public sealed class SurfaceLifecycleTests
{
    [Fact]
    public async Task Partial_Refuses_headers_or_app_basicAuth_from_a_runner_that_passes_no_app_origin()
    {
        (WebEngineOptions Options, EngineBasicAuth? BasicAuth)[] cases =
        [
            (
                new WebEngineOptions
                {
                    Headless = true,
                    Headers = new Dictionary<string, string> { ["x-gate"] = "on" },
                },
                null
            ),
            (new WebEngineOptions { Headless = true }, new EngineBasicAuth("ada", "pw")),
        ];
        foreach (var (options, basicAuth) in cases)
        {
            var error = await Assert.ThrowsAsync<EngineException>(() =>
                new WebEngine(options).StartAsync(
                    new EngineStartOptions { BasicAuth = basicAuth },
                    CancellationToken.None
                )
            );
            Assert.Equal("INVALID_CONFIG", error.Code);
        }
    }

    [Theory]
    [InlineData("focus")]
    [InlineData("select-all")]
    [InlineData("delete")]
    public async Task Stops_remaining_typing_after_cancellation_during_stage(string stage)
    {
        await using var world = await World.StartAsync();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var paused = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (stage == "focus")
        {
            world.PauseFocusOnce(entered, paused);
        }
        else
        {
            world.PausePress(stage == "select-all" ? "ControlOrMeta+A" : "Delete", entered, paused);
        }

        using var cancel = new CancellationTokenSource();
        var pending = world.Session.TypeTextAsync("replacement", true, OperationContext.Test, cancel.Token);
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
            await cancel.CancelAsync();
            var error = await Assert.ThrowsAnyAsync<Exception>(() => pending);
            Assert.True(error is OperationCanceledException or EngineException { Code: "CANCELLED" }, error.ToString());
        }
        finally
        {
            paused.TrySetResult();
        }

        await Task.Yield();
        var expected =
            stage == "focus" ? []
            : stage == "select-all" ? new[] { "ControlOrMeta+A" }
            : ["ControlOrMeta+A", "Delete"];
        Assert.Equal(expected, world.Pressed);
        Assert.Empty(world.Typed);
    }

    [Fact]
    public async Task Rejects_a_focus_read_from_a_context_replaced_before_typing_dispatches()
    {
        await using var world = await World.StartAsync();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var paused = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        world.PauseFocusOnce(entered, paused);
        var pending = world.Session.TypeTextAsync("replacement", true, OperationContext.Test, CancellationToken.None);
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
            await world.Session.ClearStateAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));
        }
        finally
        {
            paused.TrySetResult();
        }

        var error = await Assert.ThrowsAsync<EngineException>(() => pending.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Equal("NODE_STALE", error.Code);
        Assert.Empty(world.Pressed);
        Assert.Empty(world.Typed);
    }

    [Theory]
    [InlineData("cancelled", "CANCELLED")]
    [InlineData("past its deadline", "ACTION_MAY_HAVE_COMMITTED")]
    [InlineData("on a replaced context", "NODE_STALE")]
    public async Task Sends_no_key_of_a_character_press_when_its_CDP_session_opens(string ending, string code)
    {
        await using var world = await World.StartAsync();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var paused = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        world.PauseCdpSessionOnce(entered, paused);
        using var cancel = new CancellationTokenSource();
        var operation = OperationContext.Test with
        {
            Timeout = ending == "past its deadline" ? TimeSpan.FromMilliseconds(50) : null,
        };
        var pending = world.Session.PressAsync("é", operation, cancel.Token);
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
            if (ending == "cancelled")
            {
                await cancel.CancelAsync();
            }
            else if (ending == "on a replaced context")
            {
                await world.Session.ClearStateAsync(CancellationToken.None);
            }
            else
            {
                world.Clock.Advance(TimeSpan.FromSeconds(1));
            }
        }
        finally
        {
            paused.TrySetResult();
        }

        var error = await Assert.ThrowsAnyAsync<Exception>(() => pending);
        Assert.Equal(code, error is OperationCanceledException ? "CANCELLED" : ((EngineException)error).Code);
        await Task.Yield();
        Assert.Empty(world.Sent);
    }

    [Fact]
    public async Task Sends_a_character_press_as_CDP_key_events_once_its_session_opens_on_the_live_context()
    {
        await using var world = await World.StartAsync();
        await world.Session.PressAsync("é", OperationContext.Test, CancellationToken.None);
        Assert.Equal(["Input.dispatchKeyEvent keyDown é", "Input.dispatchKeyEvent keyUp é"], world.Sent);
        Assert.Empty(world.Pressed);
    }

    /// <summary>
    /// Partial: upstream's "guards deprecated keyboard input and removes credentials from browser.goto labels" also checks the
    /// <c>browser.goto</c> step labels, which the port records as written (the navigation label is #3727).
    /// </summary>
    [Fact]
    public async Task Partial_Guards_deprecated_keyboard_input()
    {
        var browser = new Browser(
            null,
            "web",
            "http://app.test/",
            Directory.GetCurrentDirectory(),
            TimeSpan.FromSeconds(30),
            TimeSpan.FromSeconds(5),
            () => CancellationToken.None,
            () => { },
            new SoftFailures()
        );
        var error = await Assert.ThrowsAsync<ConfigurationException>(() =>
            browser.Keyboard.TypeAsync(Secret.Create("token", "private"))
        );
        Assert.Equal("POLICY_DENIED", error.Code);
        Assert.Contains("browser.keyboard.type cannot take a secret", error.Message);
    }

    [Fact]
    public async Task Partial_Keeps_a_late_dialog_handler_failure_on_the_handle_that_registered_it()
    {
        List<Exception> openedReported = [];
        List<Exception> nextReported = [];
        var openedPending = new PendingErrors();
        var nextPending = new PendingErrors();

        var openedHandlers = new BackgroundHandlers(error =>
        {
            openedReported.Add(error);
            openedPending.Report(error);
        });
        var router = new DialogRouter(openedHandlers);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        router.Add(
            (DialogHandler)(
                async _ =>
                {
                    await release.Task;
                    throw new TestException("ASSERTION_FAILED", "old handler failed");
                }
            )
        );
        var pending = router.DispatchAsync(new FakeNativeDialog());

        release.SetResult();
        await pending;

        var error = Assert.Single(openedReported);
        Assert.Contains("old handler failed", error.Message, StringComparison.Ordinal);
        Assert.Empty(nextReported);
        Assert.True(openedPending.Waiting);
        Assert.False(nextPending.Waiting);
        var clean = await nextPending.StepAsync(OperationContext.Test, _ => Task.FromResult("clean"), true);
        Assert.Equal("clean", clean);
    }

    /// <summary>An ordinary context over a fake page, as upstream's mocked Playwright surface.</summary>
    private sealed class World : IAsyncDisposable
    {
        private TaskCompletionSource? _pauseFocus;
        private TaskCompletionSource? _pauseCdp;
        private (string Key, TaskCompletionSource Entered, TaskCompletionSource Paused)? _pausePress;
        private TaskCompletionSource? _focusEntered;
        private TaskCompletionSource? _cdpEntered;

        private World(FakeTimeProvider clock) => Clock = clock;

        public IEngineSession Session { get; private set; } = null!;

        public FakeTimeProvider Clock { get; }

        public List<string> Pressed { get; } = [];

        public List<string> Typed { get; } = [];

        public List<string> Sent { get; } = [];

        public static async Task<World> StartAsync()
        {
            var clock = new FakeTimeProvider();
            var world = new World(clock);
            var target = FakeTarget.Create("page");
            var (context, contextFake) = Fake<IBrowserContext>.New();
            var (keyboard, keyboardFake) = Fake<IKeyboard>.New();
            keyboardFake.Members["PressAsync"] = args => world.PressAsync((string)args[0]!);
            keyboardFake.Members["TypeAsync"] = args =>
            {
                world.Typed.Add((string)args[0]!);
                return Task.CompletedTask;
            };
            var (frame, frameFake) = Fake<IFrame>.New();
            frameFake.Members["EvaluateAsync"] = _ => world.FocusAsync();
            var (session, sessionFake) = Fake<ICDPSession>.New();
            sessionFake.Members["SendAsync"] = args =>
            {
                var parameters = (Dictionary<string, object>)args[1]!;
                world.Sent.Add($"{args[0]} {parameters["type"]} {parameters["key"]}");
                return Task.FromResult<System.Text.Json.JsonElement?>(null);
            };
            sessionFake.Members["DetachAsync"] = _ => Task.CompletedTask;
            contextFake.Members["NewCDPSessionAsync"] = _ => world.OpenCdpSessionAsync(session);
            contextFake.Members["get_Pages"] = _ => (IReadOnlyList<IPage>)[];
            contextFake.Members["NewPageAsync"] = _ => Task.FromResult(target.Page);
            contextFake.Members["AddInitScriptAsync"] = _ => Task.FromResult(FakeRemote.Registration);
            contextFake.Members["CloseAsync"] = _ => Task.CompletedTask;
            contextFake.Members["SetDefaultTimeout"] = _ => null;
            target.PageFake.Members["get_Context"] = _ => context;
            target.PageFake.Members["get_Keyboard"] = _ => keyboard;
            target.PageFake.Members["get_Frames"] = _ => (IReadOnlyList<IFrame>)[frame];
            var (browser, browserFake) = Fake<IBrowser>.New();
            browserFake.Members["NewContextAsync"] = _ => Task.FromResult(context);
            browserFake.Members["CloseAsync"] = _ => Task.CompletedTask;
            var engine = new WebEngine(
                new WebEngineOptions
                {
                    Viewport = new WebViewport(320, 200),
                    Connect = new WebConnectOptions { CdpEndpoint = _ => Task.FromResult<CdpTarget>("provisioned") },
                }
            )
            {
                CreatePlaywright = FakeRemote.Playwright,
                ConnectCdp = (_, _, _, _) => Task.FromResult(browser),
                RegisterCdpSelectors = (_, _, _) => Task.CompletedTask,
                Clock = clock,
            };
            var started = await engine.StartAsync(
                new EngineStartOptions { BaseUrl = "http://app.test/", ActionTimeout = TimeSpan.FromSeconds(1) },
                CancellationToken.None
            );
            world.Session = started;
            await started.OpenAsync("http://app.test/", CancellationToken.None);
            return world;
        }

        public void PauseFocusOnce(TaskCompletionSource entered, TaskCompletionSource paused)
        {
            _focusEntered = entered;
            _pauseFocus = paused;
        }

        public void PausePress(string key, TaskCompletionSource entered, TaskCompletionSource paused) =>
            _pausePress = (key, entered, paused);

        public void PauseCdpSessionOnce(TaskCompletionSource entered, TaskCompletionSource paused)
        {
            _cdpEntered = entered;
            _pauseCdp = paused;
        }

        private async Task<ICDPSession> OpenCdpSessionAsync(ICDPSession session)
        {
            if (_pauseCdp is { } paused)
            {
                _pauseCdp = null;
                _cdpEntered!.TrySetResult();
                await paused.Task;
            }

            return session;
        }

        public ValueTask DisposeAsync() => Session.DisposeAsync();

        private Task PressAsync(string key)
        {
            Pressed.Add(key);
            return _pausePress is { } pause && pause.Key == key
                ? PauseAsync(pause.Entered, pause.Paused)
                : Task.CompletedTask;
        }

        private async Task PauseAsync(TaskCompletionSource entered, TaskCompletionSource paused)
        {
            entered.TrySetResult();
            await paused.Task;
        }

        private async Task<bool> FocusAsync()
        {
            if (_pauseFocus is { } pause)
            {
                _pauseFocus = null;
                _focusEntered!.TrySetResult();
                await pause.Task;
            }

            return true;
        }
    }
}
