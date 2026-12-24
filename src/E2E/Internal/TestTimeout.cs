// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Runtime.CompilerServices;

namespace E2E.Internal;

/// <summary>
/// What a published timeout setter did with an update (upstream's <c>TimeoutChange</c>): <see cref="Set"/> moved the timeout; <see cref="Ended"/> changed
/// nothing, because the timeout race of the test or hook already settled; <see cref="Teardown"/> changed nothing, because the code runs on <c>CleanupTimeout</c>.
/// </summary>
internal enum TimeoutChange
{
    Set,
    Ended,
    Teardown,
}

/// <summary>
/// Code outside any test running now: a <c>beforeAll</c> or <c>afterAll</c> hook, or a worker fixture's teardown (upstream's <c>RunningSuiteHook</c>). Only a
/// <c>beforeAll</c> can have its timeout changed. <c>expect</c> reads the budget, assertion timeout, <c>toPass</c> options, and secondary-error sink from it where
/// no attempt is published (<c>CurrentAttempt() ?? CurrentSuiteHook()</c>).
/// </summary>
/// <param name="Name">What runs, as a refusal names it: <c>an afterAll hook</c>.</param>
/// <param name="Budget">The signal and deadline the hook's polls and engine calls run under.</param>
/// <param name="AssertionTimeout">The config default for a poll's <c>Timeout</c>.</param>
/// <param name="ToPass">The config's <c>toPass</c> defaults.</param>
/// <param name="RecordSecondaryError">Receives the last failed assertion of a retry the hook's timeout cut, to tell beside the timeout error; null where nothing collects them.</param>
/// <param name="SetTimeout">Moves the hook's timeout to what the update makes of it, and says what it did; null where the hook's timeout cannot change.</param>
internal sealed record RunningSuiteHook(
    string Name,
    AttemptBudget Budget,
    TimeSpan AssertionTimeout,
    PassOptions ToPass,
    Action<Exception>? RecordSecondaryError = null,
    Func<Func<TimeSpan, TimeSpan>, TimeoutChange>? SetTimeout = null
);

/// <summary>Changing the running test's timeout from inside it: <c>test.setTimeout(timeout)</c> (upstream's <c>internal/test-timeout.ts</c>).</summary>
internal static class TestTimeout
{
    /// <summary>The suite hook running now (upstream's <c>suiteHookSlot</c>, on <c>globalThis</c>). .NET-only: it flows with the hook's async context, so runs in parallel do not see each other's.</summary>
    private static readonly AsyncLocal<RunningSuiteHook?> SuiteHook = new();

    /// <summary>Returns the suite hook running outside a test attempt (upstream's <c>runningSuiteHook</c>).</summary>
    internal static RunningSuiteHook? CurrentSuiteHook() => SuiteHook.Value ?? PollScopes.HandedOverSuiteHook();

    /// <summary>Names <paramref name="hook"/> as the running suite hook while <paramref name="run"/> runs (upstream's <c>inSuiteHook</c>).</summary>
    internal static async Task InSuiteHookAsync(RunningSuiteHook hook, Func<Task> run)
    {
        ArgumentNullException.ThrowIfNull(hook);
        ArgumentNullException.ThrowIfNull(run);
        SuiteHook.Value = hook;
        try
        {
            await run().ConfigureAwait(false);
        }
        finally
        {
            if (ReferenceEquals(SuiteHook.Value, hook))
            {
                SuiteHook.Value = null;
            }
        }
    }

    /// <summary>
    /// Moves a running suite hook's timeout to what <paramref name="update"/> makes of the one in force (upstream's <c>changeTimeout</c>, hook branch). A hook whose
    /// timeout race already settled, and one that runs on <c>CleanupTimeout</c>, are test errors naming <paramref name="api"/>.
    /// </summary>
    private static void ChangeHookTimeout(RunningSuiteHook hook, Func<TimeSpan, TimeSpan> update, string api)
    {
        switch (hook.SetTimeout?.Invoke(update) ?? TimeoutChange.Teardown)
        {
            case TimeoutChange.Set:
                return;
            case TimeoutChange.Ended:
                throw EndedError(api);
            default:
                throw LateTimeoutError(hook.Name, api);
        }
    }

    /// <summary>
    /// Gives the running test a timeout of <paramref name="timeout"/>, counted from the start of its attempt, the way the configured timeout is
    /// (upstream's <c>setRunningTestTimeout</c>). <paramref name="late"/> is set once the test body returned: what runs after it is teardown, on the
    /// cleanup timeout. A timeout that is not a positive whole number of milliseconds, or above 2147483647, a hosted session (it runs no test), a
    /// teardown, and code the test left running after its timeout fired or its attempt ended are test errors, <c>INVALID_ARGUMENT</c>.
    /// </summary>
    internal static void SetRunningTestTimeout(PublishedAttempt? attempt, TimeSpan timeout, bool late = false)
    {
        if (PollScopes.LeftRunning())
        {
            throw EndedError("test.setTimeout()");
        }

        var milliseconds = timeout.TotalMilliseconds;
        if (timeout <= TimeSpan.Zero || timeout.Ticks % TimeSpan.TicksPerMillisecond != 0)
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                "SetTimeout() timeout must be a positive whole number of milliseconds, got "
                    + milliseconds.ToString(CultureInfo.InvariantCulture)
            );
        }

        if (milliseconds > Time.MaxTimerMs)
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                "SetTimeout() timeout must be at most "
                    + Time.MaxTimerMs.ToString(CultureInfo.InvariantCulture)
                    + " milliseconds, got "
                    + milliseconds.ToString(CultureInfo.InvariantCulture)
            );
        }

        if (CurrentSuiteHook() is { } hook)
        {
            ChangeHookTimeout(hook, _ => timeout, "SetTimeout()");
            return;
        }

        ArgumentNullException.ThrowIfNull(attempt);
        if (attempt.SetTimeout is not { } set)
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                "SetTimeout() changes an e2e test's timeout, and a hosted session runs none: your test runner owns the test timeout, and a session's Timeout option sets the session deadline"
            );
        }

        if (late)
        {
            throw LateTimeoutError();
        }

        if (!set(_ => timeout))
        {
            throw EndedError("test.setTimeout()");
        }
    }

    /// <summary>How much <c>Slow</c> multiplies the timeout in force by, as Playwright's does (upstream's <c>SLOW_FACTOR</c>).</summary>
    internal const int SlowFactor = 3;

    /// <summary>The attempts already slowed, keyed by the attempt's timeout setter (upstream's <c>slowed()</c> set): a retry is a new attempt with a new setter.</summary>
    private static readonly ConditionalWeakTable<object, object> Slowed = [];

    /// <summary>
    /// Triples the running test's timeout when <paramref name="condition"/> holds, as <c>test.slow()</c> does in Playwright (upstream's
    /// <c>slowRunningTest</c>): the timeout in force, so after <c>SetTimeout(10 s)</c> it is 30 s. It slows an attempt once: a later call, from a
    /// set-up or the body, does nothing, and a retry is a new attempt. The result is capped at the longest timer. A call where the timeout cannot change
    /// (teardown, a hosted session, a test that ended) is a test error, <c>INVALID_ARGUMENT</c>, even for an attempt slowed already.
    /// </summary>
    internal static void SlowRunningTest(PublishedAttempt? attempt, bool condition, bool late = false)
    {
        if (PollScopes.LeftRunning())
        {
            throw EndedError("test.slow()");
        }

        if (!condition)
        {
            return;
        }

        if (CurrentSuiteHook() is { } hook)
        {
            // Slowed once, as an attempt is: a later call changes nothing, but is still refused where the timeout cannot change.
            var slowedAlready = Slowed.TryGetValue(hook, out _);
            ChangeHookTimeout(hook, current => slowedAlready ? current : Tripled(current), "Slow()");
            if (!slowedAlready)
            {
                Slowed.Add(hook, new object());
            }

            return;
        }

        ArgumentNullException.ThrowIfNull(attempt);
        if (attempt.SetTimeout is not { } set)
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                "Slow() changes an e2e test's timeout, and a hosted session runs none: your test runner owns the test timeout, and a session's Timeout option sets the session deadline"
            );
        }

        if (late)
        {
            throw LateTimeoutError("an afterEach hook or a fixture teardown", "Slow()");
        }

        var done = Slowed.TryGetValue(set, out _);
        bool changed;
        try
        {
            changed = set(current =>
            {
                if (done || current <= TimeSpan.Zero || current == System.Threading.Timeout.InfiniteTimeSpan)
                {
                    return current;
                }

                return Tripled(current);
            });
        }
        catch (TestException ex)
            when (ex.Message.StartsWith("SetTimeout() cannot change the timeout from an", StringComparison.Ordinal))
        {
            // The session's setter refused a teardown call in SetTimeout's words; this is Slow's.
            throw LateTimeoutError(api: "Slow()");
        }

        if (!changed)
        {
            throw EndedError("test.slow()");
        }

        if (!done)
        {
            Slowed.Add(set, new object());
        }
    }

    private static TimeSpan Tripled(TimeSpan current) =>
        current <= TimeSpan.Zero || current == System.Threading.Timeout.InfiniteTimeSpan
            ? current
            : TimeSpan.FromMilliseconds(Math.Min(current.TotalMilliseconds * SlowFactor, Time.MaxTimerMs));

    /// <summary>The error for a timeout change from code a test or hook left running after it ended (upstream's <c>endedError</c>). The error is marked as an abandoned rejection, so a detached rejection is not charged to the next test.</summary>
    private static TestException EndedError(string api)
    {
        var error = new TestException(
            "INVALID_ARGUMENT",
            $"{api} cannot change the timeout from code left running after its test or hook ended: await the work the test or hook starts"
        );
        AbandonedWork.MarkRejection(error);
        return error;
    }

    /// <summary>The error for a timeout change from teardown, which runs on the cleanup timeout (upstream's <c>lateTimeoutError</c>).</summary>
    internal static TestException LateTimeoutError(
        string from = "an afterEach hook or a fixture teardown",
        string api = "SetTimeout()"
    ) =>
        new(
            "INVALID_ARGUMENT",
            $"{api} cannot change the timeout from {from}: teardown runs on CleanupTimeout, not the test timeout"
        );
}
