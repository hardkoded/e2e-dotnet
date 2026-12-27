// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Reports;
using E2E.Tests.AgentAct;
using static E2E.Tests.AgentAct.CounterPage;

namespace E2E.Tests.AgentGrammarTools;

/// <summary>
/// Upstream's <c>describe('a same-turn pass on a step recorded for replay')</c> of <c>agent-grammar-tools.test.ts</c>: a step that
/// records checks asks for the result of the last action, and discards checks the model sends alongside the action.
/// </summary>
public sealed class ASameTurnPassOnAStepRecordedForReplayTests
{
    [Fact]
    public async Task Asks_for_observed_results_and_discards_checks_sent_alongside_the_action()
    {
        var count = 0;
        var taps = 0;
        var guessed = new[]
        {
            new
            {
                role = "status",
                name = "Counter",
                check = "exact",
                expected = "5",
            },
        };
        var model = new ScriptedModel(_ =>
            Batch(
                ModelResponses.Call("tap", new { target = "n1" }),
                ModelResponses.Call(
                    "complete_step",
                    new
                    {
                        status = "passed",
                        summary = "tapped Increment",
                        verify = guessed,
                    }
                )
            )
        );
        var context = AgentStepContextFactory.Create(
            recordChecks: _ => ReplayCheckDecision.Reject("not observed"),
            observe: () =>
                new ExecutorObservation($"#n1 button \"Increment\"\n#n2 status \"Counter\" \"{count}\"")
                {
                    Revision = count.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    Viewport = new TraceViewport(800, 600),
                },
            action: (name, _) =>
            {
                if (name == "TapAsync")
                {
                    taps++;
                    count++;
                }

                return Task.CompletedTask;
            },
            model: model
        );

        var verdict = await DefaultAgent.CreateBuiltInAgent().RunStepAsync(context, CancellationToken.None);

        Assert.Equal(new StepVerdict(StepVerdictStatus.Passed, "tapped Increment"), verdict);
        Assert.Equal(1, taps);
        Assert.Single(model.Requests);
        Assert.Contains("Read the result of the last action", model.Requests[0].System, StringComparison.Ordinal);
        Assert.DoesNotContain("conclude before seeing", model.Requests[0].System, StringComparison.Ordinal);
    }
}
