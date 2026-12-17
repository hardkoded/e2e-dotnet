// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.ComponentModel;
using E2E.Engine;
using E2E.Tests.AgentAct;
using static E2E.Tests.CoreTests;

namespace E2E.Tests.ExtractSchemaDescriptions;

/// <summary>
/// The "a description in an extract schema" describe of <c>extract-schema-descriptions.test.ts</c>: what a judgment request says about the
/// caller's response schema when a registered secret value sits in one of its descriptions. <c>agent.extract</c> sends the shape of its
/// schema, and the descriptions in it are masked like the prompt, on the built-in model and on a custom executor's <c>answer</c>. The port's
/// schema comes from the C# type, and a description from a <see cref="DescriptionAttribute"/>, which takes a constant: the registered value
/// is a constant here, where upstream makes one per run.
/// </summary>
public sealed class ADescriptionInAnExtractSchemaTests
{
    private const string Value = "f1c0a3a2-5d7e-4a53-9a43-2c8f6a1e0b9d";
    private const string Marker = "<secret:sample>";

    private sealed class Described
    {
        [Description($"The order number, as shown next to {Value}")]
        public string Order { get; set; } = "";
    }

    private static DocumentWorld Page() => new DocumentWorld().Map("/start", page => page.Button("Order 42"));

    [Fact]
    public async Task Reaches_the_built_in_model_masked_and_the_value_comes_back()
    {
        var requests = new List<ModelRequest>();
        var model = new ScriptedModel(request =>
        {
            requests.Add(request);
            return ModelResponses.Extraction(new { order = "42" });
        });
        Described? result = null;

        var attempt = await RunAsync(
            async ctx =>
            {
                await ctx.Screen.NavigateAsync("/start");
                result = await ctx.Agent.ExtractAsync<Described>("the order number");
            },
            Page(),
            model,
            secrets: [Secret.Create("sample", Value)]
        );

        Assert.Null(attempt.Error);
        var sent = requests[0].Schema!.Value.GetRawText();
        Assert.DoesNotContain(Value, sent, StringComparison.Ordinal);
        Assert.Contains(
            $"\"description\":\"The order number, as shown next to {Marker}\"",
            sent,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain(
            Value,
            string.Join('\n', requests[0].Messages.Select(message => message.Content)),
            StringComparison.Ordinal
        );
        Assert.Equal("42", result!.Order);
    }

    [Fact]
    public async Task Reaches_a_custom_executors_answer_masked_and_the_value_comes_back()
    {
        var questions = new List<ExecutorQuestion>();
        var executor = new TestExecutor("answers", (_, _) =>
            Task.FromResult(new StepVerdict(StepVerdictStatus.Passed, "done"))
        )
        {
            Answer = (question, _) =>
            {
                questions.Add(question);
                return Task.FromResult(
                    new ExecutorAnswer { Text = ModelResponses.Extraction(new { order = "42" }).Content! }
                );
            },
        };
        Described? result = null;

        var attempt = await RunAsync(
            async ctx =>
            {
                await ctx.Screen.NavigateAsync("/start");
                result = await ctx.Agent.ExtractAsync<Described>("the order number");
            },
            Page(),
            executor: executor,
            secrets: [Secret.Create("sample", Value)]
        );

        Assert.Null(attempt.Error);
        var question = Assert.Single(questions);
        Assert.DoesNotContain(Value, question.Prompt, StringComparison.Ordinal);
        Assert.Contains(
            $"\"description\":\"The order number, as shown next to {Marker}\"",
            question.Prompt,
            StringComparison.Ordinal
        );
        Assert.Equal("42", result!.Order);
    }
}
