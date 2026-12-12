// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using static E2E.Bidi.Tests.Actions.PointerSteps;

namespace E2E.Bidi.Tests.Actions;

/// <summary>Ported from <c>describe('dragTo')</c> in upstream's <c>packages/bidi/tests/unit/actions.test.ts</c>.</summary>
public sealed class DragToTests
{
    private static string[] Buttons(IEnumerable<System.Text.Json.JsonElement> inputs) =>
        [.. Pointer(inputs).Where(each => !each.StartsWith("move", StringComparison.Ordinal))];

    [Fact]
    public async Task Refuses_a_drop_target_in_another_tab_before_any_input()
    {
        await using var source = await ActionsFixtures.ScriptedTabAsync(
            _ => PageAnswer.Value(null),
            ActionsFixtures.NullValue
        );
        await using var other = await ActionsFixtures.OfflineTabAsync();
        var context = new ActionContext(".", _ => new NodeHome(other.Tab, "top", "n2"));
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            E2E.Bidi.Actions.PerformOnNodeAsync(
                context,
                new NodeHome(source.Tab, "top", "n1"),
                new LocatorAction.DragTo(new NodeRef("n2", "r1")),
                ActionsFixtures.BudgetFor("dragTo")
            )
        );
        Assert.Equal("NOT_ACTIONABLE", failure.Code);
        Assert.Matches("another tab", failure.Message);
        Assert.Empty(source.Inputs);
    }

    [Theory]
    [InlineData("none")]
    [InlineData("cancelled")]
    public async Task Drags_with_the_pointer_when_the_HTML_drag_answers(string answer)
    {
        await using var page = await ActionsFixtures.ScriptedTabAsync(
            name => PageAnswer.Value(name == "htmlDrag" ? answer : null),
            ActionsFixtures.NullValue
        );
        await E2E.Bidi.Actions.PerformAtPointAsync(
            page.Tab,
            new Point(10, 10),
            new PointerAction.DragTo(new Point(50, 50)),
            ActionsFixtures.BudgetFor("dragTo")
        );
        Assert.Equal(
            ["move 10,10", "pointerDown", "move 30,30", "move 50,50", "move 50,50", "pointerUp"],
            Pointer(page.Inputs)
        );
    }

    [Theory]
    [InlineData("dropped")]
    [InlineData("refused")]
    public async Task Presses_no_button_when_the_HTML_drag_answers(string answer)
    {
        await using var page = await ActionsFixtures.ScriptedTabAsync(
            name => PageAnswer.Value(name == "htmlDrag" ? answer : null),
            ActionsFixtures.NullValue
        );
        await E2E.Bidi.Actions.PerformAtPointAsync(
            page.Tab,
            new Point(10, 10),
            new PointerAction.DragTo(new Point(50, 50)),
            ActionsFixtures.BudgetFor("dragTo")
        );
        Assert.Empty(Buttons(page.Inputs));
    }
}
