// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.CompilerServices;
using E2E.Internal;

namespace E2E.Tests.GuestSteps;

/// <summary>Upstream: packages/e2e/tests/unit/guest-steps.test.ts, describe('what an attempt offers the contexts a test makes').</summary>
public sealed class WhatAnAttemptOffersTheContextsATestMakesTests : IDisposable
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
                    FilePrefix = "",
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
        public int Released;
        public Exception? CloseFailure { get; init; }
        public Func<Task>? CloseWith { get; init; }

        public string Root => GuestRoot;

        public AppLogStore AppLogs { get; } = new(text => text, text => text);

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

        public void Release() => Interlocked.Increment(ref Released);

        private static string GuestRoot => Path.GetFullPath("/projects/shop");
    }

    private static MadeGuest Made(string name, string? key = null) => new(name, key ?? name);

    [Fact]
    public async Task Gives_a_later_serial_member_contexts_again_and_counts_only_its_own_guest_errors()
    {
        var (_, guests) = Attempt();
        var first = new FakeSession();
        Assert.NotNull(guests.Offer.Session(Made("first")).Take(first));
        Assert.Equal([first.AppLogs], guests.AppLogStores());

        await guests.CloseAllAsync();
        Assert.Equal(1, first.Closed);
        var refused = new FakeSession();
        Assert.Null(guests.Offer.Session(Made("refused")).Take(refused));
        Assert.Equal([first.AppLogs], guests.AppLogStores());

        guests.BeginSerialMember();
        var second = new FakeSession();
        Assert.NotNull(guests.Offer.Session(Made("second")).Take(second));
        Assert.Equal([second.AppLogs], guests.AppLogStores());
    }

    [Fact]
    public async Task Closes_the_contexts_the_test_made_once_each_and_releases_their_secrets_only_at_the_attempts_own_end()
    {
        var (_, guests) = Attempt();
        var idle = new FakeSession();
        var running = new FakeSession(busy: true);
        guests.Offer.Session(Made("idle")).Take(idle);
        guests.Offer.Session(Made("running")).Take(running);

        // The body is over: only the context a step still runs on is closed before teardown.
        await guests.QuiesceAsync();
        Assert.Equal([0, 1], [idle.Closed, running.Closed]);

        Assert.Empty(await guests.SettleAsync(AttemptStatus.Passed));
        Assert.Equal([1, 1, 0, 0], [idle.Closed, running.Closed, idle.Released, running.Released]);

        // The contexts' secrets stay shared until the attempt's artifacts have settled.
        guests.Release();
        Assert.Equal([1, 1], [idle.Released, running.Released]);
    }

    [Fact]
    public async Task Keeps_each_failure_a_close_found_with_its_own_code_when_the_close_throws_them_as_one_AggregateError()
    {
        var (_, guests) = Attempt();
        var stuck = new EngineException("CLEANUP_TIMEOUT", "the browser did not close");
        var lost = new TestException("ACTION_FAILED", "the video was not written");
        guests
            .Offer.Session(Made("guest"))
            .Take(new FakeSession { CloseFailure = new AggregateException("closing the session failed", stuck, lost) });
        guests
            .Offer.Session(Made("other"))
            .Take(new FakeSession { CloseFailure = new InvalidOperationException("the engine crashed") });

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
        var opening = guests.Offer.Session(Made("guest"));

        var errors = await guests.AbandonRunningAsync();

        var error = Assert.Single(errors);
        Assert.Equal("STEP_NOT_AWAITED", ((E2EException)error).Code);
        Assert.Contains("context.CreateAsync()", error.Message, StringComparison.Ordinal);
        Assert.True(opening.Signal.IsCancellationRequested);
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
        var inFlight = guests.Offer.Session(Made("guest"));
        Assert.False(inFlight.Signal.IsCancellationRequested);
        await guests.QuiesceAsync();
        Assert.True(inFlight.Signal.IsCancellationRequested);

        // Opened in the end after all: nobody takes it, so it is its opener's to close.
        Assert.Null(inFlight.Take(new FakeSession()));

        // A teardown hook may still open one, until the attempt settles.
        var inTeardown = new FakeSession();
        Assert.NotNull(guests.Offer.Session(Made("teardown")).Take(inTeardown));
        await guests.SettleAsync(AttemptStatus.Passed);
        Assert.Equal(1, inTeardown.Closed);
        var late = guests.Offer.Session(Made("late"));
        Assert.True(late.Signal.IsCancellationRequested);
        Assert.Null(late.Take(new FakeSession()));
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

        // An opening that ended in time is not waited for again.
        guests.Offer.Session(Made("done")).Wait(Task.CompletedTask);

        var errors = await guests.SettleAsync(AttemptStatus.Passed);

        Assert.Equal(
            [
                (
                    "CLEANUP_TIMEOUT",
                    "context.CreateAsync() was cancelled when the test ended, and did not finish closing what it had opened"
                ),
            ],
            errors.Select(error => (((E2EException)error).Code, error.Message))
        );
    }

    [Fact]
    public async Task Names_a_context_that_did_not_close_in_time_by_its_name()
    {
        var (_, guests) = Attempt(cleanup: TimeSpan.FromMilliseconds(20));
        Func<Task> stuck = () => new TaskCompletionSource().Task;
        guests.Offer.Session(new MadeGuest("guest", "guest~2")).Take(new FakeSession { CloseWith = stuck });

        var errors = await guests.SettleAsync(AttemptStatus.Passed);

        Assert.Equal(
            [("CLEANUP_TIMEOUT", "the context \"guest\" the test made with context.CreateAsync() did not close")],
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
    public async Task Copies_a_guest_session_screenshot_into_the_attempt_registers_it_under_the_actor_and_mirrored_step_and_deduplicates_repeated_filenames()
    {
        var source = Directory.CreateTempSubdirectory("e2e-guest-src-").FullName;
        try
        {
            var sink = new RecordingSink(Directory.CreateTempSubdirectory("e2e-guest-dst-").FullName);
            try
            {
                var (steps, guests) = Attempt(sink);
                var guest = guests.Offer.Session(Made("guest")).Take(new FakeSession())!;
                var png = Path.Combine(source, "fake.png");
                await File.WriteAllTextAsync(png, "png-one");
                var theirs = new StepRecorder("guest-attempt", new StepRecorderOptions { Mirror = guest.Progress });
                await theirs.RunAsync(StepKind.App, "screen.screenshot", "first", async () =>
                {
                    await guest.ScreenshotAsync(
                        new SessionScreenshot(png, "screenshots/fake.png", theirs.CurrentStepId)
                    );
                });
                await File.WriteAllTextAsync(png, "png-two");
                await theirs.RunAsync(StepKind.App, "screen.screenshot", "second", async () =>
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
                            "screenshots/guest-fake.png",
                            (string?)"guest",
                            (string?)"test-attempt:0"
                        ),
                        (
                            E2E.Reports.ArtifactKind.Screenshot,
                            "screenshots/guest-fake-2.png",
                            "guest",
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
                    await File.ReadAllTextAsync(Path.Combine(sink.Dir, "screenshots/guest-fake.png"))
                );
                Assert.Equal(
                    "png-two",
                    await File.ReadAllTextAsync(Path.Combine(sink.Dir, "screenshots/guest-fake-2.png"))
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
