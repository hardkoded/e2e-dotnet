// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Runtime.CompilerServices;
using E2E.Engine;

namespace E2E.Internal;

/// <summary>A point in time a wait must end by, as upstream's <c>Deadline</c>.</summary>
public sealed class Deadline(DateTimeOffset endsAt)
{
    public Deadline(TimeSpan timeout, TimeProvider clock)
        : this(clock.GetUtcNow() + timeout) { }

    public DateTimeOffset EndsAt { get; } = endsAt;

    /// <summary>Remaining budget, never negative.</summary>
    public TimeSpan Remaining(DateTimeOffset now) => now >= EndsAt ? TimeSpan.Zero : EndsAt - now;

    public bool Expired(DateTimeOffset now) => now >= EndsAt;

    /// <summary>The earlier of two deadlines (upstream's <c>Deadline.min</c>).</summary>
    public static Deadline Min(Deadline first, Deadline second) => first.EndsAt <= second.EndsAt ? first : second;
}

/// <summary>
/// The reads of one wait, as upstream's <c>ReadWindow</c>. Each engine read runs until the wait's deadline plus the longest read the
/// wait has had answered, an error included, capped by <c>cap</c> (the running phase's deadline), so a slow last read still finishes.
/// Reads past the deadline share that extra time instead of each getting it again. Without a cap, reads end at the deadline.
/// </summary>
internal sealed class ReadWindow
{
    private readonly TimeProvider _clock;
    private readonly Deadline _cap;
    private TimeSpan _slowest = TimeSpan.Zero;
    private TimeSpan _lastStartedWith = TimeSpan.MaxValue;

    public ReadWindow(Deadline deadline, TimeProvider clock, Deadline? cap = null)
    {
        Deadline = deadline;
        _clock = clock;
        _cap = cap ?? deadline;
    }

    public Deadline Deadline { get; }

    /// <summary>The budget for an engine read starting now, never under 1 ms (upstream's <c>timeoutMs</c>).</summary>
    public TimeSpan Timeout()
    {
        var now = _clock.GetUtcNow();
        var left = Deadline.EndsAt + _slowest - now;
        var capped = _cap.Remaining(now);
        var budget = capped < left ? capped : left;
        var least = TimeSpan.FromMilliseconds(1);
        return budget > Time.Unbounded ? Time.Unbounded
            : budget > least ? budget
            : least;
    }

    /// <summary>Marks a read starting now: the one <see cref="CutOff"/> judges until the next starts.</summary>
    public void Starting(DateTimeOffset? now = null) =>
        _lastStartedWith = Deadline.Remaining(now ?? _clock.GetUtcNow());

    /// <summary>Runs one engine read on <see cref="Timeout"/>, timing it when it answers, with an error too: only a timeout gave no answer.</summary>
    public async Task<T> ReadAsync<T>(Func<TimeSpan, Task<T>> call)
    {
        ArgumentNullException.ThrowIfNull(call);
        var startedAt = _clock.GetUtcNow();
        Starting(startedAt);
        var answered = true;
        try
        {
            return await call(Timeout()).ConfigureAwait(false);
        }
        catch (Exception cause)
        {
            // A wait retries a read that keeps failing retryably: its next try takes as long, and needs that time past the deadline.
            answered = !Time.IsOperationTimeout(cause);
            throw;
        }
        finally
        {
            if (answered)
            {
                var took = _clock.GetUtcNow() - startedAt;
                if (took > _slowest)
                {
                    _slowest = took;
                }
            }
        }
    }

    /// <summary>
    /// Returns a window for one confirmation read that can extend past this deadline. It gives at least <paramref name="min"/>, the slowest
    /// read seen so far, or the remaining time, whichever is longest, capped by the phase deadline. Upstream's <c>confirming</c>.
    /// </summary>
    public ReadWindow Confirming(TimeSpan min)
    {
        var now = _clock.GetUtcNow();
        var length = _slowest > min ? _slowest : min;
        var remaining = Deadline.Remaining(now);
        if (remaining > length)
        {
            length = remaining;
        }

        return new ReadWindow(new Deadline(now + length), _clock, _cap);
    }

    /// <summary>
    /// Whether <paramref name="cause"/> is a read the deadline cut off: an operation timeout of this window's latest read when it
    /// started with less than one poll tick, or the longest read this wait finished, of the deadline left, so it timed out because the
    /// wait did, not because the app stopped answering. A read that started with more and still timed out hung, and its timeout is the
    /// failure. Reads the engine error a locator failure wraps as well as a bare one.
    /// </summary>
    public bool CutOff(Exception cause) =>
        _lastStartedWith < (Time.PollInterval > _slowest ? Time.PollInterval : _slowest)
        && Time.IsOperationTimeout(cause);
}

/// <summary>What <see cref="Time.PollReadsAsync"/> polls, and how it ends.</summary>
internal sealed class PollReadsOptions
{
    public required Deadline Deadline { get; init; }

    /// <summary>The window every read of the poll runs through.</summary>
    public required ReadWindow Reads { get; init; }

    public required TimeProvider Clock { get; init; }

    public required CancellationToken Token { get; init; }

    public required bool Negated { get; init; }

    /// <summary>The longest pause between reads.</summary>
    public TimeSpan Interval { get; init; } = Time.PollInterval;

    /// <summary>
    /// Evaluates the positive condition once, every read run through the window. Returns null when the condition cannot be evaluated
    /// yet: the poll keeps waiting, negated or not.
    /// </summary>
    public required Func<ReadWindow, Task<bool?>> Evaluate { get; init; }

    /// <summary>Builds the poll's failure; the argument is the read the deadline cut off, when one did.</summary>
    public Func<Exception?, Exception>? OnTimeout { get; init; }

    /// <summary>
    /// <see cref="OnTimeout"/> for a failure that reads the screen first (a hint on a miss), taking precedence over it. One of the two is required.
    /// Upstream's <c>onTimeout</c> is async.
    /// </summary>
    public Func<Exception?, Task<Exception>>? OnTimeoutAsync { get; init; }

    internal async Task<Exception> TimedOutAsync(Exception? cause) =>
        OnTimeoutAsync is { } asynchronous
            ? await asynchronous(cause).ConfigureAwait(false)
            : (OnTimeout ?? throw new InvalidOperationException("a poll needs OnTimeout or OnTimeoutAsync"))(cause);
}

/// <summary>What <see cref="Time.PollConditionAsync"/> polls, and how it ends.</summary>
public sealed class PollConditionOptions
{
    public required Deadline Deadline { get; init; }

    public required TimeProvider Clock { get; init; }

    public required CancellationToken Token { get; init; }

    public required bool Negated { get; init; }

    /// <summary>The longest pause between reads.</summary>
    public TimeSpan Interval { get; init; } = Time.PollInterval;

    /// <summary>
    /// Evaluates the positive condition once, every read bounded by the deadline: a read on a longer budget outlasts
    /// the poll. Returns null when the condition cannot be evaluated yet: the poll keeps waiting, negated or not.
    /// </summary>
    public required Func<Task<bool?>> Evaluate { get; init; }

    /// <summary>Builds the poll's failure; the argument is the read the deadline cut off, when one did.</summary>
    public Func<Exception?, Exception>? OnTimeout { get; init; }

    /// <summary><see cref="PollReadsOptions.OnTimeoutAsync"/>.</summary>
    public Func<Exception?, Task<Exception>>? OnTimeoutAsync { get; init; }
}

/// <summary>Deadline and polling helpers, as upstream's <c>internal/time.ts</c>.</summary>
public static class Time
{
    /// <summary>The largest timer a timeout can ask for, in milliseconds (upstream's <c>MAX_TIMER_MS</c>).</summary>
    internal const long MaxTimerMs = 2147483647;

    /// <summary>A budget as a message names it, exactly, in the largest unit that divides it: <c>5m</c>, <c>30s</c>, <c>1500ms</c> (upstream's <c>budgetText</c>).</summary>
    public static string BudgetText(long ms)
    {
        if (ms > 0 && ms % 60_000 == 0)
        {
            return $"{ms / 60_000}m";
        }

        return ms > 0 && ms % 1000 == 0 ? $"{ms / 1000}s" : $"{ms}ms";
    }

    /// <summary>
    /// The token a call runs under: the caller's token, ended also by the session's. No source is made when one token
    /// already stands for both, so a call does not leave a registration on the session token. When both can cancel
    /// and differ, the linked source lives until either token ends.
    /// </summary>
    public static CancellationToken Link(CancellationToken caller, CancellationToken session)
    {
        if (caller == session || !caller.CanBeCanceled)
        {
            return session;
        }

        return session.CanBeCanceled ? TimeoutSignals.Link(caller, session) : caller;
    }

    /// <summary>
    /// The deadline of a step that has none of its own and no running phase to end it: far enough that nothing reaches it, and not
    /// <see cref="DateTimeOffset.MaxValue"/>, so adding a read's time to it cannot overflow.
    /// </summary>
    public static readonly DateTimeOffset Never = new(9000, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>The longest budget handed to an engine read or a timer: a day, standing for no limit when nothing caps a step.</summary>
    public static readonly TimeSpan Unbounded = TimeSpan.FromDays(1);

    /// <summary><paramref name="value"/> held between <paramref name="least"/> and <paramref name="most"/> (.NET-only helper for upstream's <c>Math.max(1, ms)</c>).</summary>
    public static TimeSpan Between(TimeSpan value, TimeSpan least, TimeSpan most) =>
        value < least ? least
        : value > most ? most
        : value;

    /// <summary>
    /// Refuses a per-call step timeout below zero as <c>INVALID_ARGUMENT</c> (upstream's <c>checkStepTimeout</c>; a <see cref="TimeSpan"/> is
    /// always a finite number of milliseconds, so only the sign is left to check). Zero means no step deadline: the step waits until the
    /// running phase's deadline (the test timeout in the body).
    /// </summary>
    internal static void CheckStepTimeout(TimeSpan? timeout, string api)
    {
        if (timeout is { } given && given < TimeSpan.Zero)
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                api
                    + " timeout must be a finite number of milliseconds, 0 or more; got "
                    + ((long)given.TotalMilliseconds).ToString(CultureInfo.InvariantCulture)
            );
        }
    }

    /// <summary>
    /// The deadline of a step on a call's own <paramref name="timeout"/> (upstream's <c>stepTimeout</c>, capped by the phase as
    /// <c>Deadline.min</c> does): the timeout, or <paramref name="fallback"/> when none is given, from now. Zero sets no deadline of its
    /// own, so <paramref name="phase"/> alone bounds it; with no phase it is <see cref="Never"/>.
    /// </summary>
    public static Deadline StepDeadline(
        TimeSpan? timeout,
        string api,
        TimeSpan fallback,
        Deadline? phase,
        TimeProvider clock
    )
    {
        CheckStepTimeout(timeout, api);
        if (timeout == TimeSpan.Zero)
        {
            return phase ?? new Deadline(Never);
        }

        var step = new Deadline(timeout ?? fallback, clock);
        return phase is null ? step : Deadline.Min(step, phase);
    }

    /// <summary>
    /// <see cref="StepDeadline"/> as a budget, for a call that hands one to the engine: what is left of the deadline, at least 1 ms and
    /// at most <see cref="Unbounded"/>.
    /// </summary>
    public static TimeSpan StepBudget(
        TimeSpan? timeout,
        string api,
        TimeSpan fallback,
        Deadline? phase,
        TimeProvider clock
    )
    {
        if (timeout != TimeSpan.Zero)
        {
            CheckStepTimeout(timeout, api);
            return timeout ?? fallback;
        }

        var left = StepDeadline(timeout, api, fallback, phase, clock).Remaining(clock.GetUtcNow());
        return left < TimeSpan.FromMilliseconds(1) ? TimeSpan.FromMilliseconds(1)
            : left > Unbounded ? Unbounded
            : left;
    }

    /// <summary>Canonical polling cadence for locator and assertion loops, and the longest pause between two reads of a wait.</summary>
    public static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(100);

    /// <summary>
    /// When a wait reads again after its first read, from its start, before it settles on every <see cref="PollInterval"/>. Most waits end within a
    /// frame or two of their first miss, so these come sooner (upstream's <c>EARLY_READS_MS</c>).
    /// </summary>
    private static readonly long[] EarlyReadsMs = [20, 50];

    /// <summary>The least pause between two reads of one wait (upstream's <c>MIN_POLL_GAP_MS</c>).</summary>
    private const long MinPollGapMs = 10;

    /// <summary>
    /// The pause before a wait's next read, <paramref name="elapsed"/> after the wait started (upstream's <c>pollDelay</c>): until the next time on the
    /// wait's timeline (20 ms, 50 ms, then every multiple of <see cref="PollInterval"/>) at least 10 ms away, and never longer than
    /// <see cref="PollInterval"/>. The timeline holds every multiple of the interval, so a state that arrives late is seen no later than a wait
    /// reading every <see cref="PollInterval"/> would see it; an engine whose reads outlast the early times reads as one did.
    /// </summary>
    public static TimeSpan PollDelay(TimeSpan elapsed)
    {
        var elapsedMs = elapsed.TotalMilliseconds;
        var earliest = elapsedMs + MinPollGapMs;
        var interval = PollInterval.TotalMilliseconds;
        var next = Math.Ceiling(earliest / interval) * interval;
        foreach (var at in EarlyReadsMs)
        {
            if (at >= earliest)
            {
                next = at;
                break;
            }
        }

        return TimeSpan.FromMilliseconds(Math.Min(next - elapsedMs, interval));
    }

    /// <summary>Whether <paramref name="cause"/> is the engine's <c>OPERATION_TIMEOUT</c>, bare or wrapped by the locator failure it was translated into (upstream's <c>isOperationTimeout</c>).</summary>
    public static bool IsOperationTimeout(Exception cause) =>
        (cause as EngineException ?? cause.InnerException as EngineException)
            is { Code: EngineErrorCodes.OperationTimeout };

    /// <summary>
    /// Reports whether <paramref name="cause"/> is a timeout where the engine refused or cut off input for lack of time, such as a device
    /// swipe's drags. Matches a bare or wrapped <c>OPERATION_TIMEOUT</c> or <c>ACTION_MAY_HAVE_COMMITTED</c> that has an
    /// <c>OPERATION_TIMEOUT</c> cause. Upstream's <c>isInputBudgetTimeout</c>.
    /// </summary>
    public static bool IsInputBudgetTimeout(Exception cause)
    {
        var engine = cause as EngineException;
        var failure = engine is null ? cause.InnerException as EngineException : engine;
        if (failure is null)
        {
            return false;
        }

        return failure.Code is EngineErrorCodes.OperationTimeout or EngineErrorCodes.ActionMayHaveCommitted
            && failure.InnerException is EngineException { Code: EngineErrorCodes.OperationTimeout };
    }

    /// <summary>
    /// Polls a condition until a read sees it hold (or, when negated, until a read sees it not hold), throwing the
    /// caller's error at the deadline. No sleep runs past the deadline, so the last read starts at it and never sees
    /// a state that arrived later.
    /// A read the deadline cut off (see <see cref="ReadWindow.CutOff"/>) after an earlier one completed saw nothing:
    /// the poll ends there with the caller's error.
    /// </summary>
    public static Task PollConditionAsync(PollConditionOptions options) =>
        PollReadsAsync(
            new PollReadsOptions
            {
                Deadline = options.Deadline,
                Reads = new ReadWindow(options.Deadline, options.Clock),
                Clock = options.Clock,
                Token = options.Token,
                Negated = options.Negated,
                Interval = options.Interval,
                Evaluate = _ => options.Evaluate(),
                OnTimeout = options.OnTimeout,
                OnTimeoutAsync = options.OnTimeoutAsync,
            }
        );

    /// <summary><see cref="PollConditionAsync"/> with its reads run through <c>options.Reads</c>: a window with a cap lets the last read run past the deadline by the longest read the poll has finished, and a read cut off (see <see cref="ReadWindow.CutOff"/>) is one that started with under one poll tick, or that longest read, left. Upstream's <c>pollReads</c>.</summary>
    internal static async Task PollReadsAsync(PollReadsOptions options)
    {
        var poll = new ActivePoll(options);
        ActivePoll? outermost;
        lock (OutermostPollsGate)
        {
            outermost = s_outermostPolls.TryGetValue(options.Deadline, out var running) ? running : null;
            if (outermost is null)
            {
                s_outermostPolls.Add(options.Deadline, poll);
            }
        }

        // A poll inside another poll on the same deadline (such as a wait's read that waits again) runs without registering: the call that
        // times out asks the outermost wait what it last saw.
        if (outermost is not null)
        {
            await RunPollAsync(poll).ConfigureAwait(false);
            return;
        }

        try
        {
            await RunPollAsync(poll).ConfigureAwait(false);
        }
        finally
        {
            lock (OutermostPollsGate)
            {
                if (s_outermostPolls.TryGetValue(options.Deadline, out var running) && ReferenceEquals(running, poll))
                {
                    s_outermostPolls.Remove(options.Deadline);
                }
            }
        }
    }

    // Holds the poll running on a deadline, and whether one of its reads has finished (upstream's ActivePoll).
    private sealed class ActivePoll(PollReadsOptions options)
    {
        private volatile bool _sampled;

        public PollReadsOptions Options { get; } = options;

        public bool Sampled
        {
            get => _sampled;
            set => _sampled = value;
        }
    }

    private static readonly Lock OutermostPollsGate = new();

    // Weakly held, as upstream's WeakMap is: a poll a hanging read never finishes stops being asked about once its deadline is garbage.
    private static readonly ConditionalWeakTable<Deadline, ActivePoll> s_outermostPolls = new();

    /// <summary>
    /// The options of the outermost poll running on <paramref name="deadline"/> once one of its reads has finished, or null when none runs or
    /// none finished a read yet. Upstream's <c>sampledPoll</c>: a call that ends while a wait is in a later read reports what the wait last saw.
    /// </summary>
    internal static PollReadsOptions? SampledPoll(Deadline deadline)
    {
        lock (OutermostPollsGate)
        {
            return s_outermostPolls.TryGetValue(deadline, out var poll) && poll.Sampled ? poll.Options : null;
        }
    }

    private static async Task RunPollAsync(ActivePoll poll)
    {
        var options = poll.Options;
        var (deadline, reads, clock, token, negated) = (
            options.Deadline,
            options.Reads,
            options.Clock,
            options.Token,
            options.Negated
        );
        var startedAt = clock.GetUtcNow();
        while (true)
        {
            token.ThrowIfCancellationRequested();
            bool? value;
            reads.Starting();
            try
            {
                value = await options.Evaluate(reads).ConfigureAwait(false);
                poll.Sampled = true;
            }
            catch (Exception ex) when (poll.Sampled && reads.CutOff(ex))
            {
                throw await options.TimedOutAsync(ex).ConfigureAwait(false);
            }

            if (value == !negated)
            {
                return;
            }

            var current = clock.GetUtcNow();
            if (deadline.Expired(current))
            {
                throw await options.TimedOutAsync(null).ConfigureAwait(false);
            }

            // Rounded up to whole milliseconds, which is what Task.Delay waits, so the capped pause never wakes before the deadline.
            var remaining = TimeSpan.FromMilliseconds(Math.Ceiling(deadline.Remaining(current).TotalMilliseconds));
            var pause = PollDelay(current - startedAt);
            if (pause > options.Interval)
            {
                pause = options.Interval;
            }

            await Task.Delay(remaining < pause ? remaining : pause, clock, token).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Waits for <paramref name="duration"/> on <paramref name="clock"/> (upstream's <c>sleep</c>). A cancel rejects with <c>CANCELLED</c>,
    /// immediately when it was already cancelled.
    /// </summary>
    public static async Task Sleep(TimeSpan duration, TimeProvider clock, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(clock);
        if (cancellationToken.IsCancellationRequested)
        {
            throw new EngineException(EngineErrorCodes.Cancelled, "sleep cancelled", retryable: false);
        }

        try
        {
            await Task.Delay(duration, clock, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw new EngineException(EngineErrorCodes.Cancelled, "sleep cancelled", retryable: false);
        }
    }

    /// <summary>
    /// Races <paramref name="work"/> against a timeout; on timeout throws what <paramref name="onTimeout"/> builds (upstream's
    /// <c>withTimeout</c>). An infinite timeout sets no timer.
    /// </summary>
    public static async Task<T> WithTimeout<T>(Task<T> work, TimeSpan timeout, Func<Exception> onTimeout)
    {
        ArgumentNullException.ThrowIfNull(work);
        ArgumentNullException.ThrowIfNull(onTimeout);
        if (timeout == Timeout.InfiniteTimeSpan)
        {
            return await work.ConfigureAwait(false);
        }

        using var timer = new CancellationTokenSource();
        var expired = Task.Delay(timeout, timer.Token);
        try
        {
            if (await Task.WhenAny(work, expired).ConfigureAwait(false) == expired)
            {
                Absorb(work);
                throw onTimeout();
            }
        }
        finally
        {
            timer.Cancel();
        }

        return await work.ConfigureAwait(false);
    }

    /// <summary>
    /// Waits for <paramref name="work"/> up to <paramref name="timeout"/>, then stops waiting. A failure before then is thrown; what the work does
    /// after is left to it. Upstream's <c>waitAtMost</c> (<c>internal/time.ts</c>).
    /// </summary>
    public static async Task WaitAtMost(Task work, TimeSpan timeout)
    {
        ArgumentNullException.ThrowIfNull(work);
        using var timer = new CancellationTokenSource();
        try
        {
            if (await Task.WhenAny(work, Task.Delay(timeout, timer.Token)).ConfigureAwait(false) != work)
            {
                Absorb(work);
                return;
            }
        }
        finally
        {
            timer.Cancel();
        }

        // Settled before the time was up: its failure is the caller's.
        await work.ConfigureAwait(false);
    }

    // Upstream's `Promise.race` handles the loser's rejection; a .NET task left unobserved is a stray rejection that fails the test.
    private static void Absorb(Task work) =>
        _ = work.ContinueWith(
            static failed => _ = failed.Exception,
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted,
            TaskScheduler.Default
        );

    /// <summary>
    /// Best-effort cleanup (upstream's <c>withinCleanupBudget</c>): returns when <paramref name="work"/> settles, when <paramref name="abort"/>
    /// fires, or after <paramref name="timeout"/>, and absorbs the work's failure, so a cleanup never fails the attempt it closes.
    /// </summary>
    public static async Task WithinCleanupBudget(Task work, CancellationToken abort, TimeSpan timeout)
    {
        ArgumentNullException.ThrowIfNull(work);
        if (abort.IsCancellationRequested)
        {
            return;
        }

        using var budget = CancellationTokenSource.CreateLinkedTokenSource(abort);
        budget.CancelAfter(timeout < TimeSpan.Zero ? TimeSpan.Zero : timeout);
        var settled = work.ContinueWith(
            static _ => { },
            CancellationToken.None,
            TaskContinuationOptions.None,
            TaskScheduler.Default
        );
        var stop = Task.Delay(Timeout.Infinite, budget.Token);
        try
        {
            await Task.WhenAny(settled, stop).ConfigureAwait(false);
        }
        finally
        {
            budget.Cancel();
        }
    }
}
