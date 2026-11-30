// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Runtime.CompilerServices;

namespace E2E.Internal;

/// <summary>Changing the running test's timeout from inside it: <c>test.setTimeout(timeout)</c> (upstream's <c>internal/test-timeout.ts</c>).</summary>
internal static class TestTimeout
{
    /// <summary>
    /// Gives the running test a timeout of <paramref name="timeout"/>, counted from the start of its attempt, the way the configured timeout is
    /// (upstream's <c>setRunningTestTimeout</c>). <paramref name="late"/> is set once the test body returned: what runs after it is teardown, on the
    /// cleanup timeout. A timeout that is not a positive whole number of milliseconds, or above 2147483647, a hosted session (it runs no test), a
    /// teardown, and code the test left running after its timeout fired or its attempt ended are test errors, <c>INVALID_ARGUMENT</c>.
    /// </summary>
    internal static void SetRunningTestTimeout(PublishedAttempt attempt, TimeSpan timeout, bool late = false)
    {
        ArgumentNullException.ThrowIfNull(attempt);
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
            throw new TestException(
                "INVALID_ARGUMENT",
                "SetTimeout() cannot change the timeout from code left running after its test ended: await the work the test starts"
            );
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
    internal static void SlowRunningTest(PublishedAttempt attempt, bool condition, bool late = false)
    {
        ArgumentNullException.ThrowIfNull(attempt);
        if (!condition)
        {
            return;
        }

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

                var tripled = current.TotalMilliseconds * SlowFactor;
                return TimeSpan.FromMilliseconds(Math.Min(tripled, Time.MaxTimerMs));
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
            throw new TestException(
                "INVALID_ARGUMENT",
                "Slow() cannot change the timeout from code left running after its test ended: await the work the test starts"
            );
        }

        if (!done)
        {
            Slowed.Add(set, new object());
        }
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
