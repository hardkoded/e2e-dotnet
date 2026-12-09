// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.Agent;

/// <summary>A document engine that counts every observation the agent takes.</summary>
internal sealed class ObservationCountingEngine
{
    private int _observations;

    public ObservationCountingEngine(DocumentWorld world) =>
        Handle = EngineHandleWrap.Wrap(E2E.Engine.EngineHandleAdapter.ToHandle(new DocumentEngine(world)), spec =>
            spec with
            {
                Observe = (context, options) =>
                {
                    Interlocked.Increment(ref _observations);
                    return spec.Observe!(context, options);
                },
                // A locate resolved over a look, as the session this replaces did.
                Locate = (expression, context) =>
                {
                    Interlocked.Increment(ref _observations);
                    return spec.Locate!(expression, context);
                },
            }
        );

    /// <summary>The handle of this engine, over the document engine's.</summary>
    public EngineHandle Handle { get; }

    public int Observations => Volatile.Read(ref _observations);
}
