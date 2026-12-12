// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Tests.Helpers;

namespace E2E.Tests.AgentGrammarTools;

/// <summary>
/// The <c>describe('a press with no target names only what it pressed')</c> of upstream's <c>agent-grammar-tools.test.ts</c>
/// (tester-army/e2e#2871). Each test builds the tools from a fake executor context (<see cref="FakeExecutorContext"/>, upstream's
/// <c>fakeExecutorContext</c>) whose <c>PressKeyAsync</c> it overrides, as upstream overrides <c>actions.pressKey</c>.
/// </summary>
public sealed class APressWithNoTargetNamesOnlyWhatItPressedTests
{
    private static async Task<string> PressAsync(ToolLoopTool press, object arguments)
    {
        var call = new ModelToolCall
        {
            Id = "press",
            Name = "press",
            Arguments = JsonSerializer.SerializeToElement(arguments),
        };
        var result = await press.ExecuteAsync(call, CancellationToken.None);
        return result.Content;
    }

    private static ToolLoopTool PressOf(FakeExecutorContext fake) =>
        AgentTools.CreateGrammarTools(fake.Context).Single(tool => tool.Definition.Name == "press");

    [Fact]
    public async Task Claims_no_focused_field_when_a_key_sent_with_no_target_goes_through()
    {
        var fake = FakeExecutorContext
            .Create(new HashSet<ExecutorVerb> { ExecutorVerb.PressKey })
            .On("PressKeyAsync", _ => Task.CompletedTask);
        var press = PressOf(fake);
        var once = await PressAsync(press, new { key = "Escape" });
        var twice = await PressAsync(press, new { key = "Tab", times = 2 });
        Assert.Matches("^Pressed Escape\\.", once);
        Assert.Matches("^Pressed Tab 2 times\\.", twice);
        Assert.DoesNotContain("focused field", once + twice, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Claims_no_focused_field_for_a_key_sent_with_no_target_since_focus_may_sit_on_no_field_or_no_window()
    {
        var pressed = new List<string>();
        var fake = FakeExecutorContext
            .Create(new HashSet<ExecutorVerb> { ExecutorVerb.PressKey })
            .On("PressKeyAsync", arguments =>
            {
                pressed.Add((string)arguments[0]!);
                throw new AgentException("APP_NOT_OPEN", "the app shows no window");
            });
        var text = await PressAsync(PressOf(fake), new { key = "Enter" });
        Assert.Equal(["Enter"], pressed);
        Assert.Matches("^press Enter failed: APP_NOT_OPEN: the app shows no window", text);
        Assert.DoesNotContain("focused field", text, StringComparison.Ordinal);
        Assert.True(global::E2E.LoopGuards.IsFailedResult("press", text));
    }
}
