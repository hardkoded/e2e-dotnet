// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;

namespace E2E.MobileExperimental.Core.IosSim;

// .NET-only: the synchronous channels of Rust's `std::sync::mpsc`, which a recording and a session test use. A capacity of 0
// hands a value over only while the receiver waits.

internal static class Mpsc
{
    public enum RecvKind
    {
        Received,
        Timeout,
        Disconnected,
    }

    public readonly record struct Recv<T>(RecvKind Kind, T? Value);

    public sealed class Sender<T> : IDisposable
    {
        private readonly Shared<T> _shared;
        private int _disposed;

        internal Sender(Shared<T> shared) => _shared = shared;

        public bool TrySend(T value) => _shared.TrySend(value);

        public void Send(T value) => _shared.Send(value);

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                _shared.Close();
            }
        }
    }

    public sealed class Receiver<T>
    {
        private readonly Shared<T> _shared;

        internal Receiver(Shared<T> shared) => _shared = shared;

        public Recv<T> RecvTimeout(TimeSpan limit) => _shared.RecvTimeout(limit);
    }

    public static (Sender<T> Sender, Receiver<T> Receiver) Channel<T>(int capacity)
    {
        var shared = new Shared<T>(capacity);
        return (new Sender<T>(shared), new Receiver<T>(shared));
    }

    internal sealed class Shared<T>(int capacity)
    {
        private readonly object _gate = new();
        private readonly Queue<T> _queue = new();
        private bool _closed;
        private bool _hasPending;
        private T? _pending;
        private int _receivers;

        public bool TrySend(T value)
        {
            lock (_gate)
            {
                if (_closed)
                {
                    return false;
                }

                if (capacity == 0)
                {
                    if (_receivers == 0 || _hasPending)
                    {
                        return false;
                    }

                    _pending = value;
                    _hasPending = true;
                    Monitor.PulseAll(_gate);
                    return true;
                }

                if (_queue.Count >= capacity)
                {
                    return false;
                }

                _queue.Enqueue(value);
                Monitor.PulseAll(_gate);
                return true;
            }
        }

        public void Send(T value)
        {
            lock (_gate)
            {
                if (capacity != 0)
                {
                    while (!_closed && _queue.Count >= capacity)
                    {
                        Monitor.Wait(_gate);
                    }

                    if (_closed)
                    {
                        throw new InvalidOperationException("the channel is closed");
                    }

                    _queue.Enqueue(value);
                    Monitor.PulseAll(_gate);
                    return;
                }

                while (!_closed && _hasPending)
                {
                    Monitor.Wait(_gate);
                }

                if (_closed)
                {
                    throw new InvalidOperationException("the channel is closed");
                }

                _pending = value;
                _hasPending = true;
                Monitor.PulseAll(_gate);
                while (_hasPending && !_closed)
                {
                    Monitor.Wait(_gate);
                }

                if (_closed && _hasPending)
                {
                    _pending = default;
                    _hasPending = false;
                    throw new InvalidOperationException("the channel is closed");
                }
            }
        }

        public void Close()
        {
            lock (_gate)
            {
                _closed = true;
                Monitor.PulseAll(_gate);
            }
        }

        public Recv<T> RecvTimeout(TimeSpan limit)
        {
            lock (_gate)
            {
                var deadline = Stopwatch.GetTimestamp() + (long)(limit.TotalSeconds * Stopwatch.Frequency);
                while (true)
                {
                    if (_queue.Count > 0)
                    {
                        var item = _queue.Dequeue();
                        Monitor.PulseAll(_gate);
                        return new Recv<T>(RecvKind.Received, item);
                    }

                    if (capacity == 0 && _hasPending)
                    {
                        var item = _pending!;
                        _pending = default;
                        _hasPending = false;
                        Monitor.PulseAll(_gate);
                        return new Recv<T>(RecvKind.Received, item);
                    }

                    if (_closed)
                    {
                        return new Recv<T>(RecvKind.Disconnected, default);
                    }

                    var remaining = deadline - Stopwatch.GetTimestamp();
                    if (remaining <= 0)
                    {
                        return new Recv<T>(RecvKind.Timeout, default);
                    }

                    _receivers++;
                    try
                    {
                        var milliseconds = (int)Math.Ceiling((remaining * 1000.0) / Stopwatch.Frequency);
                        Monitor.Wait(_gate, Math.Max(milliseconds, 1));
                    }
                    finally
                    {
                        _receivers--;
                    }
                }
            }
        }
    }
}
