// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.CompilerServices;
using E2E.Internal;

namespace E2E.Tests.GuestSteps;

/// <summary>Upstream: packages/e2e/tests/unit/guest-steps.test.ts, describe('what an attempt offers the hosts and sessions a test opens').</summary>
public sealed class WhatAnAttemptOffersTheHostsAndSessionsATestOpensTests : IDisposable
{
    private static readonly string Root = Path.GetFullPath("/projects/shop");

    private readonly string _dir = Directory.CreateTempSubdirectory("e2e-guests-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private (StepRecorder Steps, AttemptGuestSessions Guests) Attempt(
        IArtifactSink? artifacts = null,
        TimeSpan? cleanup = null,
        Keep? keep = null
    )
    {
        var steps = new StepRecorder("test-attempt", new StepRecorderOptions { ProjectRoot = Root });
        var sink = artifacts ?? new Sink(_dir);
        return (
            steps,
            new AttemptGuestSessions(
                steps,
                () => sink,
                new AttemptGuestOptions
                {
                    Keep = keep,
                    VideoPrefix = "",
                    CleanupTimeout = cleanup ?? TimeSpan.FromSeconds(1),
                }
            )
        );
    }

    private sealed class Sink(string dir) : IArtifactSink
    {
        public string Dir { get; } = dir;

        public string Register(
            E2E.Reports.ArtifactKind kind,
            string relativePath,
            ArtifactRegistration? registration = null
        ) => "artifact";

        public string Link(string url, ArtifactLink link) => "artifact";
    }

    private sealed class RecordingSink(string dir) : IArtifactSink
    {
        public List<(
            E2E.Reports.ArtifactKind Kind,
            string RelativePath,
            string? Actor,
            string? StepId
        )> Registered { get; } = [];

        public string Dir { get; } = dir;

        public string Register(
            E2E.Reports.ArtifactKind kind,
            string relativePath,
            ArtifactRegistration? registration = null
        )
        {
            Registered.Add((kind, relativePath, registration?.Actor, registration?.StepId));
            return "test-attempt:artifact:"
                + (Registered.Count - 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        public string Link(string url, ArtifactLink link) => "artifact";
    }

    /// <summary>A session, and what the attempt did to it.</summary>
    private sealed class FakeSession(bool busy = false) : IGuestSession
    {
        public int Closed;
        public int Abandoned;
        public Exception? CloseFailure { get; init; }
        public Func<Task>? CloseWith { get; init; }

        public string Root => GuestRoot;

        public bool Busy() => busy && Volatile.Read(ref Closed) == 0;

        public Exception? AbandonRunning()
        {
            Interlocked.Increment(ref Abandoned);
            return null;
        }

        public Task CloseAsync()
        {
            Interlocked.Increment(ref Closed);
            return CloseWith is not null ? CloseWith()
                : CloseFailure is null ? Task.CompletedTask
                : Task.FromException(CloseFailure);
        }

        private static string GuestRoot => Path.GetFullPath("/projects/shop");
    }

    private sealed class FakeHost : IGuestHost
    {
        public int Closed;
        public int Released;
        public Exception? CloseFailure { get; init; }
        public Func<Task>? CloseWith { get; init; }

        public Task CloseAsync()
        {
            Interlocked.Increment(ref Closed);
            return CloseWith is not null ? CloseWith()
                : CloseFailure is null ? Task.CompletedTask
                : Task.FromException(CloseFailure);
        }

        public void Release() => Interlocked.Increment(ref Released);
    }

    [Fact]
    public async Task Closes_the_sessions_and_hosts_the_test_opened_once_each_and_releases_a_host_only_at_the_attempts_own_end()
    {
        var (_, guests) = Attempt();
        var idle = new FakeSession();
        var running = new FakeSession(busy: true);
        var host = new FakeHost();
        guests.Offer.Session().Take(idle);
        guests.Offer.Session().Take(running);
        guests.Offer.Host().Take(host);

        // The body is over: only the session a step still runs on is closed before teardown.
        await guests.QuiesceAsync();
        Assert.Equal([0, 1, 0, 0], [idle.Closed, running.Closed, host.Closed, host.Released]);

        Assert.Empty(await guests.SettleAsync(AttemptStatus.Passed));
        Assert.Equal([1, 1, 1, 0], [idle.Closed, running.Closed, host.Closed, host.Released]);

        // The host's secrets stay shared until the attempt's artifacts have settled.
        guests.Release();
        Assert.Equal(1, host.Released);
    }

    [Fact]
    public async Task Keeps_each_failure_a_close_found_with_its_own_code_when_the_close_throws_them_as_one_AggregateError()
    {
        var (_, guests) = Attempt();
        var stuck = new EngineException("CLEANUP_TIMEOUT", "the browser did not close");
        var lost = new TestException("ACTION_FAILED", "the video was not written");
        guests
            .Offer.Session()
            .Take(new FakeSession { CloseFailure = new AggregateException("closing the session failed", stuck, lost) });
        guests.Offer.Host().Take(new FakeHost { CloseFailure = new InvalidOperationException("the engine crashed") });

        var errors = await guests.SettleAsync(AttemptStatus.Passed);

        Assert.Equal(
            [
                ("CLEANUP_TIMEOUT", "the browser did not close"),
                ("ACTION_FAILED", "the video was not written"),
                ("ERROR", "the engine crashed"),
            ],
            errors.Select(error => (error is E2EException coded ? coded.Code : "ERROR", error.Message))
        );
    }

    [Fact]
    public async Task Fails_the_test_for_an_opening_the_body_left_in_flight_and_expects_the_rejection_of_the_opening_it_cancels()
    {
        var (_, guests) = Attempt();
        var opening = guests.Offer.Session();
        var launching = guests.Offer.Host();

        var errors = await guests.AbandonRunningAsync();

        Assert.Equal(2, errors.Count);
        Assert.All(errors, error => Assert.Equal("STEP_NOT_AWAITED", ((E2EException)error).Code));
        Assert.Contains("host.NewSessionAsync()", errors[0].Message, StringComparison.Ordinal);
        Assert.Contains("launch()", errors[1].Message, StringComparison.Ordinal);
        Assert.Equal([true, true], [opening.Signal.IsCancellationRequested, launching.Signal.IsCancellationRequested]);
        var cancelled = new InvalidOperationException("opening the e2e session was cancelled");
        guests.Offer.GaveUp(cancelled);
        Assert.True(AbandonedWork.IsRejection(cancelled));
    }

    // .NET-only: an opening nobody awaited reports its rejection when its task is collected, which the body's end forces.
    [Fact]
    public async Task Fails_the_test_with_an_opening_rejection_nobody_met_and_not_with_one_the_caller_caught()
    {
        var (_, guests) = Attempt();
        var unmet = new InvalidOperationException("the context did not start");
        UnawaitedOpening(guests, unmet);

        var met = new InvalidOperationException("the browser did not start");
        var metOpening = guests.Offer.Session(new MadeGuest("alice", "alice"));
        var metTask = new TaskCompletionSource();
        metOpening.Wait(metTask.Task);
        guests.Offer.OpeningFailed(met);
        metTask.SetException(met);
        metOpening.Release();
        Assert.Same(met, await Assert.ThrowsAsync<InvalidOperationException>(async () => await metTask.Task));

        var errors = await guests.AbandonRunningAsync();

        Assert.Single(errors);
        Assert.Same(unmet, errors[0]);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void UnawaitedOpening(AttemptGuestSessions guests, Exception cause)
    {
        var seat = guests.Offer.Session(new MadeGuest("late", "late"));
        var opening = new TaskCompletionSource();
        seat.Wait(opening.Task);
        guests.Offer.OpeningFailed(cause);
        opening.SetException(cause);
        seat.Release();
    }

    [Fact]
    public async Task Cancels_an_opening_still_in_flight_when_the_body_ends_and_takes_nothing_once_the_attempt_settles()
    {
        var (_, guests) = Attempt();
        var inFlight = guests.Offer.Session();
        Assert.False(inFlight.Signal.IsCancellationRequested);
        await guests.QuiesceAsync();
        Assert.True(inFlight.Signal.IsCancellationRequested);

        // Opened in the end after all: nobody takes it, so it is its opener's to close.
        Assert.Null(inFlight.Take(new FakeSession()));

        // A teardown hook may still open one, until the attempt settles.
        var inTeardown = new FakeSession();
        Assert.NotNull(guests.Offer.Session().Take(inTeardown));
        await guests.SettleAsync(AttemptStatus.Passed);
        Assert.Equal(1, inTeardown.Closed);
        var late = guests.Offer.Host();
        Assert.True(late.Signal.IsCancellationRequested);
        Assert.False(late.Take(new FakeHost()));
    }

    [Fact]
    public async Task Tells_a_session_opened_under_a_name_under_that_name_and_leaves_the_launch_N_count_to_the_others()
    {
        var (steps, guests) = Attempt();
        var named = guests.Offer.Session(new MadeGuest("reviewer", "reviewer")).Take(new FakeSession())!;
        var launched = guests.Offer.Session().Take(new FakeSession())!;
        await new StepRecorder("reviewer-attempt", new StepRecorderOptions { Mirror = named.Progress }).RunAsync(
            StepKind.App,
            "app.open",
            "/r",
            () => Task.CompletedTask
        );
        await new StepRecorder("launch-attempt", new StepRecorderOptions { Mirror = launched.Progress }).RunAsync(
            StepKind.App,
            "app.open",
            "/l",
            () => Task.CompletedTask
        );

        Assert.Equal([("reviewer", "/r"), ("launch-1", "/l")], steps.All().Select(step => (step.Actor, step.Label)));
    }

    [Fact]
    public async Task Says_where_a_sessions_step_stands_in_the_tests_record_and_lets_its_checks_confirm_what_came_before()
    {
        var (steps, guests) = Attempt();
        var guest = guests.Offer.Session(new MadeGuest("reviewer", "reviewer")).Take(new FakeSession())!;
        var theirs = new StepRecorder("reviewer-attempt", new StepRecorderOptions { Mirror = guest.Progress });
        await steps.RunAsync(StepKind.App, "app.open", "/", () => Task.CompletedTask);
        await theirs.RunAsync(StepKind.Agent, "agent.act", "post a note", () => Task.CompletedTask);
        await steps.RunAsync(StepKind.Locator, "locator.tap", "Send", () => Task.CompletedTask);
        await theirs.RunAsync(
            StepKind.Assertion,
            "expect.toBeVisible",
            "note",
            () => Task.CompletedTask,
            new StepRunOptions { Verifies = true }
        );

        Assert.Equal([1, 3, null], new[] { guest.Placed(0), guest.Placed(1), guest.Placed(2) });
        Assert.Equal(-1, steps.LastVerifiedStepIndex);
        guest.Verified(theirs.LastVerifiedStepIndex);
        // The check is the session's second step and the test's fourth: everything before it is confirmed.
        Assert.Equal(3, steps.LastVerifiedStepIndex);
        guest.Verified(7);
        Assert.Equal(3, steps.LastVerifiedStepIndex);
    }

    [Fact]
    public async Task Waits_for_an_opening_it_cancelled_until_that_has_closed_what_it_opened()
    {
        var (_, guests) = Attempt();
        var seat = guests.Offer.Session(new MadeGuest("late", "late"));
        var opening = new TaskCompletionSource();
        seat.Wait(opening.Task);
        var settling = guests.SettleAsync(AttemptStatus.Passed);
        await Task.Delay(30);

        Assert.Equal([true, false], [seat.Signal.IsCancellationRequested, settling.IsCompleted]);

        // The opening rejects as cancelled once its own cleanup is over: only then is the attempt's.
        opening.SetException(new InvalidOperationException("opening the e2e session was cancelled"));
        Assert.Empty(await settling);
    }

    [Fact]
    public async Task Gives_a_cancelled_opening_the_cleanup_budget_and_names_the_call_that_outlasts_it()
    {
        var (_, guests) = Attempt(cleanup: TimeSpan.FromMilliseconds(20));
        guests.Offer.Session(new MadeGuest("late", "late")).Wait(new TaskCompletionSource().Task);
        guests.Offer.Host().Wait(new TaskCompletionSource().Task);

        // An opening that ended in time is not waited for again.
        guests.Offer.Session().Wait(Task.CompletedTask);

        var errors = await guests.SettleAsync(AttemptStatus.Passed);

        Assert.Equal(
            [
                (
                    "CLEANUP_TIMEOUT",
                    "context.CreateAsync() was cancelled when the test ended, and did not finish closing what it had opened"
                ),
                (
                    "CLEANUP_TIMEOUT",
                    "launch() was cancelled when the test ended, and did not finish closing what it had opened"
                ),
            ],
            errors.Select(error => (((E2EException)error).Code, error.Message))
        );
    }

    [Fact]
    public async Task Names_what_did_not_close_in_time_by_the_call_that_opened_it()
    {
        var (_, guests) = Attempt(cleanup: TimeSpan.FromMilliseconds(20));
        Func<Task> stuck = () => new TaskCompletionSource().Task;
        guests.Offer.Session(new MadeGuest("guest", "guest~2")).Take(new FakeSession { CloseWith = stuck });
        guests.Offer.Session().Take(new FakeSession { CloseWith = stuck });
        guests.Offer.Host().Take(new FakeHost { CloseWith = stuck });

        var errors = await guests.SettleAsync(AttemptStatus.Passed);

        Assert.Equal(
            [
                ("CLEANUP_TIMEOUT", "the context \"guest\" the test made with context.CreateAsync() did not close"),
                ("CLEANUP_TIMEOUT", "the session the test opened with host.NewSessionAsync() did not close"),
                ("CLEANUP_TIMEOUT", "the host the test opened with launch() did not close"),
            ],
            errors.Select(error => (((E2EException)error).Code, error.Message))
        );
    }

    [Fact]
    public async Task Names_a_video_after_its_contexts_key_so_one_made_again_under_a_closed_ones_name_is_no_later_part_of_it()
    {
        var recorded = Path.Combine(_dir, "recorded.webm");
        await File.WriteAllTextAsync(recorded, "video");
        var sink = new RecordingSink(_dir);
        var (_, guests) = Attempt(sink, keep: Keep.Always);
        var first = guests.Offer.Session(new MadeGuest("guest", "guest")).Take(new FakeSession())!;
        var again = guests.Offer.Session(new MadeGuest("guest", "guest~2")).Take(new FakeSession())!;

        // A name a part's file had before parts were told apart by `~`.
        var other = guests.Offer.Session(new MadeGuest("guest-part2", "guest-part2")).Take(new FakeSession())!;
        var video = new SessionVideoFile(recorded);
        await first.VideoAsync(video);
        await again.VideoAsync(video);
        await other.VideoAsync(video);
        await first.VideoAsync(video);

        Assert.Empty(await guests.SettleAsync(AttemptStatus.Passed));
        Assert.Equal(
            [
                ("video/guest.webm", "guest"),
                ("video/guest~2.webm", "guest"),
                ("video/guest-part2.webm", "guest-part2"),
                ("video/guest~part2.webm", "guest"),
            ],
            sink.Registered.Select(each => (each.RelativePath, each.Actor))
        );
        Assert.All(sink.Registered, each => Assert.True(File.Exists(Path.Combine(_dir, each.RelativePath))));
    }

    [Fact]
    public async Task Records_the_steps_of_a_session_opened_outside_every_test_and_leaves_that_session_alone()
    {
        var (steps, guests) = Attempt();
        var visitor = new FakeSession(busy: true);
        var visiting = new StepRecorder(
            "visitor",
            new StepRecorderOptions { Mirror = guests.Offer.Visit(visitor.Root).Progress }
        );
        var finish = new TaskCompletionSource();
        var running = visiting.RunAsync(StepKind.Locator, "locator.waitFor", "Slow", () => finish.Task);

        Assert.Empty(await guests.AbandonRunningAsync());
        await guests.SettleAsync(AttemptStatus.Passed);

        // Its step is told as cut; the session itself was neither blamed nor closed, and goes on.
        Assert.Equal(("launch-1", StepStatus.Cancelled), (steps.All()[0].Actor, steps.All()[0].Status));
        Assert.Equal([0, 0], [visitor.Closed, visitor.Abandoned]);
        finish.SetResult();
        await running;
    }

    [Fact]
    public async Task Copies_a_guest_session_screenshot_into_the_attempt_registers_it_under_the_actor_and_mirrored_step_and_deduplicates_repeated_filenames()
    {
        var source = Directory.CreateTempSubdirectory("e2e-guest-src-").FullName;
        try
        {
            var sink = new RecordingSink(Directory.CreateTempSubdirectory("e2e-guest-dst-").FullName);
            try
            {
                var (steps, guests) = Attempt(sink);
                var guest = guests.Offer.Session().Take(new FakeSession())!;
                var png = Path.Combine(source, "fake.png");
                await File.WriteAllTextAsync(png, "png-one");
                var theirs = new StepRecorder("guest-attempt", new StepRecorderOptions { Mirror = guest.Progress });
                await theirs.RunAsync(StepKind.App, "app.screenshot", "first", async () =>
                {
                    await guest.ScreenshotAsync(
                        new SessionScreenshot(png, "screenshots/fake.png", theirs.CurrentStepId)
                    );
                });
                await File.WriteAllTextAsync(png, "png-two");
                await theirs.RunAsync(StepKind.App, "app.screenshot", "second", async () =>
                {
                    await guest.ScreenshotAsync(
                        new SessionScreenshot(png, "screenshots/fake.png", theirs.CurrentStepId)
                    );
                });

                Assert.Empty(await guests.SettleAsync(AttemptStatus.Passed));
                Assert.Equal(
                    [
                        (
                            E2E.Reports.ArtifactKind.Screenshot,
                            "screenshots/launch-1-fake.png",
                            (string?)"launch-1",
                            (string?)"test-attempt:0"
                        ),
                        (
                            E2E.Reports.ArtifactKind.Screenshot,
                            "screenshots/launch-1-fake-2.png",
                            "launch-1",
                            "test-attempt:1"
                        ),
                    ],
                    sink.Registered
                );
                Assert.Equal(
                    [
                        ["test-attempt:artifact:0"],
                        ["test-attempt:artifact:1"],
                    ],
                    steps.All().Select(step => step.Artifacts.ToList())
                );
                Assert.Equal(
                    "png-one",
                    await File.ReadAllTextAsync(Path.Combine(sink.Dir, "screenshots/launch-1-fake.png"))
                );
                Assert.Equal(
                    "png-two",
                    await File.ReadAllTextAsync(Path.Combine(sink.Dir, "screenshots/launch-1-fake-2.png"))
                );
            }
            finally
            {
                Directory.Delete(sink.Dir, recursive: true);
            }
        }
        finally
        {
            Directory.Delete(source, recursive: true);
        }
    }
}
