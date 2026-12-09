// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Reports;

namespace E2E.Tests.Traces;

/// <summary>
/// Test helper: stands for the fake engine of upstream's <c>engine-contract</c> and <c>skip-after-failure</c> tests whose
/// <c>endAttempt</c> throws <paramref name="failure"/>.
/// </summary>
internal sealed class FailingCloseEngine(Exception failure)
{
    private int _endings;

    /// <summary>The handle of this engine.</summary>
    public EngineHandle Handle =>
        EngineManifest.DefineEngine(
            new EngineSpec
            {
                Name = "fake",
                Version = "test",
                SpiVersion = EngineManifest.SpiVersion,
                Platform = "fake",
                Observe = (context, options) =>
                    Task.FromResult(
                        new EngineSnapshot(
                            new SemanticNode(new NodeRef("root", ""), Role: "document"),
                            new ViewportSize { Width = 0, Height = 0 }
                        )
                    ),
                StartAttempt = context =>
                {
                    Volatile.Write(ref _endings, 0);
                    return Task.CompletedTask;
                },
                // The harness ends an attempt through the target and again through the starter: the close fails once, as the
                // session this replaces was disposed once.
                EndAttempt = _ =>
                    Interlocked.Increment(ref _endings) == 1 ? Task.FromException(failure) : Task.CompletedTask,
            }
        );
}
