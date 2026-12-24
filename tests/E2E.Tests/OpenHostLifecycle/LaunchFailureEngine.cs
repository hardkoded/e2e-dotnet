// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Reports;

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
        Func<Task>? onDispose = null,
        bool withInit = false
    ) =>
        Handle = EngineManifest.DefineEngine(
            Toy(spec =>
                spec with
                {
                    Init = withInit ? _ => Task.CompletedTask : null,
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

    /// <summary>Upstream's <c>toy</c> root: a root with a Save and a Cancel button (<c>engine-protocol.test.ts</c>'s <c>ROOT</c>, removed with the protocol, #3246).</summary>
    private static readonly SemanticNode RootNode = new(
        new NodeRef("root", ""),
        "root",
        null,
        [Node("n1", "Save"), Node("n2", "Cancel")]
    );

    private static SemanticNode Node(string id, string name, string role = "button") =>
        new(new NodeRef(id, ""), role, name);

    /// <summary>Upstream's <c>toy</c>: an engine that observes <see cref="RootNode"/>, with <paramref name="extra"/> changing it.</summary>
    private static EngineSpec Toy(Func<EngineSpec, EngineSpec> extra) =>
        extra(
            new EngineSpec
            {
                AppIdentity = (_, _) => "test-app",
                Name = "toy",
                Version = "1.0.0",
                Platform = "toy",
                Observe = (_, _) =>
                    Task.FromResult(new EngineSnapshot(RootNode, new ViewportSize { Width = 1280, Height = 720 })),
            }
        );

    public EngineHandle Handle { get; }

    public int AttemptsStarted => Volatile.Read(ref _started);

    public int AttemptsEnded => Volatile.Read(ref _ended);

    public int Disposes => Volatile.Read(ref _disposes);

    public int Finishes => Volatile.Read(ref _finishes);
}
