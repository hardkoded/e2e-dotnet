// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using static E2E.Tests.EngineProtocol.OverLoopback;

namespace E2E.Tests.OpenHostLifecycle;

/// <summary>
/// An engine handle that counts its attempts and runs a hook at each end of one. Upstream's <c>createFakeEngine</c> (<c>tests/helpers/fake-engine.ts</c>)
/// with its <c>onStartAttempt(context, index)</c>, <c>onEndAttempt</c> and <c>onDispose</c> options and the <c>attemptsStarted</c>, <c>attemptsEnded</c>
/// and <c>disposes</c> of its <c>stats()</c>. A handle, because only a handle has an <c>EndAttempt</c> that runs after a start that threw.
/// </summary>
internal sealed class LaunchFailureEngine
{
    private int _started;
    private int _ended;
    private int _disposes;
    private int _finishes;

    public LaunchFailureEngine(
        Func<int, Task>? onStartAttempt = null,
        Func<Task>? onEndAttempt = null,
        Func<Task>? onDispose = null
    ) =>
        Handle = EngineManifest.DefineEngine(
            Toy(spec =>
                spec with
                {
                    StartAttempt = async _ =>
                    {
                        var index = Interlocked.Increment(ref _started) - 1;
                        if (onStartAttempt is not null)
                        {
                            await onStartAttempt(index).ConfigureAwait(false);
                        }
                    },
                    EndAttempt = async _ =>
                    {
                        Interlocked.Increment(ref _ended);
                        if (onEndAttempt is not null)
                        {
                            await onEndAttempt().ConfigureAwait(false);
                        }
                    },
                    Dispose = async _ =>
                    {
                        Interlocked.Increment(ref _disposes);
                        if (onDispose is not null)
                        {
                            await onDispose().ConfigureAwait(false);
                        }
                    },
                    Finish = _ =>
                    {
                        Interlocked.Increment(ref _finishes);
                        return Task.CompletedTask;
                    },
                }
            )
        );

    public EngineHandle Handle { get; }

    public int AttemptsStarted => Volatile.Read(ref _started);

    public int AttemptsEnded => Volatile.Read(ref _ended);

    public int Disposes => Volatile.Read(ref _disposes);

    public int Finishes => Volatile.Read(ref _finishes);
}
