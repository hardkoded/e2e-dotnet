// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Reports;
using E2E.Tests.Helpers;

namespace E2E.Tests.HandleSessionGuards;

/// <summary>
/// Upstream: packages/e2e/tests/unit/handle-session-guards.test.ts, <c>describe('HandleSession app lifecycle')</c>. The port oversees the
/// handle's app calls through <see cref="EngineSessionHandle"/>; its <c>Observe</c> is checked for a caller that abandoned the capture.
/// </summary>
public sealed class HandleSessionAppLifecycleTests
{
    private static ITargetSession Open(EngineSessionHandle handle) =>
        EngineSessionFactory.CreateEngineSession(
            new EngineSessionOptions
            {
                Engine = handle,
                EngineName = "toy",
                TargetName = "toy",
            }
        );

    [Fact]
    public async Task Discards_a_replay_capture_that_returns_after_its_caller_abandoned_it()
    {
        using var caller = new CancellationTokenSource();
        var session = Open(
            new EngineSessionHandle
            {
                Dispose = _ => Task.CompletedTask,
                Observe = (_, _) =>
                {
                    caller.Cancel();
                    return Task.FromResult(
                        new EngineSnapshot(
                            new SemanticNode(new NodeRef("late", "1"), Role: "window"),
                            new ViewportSize { Width = 1, Height = 1 }
                        )
                    );
                },
            }
        );

        var error = await Assert.ThrowsAsync<EngineException>(() =>
            session.ObserveAsync(Snapshot.Operation with { Signal = caller.Token })
        );
        Assert.Equal("CANCELLED", error.Code);
    }
}
