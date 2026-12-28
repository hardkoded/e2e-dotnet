// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Runtime.ExceptionServices;

namespace E2E.MobileExperimental.Core.IosSim;

// One thread per session, which owns everything the session holds on the simulator. Upstream's `ios_sim/worker.rs`.
//
// CoreSimulator can block for as long as the simulator is stuck, and none of its calls takes a deadline. On a thread of
// its own such a call cannot hold up the engine: the caller stops waiting when its `Call` ends.

/// <summary>A flag several threads set and read. .NET-only: Rust's <c>AtomicBool</c>.</summary>
internal sealed class AtomicBool
{
    private int _value;

    public bool Load() => Volatile.Read(ref _value) != 0;

    public void Store(bool value) => Volatile.Write(ref _value, value ? 1 : 0);

    public bool Swap(bool value) => Interlocked.Exchange(ref _value, value ? 1 : 0) != 0;
}

internal static class Worker
{
    /// <summary>How long a call that ended may still take to stop by itself, which it does at its next <c>Check</c>.</summary>
    private static readonly TimeSpan s_grace = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Runs one change of the device, unless the call ended before it. The device counts as touched from its start, since a
    /// change that failed may have been made, but not for a refusal that says nothing was.
    /// </summary>
    public static T Change<T>(AtomicBool touched, Call call, Func<T> work)
    {
        call.Check();
        var earlier = touched.Swap(true);
        try
        {
            return work();
        }
        catch (DriverFailureException failure)
            when (failure.Failure.Code
                    is DriverErrorCode.InvalidArgument
                        or DriverErrorCode.InvalidConfig
                        or DriverErrorCode.UnsupportedCapability
                        or DriverErrorCode.AppNotInstalled
            )
        {
            touched.Store(earlier);
            throw;
        }
    }

    public static void Change(AtomicBool touched, Call call, Action work) => Change(touched, call, () =>
        {
            work();
            return true;
        });

    /// <summary>Runs a call that belongs to no session on a thread of its own, for the same reason.</summary>
    public static T Apart<T>(Call call, Func<Call, T> work)
    {
        var answer = new Answer<T>();
        Spawn("ios-sim", () => answer.Run(() => ObjC.AutoreleasePool(() => work(call))));
        return AwaitAnswer(call, answer) ? answer.Value() : throw Stopped(call);
    }

    internal static void Spawn(string name, Action run)
    {
        try
        {
            new Thread(() => run()) { IsBackground = true, Name = name }.Start();
        }
        catch (Exception error) when (error is OutOfMemoryException or ThreadStateException)
        {
            throw new DriverFailureException(DriverFailure.Engine($"could not start a thread: {error.Message}"));
        }
    }

    /// <summary>
    /// Whether an answer came; false when the call ended and the work did not follow. A panic goes on in the caller, from
    /// <see cref="Answer{T}.Value"/>, which is where the session manager catches it.
    /// </summary>
    internal static bool AwaitAnswer<T>(Call call, Answer<T> answer)
    {
        TimeSpan? ended = null;
        while (true)
        {
            if (answer.Wait(Device.Tick))
            {
                if (answer.Panic is { } panic)
                {
                    Console.Error.WriteLine(
                        $"the iOS simulator driver panicked in {call.Label}: {panic.SourceException.Message}"
                    );
                }

                return !answer.Lost;
            }

            if (ended is { } since && Call.Now - since > s_grace)
            {
                return false;
            }

            if (ended is null && Ended(call) is not null)
            {
                ended = Call.Now;
            }
        }
    }

    /// <summary>Why a call has no answer: it was cancelled, or the simulator did not let go in time.</summary>
    internal static DriverFailureException Stopped(Call call)
    {
        var failure = Ended(call);
        if (failure is null)
        {
            return new DriverFailureException(DriverFailure.Engine($"{call.Label}: the simulator's thread has ended"));
        }

        if (failure.Code == DriverErrorCode.Cancelled)
        {
            return new DriverFailureException(failure);
        }

        return new DriverFailureException(
            new DriverFailure(failure.Code, $"{failure.Message}: the simulator did not respond").WithHint(
                "if this repeats, restart it with `xcrun simctl shutdown` and `xcrun simctl boot`"
            )
        );
    }

    /// <summary>What <c>call.check()</c> would answer.</summary>
    internal static DriverFailure? Ended(Call call)
    {
        try
        {
            call.Check();
            return null;
        }
        catch (DriverFailureException failure)
        {
            return failure.Failure;
        }
    }

    /// <summary>What a thread sends back once: a value, a failure, a panic, or that there will be none. .NET-only: a channel of one.</summary>
    internal sealed class Answer<T>
    {
        private readonly TaskCompletionSource _sent = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private T _value = default!;
        private ExceptionDispatchInfo? _failure;

        public ExceptionDispatchInfo? Panic => _failure?.SourceException is DriverFailureException ? null : _failure;

        /// <summary>The work never started, and nothing was sent.</summary>
        public bool Lost { get; private set; }

        public void Run(Func<T> work)
        {
            try
            {
                _value = work();
            }
#pragma warning disable CA1031 // It goes on in the caller.
            catch (Exception error)
#pragma warning restore CA1031
            {
                _failure = ExceptionDispatchInfo.Capture(error);
            }

            _sent.TrySetResult();
        }

        public void Drop()
        {
            Lost = true;
            _sent.TrySetResult();
        }

        public bool Wait(TimeSpan limit) => _sent.Task.Wait(limit);

        public T Value()
        {
            _failure?.Throw();
            return _value;
        }
    }
}

/// <summary>The thread of one session, and what it owns.</summary>
/// <typeparam name="TState">What the thread builds, and alone uses.</typeparam>
internal sealed class Worker<TState> : IDisposable
{
    private readonly BlockingCollection<Action<TState>> _jobs;
    private readonly ManualResetEventSlim _ended;

    /// <summary>Set by whatever changes the device, so a failure after it is delivered.</summary>
    private readonly AtomicBool _touched;

    private int _stopped;

    private Worker(BlockingCollection<Action<TState>> jobs, ManualResetEventSlim ended, AtomicBool touched)
    {
        _jobs = jobs;
        _ended = ended;
        _touched = touched;
    }

    /// <summary>Set once the thread let go of the device.</summary>
    internal ManualResetEventSlim Ended => _ended;

    /// <summary>
    /// Starts the thread, and builds what it owns there. <paramref name="touched"/> is the flag that state sets. The thread
    /// keeps <paramref name="hold"/> until it ends, however long after its session that is: a call that is stuck can still act
    /// on the device.
    /// </summary>
    public static Worker<TState> Start(
        string name,
        AtomicBool touched,
        IDisposable? hold,
        Call call,
        Func<Call, TState> build
    )
    {
        // Neither is disposed: the thread may use them long after this worker is gone.
        var jobs = new BlockingCollection<Action<TState>>();
        var ended = new ManualResetEventSlim();
        var built = new Worker.Answer<bool>();
        var worker = new Worker<TState>(jobs, ended, touched);

        void Run()
        {
            TState? state = default;
            built.Run(() =>
                ObjC.AutoreleasePool(() =>
                {
                    state = build(call);
                    return true;
                })
            );
            // A build that failed leaves no state, and the caller that gave up takes no more jobs.
            foreach (var job in jobs.GetConsumingEnumerable())
            {
                if (state is not null)
                {
                    ObjC.AutoreleasePool(() =>
                    {
                        job(state);
                        return true;
                    });
                }
            }

            ObjC.AutoreleasePool(() =>
            {
                (state as IDisposable)?.Dispose();
                return true;
            });
            hold?.Dispose();
            ended.Set();
        }

        try
        {
            try
            {
                Worker.Spawn(name, Run);
            }
            catch
            {
                // No thread will let go of the device.
                hold?.Dispose();
                throw;
            }

            if (!Worker.AwaitAnswer(call, built))
            {
                throw Worker.Stopped(call);
            }

            built.Value();
        }
        catch
        {
            jobs.CompleteAdding();
            throw;
        }

        return worker;
    }

    /// <summary>Runs work that only reads the device.</summary>
    public T Read<T>(Call call, Func<TState, Call, T> work) => Run(call, false, work);

    /// <summary>Runs work that changes the device, or the app. Its failure is delivered once something was sent.</summary>
    public T Act<T>(Call call, Func<TState, Call, T> work) => Run(call, true, work);

    /// <summary>Ends the thread and waits until it let go of the device, or for <paramref name="limit"/>.</summary>
    public void Stop(TimeSpan limit)
    {
        if (Interlocked.Exchange(ref _stopped, 1) == 0)
        {
            _jobs.CompleteAdding();
            _ended.Wait(limit);
        }
    }

    public void Dispose() => Stop(TimeSpan.FromSeconds(2));

    private T Run<T>(Call call, bool acts, Func<TState, Call, T> work)
    {
        call.Check();
        var answer = new Worker.Answer<T>();
        var started = new AtomicBool();

        void Job(TState state)
        {
            // Its caller may have given up while an earlier call was stuck.
            if (Worker.Ended(call) is not null)
            {
                answer.Drop();
                return;
            }

            _touched.Store(false);
            started.Store(true);
            answer.Run(() =>
            {
                try
                {
                    return work(state, call);
                }
                catch (DriverFailureException failure) when (acts && _touched.Load())
                {
                    throw new DriverFailureException(failure.Failure.AsDelivered());
                }
            });
        }

        try
        {
            _jobs.Add(Job);
        }
        catch (InvalidOperationException)
        {
            throw new DriverFailureException(
                DriverFailure.Engine("the simulator's thread has ended").WithHint("open the session again")
            );
        }

        if (Worker.AwaitAnswer(call, answer))
        {
            return answer.Value();
        }

        var stopped = Worker.Stopped(call);
        // What the stuck call does from here on is anyone's guess.
        throw acts && started.Load() ? new DriverFailureException(stopped.Failure.AsDelivered()) : stopped;
    }
}
