// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using E2E.Internal;

namespace E2E;

/// <summary>
/// The polls one phase started: a test body with its fixtures and <c>BeforeEach</c> hooks. A poll is not a step and records nothing; what the
/// scope adds is that a poll the phase did not await ends with the phase instead of failing whatever runs when it times out. Upstream's
/// <c>PollScope</c> (<c>expect/poll-scope.ts</c>).
/// </summary>
internal sealed class PollScope(string owner)
{
    private readonly Lock _gate = new();
    private readonly List<RunningPoll> _running = [];
    private readonly List<Task> _cleanups = [];
    private bool _closed;

    /// <summary>Whether the phase has ended: what its work still does then is no test's, whichever one runs now. Upstream's <c>over</c>.</summary>
    public bool Over
    {
        get
        {
            lock (_gate)
            {
                return _closed;
            }
        }
    }

    /// <summary>
    /// Runs one poll, owned by this scope until it settles. <paramref name="work"/> receives the token that cancels it when the scope closes first.
    /// A poll started after the scope closed, by work its phase left running (a body past its timeout), is cancelled before its first read: it
    /// belongs to no phase that could still fail, and must not fail the one running now. Upstream's <c>track</c>.
    /// </summary>
    public Task<T> Track<T>(string label, StackTrace? stack, Func<CancellationToken, Task<T>> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        var poll = new RunningPoll(label, stack);
        lock (_gate)
        {
            if (_closed)
            {
                poll.Cancel();
            }
            else
            {
                _running.Add(poll);
            }
        }

        var promise = RunAsync(poll, work);
        poll.Promise = promise;
        if (poll.Abandoned)
        {
            Observe(promise);
        }

        return promise;
    }

    /// <summary>
    /// Keeps the phase open until <paramref name="work"/> ends: what a matcher must finish even when it is abandoned. False, holding nothing,
    /// once the phase has ended: a phase ends on another thread here, so a matcher holds before it starts and does not start then (.NET-only:
    /// upstream's start and hold run in one turn). Upstream's <c>holdForCleanup</c>.
    /// </summary>
    public bool HoldForCleanup(Task work)
    {
        ArgumentNullException.ThrowIfNull(work);
        lock (_gate)
        {
            if (_closed)
            {
                return false;
            }

            _cleanups.Add(work);
            return true;
        }
    }

    /// <summary>Waits for the work held for cleanup, however it ends. Upstream's <c>settle</c>.</summary>
    public async Task SettleAsync()
    {
        Task[] cleanups;
        lock (_gate)
        {
            cleanups = [.. _cleanups];
        }

        await ((Task)Task.WhenAll(cleanups)).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
    }

    /// <summary>
    /// Ends the scope when its phase has returned: every poll still running is cancelled and its later rejection observed. Returns the error naming
    /// them, at the line of the first, or null when every poll had settled. A caller whose phase was cut short (a timeout, a throw) may drop the
    /// error: the phase may have been awaiting the poll. Closing twice returns null the second time. Upstream's <c>close</c>.
    /// </summary>
    public TestException? Close()
    {
        RunningPoll[] polls;
        lock (_gate)
        {
            _closed = true;
            polls = [.. _running];
            _running.Clear();
        }

        if (polls.Length == 0)
        {
            return null;
        }

        foreach (var poll in polls)
        {
            poll.Cancel();
            if (poll.Promise is { } promise)
            {
                Observe(promise);
            }
        }

        var first = polls[0];
        var more =
            polls.Length > 1
                ? " and " + (polls.Length - 1).ToString(System.Globalization.CultureInfo.InvariantCulture) + " more"
                : "";
        var error = new TestException(
            "STEP_NOT_AWAITED",
            TextRules.WithHint(
                $"{owner} returned before {first.Label}{more} finished",
                "put `await` in front of every expect.poll, resolves, rejects, toPass, and toPassVideoReview matcher"
            )
        );
        AbandonedWork.RelocateStack(error, first.Stack);
        return error;
    }

    private static void Observe(Task task) =>
        _ = task.ContinueWith(
            static t => _ = t.Exception,
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default
        );

    private async Task<T> RunAsync<T>(RunningPoll poll, Func<CancellationToken, Task<T>> work)
    {
        try
        {
            return await work(poll.Token).ConfigureAwait(false);
        }
        catch (Exception cause)
        {
            if (poll.Abandoned)
            {
                AbandonedWork.MarkRejection(cause);
            }

            throw;
        }
        finally
        {
            lock (_gate)
            {
                _running.Remove(poll);
            }
        }
    }

    private sealed class RunningPoll(string label, StackTrace? stack)
    {
        private readonly CancellationTokenSource _cancel = new();

        public string Label { get; } = label;

        public StackTrace? Stack { get; } = stack;

        public Task? Promise { get; set; }

        public volatile bool Abandoned;

        public CancellationToken Token => _cancel.Token;

        public void Cancel()
        {
            Abandoned = true;
            _cancel.Cancel();
        }
    }
}

/// <summary>
/// The marker of an <c>expect.poll</c> read, upstream's <c>pollRead</c> and <c>insidePollRead</c> (<c>expect/poll-scope.ts</c>), and the scope a
/// poll started in this flow belongs to (<c>runInPollScope</c>, <c>currentPollScope</c>), with the lineage of work that spans two phases
/// (<c>pollLineage</c>, <c>outlivesTest</c>). The marker flows
/// with the async call of the read, so every step the read calls sees it. <c>toPass</c>, the other block the marker covers, runs its tries through the same read marker.
/// </summary>
internal static class PollScopes
{
    private static readonly AsyncLocal<bool> Reading = new();
    private static readonly AsyncLocal<CancellationToken?> ReadSignal = new();
    private static readonly AsyncLocal<PollOwner?> Owner = new();

    /// <summary>The scope a poll started here belongs to, or null outside any phase (upstream's <c>currentPollScope</c>).</summary>
    public static PollScope? CurrentPollScope() => Owner.Value?.Scope;

    /// <summary>The suite hook the current lineage was handed over to (.NET-only: upstream's hook slot is process-wide, and a fixture's teardown resumes in the context its setup captured).</summary>
    internal static RunningSuiteHook? HandedOverSuiteHook() => Owner.Value?.SuiteHook;

    /// <summary>
    /// Whether this async flow is work that outlives the test it started in, such as a worker fixture set up by the first test that names it
    /// (upstream's <c>outlivesTest</c>).
    /// </summary>
    public static bool OutlivesTest() => Owner.Value?.Outlives == true;

    /// <summary>
    /// Whether this async flow is work its phase left running: a body past its timeout, a task nobody awaited. A worker fixture's never is; it belongs
    /// to no phase (upstream's <c>leftRunning</c>).
    /// </summary>
    public static bool LeftRunning() => CurrentPollScope()?.Over == true && !OutlivesTest();

    /// <summary>Runs <paramref name="run"/> with <paramref name="scope"/> owning every poll it starts, however long that work outlives the phase (upstream's <c>runInPollScope</c>).</summary>
    public static T RunInPollScope<T>(PollScope scope, Func<T> run)
    {
        ArgumentNullException.ThrowIfNull(run);
        return Enter(new PollOwner { Scope = scope }, run);
    }

    /// <summary>
    /// Names <paramref name="scope"/> as the scope of this flow until it is named again (.NET-only: a framework that calls
    /// before/after hooks separately, as xUnit does, has no call to wrap the body in, so the adapter names the body's scope
    /// before it and clears it after it; work the body left running keeps the scope its flow captured, whichever phase runs now).
    /// </summary>
    internal static void SetCurrentPollScope(PollScope? scope) =>
        Owner.Value = scope is null ? null : new PollOwner { Scope = scope };

    /// <summary>
    /// A lineage for work that spans two phases, a fixture: its setup runs in the body's phase, and the rest of its function after <c>use</c> is its
    /// teardown's. <paramref name="outlivesTest"/> marks a worker fixture's, which no test owns (upstream's <c>pollLineage</c>).
    /// </summary>
    public static PollLineage PollLineage(bool outlivesTest = false) =>
        new(new PollOwner { Scope = CurrentPollScope(), Outlives = outlivesTest });

    /// <summary>Runs one <c>expect.poll</c> read, marked so <see cref="InsidePollRead"/> sees it in every step the read calls (upstream's <c>pollRead</c>).</summary>
    public static async Task<T> PollReadAsync<T>(Func<Task<T>> run, CancellationToken? signal = null)
    {
        ArgumentNullException.ThrowIfNull(run);
        var before = Reading.Value;
        var signalBefore = ReadSignal.Value;
        Reading.Value = true;
        ReadSignal.Value = signal;
        try
        {
            // Started here, so the marker is the one the read's own flow inherits; the caller's flow gets its value back.
            return await run().ConfigureAwait(false);
        }
        finally
        {
            Reading.Value = before;
            ReadSignal.Value = signalBefore;
        }
    }

    /// <summary>The token of the <c>expect.poll</c> read this async flow is inside, or null outside one: it ends when the poll gives up on the read (upstream's <c>pollReadSignal</c>).</summary>
    public static CancellationToken? PollReadSignal() => ReadSignal.Value;

    private const string ForbiddenRead = "e2e.forbiddenRead.v1";

    /// <summary>
    /// Fails with <c>INVALID_ARGUMENT</c> inside <c>toPass</c> or <c>expect.poll</c>, for work that must run once: the retry does not try
    /// again on it. Upstream's <c>requireOutsideRead</c>.
    /// </summary>
    public static void RequireOutsideRead(string operation)
    {
        if (PollReadSignal() is null)
        {
            return;
        }

        var error = new TestException(
            "INVALID_ARGUMENT",
            operation + " cannot run inside toPass or expect.poll. Run it once after the retry."
        );
        error.Data[ForbiddenRead] = true;
        throw error;
    }

    /// <summary>Whether <paramref name="error"/> is a refusal of <see cref="RequireOutsideRead"/> (upstream's <c>isForbiddenRead</c>).</summary>
    public static bool IsForbiddenRead(Exception error) => error.Data[ForbiddenRead] is true;

    /// <summary>Whether this async flow is inside an <c>expect.poll</c> read (upstream's <c>insidePollRead</c>).</summary>
    public static bool InsidePollRead() => Reading.Value;

    internal static T Enter<T>(PollOwner owner, Func<T> run)
    {
        var before = Owner.Value;
        Owner.Value = owner;
        try
        {
            return run();
        }
        finally
        {
            Owner.Value = before;
        }
    }
}

/// <summary>Which scope the polls of one async lineage go to; a fixture's lineage moves to its teardown's scope. Upstream's <c>PollOwner</c>.</summary>
internal sealed class PollOwner
{
    public PollScope? Scope { get; set; }

    /// <summary>Set for work that outlives the test it started in, a worker fixture: what it opens is its own to end.</summary>
    public bool Outlives { get; init; }

    /// <summary>The suite hook the lineage runs in since <see cref="PollLineage.HandOver"/>, which a teardown that resumes outside the hook's async flow reads.</summary>
    public RunningSuiteHook? SuiteHook { get; set; }
}

/// <summary>One lineage of async work whose polls go to the scope current where it started, until <see cref="HandOver"/>. Upstream's <c>PollLineage</c>.</summary>
internal sealed class PollLineage(PollOwner owner)
{
    /// <summary>Runs <paramref name="run"/> in the lineage.</summary>
    public T Run<T>(Func<T> run)
    {
        ArgumentNullException.ThrowIfNull(run);
        return PollScopes.Enter(owner, run);
    }

    /// <summary>Sends the lineage's polls from now on to the scope current at this call.</summary>
    public void HandOver()
    {
        owner.Scope = PollScopes.CurrentPollScope();
        owner.SuiteHook = E2E.Internal.TestTimeout.CurrentSuiteHook();
    }
}
