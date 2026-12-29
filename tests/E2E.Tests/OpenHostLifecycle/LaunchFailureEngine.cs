// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Reports;

namespace E2E.Tests.OpenHostLifecycle;

/// <summary>
/// An engine that counts its attempts and runs a hook at each end of one. Upstream's <c>createFakeEngine</c> (<c>tests/helpers/fake-engine.ts</c>)
/// with its <c>onOpen</c>, <c>onClose</c> and <c>onDispose</c> options and its <c>opens</c>, <c>closes</c> and <c>disposes</c> of its <c>stats()</c>.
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
        Engine = new Engine<object>
        {
            Name = "toy",
            Version = "1.0.0",
            Platform = "toy",
            AppIdentity = (_, _) => "test-app",
            // The finish runs after the last worker is gone, as the old engine's Finish hook did.
            Prepare = _ =>
                Task.FromResult(
                    new EnginePrepareResult<object>
                    {
                        Dispose = _ =>
                        {
                            Interlocked.Increment(ref _finishes);
                            return Task.CompletedTask;
                        },
                    }
                ),
            Start = _ =>
                Task.FromResult(
                    new EngineWorker
                    {
                        Open = async open =>
                        {
                            var index = Interlocked.Increment(ref _started) - 1;
                            try
                            {
                                if (onStartAttempt is not null)
                                {
                                    await onStartAttempt(index).ConfigureAwait(false);
                                }
                            }
                            catch (Exception cause)
                            {
                                // A failed open ends what it acquired, as the fake's open disposes the handle it was building.
                                Exception? ending = null;
                                try
                                {
                                    Interlocked.Increment(ref _ended);
                                    if (onEndAttempt is not null)
                                    {
                                        await onEndAttempt().ConfigureAwait(false);
                                    }
                                }
                                catch (Exception endCause)
                                {
                                    ending = endCause;
                                }

                                if (ending is not null)
                                {
                                    throw new AggregateException(cause, ending);
                                }

                                throw;
                            }

                            return new EngineSessionHandle
                            {
                                Observe = (_, _) =>
                                    Task.FromResult(
                                        new EngineSnapshot(RootNode, new ViewportSize { Width = 1280, Height = 720 })
                                    ),
                                Dispose = async _ =>
                                {
                                    Interlocked.Increment(ref _ended);
                                    if (onEndAttempt is not null)
                                    {
                                        await onEndAttempt().ConfigureAwait(false);
                                    }
                                },
                            };
                        },
                        Dispose = async _ =>
                        {
                            Interlocked.Increment(ref _disposes);
                            if (onDispose is not null)
                            {
                                await onDispose().ConfigureAwait(false);
                            }
                        },
                    }
                ),
        };

    /// <summary>Upstream's <c>toy</c> root: a root with a Save and a Cancel button (<c>engine-protocol.test.ts</c>'s <c>ROOT</c>, removed with the protocol, #3246).</summary>
    private static readonly SemanticNode RootNode = new(
        new NodeRef("root", ""),
        "root",
        null,
        [Node("n1", "Save"), Node("n2", "Cancel")]
    );

    private static SemanticNode Node(string id, string name, string role = "button") =>
        new(new NodeRef(id, ""), role, name);

    /// <summary>This engine.</summary>
    public Engine<object> Engine { get; }

    public int AttemptsStarted => Volatile.Read(ref _started);

    public int AttemptsEnded => Volatile.Read(ref _ended);

    public int Disposes => Volatile.Read(ref _disposes);

    public int Finishes => Volatile.Read(ref _finishes);
}
