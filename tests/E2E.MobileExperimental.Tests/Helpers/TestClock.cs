// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.MobileExperimental.Tests.Helpers;

/// <summary>
/// .NET-only: the clock the engine tests drive. <see cref="AutoAdvance"/> makes each timer fire as soon as it is created, moving the
/// clock by its delay, as vitest's <c>nextTimerAsync</c> fake timers do; <see cref="ManualTimers"/> makes timers fire only when
/// <see cref="Advance(TimeSpan)"/> moves the clock to them. Otherwise timers are real.
/// </summary>
internal sealed class TestClock : TimeProvider
{
    private readonly Lock _gate = new();
    private readonly List<ManualTimer> _timers = [];
    private DateTimeOffset _now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public bool AutoAdvance { get; set; }

    public bool ManualTimers { get; set; }

    public int PendingCount
    {
        get
        {
            lock (_gate)
            {
                return _timers.Count(timer => !timer.Disposed);
            }
        }
    }

    public int TimerCreateCount { get; private set; }

    public override DateTimeOffset GetUtcNow()
    {
        lock (_gate)
        {
            return _now;
        }
    }

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override long GetTimestamp()
    {
        lock (_gate)
        {
            return _now.UtcTicks;
        }
    }

    public void Advance(TimeSpan span)
    {
        List<ManualTimer> due;
        lock (_gate)
        {
            _now += span;
            due = [.. _timers.Where(timer => timer.DueAt <= _now.UtcTicks)];
            _timers.RemoveAll(due.Contains);
        }

        foreach (var timer in due)
        {
            timer.Fire();
        }
    }

    public void Advance(int ms) => Advance(TimeSpan.FromMilliseconds(ms));

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        ArgumentNullException.ThrowIfNull(callback);
        if (dueTime == Timeout.InfiniteTimeSpan)
        {
            return base.CreateTimer(callback, state, dueTime, period);
        }

        if (AutoAdvance)
        {
            var timer = new AutoTimer(callback, state);
            _ = Task.Run(() =>
            {
                if (!timer.Disposed)
                {
                    Advance(dueTime);
                    timer.Fire();
                }
            });
            return timer;
        }

        if (!ManualTimers)
        {
            return base.CreateTimer(callback, state, dueTime, period);
        }

        var manual = new ManualTimer(callback, state, dueTime);
        lock (_gate)
        {
            TimerCreateCount += 1;
            manual.DueAt = _now.UtcTicks + dueTime.Ticks;
            _timers.Add(manual);
        }

        return manual;
    }

    private abstract class TimerBase(TimerCallback callback, object? state) : ITimer
    {
        public bool Disposed { get; protected set; }

        protected TimerCallback Callback { get; } = callback;

        protected object? State { get; } = state;

        public void Fire()
        {
            if (!Disposed)
            {
                Callback(State);
            }
        }

        public virtual bool Change(TimeSpan dueTime, TimeSpan period) => false;

        public void Dispose() => Disposed = true;

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }

    private sealed class AutoTimer(TimerCallback callback, object? state) : TimerBase(callback, state);

    private sealed class ManualTimer(TimerCallback callback, object? state, TimeSpan due) : TimerBase(callback, state)
    {
        public long DueAt { get; set; }

        public override string ToString() => $"due at {DueAt} ({due})";
    }
}
