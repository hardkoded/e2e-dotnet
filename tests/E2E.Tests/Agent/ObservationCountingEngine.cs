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
        Engine = EngineDefinitionWrap.Wrap(E2E.Engine.DocumentEngine.Create(world), handle =>
        {
            var observe = handle.Observe!;
            var locate = handle.Locate!;
            return handle with
            {
                Observe = (options, call) =>
                {
                    Interlocked.Increment(ref _observations);
                    return observe(options, call);
                },
                // A locate resolved over a look, as the session this replaces did.
                Locate = (expression, call) =>
                {
                    Interlocked.Increment(ref _observations);
                    return locate(expression, call);
                },
            };
        });

    /// <summary>The engine, over the document engine's.</summary>
    public Engine<object> Engine { get; }

    public int Observations => Volatile.Read(ref _observations);
}
