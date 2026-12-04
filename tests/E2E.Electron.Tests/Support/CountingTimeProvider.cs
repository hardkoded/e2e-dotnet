// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using Microsoft.Extensions.Time.Testing;

namespace E2E.Electron.Tests.Support;

/// <summary>
/// .NET-only: the clock a test moves, where upstream's tests call vitest's fake timers (<c>vi.useFakeTimers</c>, <c>advanceTimersByTimeAsync</c>,
/// <c>getTimerCount</c>). It counts the timers it made and the ones still live.
/// </summary>
internal sealed class CountingTimeProvider : TimeProvider
{
    private readonly FakeTimeProvider _inner = new();
    private int _created;
    private int _live;

    /// <summary>How many timers are live: made and not yet disposed. Upstream's <c>vi.getTimerCount()</c>.</summary>
    public int Live => Volatile.Read(ref _live);

    public override DateTimeOffset GetUtcNow() => _inner.GetUtcNow();

    public override long GetTimestamp() => _inner.GetTimestamp();

    public override long TimestampFrequency => _inner.TimestampFrequency;

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        Interlocked.Increment(ref _created);
        Interlocked.Increment(ref _live);
        return new CountedTimer(_inner.CreateTimer(callback, state, dueTime, period), () =>
            Interlocked.Decrement(ref _live)
        );
    }

    /// <summary>Moves the clock, firing every timer that falls due. Upstream's <c>vi.advanceTimersByTime</c>.</summary>
    public void Advance(TimeSpan by) => _inner.Advance(by);

    /// <summary>
    /// Moves the clock <paramref name="by"/>, 50 ms at a time, letting what a timer woke run to its next wait before the next step: the
    /// waiter's own polls, as <c>vi.advanceTimersByTimeAsync</c> does. Stops early once <paramref name="until"/> holds.
    /// </summary>
    public async Task AdvanceAsync(TimeSpan by, Func<bool>? until = null)
    {
        for (var left = by; left > TimeSpan.Zero && until?.Invoke() != true; left -= TimeSpan.FromMilliseconds(50))
        {
            var created = Volatile.Read(ref _created);
            _inner.Advance(TimeSpan.FromMilliseconds(50));
            for (var spin = 0; spin < 500 && Volatile.Read(ref _created) == created && until?.Invoke() != true; spin++)
            {
                await Task.Delay(1);
            }
        }
    }

    private sealed class CountedTimer(ITimer inner, Action disposed) : ITimer
    {
        private int _disposed;

        public bool Change(TimeSpan dueTime, TimeSpan period) => inner.Change(dueTime, period);

        public void Dispose()
        {
            inner.Dispose();
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                disposed();
            }
        }

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
