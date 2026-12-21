// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using static E2E.Tests.CoreTests;

namespace E2E.Tests.ToolLoopToolChoice;

/// <summary>The "tool loop downgraded tool choice" describe. The port ends a step with <c>done</c>, where upstream's tool is <c>complete_step</c>.</summary>
public sealed class ToolLoopDowngradedToolChoiceTests
{
    /// <summary>The warning the AI SDK's Anthropic provider attaches when it sends <c>auto</c> in place of a forced choice.</summary>
    private static readonly ModelWarning Downgrade = new(
        "unsupported",
        "toolChoice",
        "toolChoice 'required' is not supported by this model because it rejects forced tool use. Using 'auto' instead."
    );

    private static DocumentWorld Page() => new DocumentWorld().Map("/start", page => page.Button("Peek"));

    private static ModelResponse Done() => ModelResponses.Done("passed", "done");

    /// <summary>A provider that rewrites every forced choice to <c>auto</c> and says so only as a call warning.</summary>
    private static Func<LoopCall, ModelResponse> DowngradingForcedChoice(Func<LoopCall, ModelResponse> respond) =>
        call =>
        {
            var answer = respond(call);
            return call.ToolChoice == "auto"
                ? answer
                : new ModelResponse
                {
                    Content = answer.Content,
                    ToolCalls = answer.ToolCalls,
                    Warnings = [Downgrade],
                };
        };

    [Fact]
    public async Task Continues_the_step_with_auto_under_the_same_instructions_once_the_provider_reports_a_downgrade()
    {
        var loop = new FakeLoopModel(
            DowngradingForcedChoice(call => call.Turn == 1 ? ModelResponses.Call("peek", new { }) : Done())
        );
        ActResult? result = null;

        var attempt = await RunAsync(
            async ctx =>
            {
                await ctx.Screen.NavigateAsync("/start");
                result = await ctx.Agent.ActAsync("look around");
            },
            Page(),
            loop.Model,
            agentTools: ToolLoopForcedToolChoiceTests.Peek()
        );

        Assert.Null(attempt.Error);
        // The downgraded turn succeeded, so nothing is sent again, and the next request keeps the system prompt its reasoning is bound to.
        Assert.Equal(["required", "auto"], loop.Calls.Select(call => call.ToolChoice));
        Assert.Contains("Reply with tool calls only", loop.Calls[0].System, StringComparison.Ordinal);
        Assert.Equal(loop.Calls[0].System, loop.Calls[1].System);
        Assert.Equal(2, result!.ModelCalls);
    }

    [Fact]
    public async Task Retries_with_auto_when_a_downgraded_turn_answers_in_prose()
    {
        var loop = new FakeLoopModel(
            DowngradingForcedChoice(call =>
                call.Turn == 1 ? new ModelResponse { Content = "Let me look around first." } : Done()
            )
        );
        ActResult? result = null;

        var attempt = await RunAsync(
            async ctx =>
            {
                await ctx.Screen.NavigateAsync("/start");
                result = await ctx.Agent.ActAsync("look around");
            },
            Page(),
            loop.Model
        );

        Assert.Null(attempt.Error);
        Assert.Equal(["required", "auto"], loop.Calls.Select(call => call.ToolChoice));
        Assert.Equal(loop.Calls[0].Prompt, loop.Calls[1].Prompt);
        Assert.Equal(loop.Calls[0].System, loop.Calls[1].System);
        // The prose reply was answered and billed before the loop sent the request again.
        Assert.Equal(2, result!.ModelCalls);
    }

    [Theory]
    [InlineData(1, new[] { "tool:complete_step" })]
    [InlineData(4, new[] { "required", "required", "tool:complete_step", "tool:complete_step" })]
    public async Task Stops_at_maxModelCalls_when_the_last_forced_turn_answers_in_prose(
        int maxModelCalls,
        string[] forced
    )
    {
        var loop = new FakeLoopModel(call =>
            call.ToolChoice == "auto" ? Done()
            : maxModelCalls == 1 || call.Turn >= 4 ? new ModelResponse { Content = "Let me look around first." }
            : ModelResponses.Call("peek", new { })
        );

        var attempt = await RunAsync(
            async ctx =>
            {
                await ctx.Screen.NavigateAsync("/start");
                await ctx.Agent.ActAsync("look around", new ActOptions { MaxModelCalls = maxModelCalls });
            },
            Page(),
            loop.Model,
            agentTools: ToolLoopForcedToolChoiceTests.Peek(),
            debug: true
        );

        Assert.Equal("STEP_NO_CONCLUSION", Assert.IsType<AgentException>(attempt.Error).Code);
        Assert.Equal(forced, loop.Calls.Select(call => call.ToolChoice));
        // The prose reply was billed; no retry with auto follows it.
        var step = attempt.Steps!.Single(step => step.Api == "agent.act");
        Assert.Equal(maxModelCalls, step.Metrics!.ModelCalls);
        Assert.DoesNotContain(step.Turns!, turn =>
            turn.Outcome.Contains("retrying with auto", StringComparison.Ordinal)
        );
    }

    [Fact]
    public async Task Starts_later_steps_on_the_same_model_in_auto()
    {
        var loop = new FakeLoopModel(DowngradingForcedChoice(_ => Done()));

        var attempt = await RunAsync(
            async ctx =>
            {
                await ctx.Screen.NavigateAsync("/start");
                await ctx.Agent.ActAsync("first");
                await ctx.Agent.ActAsync("second");
            },
            Page(),
            loop.Model
        );

        Assert.Null(attempt.Error);
        Assert.Equal(["required", "auto"], loop.Calls.Select(call => call.ToolChoice));
        Assert.Equal(loop.Calls[0].System, loop.Calls[1].System);
    }

    private const string Thinking = """{"anthropic":{"thinking":{"type":"enabled","budgetTokens":2048}}}""";

    [Fact]
    public async Task Remembers_a_downgrade_only_for_the_providerOptions_it_came_with()
    {
        // The Anthropic provider downgrades a forced choice under manual thinking and says only toolChoice.
        var loop = new FakeLoopModel(call =>
            call.ProviderOptions is not null && call.ToolChoice != "auto"
                ? new ModelResponse { ToolCalls = Done().ToolCalls, Warnings = [Downgrade] }
                : Done()
        );

        var attempt = await RunAsync(
            async ctx =>
            {
                await ctx.Screen.NavigateAsync("/start");
                await ctx.Agent.ActAsync("thinking step");
                await ctx.Agent.ActAsync("lean step", new ActOptions { Agent = "lean" });
                await ctx.Agent.ActAsync("second thinking step");
            },
            Page(),
            loop.Model,
            providerOptions: FakeLoopModel.Options(Thinking),
            agents: new Dictionary<string, AgentOptions>
            {
                ["lean"] = new() { Model = loop.Model, MaxModelCalls = 1 },
            }
        );

        Assert.Null(attempt.Error);
        Assert.Equal(["required", "tool:complete_step", "auto"], loop.Calls.Select(call => call.ToolChoice));
    }

    [Fact]
    public async Task Remembers_a_prose_reply_under_a_forced_choice_only_for_the_providerOptions_it_came_with()
    {
        var loop = new FakeLoopModel(call =>
            call.ProviderOptions is not null && call.ToolChoice != "auto"
                ? new ModelResponse { Content = "Let me look around first." }
                : Done()
        );

        var attempt = await RunAsync(
            async ctx =>
            {
                await ctx.Screen.NavigateAsync("/start");
                await ctx.Agent.ActAsync("thinking step");
                await ctx.Agent.ActAsync("lean step", new ActOptions { Agent = "lean" });
                await ctx.Agent.ActAsync("second thinking step");
            },
            Page(),
            loop.Model,
            providerOptions: FakeLoopModel.Options(Thinking),
            agents: new Dictionary<string, AgentOptions>
            {
                ["lean"] = new() { Model = loop.Model, MaxModelCalls = 1 },
            }
        );

        Assert.Null(attempt.Error);
        Assert.Equal(["required", "auto", "tool:complete_step", "auto"], loop.Calls.Select(call => call.ToolChoice));
    }

    [Fact]
    public async Task Ignores_warnings_about_other_features()
    {
        var loop = new FakeLoopModel(_ => new ModelResponse
        {
            ToolCalls = Done().ToolCalls,
            Warnings = [new ModelWarning("unsupported", "temperature")],
        });

        var attempt = await RunAsync(
            async ctx =>
            {
                await ctx.Screen.NavigateAsync("/start");
                await ctx.Agent.ActAsync("first");
                await ctx.Agent.ActAsync("second");
            },
            Page(),
            loop.Model
        );

        Assert.Null(attempt.Error);
        Assert.Equal(["required", "required"], loop.Calls.Select(call => call.ToolChoice));
    }
}
