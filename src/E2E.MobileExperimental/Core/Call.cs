// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;

namespace E2E.MobileExperimental.Core;

/// <summary>Cancels a call from another thread, and wakes it if it waits. Upstream's <c>CancelToken</c>, <c>call.rs</c>.</summary>
internal sealed class CancelToken
{
    // Never disposed: a cancel may come after the call ended, and the source holds no timer.
    private readonly CancellationTokenSource _source = new();

    public bool IsCancelled => _source.IsCancellationRequested;

    public void Cancel() => _source.Cancel();

    /// <summary>Waits <paramref name="duration"/>, or less when the call is cancelled.</summary>
    public void Wait(TimeSpan duration)
    {
        var until = Call.Now + duration;
        // A wait handle counts in whole milliseconds, or the system's ticks, and can wake before its time.
        for (var left = duration; left > TimeSpan.Zero; left = until - Call.Now)
        {
            if (_source.Token.WaitHandle.WaitOne(TimeSpan.FromMilliseconds(Math.Ceiling(left.TotalMilliseconds))))
            {
                return;
            }
        }
    }
}

/// <summary>
/// One call: what it is, when it must end, and whether the engine still wants it. Upstream's <c>Call</c>, <c>call.rs</c>.
///
/// A backend runs on a blocking thread and keeps to it: it calls <see cref="Check"/> before every input it sends and between the
/// steps of a long read, pauses with <see cref="Wait"/> and never <see cref="Thread.Sleep(TimeSpan)"/>, and gives no socket or
/// request more than <see cref="Remaining"/>.
/// </summary>
internal sealed class Call
{
    private readonly TimeSpan _deadline;

    public Call(string label, TimeSpan timeout, CancelToken token)
    {
        Label = label;
        _deadline = Now + timeout;
        Token = token;
    }

    /// <summary>A monotonic clock, which every instant of the driver core is read from. .NET-only: Rust's <c>Instant::now</c>.</summary>
    public static TimeSpan Now => Stopwatch.GetElapsedTime(0, Stopwatch.GetTimestamp());

    /// <summary>What a failure calls it, such as <c>tap</c>.</summary>
    public string Label { get; }

    public CancelToken Token { get; }

    public TimeSpan Remaining => Max(_deadline - Now, TimeSpan.Zero);

    /// <summary>Fails once the call was cancelled or ran out of time. Mark the failure delivered when input already went out.</summary>
    public void Check()
    {
        if (Token.IsCancelled)
        {
            throw new DriverFailureException(new DriverFailure(DriverErrorCode.Cancelled, $"{Label} was cancelled"));
        }

        if (Remaining == TimeSpan.Zero)
        {
            throw new DriverFailureException(new DriverFailure(DriverErrorCode.Timeout, $"{Label} ran out of time"));
        }
    }

    /// <summary>Pauses, then checks. A cancel or the deadline ends the pause early.</summary>
    public void Wait(TimeSpan duration)
    {
        Token.Wait(Min(Max(duration, TimeSpan.Zero), Remaining));
        Check();
    }

    /// <summary>
    /// Looks until there is an answer, for <paramref name="limit"/> at most and with <paramref name="gap"/> between two looks.
    /// Null when none came. It always looks once, and a call that ends first is a failure.
    /// </summary>
    public T? Until<T>(TimeSpan limit, TimeSpan gap, Func<T?> look)
        where T : class
    {
        var started = Now;
        while (true)
        {
            if (look() is { } answer)
            {
                return answer;
            }

            if (Now - started >= limit)
            {
                return null;
            }

            Wait(Min(gap, limit - (Now - started)));
        }
    }

    /// <summary>A call of its own to clean up after this one, which may be cancelled or have no time left.</summary>
    public Call Cleanup(TimeSpan limit) => new(Label, limit, new CancelToken());

    /// <summary>The same call with <paramref name="limit"/> at most of the time it has left.</summary>
    public Call Capped(TimeSpan limit) => new(Label, Min(Remaining, limit), Token);

    private static TimeSpan Min(TimeSpan a, TimeSpan b) => a < b ? a : b;

    private static TimeSpan Max(TimeSpan a, TimeSpan b) => a > b ? a : b;
}
