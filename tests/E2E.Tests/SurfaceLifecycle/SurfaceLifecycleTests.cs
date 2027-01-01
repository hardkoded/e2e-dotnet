// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using E2E.Engine;
using E2E.Tests.AttemptSession;
using E2E.Tests.Dialogs;
using Microsoft.Extensions.Time.Testing;
using Microsoft.Playwright;

namespace E2E.Tests.SurfaceLifecycle;

/// <summary>
/// Tests of <c>surface-lifecycle.test.ts</c>: the origin-scoping test, the typing and character-press checkpoint tests, the
/// late handler failure test, the lifecycle queue tests, the late-page retirement tests, the saved-video segment test and the
/// keyboard and <c>screen.navigate</c> label guard (an ordinary context over fake pages, as upstream's mocked Playwright surface).
/// Not ported: "opens no session for an attempt the runner gave up on while its basic-auth password resolved" (its origin-scoped
/// credential assertion needs a mocked Playwright surface). Partial: the port has no <c>init</c>; the engine refuses at
/// <c>StartAsync</c>, which has the app's base URL where upstream's <c>init</c> has <c>app.origin</c>. Partial: the
/// "keeps a late %s failure on the handle that registered it" test, its <c>dialog</c> case only (the <c>route</c> case needs a
/// route handler over a fake browser).
/// </summary>
public sealed class SurfaceLifecycleTests
{
    private const string BaseUrl = "http://app.test/";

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
                new WebEngineAdapter(options).StartAsync(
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

    [Fact]
    [SlopwatchSuppress(
        "SW004",
        "The pause proves a queued reopen has not run while the held close still owns the turn"
    )]
    public async Task Keeps_the_close_in_turn_through_video_finalization_even_when_the_caller_times_out()
    {
        await using var world = await SurfaceLifecycleWorld.StartAsync();
        var video = new HeldVideo();
        WebEngineAdapter.SetVideo(world.Session, video);
        await world.Session.OpenAsync(BaseUrl, OperationContext.Test, CancellationToken.None);
        Assert.Single(WebEngineAdapter.TabsOf(world.Session).Open);

        var closing = world.Session.CloseAppAsync(
            OperationContext.Test with
            {
                Timeout = TimeSpan.FromMilliseconds(10),
            },
            CancellationToken.None
        );
        await video.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        world.Clock.Advance(TimeSpan.FromMilliseconds(20));
        var error = await Assert.ThrowsAsync<EngineException>(() => closing);
        Assert.Equal("OPERATION_TIMEOUT", error.Code);
        Assert.Equal(1, video.ClosingCalls);
        Assert.Empty(WebEngineAdapter.TabsOf(world.Session).Open);

        var reopened = world.Session.OpenAsync(BaseUrl, OperationContext.Test, CancellationToken.None);
        await Task.Delay(50);
        Assert.Empty(WebEngineAdapter.TabsOf(world.Session).Open);
        video.Release();
        await reopened;
        var tab = Assert.Single(WebEngineAdapter.TabsOf(world.Session).Open);
        Assert.Same(tab.Page, WebEngineAdapter.SurfaceOf(world.Session)!.Page());
    }

    /// <summary>
    /// The port's storage write takes bytes (there is no asynchronous blob read at the engine boundary), so the async step of
    /// <c>storage.set</c> that holds the turn is the candidate context's storage state setup.
    /// </summary>
    [Fact]
    [SlopwatchSuppress("SW004", "The pause proves a queued close has not run while the storage write owns the turn")]
    public async Task Holds_the_lifecycle_queue_while_storage_set_reads_its_blob()
    {
        await using var world = await SurfaceLifecycleWorld.StartAsync();
        await world.Session.OpenAsync(BaseUrl, OperationContext.Test, CancellationToken.None);
        Assert.Single(WebEngineAdapter.TabsOf(world.Session).Open);

        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        world.OnNewContext = candidate =>
            candidate.SetStorageState = async () =>
            {
                entered.TrySetResult();
                await release.Task;
                throw new PlaywrightException("invalid");
            };
        var restoring = world.Session.RestoreStateAsync(StorageData(), OperationContext.Test, CancellationToken.None);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var closing = world.Session.CloseAppAsync(OperationContext.Test, CancellationToken.None);
        await Task.Delay(50);
        Assert.Single(WebEngineAdapter.TabsOf(world.Session).Open);
        release.SetResult();
        var error = await Assert.ThrowsAsync<ConfigurationException>(() => restoring);
        Assert.Equal("SESSION_INVALID", error.Code);
        await closing;
        Assert.Empty(WebEngineAdapter.TabsOf(world.Session).Open);
    }

    [Theory]
    [InlineData("first timeout")]
    [InlineData("background timeout")]
    [InlineData("background close")]
    public async Task Retires_a_late_page_after(string scenario)
    {
        await using var world = await SurfaceLifecycleWorld.StartAsync();
        if (scenario != "first timeout")
        {
            await world.Session.OpenAsync(BaseUrl, OperationContext.Test, CancellationToken.None);
        }

        var (entered, release) = world.PauseNextNewPage();
        var budget = OperationContext.Test with
        {
            Timeout = TimeSpan.FromMilliseconds(scenario == "background close" ? 1_000 : 30),
        };
        Task opening =
            scenario == "first timeout"
                ? world.Session.OpenAsync(BaseUrl, budget, CancellationToken.None)
                : AwaitScreenAsync(world.Session.OpenScreenAsync(budget, CancellationToken.None));
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var rejected = Assert.ThrowsAnyAsync<Exception>(() => opening);
        if (scenario == "background close")
        {
            await world.Session.CloseAppAsync(OperationContext.Test, CancellationToken.None);
        }
        else
        {
            world.Clock.Advance(TimeSpan.FromMilliseconds(40));
            await rejected;
        }

        release.SetResult();
        await rejected;
        var pages = scenario == "first timeout" ? 1 : 2;
        await WaitForAsync(() => world.Pages.Count == pages && world.Pages[^1].Closed);
        Assert.Equal(scenario == "background timeout" ? 1 : 0, WebEngineAdapter.TabsOf(world.Session).Open.Count);
        await world.Session.OpenAsync(BaseUrl, OperationContext.Test, CancellationToken.None);
        Assert.Single(WebEngineAdapter.TabsOf(world.Session).Open);
    }

    [Fact]
    public async Task Opens_the_app_on_its_own_budget_when_it_joins_a_page_that_an_earlier_call_gave_up_on()
    {
        await using var world = await SurfaceLifecycleWorld.StartAsync();
        var (entered, release) = world.PauseNextNewPage();
        var opening = world.Session.OpenAsync(
            BaseUrl,
            OperationContext.Test with
            {
                Timeout = TimeSpan.FromMilliseconds(30),
            },
            CancellationToken.None
        );
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var rejected = Assert.ThrowsAsync<EngineException>(() => opening);
        world.Clock.Advance(TimeSpan.FromMilliseconds(40));
        Assert.Equal(EngineErrorCodes.OperationTimeout, (await rejected).Code);
        // Not through app.open, which waits its turn: this call joins the page still being opened.
        var reopened = WebEngineAdapter.EnsurePageAsync(world.Session);
        release.SetResult();
        await reopened;
        Assert.Single(WebEngineAdapter.TabsOf(world.Session).Open);
    }

    [Fact]
    public async Task Collects_saved_video_segments_after_ordinary_context_replacement_fails()
    {
        await using var world = await SurfaceLifecycleWorld.StartAsync(artifacts: true);
        await world.Session.StartVideoAsync(OperationContext.Test, CancellationToken.None);
        await world.Session.OpenAsync("https://example.test/", OperationContext.Test, CancellationToken.None);
        world.FailNextNewContext(new PlaywrightException("replacement failed"));
        var reset = await Assert.ThrowsAsync<PlaywrightException>(() =>
            world.Session.ClearStateAsync(OperationContext.Test, CancellationToken.None)
        );
        Assert.Contains("replacement failed", reset.Message, StringComparison.Ordinal);
        var videos = await world.Session.StopVideoAsync(OperationContext.Test, CancellationToken.None);
        var video = Assert.IsType<VideoFile>(Assert.Single(videos));
        Assert.Equal("video.webm", Path.GetFileName(video.Data.SourceFile));
        Assert.Equal("recording", Encoding.UTF8.GetString(await video.Data.ToArrayAsync()));
        Assert.Equal("recording", File.ReadAllText(video.Data.SourceFile!));
        var again = await Assert.ThrowsAsync<PlaywrightException>(() =>
            world.Session.OpenAsync("https://example.test/", OperationContext.Test, CancellationToken.None)
        );
        Assert.Contains("replacement failed", again.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Holds_an_offline_toggle_for_the_context_a_storage_restore_publishes()
    {
        await using var world = await SurfaceLifecycleWorld.StartAsync();
        var video = new HeldVideo();
        WebEngineAdapter.SetVideo(world.Session, video);
        SurfaceLifecycleWorld.ContextModel? candidate = null;
        world.OnNewContext = context => candidate = context;
        var restoring = world.Session.RestoreStateAsync(StorageData(), OperationContext.Test, CancellationToken.None);
        await video.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var offline = ((IBrowserSession)world.Session).SetOfflineAsync(true, CancellationToken.None);
        Assert.False(offline.IsCompleted);
        Assert.Empty(world.InitialContext.OfflineCalls);
        video.Release();
        await restoring;
        await offline;
        candidate = Assert.IsType<SurfaceLifecycleWorld.ContextModel>(candidate);
        Assert.Empty(world.InitialContext.OfflineCalls);
        Assert.NotEmpty(candidate.OfflineCalls);
        Assert.All(candidate.OfflineCalls, Assert.True);
    }

    /// <summary>Upstream's "guards keyboard input and removes credentials from screen.navigate labels".</summary>
    [Fact]
    public async Task Guards_keyboard_input_and_removes_credentials_from_screen_navigate_labels()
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

        await using var session = await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                EngineHandle = LabelEngine(),
                BaseUrl = "https://example.test",
                TestTitle = "surface labels",
                CacheEnabled = false,
            }
        );
        var refused = await Assert.ThrowsAsync<ConfigurationException>(() =>
            session.Screen.Keyboard.TypeAsync(Secret.Create("token", "private"))
        );
        Assert.Equal("POLICY_DENIED", refused.Code);
        Assert.Contains("screen.keyboard.type cannot take a secret", refused.Message);
        await session.Screen.NavigateAsync("https://user:pw@example.test/verify?token=private#test");
        await session.Screen.NavigateAsync("/@oskar");
        Assert.Equal(["https://example.test/verify", "/@oskar"], session.StepRecords.Select(step => step.Label));
    }

    private static EngineHandle LabelEngine() =>
        EngineManifest.DefineEngine(
            new EngineSpec
            {
                AppIdentity = (_, _) => "test-app",
                Name = "fake",
                Version = "1",
                Platform = "fake",
                Observe = (context, options) =>
                    Task.FromResult(EngineHandleWrap.SnapshotOf(new Observation { Route = "/", Roots = [] })),
                Session = new EngineSessionSpec { Open = (url, context) => Task.CompletedTask },
            }
        );

    private static EngineStorageData StorageData() =>
        new(
            Blob.FromBytes(
                Encoding.UTF8.GetBytes(
                    """{"format":"playwright-storage-state","version":2,"state":{"cookies":[],"origins":[]}}"""
                )
            )
        );

    private static async Task AwaitScreenAsync(Task<EngineScreen> opening)
    {
        _ = await opening;
    }

    [SlopwatchSuppress("SW004", "Polls for the late page's close after its held creation is released")]
    private static async Task WaitForAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition() && DateTime.UtcNow < deadline)
        {
            await Task.Delay(10);
        }

        Assert.True(condition());
    }

    private sealed class HeldVideo : IAttemptVideo
    {
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int ClosingCalls { get; private set; }

        public bool IsArmed => true;

        public Task ArmAsync(IPage? page, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task PageOpenedAsync(IPage page) => Task.CompletedTask;

        public Task PageClosingAsync()
        {
            ClosingCalls++;
            Entered.TrySetResult();
            return _release.Task;
        }

        public Task PageClosedAsync() => Task.CompletedTask;

        public Task<IReadOnlyList<VideoSegment>> StopAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<VideoSegment>>([]);

        public Task AbandonAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public void Release() => _release.TrySetResult();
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
            frameFake.Members["get_Page"] = _ => target.Page;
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
            var engine = new WebEngineAdapter(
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
