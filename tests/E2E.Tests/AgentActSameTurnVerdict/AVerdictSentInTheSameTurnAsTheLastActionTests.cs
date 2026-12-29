// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using E2E.Internal;
using E2E.Tests.AgentAct;
using static E2E.Tests.AgentAct.CounterPage;
using static E2E.Tests.AgentActSameTurnVerdict.AgentActSameTurnVerdictHelpers;
using static E2E.Tests.CoreTests;

namespace E2E.Tests.AgentActSameTurnVerdict;

/// <summary>
/// Upstream's <c>describe('a verdict sent in the same turn as the last action')</c> (<c>agent-act-same-turn-verdict.test.ts</c>): a
/// <c>complete_step</c> the model sends in the same turn as the step's last action waits for that action instead of skipping it, ends the
/// step without a turn spent reading the result, and is refused when the action failed or had no visible effect. A call after it in the
/// turn never runs.
/// </summary>
public sealed class AVerdictSentInTheSameTurnAsTheLastActionTests
{
    [Fact]
    public async Task Runs_the_action_first_and_ends_the_step_in_one_model_call()
    {
        var model = new ScriptedModel(request =>
            request.Messages.Count(message => message.Role == "tool") > 0
                ? throw new InvalidOperationException("unexpected turn 2")
                : Batch(ModelResponses.Tap("button", "Increment"), Passed)
        );
        var attempt = await RunAsync(
            async ctx =>
            {
                await ctx.Screen.NavigateAsync("/");
                await ctx.Agent.ActAsync("tap Increment once");
                await Expect.That(ctx.Screen.GetByRole("status")).ToHaveTextAsync("1");
            },
            FixtureWorld(),
            model,
            debug: true
        );

        Assert.Null(attempt.Error);
        var step = ActStep(attempt.Steps);
        Assert.Equal(StepStatus.Passed, step.Status);
        Assert.Equal(1, step.Metrics!.ActionSteps);
        Assert.Equal(1, step.Metrics.ModelCalls);
        Assert.Single(model.Requests);

        // The rule that tells the model it may do this goes out with every step.
        Assert.Contains(
            "send that action and then complete_step with status \"passed\" in one reply",
            model.Requests[0].System,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Rejects_a_wrong_result_and_records_a_corrected_node_check_without_repeating_the_tap()
    {
        var directory = TempCache();
        var turn = 0;
        var node = "";
        var model = new ScriptedModel(request =>
        {
            turn++;
            if (turn == 1)
            {
                return ModelResponses.Tap("button", "Increment");
            }

            if (turn == 2)
            {
                var last = request.Messages.Last(message => message.Role == "tool").Content ?? "";
                node = Regex.Match(last, @"#(\S+) status ""Counter""").Groups[1].Value;
                Assert.NotEmpty(node);
            }

            var expected = turn == 2 ? "2" : "1";
            return ModelResponses.Call(
                "complete_step",
                new
                {
                    status = "passed",
                    summary = "tapped once",
                    verify = new[]
                    {
                        new
                        {
                            node,
                            check = "exact",
                            expected,
                        },
                    },
                }
            );
        });
        var attempt = await RunAsync(
            async ctx =>
            {
                await ctx.Screen.NavigateAsync("/");
                await ctx.Agent.ActAsync("tap Increment once");
            },
            FixtureWorld(),
            model,
            cacheDirectory: directory,
            debug: true
        );

        Assert.Null(attempt.Error);
        Assert.Equal(3, model.Requests.Count);
        Assert.Contains(
            "Rejected: check 1 (exact) failed",
            model.Requests[2].Messages.Last(message => message.Role == "tool").Content,
            StringComparison.Ordinal
        );
        Assert.Equal(
            ["complete_step", "observe", "screenshot"],
            model.Requests[2].Tools.Select(tool => tool.Name).Order(StringComparer.Ordinal)
        );
        var file = Assert.Single(BillingSession.Entries(directory));
        var entry = RecordingFiles.ReadFile(file);
        var action = Assert.Single(entry.Actions);
        Assert.Equal("tap", action.Kind);
        var recorded = Assert.Single(entry.Verify!);
        Assert.Equal("exact", recorded.Check);
        Assert.Equal("1", recorded.Expected);
        Assert.DoesNotContain(
            "\"node\":",
            JsonSerializer.Serialize(recorded, JsonDefaults.Options),
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Does_not_cache_a_guessed_result_even_when_the_guess_happens_to_match()
    {
        var directory = TempCache();
        var model = new ScriptedModel(_ =>
            Batch(
                ModelResponses.Tap("button", "Increment"),
                ModelResponses.Call(
                    "complete_step",
                    new
                    {
                        status = "passed",
                        summary = "tapped once",
                        verify = new[]
                        {
                            new
                            {
                                role = "status",
                                check = "exact",
                                expected = "1",
                            },
                        },
                    }
                )
            )
        );
        var attempt = await RunAsync(
            async ctx =>
            {
                await ctx.Screen.NavigateAsync("/");
                await ctx.Agent.ActAsync("tap Increment once");
            },
            FixtureWorld(),
            model,
            cacheDirectory: directory,
            debug: true
        );

        Assert.Null(attempt.Error);
        Assert.Single(model.Requests);
        Assert.Empty(BillingSession.Entries(directory));
    }

    [Fact]
    public async Task Is_refused_when_the_action_had_no_visible_effect_and_the_model_concludes_again()
    {
        var model = new ScriptedModel(request =>
            request.Messages.Any(message => message.Role == "tool")
                ? ModelResponses.Done("failed", "the dead end button did nothing", "ACTION_FAILED")
                : Batch(ModelResponses.Tap("button", "Dead end"), Passed)
        );
        var attempt = await RunAsync(
            async ctx =>
            {
                await ctx.Screen.NavigateAsync("/delayed");
                await ctx.Agent.ActAsync("tap the dead end button");
            },
            FixtureWorld(),
            model,
            debug: true
        );

        Assert.NotNull(attempt.Error);
        Assert.Contains("the dead end button did nothing", attempt.Error.Message, StringComparison.Ordinal);
        Assert.Contains(
            "No listed node changed within the wait after this action",
            ToolResult(model, 1, 0),
            StringComparison.Ordinal
        );
        Assert.Contains(
            "Rejected: tap had no visible effect in this turn",
            ToolResult(model, 1, 1),
            StringComparison.Ordinal
        );
        Assert.Equal(2, ActStep(attempt.Steps).Metrics!.ModelCalls);
    }

    [Fact]
    public async Task Is_taken_when_only_an_earlier_action_of_the_turn_changed_nothing()
    {
        var model = new ScriptedModel(request =>
            request.Messages.Any(message => message.Role == "tool")
                ? throw new InvalidOperationException("unexpected turn 2")
                : Batch(ModelResponses.Tap("button", "Dead end"), ModelResponses.Tap("button", "Continue"), Passed)
        );
        var attempt = await RunAsync(
            async ctx =>
            {
                await ctx.Screen.NavigateAsync("/delayed");
                await ctx.Agent.ActAsync("tap the dead end button, then tap Continue");
                await Expect.That(ctx.Screen.GetByRole("heading", "Second view")).ToBeVisibleAsync();
            },
            FixtureWorld(),
            model,
            debug: true
        );

        Assert.Null(attempt.Error);
        var step = ActStep(attempt.Steps);
        Assert.Equal(2, step.Metrics!.ActionSteps);
        Assert.Equal(1, step.Metrics.ModelCalls);
    }

    [Fact]
    public async Task Is_refused_when_the_action_failed()
    {
        var model = new ScriptedModel(request =>
            request.Messages.Any(message => message.Role == "tool")
                ? Batch(ModelResponses.Tap("button", "Increment"), Passed)
                : Batch(ModelResponses.Call("tap", new { target = "n99999" }), Passed)
        );
        var attempt = await RunAsync(
            async ctx =>
            {
                await ctx.Screen.NavigateAsync("/");
                await ctx.Agent.ActAsync("tap Increment once");
                await Expect.That(ctx.Screen.GetByRole("status")).ToHaveTextAsync("1");
            },
            FixtureWorld(),
            model,
            debug: true
        );

        Assert.Null(attempt.Error);
        Assert.Matches("^tap #?n99999 failed: ", ToolResult(model, 1, 0));
        Assert.Contains("Rejected: tap failed in this turn", ToolResult(model, 1, 1), StringComparison.Ordinal);
        Assert.Equal(2, ActStep(attempt.Steps).Metrics!.ModelCalls);
    }

    [Fact]
    public async Task Is_refused_when_the_SDK_turned_the_action_away_before_it_ran()
    {
        var model = new ScriptedModel(request =>
            request.Messages.Any(message => message.Role == "tool")
                ? Batch(ModelResponses.Tap("button", "Increment"), Passed)
                : Batch(ModelResponses.Call("tap", new { target = 42 }), Passed)
        );
        var attempt = await RunAsync(
            async ctx =>
            {
                await ctx.Screen.NavigateAsync("/");
                await ctx.Agent.ActAsync("tap Increment once");
                await Expect.That(ctx.Screen.GetByRole("status")).ToHaveTextAsync("1");
            },
            FixtureWorld(),
            model,
            debug: true
        );

        Assert.Null(attempt.Error);
        Assert.Contains("Rejected: tap did not run in this turn", ToolResult(model, 1, 1), StringComparison.Ordinal);
        var step = ActStep(attempt.Steps);
        Assert.Equal(1, step.Metrics!.ActionSteps);
        Assert.Equal(2, step.Metrics.ModelCalls);
    }

    [Fact]
    public async Task Runs_nothing_the_model_sent_after_it()
    {
        var model = new ScriptedModel(request =>
            request.Messages.Any(message => message.Role == "tool")
                ? throw new InvalidOperationException("unexpected turn 2")
                : Batch(Passed, ModelResponses.Tap("button", "Increment"))
        );
        var attempt = await RunAsync(
            async ctx =>
            {
                await ctx.Screen.NavigateAsync("/");
                await ctx.Agent.ActAsync("tap Increment once");
                await Expect.That(ctx.Screen.GetByRole("status")).ToHaveTextAsync("0");
            },
            FixtureWorld(),
            model,
            debug: true
        );

        Assert.Null(attempt.Error);
        var step = ActStep(attempt.Steps);
        Assert.Equal(0, step.Metrics!.ActionSteps);
        Assert.Equal(1, step.Metrics.ModelCalls);
    }

    [Fact]
    public async Task Answers_a_call_sent_after_it_without_that_tools_own_renderer()
    {
        var ran = 0;
        var turns = 0;
        var model = new ScriptedModel(request =>
        {
            if (turns++ > 0)
            {
                throw new InvalidOperationException(
                    "unexpected turn 2: " + request.Messages.LastOrDefault(message => message.Role == "tool")?.Content
                );
            }

            return Batch(Passed, ModelResponses.Call("check", new { }));
        });
        var executor = ToolLoop.CreateToolLoopExecutor(
            new ToolLoopExecutorOptions
            {
                Name = "check-only",
                Version = "1",
                BuildPrompt = context => Task.FromResult(context.Step.Instruction),
                Tools = (_, _) =>
                    [
                        ToolLoopTool.FromResult(
                            new ModelTool
                            {
                                Name = "check",
                                Description = "Run the check",
                                Parameters = JsonDocument
                                    .Parse("""{ "type": "object", "properties": {} }""")
                                    .RootElement,
                            },
                            (_, _) =>
                            {
                                ran++;
                                return Task.FromResult<JsonNode?>(
                                    new JsonObject { ["rows"] = new JsonArray("a", "b") }
                                );
                            },
                            (_, output) => new AgentToolModelOutput.Text($"{output!["rows"]!.AsArray().Count} rows")
                        ),
                    ],
            }
        );
        var attempt = await RunAsync(
            async ctx =>
            {
                await ctx.Screen.NavigateAsync("/");
                await ctx.Agent.ActAsync("run the check");
            },
            FixtureWorld(),
            model,
            executor: executor
        );

        Assert.Null(attempt.Error);
        Assert.Equal(0, ran);
    }
}
