// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Reports;

namespace E2E.Tests.HandleSessionGuards;

/// <summary>
/// Upstream: packages/e2e/tests/unit/handle-session-guards.test.ts, <c>describe('HandleSession pending error events')</c>. The port reports an
/// <c>error</c> event to the <see cref="PendingErrors"/> its session shares (<see cref="EngineSessionOptions.Pending"/>), as its route does.
/// Partial: the cases that run a step an engine's <c>extend</c> builds (<c>step</c> of <c>EngineExtension</c>) cannot run on the session, which does
/// not run <c>Extend</c> yet (#3352): they run the same wait on <see cref="PendingErrors.StepAsync"/>, which is where upstream's session sends
/// them, and are named <c>Partial_</c>. Not ported for the same reason: <c>keeps a class-based extension's prototype getters when it wraps the
/// screen members</c>, <c>keeps app members and delivers a pending failure to a keyboard step</c> and <c>fails an engine's own steps too, the
/// context's and each screen's, before their body runs</c> (#3655).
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
    public async Task Partial_Settles_with_a_failure_handed_to_a_wait_that_ignores_its_signal_and_never_ends()
    {
        var pending = new PendingErrors();
        var forever = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var waiting = pending.StepAsync(Op, _ => forever.Task, verifies: true);
        var broke = new InvalidOperationException("unhandled confirm dialog: Leave?");
        pending.Report(broke);
        Assert.Same(broke, pending.Drain());
        // The settle took the failure meanwhile, so the step that ends later has none left to throw.
        forever.SetResult(true);
        Assert.True(await waiting);
    }

    [Fact]
    public async Task Partial_Keeps_ACTION_MAY_HAVE_COMMITTED_from_a_step_that_verifies_and_leaves_the_failure_handed_to_it_queued()
    {
        var committed = new EngineException(
            "ACTION_MAY_HAVE_COMMITTED",
            "submit timed out; its input may have reached the app",
            retryable: false
        );
        var broke = new InvalidOperationException("route handler broke");
        var pending = new PendingErrors();
        var thrown = await Assert.ThrowsAsync<EngineException>(() =>
            pending.StepAsync<bool>(
                Op,
                _ =>
                {
                    pending.Report(broke);
                    throw committed;
                },
                verifies: true
            )
        );
        Assert.Same(committed, thrown);
        Assert.Same(broke, pending.Drain());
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
    public async Task Partial_Leaves_it_pending_when_the_step_was_given_up_on_so_no_ignored_rejection_takes_it()
    {
        var broke = new InvalidOperationException("route handler broke");
        using var caller = new CancellationTokenSource();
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
            }
        );
        pending = shared;
        var failed = await Assert.ThrowsAsync<EngineException>(() =>
            session.App.ResetAsync(Op with { Signal = caller.Token })
        );
        Assert.Equal("ENGINE_FAILURE", failed.Code);
        Assert.Same(broke, await Assert.ThrowsAsync<InvalidOperationException>(() => session.SettleAsync(Op)));
        // A step an engine's extend builds, given up on before it runs.
        pending.Report(broke);
        using var abandoned = new CancellationTokenSource();
        await abandoned.CancelAsync();
        var page = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            pending.StepAsync<bool>(
                Op with
                {
                    Signal = abandoned.Token,
                },
                _ => throw new InvalidOperationException("page closed"),
                verifies: false
            )
        );
        Assert.Equal("route handler broke", page.Message);
    }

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
    public async Task Partial_Ends_an_engine_steps_wait_at_once_with_an_error_reported_under_it_and_fails_a_read_that_matched_as_it_arrived()
    {
        var pending = new PendingErrors();
        var started = DateTime.UtcNow;
        var waiting = pending.StepAsync<bool>(
            Op with
            {
                Timeout = TimeSpan.FromMinutes(1),
            },
            async call =>
            {
                await Task.Delay(60_000, call.Signal);
                return true;
            },
            verifies: true
        );
        await Task.Delay(10);
        pending.Report(new InvalidOperationException("unhandled confirm dialog: Later?"));
        var later = await Assert.ThrowsAsync<InvalidOperationException>(() => waiting);
        Assert.Equal("unhandled confirm dialog: Later?", later.Message);
        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(1));
        var matched = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            pending.StepAsync(
                Op,
                _ =>
                {
                    pending.Report(new InvalidOperationException("unhandled confirm dialog: During title read?"));
                    return Task.FromResult("Sign In");
                },
                verifies: true
            )
        );
        Assert.Contains("During title read?", matched.Message, StringComparison.Ordinal);
        // Each went to its step alone.
        Assert.Null(pending.Drain());
    }

    [Fact]
    public async Task Partial_Leaves_one_reported_while_an_engine_action_ran_to_the_next_step_so_the_action_still_answers()
    {
        var pending = new PendingErrors();
        var first = await pending.StepAsync(
            Op,
            async call =>
            {
                pending.Report(new InvalidOperationException("unhandled confirm dialog: Really?"));
                await Task.Delay(10, call.Signal);
                return false;
            },
            verifies: false
        );
        Assert.False(first);
        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            pending.StepAsync(Op, _ => Task.FromResult(false), verifies: false)
        );
        Assert.Equal("unhandled confirm dialog: Really?", thrown.Message);
    }

    [Fact]
    public async Task Partial_Fails_the_oldest_wait_running_with_an_error_reported_under_it_never_an_action_beside_it()
    {
        var pending = new PendingErrors();
        var released = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<bool> Wait() =>
            pending.StepAsync<bool>(
                Op with
                {
                    Timeout = TimeSpan.FromMinutes(1),
                },
                async call =>
                {
                    await Task.Delay(60_000, call.Signal);
                    return true;
                },
                verifies: true
            );
        var firstWait = Wait();
        var secondWait = Wait();
        var evaluating = pending.StepAsync(
            Op,
            async _ =>
            {
                await released.Task;
                return "done";
            },
            verifies: false
        );
        pending.Report(new InvalidOperationException("route handler broke"));
        Assert.Equal(
            "route handler broke",
            (await Assert.ThrowsAsync<InvalidOperationException>(() => firstWait)).Message
        );
        pending.Report(new InvalidOperationException("dialog handler broke"));
        Assert.Equal(
            "dialog handler broke",
            (await Assert.ThrowsAsync<InvalidOperationException>(() => secondWait)).Message
        );
        released.SetResult();
        Assert.Equal("done", await evaluating);
        Assert.Null(pending.Drain());
    }
}
