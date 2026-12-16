// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;
using E2E.Tests.ProviderCredentials;
using E2E.Tests.SessionSecrecy;
using E2E.Tests.ToolLoopToolChoice;
using static E2E.Tests.CoreTests;

namespace E2E.Tests.ToolLoopProviderKey;

/// <summary>
/// The <c>describe('a provider key the model repeats')</c> of upstream's <c>tool-loop-provider-key.test.ts</c>: a model that repeats a provider
/// key it was shown, in an error it read or on a screen, is not handed the key again as its own words, and the turn the step reports holds no
/// part of it, however the report cuts the turn. The port ends a step with a <c>done</c> tool, not <c>complete_step</c>.
/// </summary>
[Collection(SharedSecretsCollection.Name)]
public sealed class AProviderKeyTheModelRepeatsTests : ProviderEnvironment
{
    private static DocumentWorld Page() => new DocumentWorld().Map("/start", page => page.Button("Peek"));

    private static ModelResponse Done() => ModelResponses.Done("passed", "done");

    [Fact]
    public async Task Is_redacted_in_the_models_own_words_before_they_are_sent_back_to_it()
    {
        var key = "sk-loop-history-7a2e9c4f1b6d8035";
        ProviderKeys.RegisterProviderKey("loop.history-key", key);
        var loop = new FakeLoopModel(call =>
            call.Turn == 1
                ? new ModelResponse
                {
                    Content = $"the error quoted {key}",
                    ReasoningItems = [JsonSerializer.SerializeToElement($"thinking of {key}")],
                    ToolCalls = ModelResponses.Call("peek", new { }).ToolCalls,
                }
                : Done()
        );

        var attempt = await RunAsync(
            async ctx =>
            {
                await ctx.Screen.NavigateAsync("/start");
                await ctx.Agent.ActAsync("look around");
            },
            Page(),
            loop.Model,
            agentTools: ToolLoopForcedToolChoiceTests.Peek()
        );

        Assert.Null(attempt.Error);
        // Its reasoning goes back as it wrote it: a provider signs reasoning, and refuses it changed.
        Assert.Equal([$"thinking of {key}", "the error quoted <secret:loop.history-key>"], loop.Calls[1].AssistantText);
        // What the tool answered is still there, as it was.
        Assert.Equal("looked", loop.Calls[1].LastToolResult);
    }

    [Fact]
    public async Task Is_redacted_in_the_system_text_a_config_wrote_it_into_before_the_model_reads_it()
    {
        var key = "sk-loop-system-5e1a8c3f9d2b7046";
        ProviderKeys.RegisterProviderKey("loop.system-key", key);
        var loop = new FakeLoopModel(_ => Done());

        var attempt = await RunAsync(
            async ctx =>
            {
                await ctx.Screen.NavigateAsync("/start");
                await ctx.Agent.ActAsync("look around");
            },
            Page(),
            loop.Model,
            agentSystem: $"Sign in with {key} when the form asks."
        );

        Assert.Null(attempt.Error);
        Assert.Contains(
            "Sign in with <secret:loop.system-key> when the form asks.",
            loop.Calls[0].System,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain(key[^12..], loop.Calls[0].System, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Leaves_a_value_an_earlier_test_learned_in_the_system_text_as_it_is()
    {
        NewSession().Register("earlier.pin", "order-5d2f8e1a7c");
        var loop = new FakeLoopModel(_ => Done());

        var attempt = await RunAsync(
            async ctx =>
            {
                await ctx.Screen.NavigateAsync("/start");
                await ctx.Agent.ActAsync("look around");
            },
            Page(),
            loop.Model,
            agentSystem: "Select order-5d2f8e1a7c in the list."
        );

        Assert.Null(attempt.Error);
        Assert.Contains("Select order-5d2f8e1a7c in the list.", loop.Calls[0].System, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Reaches_the_model_as_its_marker_in_an_instruction()
    {
        var key = "sk-loop-instruction-8a3c6e1f4b9d2057";
        ProviderKeys.RegisterProviderKey("loop.instruction-key", key);
        var loop = new FakeLoopModel(_ => Done());

        var attempt = await RunAsync(
            async ctx =>
            {
                await ctx.Screen.NavigateAsync("/start");
                await ctx.Agent.ActAsync($"type {key} into the key field");
            },
            Page(),
            loop.Model
        );

        Assert.Null(attempt.Error);
        Assert.Contains(
            "type <secret:loop.instruction-key> into the key field",
            loop.Calls[0].PromptText,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain(key[^12..], loop.Calls[0].PromptText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Is_redacted_from_the_model_the_step_records_when_the_key_was_given_as_its_id()
    {
        var key = "sk-loop-model-id-4b9e2d7a1c6f3085";
        ProviderKeys.RegisterProviderKey("loop.model-key", key);
        var loop = new FakeLoopModel(_ => Done());

        var attempt = await RunAsync(
            async ctx =>
            {
                await ctx.Screen.NavigateAsync("/start");
                await ctx.Agent.ActAsync("look around");
            },
            Page(),
            new NamedModel(loop.Model, key),
            debug: true
        );

        Assert.Null(attempt.Error);
        var recorded = attempt.Steps!.First(step => step.Api == "agent.act").Model;
        Assert.Equal("<secret:loop.model-key>", recorded?.Model);
        Assert.DoesNotContain(
            key[^12..],
            JsonSerializer.Serialize(attempt.Steps!.Select(step => step.Model)),
            StringComparison.Ordinal
        );
    }

    [Theory]
    // 579: the 600 characters a reported turn is cut to. 990: the 1000 characters a turn's prose is cut to.
    [InlineData(579)]
    [InlineData(990)]
    public async Task Is_redacted_in_the_turn_the_step_reports_before_the_cut_at(int padding)
    {
        var key = $"sk-loop-report-{padding}-3c8f0a5d7e2b9146";
        ProviderKeys.RegisterProviderKey("loop.report-key", key);
        // The key starts 10 characters before the cut: cutting first would keep its head.
        var prose = $"{new string('x', padding)}{key} and more";
        var loop = new FakeLoopModel(call => call.Turn == 1 ? new ModelResponse { Content = prose } : Done());

        var attempt = await RunAsync(
            async ctx =>
            {
                await ctx.Screen.NavigateAsync("/start");
                await ctx.Agent.ActAsync("look around");
            },
            Page(),
            loop.Model,
            debug: true
        );

        Assert.Null(attempt.Error);
        var reported = string.Join(
            '\n',
            attempt
                .Steps!.SelectMany(step => step.Turns ?? [])
                .Select(turn => string.Join('\n', turn.Calls) + turn.Outcome)
        );
        Assert.Contains("assistant: xxxxxxxx", reported, StringComparison.Ordinal);
        Assert.DoesNotContain(key[..10], reported, StringComparison.Ordinal);
        // The debug transcript holds the prose cut at 1000 characters: redacted first, no head of the key is left at the cut.
        Assert.NotNull(attempt.LogText);
        Assert.DoesNotContain(key[..10], attempt.LogText, StringComparison.Ordinal);
        // The transcript reached the boundary: it holds the prose up to the marker the key became.
        Assert.Contains($"{new string('x', padding)}<secret:lo", attempt.LogText, StringComparison.Ordinal);
        if (padding == 990)
        {
            Assert.Contains("<secret:lo…[truncated]", attempt.LogText, StringComparison.Ordinal);
        }
        if (padding == 579)
        {
            Assert.Contains($"{new string('x', 579)}<secret:lo…[truncated]", reported, StringComparison.Ordinal);
        }
    }

    /// <summary>A model that answers as <paramref name="inner"/> does under another name: upstream's <c>Object.defineProperty(model, 'modelId', ...)</c>.</summary>
    private sealed class NamedModel(IAgentModel inner, string name) : IAgentModel
    {
        public string Name => name;

        public Task<ModelResponse> CompleteAsync(ModelRequest request, CancellationToken cancellationToken) =>
            inner.CompleteAsync(request, cancellationToken);
    }
}
