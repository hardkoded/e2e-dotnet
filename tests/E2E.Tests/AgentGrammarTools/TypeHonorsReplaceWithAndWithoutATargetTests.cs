// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;
using E2E.Tests.Helpers;

namespace E2E.Tests.AgentGrammarTools;

/// <summary>
/// The <c>describe('type honors replace with and without a target')</c> of upstream's <c>agent-grammar-tools.test.ts</c>
/// (e2e-inc/e2e#3249).
/// </summary>
public sealed class TypeHonorsReplaceWithAndWithoutATargetTests
{
    private static SessionObservation Observe() =>
        FakeExecutorContext.Screen with
        {
            Tree = new SemanticNode(
                new NodeRef("root", "1"),
                Role: "root",
                Children: [new SemanticNode(new NodeRef("n772", "1"), Role: "textbox", Name: "Document")]
            ),
        };

    private static Task<ToolLoopResult> CallAsync(ToolLoopTool type, object input) =>
        type.ExecuteAsync(
            new ModelToolCall
            {
                Id = "type",
                Name = "type",
                Arguments = JsonSerializer.SerializeToElement(input),
            },
            CancellationToken.None
        );

    [Fact]
    public async Task Taps_and_inserts_through_the_keyboard_for_target_plus_replace_false_fills_for_replace_true_or_omitted_and_preserves_focused_typing_without_target()
    {
        var calls = new List<object?[]>();
        Task Record(params object?[] call)
        {
            calls.Add(call);
            return Task.CompletedTask;
        }

        var context = FakeExecutorContext
            .Create(observe: Observe)
            .On("TapAsync", args => Record("tap", ((ExecutorTarget)args[0]!).Id))
            .On("TypeAsync", args => Record("type", ((ExecutorTarget)args[0]!).Id, (string)args[1]!))
            .On("TypeTextAsync", args =>
                Record("typeText", (string)args[0]!, ((TypeTextOptions?)args[1])?.Replace == true)
            );
        var type = AgentTools.CreateGrammarTools(context.Context).Single(tool => tool.Definition.Name == "type");
        await CallAsync(
            type,
            new
            {
                target = "n772",
                value = " + append",
                replace = false,
            }
        );
        await CallAsync(
            type,
            new
            {
                target = "n772",
                value = "replaced",
                replace = true,
            }
        );
        await CallAsync(type, new { target = "n772", value = "default" });
        await CallAsync(type, new { value = "focused-default" });
        await CallAsync(type, new { value = "focused-false", replace = false });
        await CallAsync(type, new { value = "focused-true", replace = true });
        Assert.Equal(
            [
                ["tap", "n772"],
                ["typeText", " + append", false],
                ["type", "n772", "replaced"],
                ["type", "n772", "default"],
                ["typeText", "focused-default", false],
                ["typeText", "focused-false", false],
                ["typeText", "focused-true", true],
            ],
            calls
        );
    }

    [Fact]
    public async Task Omits_replace_from_the_schema_when_the_engine_lacks_typeText()
    {
        var context = FakeExecutorContext
            .Create(new HashSet<ExecutorVerb> { ExecutorVerb.Tap, ExecutorVerb.Type }, observe: Observe)
            .On("TypeAsync", _ => Task.CompletedTask);
        var type = AgentTools.CreateGrammarTools(context.Context).Single(tool => tool.Definition.Name == "type");
        Assert.False((await CallAsync(type, new { target = "n772", value = "ada" })).Failed);
        Assert.True(
            (
                await CallAsync(
                    type,
                    new
                    {
                        target = "n772",
                        value = "ada",
                        replace = false,
                    }
                )
            ).Failed
        );
    }
}
