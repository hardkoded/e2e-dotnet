// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;

namespace E2E.Tests.AgentPhases;

/// <summary>Upstream's <c>describe("a step's failed tool call")</c> of <c>agent-phases.test.ts</c>.</summary>
public sealed class AStepsFailedToolCallTests
{
    [Fact]
    public async Task Shows_no_line_of_a_secret_split_over_lines_in_the_message_the_tool_failed_with()
    {
        var ledger = global::E2E.Tests.SecretLedger.Ledger.Of(("tok", "half-one-77\nhalf-two-77"));
        var steps = new StepRecorder("attempt");
        try
        {
            await steps.RunAsync(StepKind.Agent, "agent.act", "probe", async () =>
            {
                try
                {
                    await Phases.InstrumentPhaseAsync(
                        new PhaseHost(steps, DebugTrace.Off, ledger.Redact),
                        new PhaseSpec(StepEventKind.Engine, Phases.Action, "tool:read"),
                        () =>
                            Task.FromException<int>(
                                new InvalidOperationException("read half-one-77\nhalf-two-77 failed")
                            )
                    );
                }
                catch (InvalidOperationException ex)
                {
                    Assert.NotNull(ex);
                }

                throw new InvalidOperationException("end the step");
            });
        }
        catch (InvalidOperationException ex)
        {
            Assert.Equal("end the step", ex.Message);
        }

        var failed = Assert.Single(steps.All()[0].Events, candidate => candidate.Kind == StepEventKind.Engine);
        Assert.Equal("tool:read: read <secret:tok> failed", failed.Detail);
    }
}
