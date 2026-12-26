// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.LocatorEngine;

/// <summary>
/// Wraps an engine and records the origin of every action it is asked to perform (.NET-only): what <c>makeEngine</c> in upstream's
/// <c>locator-engine.test.ts</c> records at its fake session, here at the real session a test's step reaches. An action that reaches the
/// session without a context is not recorded, so a caller that never says who acts fails the test.
/// </summary>
internal sealed class OriginRecordingEngine
{
    private readonly List<OperationOrigin> _origins = [];

    public OriginRecordingEngine(Engine<object> inner)
    {
        Engine = EngineDefinitionWrap.Wrap(inner, handle =>
        {
            var perform = handle.Perform!;
            return handle with
            {
                Perform = (nodeRef, action, call) =>
                {
                    lock (_origins)
                    {
                        _origins.Add(call.Origin);
                    }

                    return perform(nodeRef, action, call);
                },
            };
        });
    }

    /// <summary>The engine, over the inner engine's.</summary>
    public Engine<object> Engine { get; }

    public IReadOnlyList<OperationOrigin> Origins
    {
        get
        {
            lock (_origins)
            {
                return [.. _origins];
            }
        }
    }
}
