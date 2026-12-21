// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.AgentAct;

namespace E2E.Tests.JudgmentInstruction;

/// <summary>
/// <c>agent.assert</c>, <c>agent.waitFor</c> and <c>agent.extract</c> refuse an instruction that is null or holds only whitespace before
/// the judge is asked anything, and pass every other one on as written. Ported from upstream <c>judgment-instruction.test.ts</c>
/// (<c>describe('judgment instructions')</c>). Upstream runs one project for the describe and reads each result from its report; the port
/// runs each <c>it</c> in its own session with a scripted judge in place of upstream's fake model.
/// Partial: upstream also refuses <c>5</c> ("a number"); the port types the instruction as a string, so that shape cannot be built.
/// </summary>
public sealed class JudgmentInstructionsTests
{
    // A secret written decomposed: NFC would compose it into text the ledger no longer matches.
    private const string Secret = "synthetic-probe-café-777";

    private static readonly string Long = new('x', 9_000);

    public static TheoryData<string, string, string?> InvalidCases()
    {
        var data = new TheoryData<string, string, string?>();
        foreach (var api in new[] { "agent.assert", "agent.waitFor", "agent.extract" })
        {
            data.Add(api, "empty", "");
            data.Add(api, "blank", "  \n\t ");
            data.Add(api, "undefined", null);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(InvalidCases))]
    public async Task Refuses_an_instruction_before_any_model_call(string api, string label, string? instruction)
    {
        Assert.NotNull(label);
        var judge = Judge();
        await using var session = await StartAsync(judge);
        await session.Screen.NavigateAsync("/");

        var error = await Assert.ThrowsAsync<TestException>(() => Call(session, api, instruction!));

        Assert.Equal("INVALID_ARGUMENT", error.Code);
        Assert.Contains(api + " requires a non-empty instruction", error.Message, StringComparison.Ordinal);
        Assert.Empty(judge.Requests);
    }

    [Fact]
    public async Task Asks_the_model_only_for_the_valid_instructions_as_written_and_redacted()
    {
        var judge = Judge();
        await using var session = await StartAsync(judge);
        session.Register("probe", Secret);
        await session.Screen.NavigateAsync("/");

        foreach (var api in new[] { "agent.assert", "agent.waitFor", "agent.extract" })
        {
            await Call(session, api, "look for " + Secret);
            await Call(session, api, Long);
        }

        var sent = judge.Requests.Select(request => request.Messages[0].Content ?? "").ToList();
        Assert.Equal(6, sent.Count);
        Assert.Equal(3, sent.Count(text => text.Contains("look for <secret:probe>", StringComparison.Ordinal)));
        Assert.Equal(3, sent.Count(text => text.Contains(Long, StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Keeps_a_decomposed_secret_out_of_the_model_input_and_the_report()
    {
        var judge = Judge();
        await using var session = await StartAsync(judge);
        session.Register("probe", Secret);
        await session.Screen.NavigateAsync("/");
        foreach (var api in new[] { "agent.assert", "agent.waitFor", "agent.extract" })
        {
            await Call(session, api, "look for " + Secret);
        }

        session.Complete();
        var text =
            string.Join(
                '\n',
                judge.Requests.Select(request =>
                    request.System + "\n" + string.Join('\n', request.Messages.Select(message => message.Content))
                )
            )
            + "\n"
            + string.Join('\n', session.Steps().Select(step => step.Label));
        foreach (var value in new[] { Secret, Secret.Normalize(System.Text.NormalizationForm.FormC) })
        {
            Assert.DoesNotContain(value, text, StringComparison.Ordinal);
        }
    }

    private static Task Call(E2ESession session, string api, string instruction) =>
        api switch
        {
            "agent.assert" => session.Agent.AssertAsync(instruction),
            "agent.waitFor" => session.Agent.WaitForAsync(
                instruction,
                new WaitForOptions { Interval = TimeSpan.FromMilliseconds(100) }
            ),
            _ => session.Agent.ExtractAsync<Reading>(instruction),
        };

    private static ScriptedModel Judge() =>
        new(request =>
            request.SchemaName == "agent-extract-2"
                ? ModelResponses.Extraction(new { counter = "0" })
                : ModelResponses.Judgment("holds", "the observation supports it")
        );

    private static Task<E2ESession> StartAsync(ScriptedModel judge) =>
        E2ESession.StartAsync(
            new E2ESessionOptions
            {
                EngineHandle = E2E.Engine.DocumentEngine.Create(CounterPage.World()),
                Model = judge,
                Judge = judge,
                BaseUrl = "https://app.test",
                TestTitle = "judgment instructions",
                AssertionTimeout = TimeSpan.FromSeconds(5),
                TestTimeout = TimeSpan.FromSeconds(20),
            }
        );

    private sealed class Reading
    {
        public string Counter { get; set; } = "";
    }
}
