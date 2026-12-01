// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Desktop.Tests;

/// <summary>
/// A clock the test moves: upstream's <c>vi.useFakeTimers()</c> with <c>runAllTimersAsync()</c>. Code under test waits on its timers; <see cref="RunAllAsync"/>
/// jumps to the earliest pending timer until the task ends. .NET-only: vitest's fake timers are built in.
/// </summary>
internal sealed class ManualClock : TimeProvider
{
    private readonly object _gate = new();
    private readonly List<ManualTimer> _timers = [];
    private DateTimeOffset _now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow()
    {
        lock (_gate)
        {
            return _now;
        }
    }

    public override long GetTimestamp() => GetUtcNow().Ticks;

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new ManualTimer(this, callback, state);
        timer.Change(dueTime, period);
        return timer;
    }

    /// <summary>Fires the timers in due order, moving the clock to each, until <paramref name="task"/> is done.</summary>
    public async Task RunAllAsync(Task task)
    {
        ArgumentNullException.ThrowIfNull(task);
        // A real-time watchdog: a wait that stops scheduling timers and never ends fails the test instead of hanging it.
        var watchdog = global::System.Diagnostics.Stopwatch.StartNew();
        while (!task.IsCompleted)
        {
            if (watchdog.Elapsed > TimeSpan.FromSeconds(30))
            {
                int pending;
                lock (_gate)
                {
                    pending = _timers.Count;
                }

                throw new TimeoutException(
                    $"the task did not end within 30 s of real time; {pending} timers pending at {GetUtcNow():O}"
                );
            }

            ManualTimer? next;
            lock (_gate)
            {
                next = _timers.OrderBy(timer => timer.Due).FirstOrDefault();
                if (next is not null)
                {
                    if (next.Due > _now)
                    {
                        _now = next.Due;
                    }

                    _timers.Remove(next);
                }
            }

            if (next is null)
            {
                // The code under test has not started its next wait yet.
                await Task.Yield();
                continue;
            }

            next.Fire();
            // Let what the timer woke run to its next wait before the clock moves again.
            for (var turn = 0; turn < 20 && !task.IsCompleted; turn++)
            {
                await Task.Yield();
            }
        }
    }

    private sealed class ManualTimer(ManualClock clock, TimerCallback callback, object? state) : ITimer
    {
        public DateTimeOffset Due { get; private set; }

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            lock (clock._gate)
            {
                clock._timers.Remove(this);
                if (dueTime == Timeout.InfiniteTimeSpan)
                {
                    return true;
                }

                Due = clock._now + dueTime;
                clock._timers.Add(this);
            }

            return true;
        }

        public void Fire() => callback(state);

        public void Dispose()
        {
            lock (clock._gate)
            {
                clock._timers.Remove(this);
            }
        }

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
