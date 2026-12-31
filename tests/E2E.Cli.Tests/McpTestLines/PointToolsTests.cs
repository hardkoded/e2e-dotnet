// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using static E2E.Cli.Tests.McpTestLines.TestLineHarness;

namespace E2E.Cli.Tests.McpTestLines;

/// <summary>
/// The point tools' test lines: built from the listed control under the point, or the bare point where the engine takes it, through
/// the harness's screenshot scaling and hit test. Upstream's nested <c>point tools</c> describe of <c>mcp-test-lines.test.ts</c>.
/// </summary>
public sealed class PointToolsTests
{
    private static readonly Fake Save = new("n2", "button", "Save", Y: 40);

    private static readonly Fake Notes = new("n20", "textbox", "Notes", Y: 100);

    private static readonly Fake Plan = new("n21", "combobox", "Plan", Y: 140);

    /// <summary>
    /// Partial: upstream also asserts the tool's own "No screenshot has been taken" lead, which the harness's stub tool does not
    /// produce; that lead is covered through a real MCP session by <c>E2EMcpTests</c>. What is checked here is that nothing prints
    /// and nothing is recorded.
    /// </summary>
    [Fact]
    public async Task Partial_Prints_nothing_for_a_point_tool_before_the_first_screenshot_which_does_not_act()
    {
        var session = new TestLineHarness(
            [Save],
            verbs: [ExecutorVerb.TapAt, ExecutorVerb.HoverAt, ExecutorVerb.DragAt, ExecutorVerb.SwipeAt]
        );
        var text = await session.RunAsync("tap_at", """{ "x": 20, "y": 100 }""");
        Assert.DoesNotContain("Test line:", text, StringComparison.Ordinal);
        Assert.DoesNotContain("No test line:", text, StringComparison.Ordinal);
        Assert.Matches(@"^No test lines yet\.", session.Lines.Draft());
    }

    [Fact]
    public async Task Writes_a_bare_tap_as_Screen_TapAtAsync_in_CSS_pixels_where_the_engine_takes_the_bare_point()
    {
        var session = new TestLineHarness(
            [Save],
            verbs: [ExecutorVerb.TapAt, ExecutorVerb.HoverAt, ExecutorVerb.DragAt, ExecutorVerb.SwipeAt]
        );
        await session.RunAsync("screenshot");
        Assert.Equal(
            "Test line: await Screen.TapAtAsync(new Point(10, 51)); // a bare point holds only while the layout does; tap a listed node by id for a locator line",
            NoteOf(await session.RunAsync("tap_at", """{ "x": 20, "y": 102 }"""))
        );
        Assert.Equal(
            "No test line: a hover at a bare point has no screen call; hover a listed node by id for a line.",
            NoteOf(await session.RunAsync("hover_at", """{ "x": 20, "y": 101 }"""))
        );
        Assert.Equal(
            "No test line: a drag between bare points has no screen call; drag a listed node onto another by id for a line.",
            NoteOf(await session.RunAsync("drag_at", """{ "x": 20, "y": 101, "to_x": 20, "to_y": 220 }"""))
        );
    }

    [Fact]
    public async Task Writes_a_bare_swipe_as_Screen_SwipeAsync_between_the_two_points_on_an_engine_with_no_bare_drag()
    {
        var session = new TestLineHarness([Save], verbs: [ExecutorVerb.TapAt, ExecutorVerb.SwipeAt]);
        await session.RunAsync("screenshot");
        Assert.Equal(
            "Test line: await Screen.SwipeAsync(new SwipePathOptions { From = new Point(300, 51), To = new Point(20, 51) }); // bare points hold only while the layout does",
            NoteOf(await session.RunAsync("swipe_at", """{ "x": 600, "y": 101, "to_x": 40, "to_y": 101 }"""))
        );
    }

    [Fact]
    public async Task Writes_the_listed_control_locator_where_the_step_acts_on_it_by_id()
    {
        var session = new TestLineHarness([Save, Notes, Plan], verbs: []);
        await session.RunAsync("screenshot");
        Assert.Equal(
            "Test line: await Screen.GetByRole(\"button\", \"Save\").TapAsync();",
            NoteOf(await session.RunAsync("tap_at", """{ "x": 20, "y": 100 }"""))
        );
        Assert.Equal(
            "Test line: await Screen.GetByRole(\"button\", \"Save\").HoverAsync();",
            NoteOf(await session.RunAsync("hover_at", """{ "x": 20, "y": 100 }"""))
        );
        Assert.Equal(
            "Test line: await Screen.GetByRole(\"textbox\", \"Notes\").FillAsync(Credentials.User(\"admin\").Username);",
            NoteOf(await session.RunAsync("type_at", """{ "x": 20, "y": 220, "value": "ada@example.test" }"""))
        );
        Assert.Equal(
            "Test line: await Screen.GetByRole(\"textbox\", \"Notes\").TapAsync(); await Screen.Keyboard.TypeAsync(\" + append\");",
            NoteOf(
                await session.RunAsync("type_at", """{ "x": 20, "y": 220, "value": " + append", "replace": false }""")
            )
        );
        Assert.Equal(
            "Test line: await Screen.GetByRole(\"textbox\", \"Notes\").PressAsync(\"Enter\");",
            NoteOf(await session.RunAsync("press_at", """{ "x": 20, "y": 220, "key": "Enter" }"""))
        );
        Assert.Equal(
            "Test line: await Screen.GetByRole(\"combobox\", \"Plan\").SelectOptionAsync(\"Pro\");",
            NoteOf(await session.RunAsync("select_at", """{ "x": 20, "y": 300, "value": "Pro" }"""))
        );
        Assert.Equal(
            "Test line: await Screen.GetByRole(\"button\", \"Save\").DragToAsync(Screen.GetByRole(\"combobox\", \"Plan\"));",
            NoteOf(await session.RunAsync("drag_at", """{ "x": 20, "y": 100, "to_x": 20, "to_y": 300 }"""))
        );
    }

    [Theory]
    [InlineData("type")]
    [InlineData("type_at")]
    public async Task Records_ordinary_text_but_omits_credential_usernames_in_nested_frames(string tool)
    {
        var field = Notes with { FramePath = ["#outer", "#login"] };
        var session = new TestLineHarness([field], verbs: [], resolve: _ => [field.ToNode()]);
        await session.RunAsync("screenshot");
        var target = tool == "type" ? "\"target\": \"n20\"" : "\"x\": 20, \"y\": 220";
        var result = await session.RunAsync(
            tool,
            $$"""{ {{target}}, "text": "ada@example.test", "value": "ada@example.test" }"""
        );
        Assert.Contains(
            "No test line: replay cannot verify the destination of a credential username inside a frame",
            result,
            StringComparison.Ordinal
        );
        Assert.Equal(0, session.Resolves);
        Assert.Contains("// " + tool + ": no test line", session.Lines.Draft(), StringComparison.Ordinal);
        Assert.DoesNotContain("ada@example.test", session.Lines.Draft(), StringComparison.Ordinal);
        Assert.DoesNotContain("Credentials.User", session.Lines.Draft(), StringComparison.Ordinal);
        await session.RunAsync("screenshot");
        var hello = await session.RunAsync(tool, $$"""{ {{target}}, "text": "Hello", "value": "Hello" }""");
        Assert.Contains(
            ".GetByRole(\"textbox\", \"Notes\").FillAsync(\"Hello\");",
            NoteOf(hello),
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Says_why_a_point_on_nothing_listed_has_no_line_and_the_draft_keeps_the_step_as_a_comment()
    {
        var session = new TestLineHarness([Save], verbs: []);
        await session.RunAsync("screenshot");
        Assert.Equal(
            "No test line: no listed control is at the point: it was tapped to focus what is there and the keys went through the keyboard, which no locator line repeats.",
            NoteOf(await session.RunAsync("press_at", """{ "x": 20, "y": 500, "key": "Enter" }"""))
        );
        Assert.Contains(
            "\n// press_at: no test line: no listed control is at the point: it was tapped",
            session.Lines.Draft(),
            StringComparison.Ordinal
        );
    }
}
