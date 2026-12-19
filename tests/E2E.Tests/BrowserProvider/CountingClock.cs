// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using Microsoft.Extensions.Time.Testing;

namespace E2E.Tests.BrowserProvider;

/// <summary>
/// .NET-only: the clock a test moves, where upstream's tests call vitest's fake timers (<c>vi.useFakeTimers</c>,
/// <c>advanceTimersByTimeAsync</c>, <c>getTimerCount</c>). It counts the timers it made and the ones still live.
/// </summary>
internal sealed class CountingClock : TimeProvider
{
    private readonly FakeTimeProvider _inner = new();
    private int _live;

    /// <summary>How many timers are live: made and not yet disposed. Upstream's <c>vi.getTimerCount()</c>.</summary>
    public int Live => Volatile.Read(ref _live);

    public override DateTimeOffset GetUtcNow() => _inner.GetUtcNow();

    public override long GetTimestamp() => _inner.GetTimestamp();

    public override long TimestampFrequency => _inner.TimestampFrequency;

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        Interlocked.Increment(ref _live);
        return new CountedTimer(_inner.CreateTimer(callback, state, dueTime, period), () =>
            Interlocked.Decrement(ref _live)
        );
    }

    /// <summary>Moves the clock, firing every timer that falls due. Upstream's <c>vi.advanceTimersByTime</c>.</summary>
    public void Advance(TimeSpan by) => _inner.Advance(by);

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
