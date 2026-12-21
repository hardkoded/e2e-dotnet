// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.ToolLoopToolChoice;
using static E2E.Tests.CoreTests;

namespace E2E.Tests.ToolLoopOverflow;

/// <summary>Upstream's <c>describe('act observation budget')</c> of <c>tool-loop-overflow.test.ts</c>, which e2e-inc/e2e#2723 added.</summary>
public sealed class ActObservationBudgetTests
{
    /// <summary>The bytes of the opening screen one act step on the big screen sends under a 20,000-token ceiling.</summary>
    private static async Task<int> OpeningScreenBytes(
        string instruction,
        Dictionary<string, object?>? parameters = null
    )
    {
        var loop = new FakeLoopModel(_ => ModelResponses.Done("passed", "read the rows"));
        var attempt = await RunAsync(
            async ctx =>
            {
                await ctx.Screen.NavigateAsync("/big");
                await ctx.Agent.ActAsync(
                    instruction,
                    parameters is null ? null : new ActOptions { Params = parameters }
                );
            },
            new DocumentWorld().Map("/big", page =>
            {
                for (var i = 0; i < 600; i++)
                {
                    page.Paragraph("row " + i + " " + new string('x', 40));
                }
            }),
            loop.Model,
            maxInputTokens: 20_000,
            debug: true
        );

        Assert.Null(attempt.Error);
        return attempt.Steps!.First(step => step.Api == "agent.act").Metrics!.ObservationBytes;
    }

    [Fact]
    public async Task Cuts_the_screen_by_the_step_params_every_turn_resends_as_it_does_by_the_instruction()
    {
        var filler = new string('y', 6_000);
        var plain = await OpeningScreenBytes("read the rows");
        var longInstruction = await OpeningScreenBytes($"read the rows {filler}");
        var longParams = await OpeningScreenBytes("read the rows", new() { ["note"] = filler });

        Assert.True(longInstruction < plain - 5_000);
        // Equal-sized text costs the screen the same whether it rides the instruction or the params; the two differ by the JSON
        // wrapping and the line the cut lands on.
        Assert.True(Math.Abs(longParams - longInstruction) < 100);
    }
}
