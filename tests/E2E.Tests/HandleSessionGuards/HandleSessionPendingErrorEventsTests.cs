// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Reports;

namespace E2E.Tests.HandleSessionGuards;

/// <summary>
/// Upstream: packages/e2e/tests/unit/handle-session-guards.test.ts, <c>describe('HandleSession pending error events')</c>. The port reports an
/// <c>error</c> event to the <see cref="PendingErrors"/> its session shares (<see cref="EngineSessionOptions.Pending"/>), as its route does.
/// The cases that run a step an engine's <c>extend</c> builds go through <see cref="EngineSessionHandle.Extend"/>, whose steps the session wraps
/// (upstream's <c>pendingFirst</c> and <c>withScreenSteps</c>). <c>Partial_</c>: the keyboard test runs the extension's keyboard hook, not
/// <c>screen.Keyboard</c> of a launched attempt, and reads <c>EngineExtension.App</c>, not <c>app.Members&lt;T&gt;()</c>. Not ported: <c>keeps a class-based extension's prototype getters when it wraps the
/// screen members</c>, since a C# extension is a record whose members are read as written, with no prototype getters to lose.
/// </summary>
public sealed class HandleSessionPendingErrorEventsTests
{
    private static readonly OperationContext Op = OperationContext.Test with { Timeout = TimeSpan.FromSeconds(1) };

    private static readonly Func<EngineCall, Task> Noop = _ => Task.CompletedTask;

    private static readonly EngineScreen Screen = new("tab-1", "Home", true, true);

    private static (ITargetSession Session, PendingErrors Pending) Failing(EngineSessionHandle members)
    {
        var pending = new PendingErrors();
        var session = EngineSessionFactory.CreateEngineSession(
            new EngineSessionOptions
            {
                Engine = members with { Dispose = _ => Task.CompletedTask },
                EngineName = "toy",
                TargetName = "toy",
                Pending = pending,
                ArtifactsDir = Path.Combine(Path.GetTempPath(), "e2e-pending-" + Guid.NewGuid().ToString("N")),
            }
        );
        return (session, pending);
    }

    private static EngineSnapshot Snapshot() =>
        new(
            new SemanticNode(new NodeRef("root", ""), Role: "document"),
            new ViewportSize { Width = 800, Height = 600 }
        );

    /// <summary>
    /// What a test hands an engine's <c>extend</c> where upstream passes <c>(_options, run) =&gt; (...args) =&gt; run(OP, ...args)</c>: each step
    /// runs its body over <see cref="Op"/>, or over <paramref name="signal"/> when the test gives the call up.
    /// </summary>
    private sealed class OpSteps(CancellationToken signal = default) : EngineStepFactory
    {
        private EngineCall Call() =>
            new(signal == default ? Op.Signal : signal, Op.Timeout ?? TimeSpan.FromSeconds(1), Op.Origin);

        public override Func<Task<TResult>> Step<TResult>(
            EngineStepOptions options,
            Func<EngineCall, Task<TResult>> run
        ) => () => run(Call());

        public override Func<T1, Task<TResult>> Step<T1, TResult>(
            EngineStepOptions options,
            Func<EngineCall, T1, Task<TResult>> run
        ) => first => run(Call(), first);

        public override Func<T1, T2, Task<TResult>> Step<T1, T2, TResult>(
            EngineStepOptions options,
            Func<EngineCall, T1, T2, Task<TResult>> run
        ) => (first, second) => run(Call(), first, second);
    }

    /// <summary>The session over a handle whose <c>extend</c> is <paramref name="extend"/>, and the extension it builds over <paramref name="steps"/>.</summary>
    private static (ITargetSession Session, PendingErrors Pending, EngineExtension Extension) Extended(
        Func<EngineStepFactory, EngineExtension> extend,
        EngineStepFactory? steps = null
    )
    {
        var (session, pending) = Failing(new EngineSessionHandle { Extend = (step, _) => extend(step) });
        return (session, pending, session.Extend(steps ?? new OpSteps(), ScreenFixture.Create())!);
    }

    [Fact]
    public async Task Fails_the_next_step_with_it_once_before_the_engine_sees_the_step()
    {
        var reset = new List<string>();
        var (session, pending) = Failing(
            new EngineSessionHandle
            {
                Reset = _ =>
                {
                    reset.Add("reset");
                    return Task.CompletedTask;
                },
            }
        );
        var unhandled = new EngineException("INVALID_STATE", "unhandled alert dialog: hello", retryable: false);
        pending.Report(unhandled);
        Assert.Same(unhandled, await Assert.ThrowsAsync<EngineException>(() => session.App.ResetAsync(Op)));
        Assert.Empty(reset);
        await session.App.ResetAsync(Op);
        Assert.Equal(["reset"], reset);
        await session.SettleAsync(Op);
    }

    [Fact]
    public async Task Fails_a_step_whose_call_failed_with_the_error_reported_while_it_ran_its_cause()
    {
        var refused = new TestException("INVALID_ARGUMENT", "route.fulfill has an invalid header name");
        PendingErrors? pending = null;
        var (session, shared) = Failing(
            new EngineSessionHandle
            {
                Navigate = (_, _) =>
                {
                    pending!.Report(refused);
                    throw new InvalidOperationException("page.goto: net::ERR_FAILED");
                },
            }
        );
        pending = shared;
        Assert.Same(refused, await Assert.ThrowsAsync<TestException>(() => session.App.OpenAsync("/", Op)));
        await session.SettleAsync(Op);
    }

    [Fact]
    public async Task Leaves_one_reported_while_a_step_succeeded_to_the_next_step()
    {
        var late = new TestException("ASSERTION_FAILED", "dialog handler expected another message");
        PendingErrors? pending = null;
        var (session, shared) = Failing(
            new EngineSessionHandle
            {
                Reset = _ =>
                {
                    pending!.Report(late);
                    return Task.CompletedTask;
                },
            }
        );
        pending = shared;
        await session.App.ResetAsync(Op);
        Assert.Same(late, await Assert.ThrowsAsync<TestException>(() => session.App.ResetAsync(Op)));
    }

    [Fact]
    public async Task Delivers_a_retryable_error_never_retryable_so_a_retry_loop_cannot_swallow_it()
    {
        var stale = new EngineException("NODE_STALE", "node n1 is stale; re-resolve", retryable: true);
        var listed = new List<string>();
        var (session, pending) = Failing(
            new EngineSessionHandle
            {
                Observe = (_, _) => Task.FromResult(Snapshot()),
                Screens = new EngineScreens
                {
                    List = _ =>
                    {
                        listed.Add("list");
                        return Task.FromResult<IReadOnlyList<EngineScreen>>([Screen]);
                    },
                    Focus = (_, _) => Task.CompletedTask,
                    Close = (_, _) => Task.CompletedTask,
                },
            }
        );
        pending.Report(stale);
        var thrown = await Assert.ThrowsAsync<EngineException>(() => session.Windows.ListAsync(Op));
        Assert.Equal("NODE_STALE", thrown.Code);
        Assert.Equal(stale.Message, thrown.Message);
        Assert.False(thrown.Retryable);
        Assert.Same(stale, thrown.InnerException);
        Assert.Empty(listed);
        await session.SettleAsync(Op);
    }

    [Fact]
    public async Task Leaves_it_to_the_settle_when_no_step_follows_which_throws_the_first_and_drops_its_cascade()
    {
        var flushed = new List<string>();
        var (session, pending) = Failing(
            new EngineSessionHandle
            {
                Flush = _ =>
                {
                    flushed.Add("flush");
                    return Task.CompletedTask;
                },
                Info = _ =>
                    Task.FromResult<IReadOnlyDictionary<string, string>>(
                        new Dictionary<string, string> { ["browser"] = "toy" }
                    ),
                Reset = Noop,
            }
        );
        pending.Report(new InvalidOperationException("first"));
        pending.Report(new InvalidOperationException("second"));
        // The flush is skipped: the failure is the verdict already.
        var settled = await Assert.ThrowsAsync<InvalidOperationException>(() => session.SettleAsync(Op));
        Assert.Equal("first", settled.Message);
        Assert.Empty(flushed);
        // Nothing of the cascade is left to fail what runs after the settle, such as an afterEach.
        await session.App.ResetAsync(Op);
        await session.SettleAsync(Op);
        Assert.Equal(["flush"], flushed);
    }

    [Fact]
    public async Task Flushes_again_once_a_step_threw_the_failure_so_a_handler_still_running_is_waited_for()
    {
        var flushed = new List<string>();
        var (session, pending) = Failing(
            new EngineSessionHandle
            {
                Flush = _ =>
                {
                    flushed.Add("flush");
                    return Task.CompletedTask;
                },
                Reset = Noop,
            }
        );
        pending.Report(new InvalidOperationException("route handler broke"));
        // The test caught it.
        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => session.App.ResetAsync(Op));
        Assert.Equal("route handler broke", thrown.Message);
        await session.SettleAsync(Op);
        Assert.Equal(["flush"], flushed);
    }

    [Fact]
    public async Task Settles_with_a_failure_handed_to_a_wait_that_ignores_its_signal_and_never_ends()
    {
        var forever = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var (session, pending, extension) = Extended(step => new EngineExtension
        {
            Context = new WaitContext(
                step.Step<bool>(new EngineStepOptions { Name = "context.waitForURL", Verifies = true }, _ =>
                    forever.Task
                )
            ),
        });
        _ = ((WaitContext)extension.Context!).Run();
        var broke = new InvalidOperationException("unhandled confirm dialog: Leave?");
        pending.Report(broke);
        Assert.Same(broke, await Assert.ThrowsAsync<InvalidOperationException>(() => session.SettleAsync(Op)));
        forever.SetResult(true);
    }

    private sealed record WaitContext(Func<Task<bool>> Run);

    [Fact]
    public async Task Keeps_ACTION_MAY_HAVE_COMMITTED_from_a_step_that_verifies_and_leaves_the_failure_handed_to_it_queued()
    {
        var committed = new EngineException(
            "ACTION_MAY_HAVE_COMMITTED",
            "submit timed out; its input may have reached the app",
            retryable: false
        );
        var broke = new InvalidOperationException("route handler broke");
        PendingErrors? pending = null;
        var (session, shared, extension) = Extended(step => new EngineExtension
        {
            Context = new WaitContext(
                step.Step<bool>(new EngineStepOptions { Name = "context.submitAndWait", Verifies = true }, _ =>
                {
                    pending!.Report(broke);
                    throw committed;
                })
            ),
        });
        pending = shared;
        Assert.Same(
            committed,
            await Assert.ThrowsAsync<EngineException>(() => ((WaitContext)extension.Context!).Run())
        );
        Assert.Same(broke, await Assert.ThrowsAsync<InvalidOperationException>(() => session.SettleAsync(Op)));
    }

    [Fact]
    public async Task Leaves_it_pending_through_the_harnesss_diagnostic_reads_which_still_answer()
    {
        var (session, pending) = Failing(
            new EngineSessionHandle
            {
                Observe = (_, _) => Task.FromResult(Snapshot()),
                Screens = new EngineScreens
                {
                    List = _ => Task.FromResult<IReadOnlyList<EngineScreen>>([Screen]),
                    Focus = (_, _) => Task.CompletedTask,
                    Close = (_, _) => Task.CompletedTask,
                },
                Artifacts = new EngineArtifacts
                {
                    Screenshot = (_, _) => Task.FromResult(Blob.FromBytes([1, 2, 3], "image/png")),
                    StartVideo = Noop,
                    StopVideo = _ => Task.FromResult<IReadOnlyList<VideoSegment>>([]),
                },
            }
        );
        var broke = new InvalidOperationException("dialog handler broke");
        pending.Report(broke);
        var diagnostic = OperationContext.DiagnosticCall(Op);
        Assert.NotNull(await session.ObserveAsync(diagnostic));
        Assert.EndsWith(
            "failure.png",
            await session.Artifacts.ScreenshotAsync("failure", diagnostic),
            StringComparison.Ordinal
        );
        Assert.Single(await session.Windows.ListAsync(diagnostic));
        await session.Artifacts.StartVideo!(diagnostic);
        Assert.Same(broke, await Assert.ThrowsAsync<InvalidOperationException>(() => session.SettleAsync(Op)));
    }

    [Fact]
    public async Task Never_puts_a_retryable_error_in_place_of_ACTION_MAY_HAVE_COMMITTED_so_the_locator_never_repeats_the_input()
    {
        var stale = new EngineException("NODE_STALE", "node n1 is stale; re-resolve", retryable: true);
        var committed = new EngineException(
            "ACTION_MAY_HAVE_COMMITTED",
            "tap timed out; its input may have reached the app",
            retryable: false
        );
        PendingErrors? pending = null;
        var (session, shared) = Failing(
            new EngineSessionHandle
            {
                Reset = _ =>
                {
                    pending!.Report(stale);
                    throw committed;
                },
            }
        );
        pending = shared;
        Assert.Same(committed, await Assert.ThrowsAsync<EngineException>(() => session.App.ResetAsync(Op)));
        Assert.Same(stale, await Assert.ThrowsAsync<EngineException>(() => session.SettleAsync(Op)));
    }

    [Fact]
    public async Task Leaves_it_pending_when_the_step_was_given_up_on_so_no_ignored_rejection_takes_it()
    {
        var broke = new InvalidOperationException("route handler broke");
        using var caller = new CancellationTokenSource();
        using var abandoned = new CancellationTokenSource();
        await abandoned.CancelAsync();
        PendingErrors? pending = null;
        var (session, shared) = Failing(
            new EngineSessionHandle
            {
                Reset = _ =>
                {
                    pending!.Report(broke);
                    caller.Cancel();
                    throw new InvalidOperationException("page closed");
                },
                Extend = (step, _) =>
                    new EngineExtension
                    {
                        Context = new Gadget(
                            Cookies: step.Step<bool>(new EngineStepOptions { Name = "context.cookies" }, _ =>
                            {
                                pending!.Report(broke);
                                throw new InvalidOperationException("page closed");
                            })
                        ),
                    },
            }
        );
        pending = shared;
        var failed = await Assert.ThrowsAsync<EngineException>(() =>
            session.App.ResetAsync(Op with { Signal = caller.Token })
        );
        Assert.Equal("ENGINE_FAILURE", failed.Code);
        Assert.Same(broke, await Assert.ThrowsAsync<InvalidOperationException>(() => session.SettleAsync(Op)));
        var cookies = ((Gadget)session.Extend(new OpSteps(abandoned.Token), ScreenFixture.Create())!.Context!).Cookies!;
        var page = await Assert.ThrowsAsync<InvalidOperationException>(() => cookies());
        Assert.Equal("page closed", page.Message);
        Assert.Same(broke, await Assert.ThrowsAsync<InvalidOperationException>(() => session.SettleAsync(Op)));
    }

    private sealed record Gadget(
        Func<Task<bool>>? Cookies = null,
        Func<Task<bool>>? WaitForUrl = null,
        Func<Task<string>>? ToHaveTitle = null,
        Func<Task<string>>? Evaluate = null
    );

    [Fact]
    public async Task Never_costs_a_video_a_stop_leaves_the_failure_which_throwPending_throws_once_the_recording_is_saved()
    {
        var stopped = new List<string>();
        var (session, pending) = Failing(
            new EngineSessionHandle
            {
                Artifacts = new EngineArtifacts
                {
                    Screenshot = (_, _) => Task.FromResult(Blob.FromBytes([1, 2, 3], "image/png")),
                    StartVideo = Noop,
                    StopVideo = _ =>
                    {
                        stopped.Add("stop");
                        return Task.FromResult<IReadOnlyList<VideoSegment>>([]);
                    },
                },
            }
        );
        pending.Report(new InvalidOperationException("handler broke"));
        Assert.Empty(await session.Artifacts.StopVideo!(Op));
        Assert.Equal(["stop"], stopped);
        Assert.Equal("handler broke", Assert.Throws<InvalidOperationException>(session.ThrowPending).Message);
        session.ThrowPending();
        Assert.EndsWith("after.png", await session.Artifacts.ScreenshotAsync("after", Op), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Ends_an_engine_steps_wait_at_once_with_an_error_reported_under_it_and_fails_a_read_that_matched_as_it_arrived()
    {
        PendingErrors? pending = null;
        var (session, shared, extension) = Extended(step => new EngineExtension
        {
            Context = new Gadget(
                WaitForUrl: step.Step<bool>(
                    new EngineStepOptions { Name = "context.waitForURL", Verifies = true },
                    async call =>
                    {
                        await Task.Delay(60_000, call.Signal);
                        return true;
                    }
                ),
                ToHaveTitle: step.Step<string>(
                    new EngineStepOptions { Name = "context.toHaveTitle", Assertion = true },
                    _ =>
                    {
                        pending!.Report(new InvalidOperationException("unhandled confirm dialog: During title read?"));
                        return Task.FromResult("Sign In");
                    }
                )
            ),
        });
        pending = shared;
        var context = (Gadget)extension.Context!;
        var started = DateTime.UtcNow;
        var waiting = context.WaitForUrl!();
        await Task.Delay(10);
        pending.Report(new InvalidOperationException("unhandled confirm dialog: Later?"));
        var later = await Assert.ThrowsAsync<InvalidOperationException>(() => waiting);
        Assert.Equal("unhandled confirm dialog: Later?", later.Message);
        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(1));
        var matched = await Assert.ThrowsAsync<InvalidOperationException>(() => context.ToHaveTitle!());
        Assert.Contains("During title read?", matched.Message, StringComparison.Ordinal);
        // Each went to its step alone.
        await session.SettleAsync(Op);
    }

    [Fact]
    public async Task Leaves_one_reported_while_an_engine_action_ran_to_the_next_step_so_the_action_still_answers()
    {
        PendingErrors? pending = null;
        var report = true;
        var (_, shared, extension) = Extended(step => new EngineExtension
        {
            Context = new Gadget(
                Cookies: step.Step<bool>(new EngineStepOptions { Name = "context.evaluate" }, async call =>
                {
                    if (report)
                    {
                        pending!.Report(new InvalidOperationException("unhandled confirm dialog: Really?"));
                    }

                    await Task.Delay(10, call.Signal);
                    return false;
                })
            ),
        });
        pending = shared;
        var evaluate = ((Gadget)extension.Context!).Cookies!;
        Assert.False(await evaluate());
        report = false;
        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => evaluate());
        Assert.Equal("unhandled confirm dialog: Really?", thrown.Message);
    }

    [Fact]
    public async Task Fails_the_oldest_wait_running_with_an_error_reported_under_it_never_an_action_beside_it()
    {
        var released = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var (session, pending, extension) = Extended(step => new EngineExtension
        {
            Context = new Gadget(
                WaitForUrl: step.Step<bool>(
                    new EngineStepOptions { Name = "context.waitForURL", Verifies = true },
                    async call =>
                    {
                        await Task.Delay(60_000, call.Signal);
                        return true;
                    }
                ),
                Evaluate: step.Step<string>(new EngineStepOptions { Name = "context.evaluate" }, async _ =>
                {
                    await released.Task;
                    return "done";
                })
            ),
        });
        var context = (Gadget)extension.Context!;
        var first = context.WaitForUrl!();
        var second = context.WaitForUrl!();
        var evaluating = context.Evaluate!();
        pending.Report(new InvalidOperationException("route handler broke"));
        Assert.Equal("route handler broke", (await Assert.ThrowsAsync<InvalidOperationException>(() => first)).Message);
        pending.Report(new InvalidOperationException("dialog handler broke"));
        Assert.Equal(
            "dialog handler broke",
            (await Assert.ThrowsAsync<InvalidOperationException>(() => second)).Message
        );
        released.SetResult();
        Assert.Equal("done", await evaluating);
        await session.SettleAsync(Op);
    }

    [Fact]
    public async Task Fails_an_engines_own_steps_too_the_contexts_and_each_screens_before_their_body_runs()
    {
        var ran = new List<string>();
        var (_, pending, extension) = Extended(step => new EngineExtension
        {
            Context = new Gadget(Cookies: step.Step<bool>(new EngineStepOptions { Name = "context.cookies" }, _ =>
                {
                    ran.Add("cookies");
                    return Task.FromResult(true);
                })),
            Screen = (_, _, screenStep) =>
                new Gadget(Evaluate: screenStep.Step<string>(new EngineStepOptions { Name = "screen.evaluate" }, _ =>
                    {
                        ran.Add("evaluate");
                        return Task.FromResult("done");
                    })),
        });
        var cookies = ((Gadget)extension.Context!).Cookies!;
        var evaluate = ((Gadget)extension.Screen!(ScreenFixture.Create(), Screen, new OpSteps())).Evaluate!;
        pending.Report(new InvalidOperationException("route handler broke"));
        Assert.Equal(
            "route handler broke",
            (await Assert.ThrowsAsync<InvalidOperationException>(() => cookies())).Message
        );
        pending.Report(new InvalidOperationException("dialog handler broke"));
        Assert.Equal(
            "dialog handler broke",
            (await Assert.ThrowsAsync<InvalidOperationException>(() => evaluate())).Message
        );
        Assert.Empty(ran);
        await cookies();
        await evaluate();
        Assert.Equal(["cookies", "evaluate"], ran);
    }

    [Fact]
    public async Task Partial_Keeps_app_members_and_delivers_a_pending_failure_to_a_keyboard_step()
    {
        var app = new { Build = "debug" };
        var (_, pending, extension) = Extended(_ => new EngineExtension
        {
            App = app,
            Keyboard = (core, _, step) =>
                new PressedKeyboard(
                    core,
                    step.Step<string, bool>(new EngineStepOptions { Name = "screen.keyboard.press" }, (_, _) =>
                        Task.FromResult(true)
                    )
                ),
        });
        Assert.Same(app, extension.App);
        var keyboard = extension.Keyboard!(ScreenFixture.Create().Keyboard, Screen, new OpSteps());
        pending.Report(new InvalidOperationException("handler broke"));
        Assert.Equal(
            "handler broke",
            (await Assert.ThrowsAsync<InvalidOperationException>(() => keyboard.PressAsync("Enter"))).Message
        );
        await keyboard.PressAsync("Enter");
    }

    private sealed class PressedKeyboard(E2E.Keyboard core, Func<string, Task<bool>> press) : E2E.Keyboard(core)
    {
        public override Task PressAsync(
            string key,
            ActionOptions? options = null,
            CancellationToken cancellationToken = default
        ) => press(key);
    }
}
