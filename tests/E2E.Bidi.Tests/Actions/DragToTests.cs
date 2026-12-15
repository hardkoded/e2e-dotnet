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

    [Fact]
    public async Task Translates_an_iframe_element_probe_point_through_its_frame_offset_before_clicking()
    {
        var frameChecks = new List<string>();
        var inputs = new List<System.Text.Json.JsonElement>();
        await using var page = await ScriptedTab.StartRawAsync(command =>
        {
            if (command.Method == "input.performActions")
            {
                lock (inputs)
                {
                    inputs.Add(command.Params.Clone());
                }

                return FakeAnswer.Success("{}");
            }

            var arguments = command.Params.TryGetProperty("arguments", out var found) ? found : default;
            if (
                command.Params.GetProperty("functionDeclaration").GetString() != E2E.Bidi.PageLib.LibraryCall
                || arguments.ValueKind != System.Text.Json.JsonValueKind.Array
                || arguments.GetArrayLength() != 2
            )
            {
                return FakeAnswer.Success("""{"type":"success","realm":"r","result":{"type":"null"}}""");
            }

            var context = command.Params.GetProperty("target").GetProperty("context").GetString();
            var name = arguments[0].GetProperty("value").GetString()!;
            var args = System.Text.Json.JsonDocument.Parse(arguments[1].GetProperty("value").GetString()!).RootElement;
            var op = name == "op" ? args[1].GetString()! : name;
            var value = op switch
            {
                "probeActionable" when context == "iframe-1" =>
                    """{"ok":true,"point":{"x":100,"y":50},"ownBox":{"x":0,"y":0,"width":200,"height":420}}""",
                "frameBox" => Record(args.GetRawText()),
                _ => "null",
            };
            return FakeAnswer.Success(
                """{"type":"success","realm":"r","result":{"type":"string","value":"""
                    + System.Text.Json.JsonSerializer.Serialize(value)
                    + "}}"
            );

            string Record(string check)
            {
                lock (frameChecks)
                {
                    frameChecks.Add(check);
                }

                return """{"x":10,"y":20,"hit":true}""";
            }
        });
        var tab = new E2E.Bidi.Tab(page.Tab.Driver, "top");
        tab.LinkFrame("iframe-1", "top", "#tall");
        var home = new NodeHome(tab, "iframe-1", "n1");
        await E2E.Bidi.Actions.PerformOnNodeAsync(
            new ActionContext(".", _ => home),
            home,
            new LocatorAction.Tap(),
            ActionsFixtures.BudgetFor("tap")
        );
        Assert.Equal(["[\"#tall\",100,50]"], frameChecks);
        Assert.Equal(["move 110,70", "pointerDown", "pointerUp"], Pointer(inputs));
    }

    [Fact]
    public async Task Rejects_swipe_on_a_boxless_control_drawn_only_by_its_label()
    {
        await using var page = await ActionsFixtures.ScriptedTabAsync(
            name =>
                PageAnswer.Value(
                    name == "probeActionable"
                        ? new
                        {
                            ok = true,
                            point = new { x = 120, y = 60 },
                            ownBox = (object?)null,
                        }
                        : null
                ),
            ActionsFixtures.NullValue
        );
        var home = new NodeHome(page.Tab, "top", "n1");
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            E2E.Bidi.Actions.PerformOnNodeAsync(
                new ActionContext(".", _ => home),
                home,
                new LocatorAction.Swipe(ScrollDirection.Down),
                ActionsFixtures.BudgetFor("swipe")
            )
        );
        Assert.Equal("NOT_ACTIONABLE", failure.Code);
        Assert.Matches("no box on screen to swipe", failure.Message);
        Assert.Empty(page.Inputs);
    }
}
