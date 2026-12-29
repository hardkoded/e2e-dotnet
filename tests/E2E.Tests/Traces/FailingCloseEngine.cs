// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Reports;

namespace E2E.Tests.Traces;

/// <summary>
/// Test helper: stands for the fake engine of upstream's <c>engine-contract</c> and <c>skip-after-failure</c> tests whose
/// handle's <c>Dispose</c> throws <paramref name="failure"/>.
/// </summary>
internal sealed class FailingCloseEngine(Exception failure)
{
    private int _endings;

    /// <summary>This engine.</summary>
    public Engine<object> Engine => TestEngines.Of("fake", Open, version: "test");

    private EngineSessionHandle Open()
    {
        Volatile.Write(ref _endings, 0);
        return new EngineSessionHandle
        {
            Observe = (_, _) =>
                Task.FromResult(
                    new EngineSnapshot(
                        new SemanticNode(new NodeRef("root", ""), Role: "document"),
                        new ViewportSize { Width = 0, Height = 0 }
                    )
                ),
            // The close fails once, as the session this replaces was disposed once.
            Dispose = _ => Interlocked.Increment(ref _endings) == 1 ? Task.FromException(failure) : Task.CompletedTask,
        };
    }
}
