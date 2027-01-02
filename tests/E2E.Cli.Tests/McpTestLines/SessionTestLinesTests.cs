// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Cli.Mcp;
using E2E.Cli.Session;
using E2E.Cli.SessionTools;
using E2E.Cli.Tests.Helpers;
using E2E.Engine;
using E2E.Tests.Helpers;
using static E2E.Cli.Tests.McpTestLines.TestLineHarness;

namespace E2E.Cli.Tests.McpTestLines;

/// <summary>
/// The test line a session action answers with: built from the target as the newest observation listed it, tried against the live
/// screen (here resolved by the port's locator resolver), printed only when it reaches the target alone, narrowed when it reaches
/// twins too, and collected by <c>test_lines</c>.
/// </summary>
public sealed class SessionTestLinesTests
{
    private static readonly Fake Save = new("n2", "button", "Save", Y: 40);

    [Fact]
    public async Task Answers_every_grammar_action_that_acts_the_point_tools_among_them_so_a_new_verb_needs_a_line_or_a_reason()
    {
        var engine = new FakeEngine();
        await using var context = await SessionContext.StartAsync(engine);
        const EngineCapabilities all =
            EngineCapabilities.Observation
            | EngineCapabilities.Actions
            | EngineCapabilities.Location
            | EngineCapabilities.Keyboard
            | EngineCapabilities.Scroll
            | EngineCapabilities.History
            | EngineCapabilities.Screenshot
            | EngineCapabilities.TapModifiers
            | EngineCapabilities.Resize
            | EngineCapabilities.SwitchTab
            | EngineCapabilities.CloseTab
            | EngineCapabilities.Upload;
        var catalog = SessionCatalog.Create(
            context,
            all,
            secrets: ["apiKey"],
            projectRoot: "/project",
            attemptDir: "/project/.e2e/results/attempt",
            actionKinds: EngineActionKinds.Locator,
            pointerKinds: ["tap", "hover", "dragTo"],
            canDismissKeyboard: true
        );

        // Only what looks at the screen or reads the draft prints no line.
        Assert.Equal(
            ["observe", "screenshot", "locate", "test_lines"],
            catalog.Entries.Select(pair => pair.Key).Where(name => !SessionTestLines.HasLine(name))
        );
        Assert.Equal(
            [
                "tap",
                "double_tap",
                "long_press",
                "right_click",
                "hover",
                "type",
                "press",
                "select",
                "check",
                "uncheck",
                "clear",
                "upload",
                "drag",
                "scroll_to",
                "scroll",
                "navigate",
                "back",
                "resize_viewport",
                "switch_tab",
                "close_tab",
                "dismiss_keyboard",
                "tap_at",
                "hover_at",
                "drag_at",
                "type_at",
                "press_at",
                "select_at",
                "type_secret",
            ],
            catalog.Entries.Select(pair => pair.Key).Where(SessionTestLines.HasLine)
        );
    }

    [Fact]
    public async Task Offers_press_times_so_a_repeated_key_reaches_its_reason()
    {
        var engine = new FakeEngine();
        await using var context = await SessionContext.StartAsync(engine);
        var catalog = SessionCatalog.Create(
            context,
            EngineCapabilities.Observation | EngineCapabilities.Actions,
            secrets: [],
            projectRoot: "/project",
            attemptDir: "/project/.e2e/results/attempt",
            actionKinds: EngineActionKinds.Locator,
            pointerKinds: [],
            canDismissKeyboard: false
        );
        var press = catalog.Find("press")!;
        Assert.True(press.InputSchema.GetProperty("properties").TryGetProperty("times", out var times));
        Assert.Equal(20, times.GetProperty("maximum").GetInt32());
    }

    [Fact]
    public async Task Scopes_the_probe_and_the_narrowed_line_to_the_same_nested_document()
    {
        string[] framePath = ["#outer", "iframe:nth-child(2)"];
        var first = Save with { FramePath = framePath };
        var second = first with { Id = "n3", Y = 80 };
        var probes = new List<LocatorExpression>();
        var saveQuery = SessionCatalog.LocateQuery(new LocateArgs { Role = "button", Name = "Save" }).Query.Describe();
        var session = new TestLineHarness(
            [Save with { Id = "n1" }, new Fake("doc", Y: 0, FramePath: framePath, Children: [first, second])],
            resolve: expression =>
            {
                probes.Add(expression);
                if (expression is not { Kind: "custom", Source: { } source })
                {
                    return [];
                }

                return source.Kind == "index" ? [second.ToNode()]
                    : source.Describe() == saveQuery ? [first.ToNode(), second.ToNode()]
                    : [];
            }
        );
        var line =
            "await ((WindowScreen)Screen).Members<WebScreenMembers>().FrameLocator(\"css:light=#outer\").FrameLocator(\"css:light=iframe:nth-child(2)\").GetByRole(\"button\", \"Save\").Nth(1).TapAsync();";
        Assert.Contains(
            "Test line: " + line + " // frame selected by position; 2 of 2 matches",
            NoteOf(await session.RunAsync("tap", """{ "target": "n3" }""")),
            StringComparison.Ordinal
        );
        foreach (var probe in probes)
        {
            Assert.Equal("custom", probe.Kind);
            Assert.Equal("observedTarget", probe.Type);
            Assert.Equal(
                ["n3", .. framePath],
                probe.CustomValue!.Json!.AsArray().Select(part => part!.GetValue<string>())
            );
        }

        Assert.Equal(1, probes[^1].Source!.Index);
        Assert.Contains(line, session.Lines.Draft(), StringComparison.Ordinal);
        Assert.Contains("add using E2E.Engine;", session.Lines.Draft(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Describes_an_unnamed_control_as_unique_only_in_its_frame()
    {
        var button = new Fake("n3", "button", Y: 80, FramePath: ["[name=\"panel:nth-child(1)\"]"]);
        var session = new TestLineHarness([Save, button], resolve: _ => [button.ToNode()]);
        Assert.Contains(
            ".GetByRole(\"button\").TapAsync(); // the only button in this frame",
            NoteOf(await session.RunAsync("tap", """{ "target": "n3" }""")),
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Skips_the_line_when_a_sibling_takes_the_frame_position_during_the_probe()
    {
        var button = Save with { FramePath = ["iframe:nth-child(1)"] };
        var moved = false;
        var session = new TestLineHarness([button], resolve: _ =>
        {
            if (moved)
            {
                return [];
            }

            moved = true;
            return [button.ToNode()];
        });
        var tapped = await session.RunAsync("tap", """{ "target": "n2" }""");
        Assert.Contains("done #tap", tapped, StringComparison.Ordinal);
        Assert.Contains("No test line: the frame path or locator changed", tapped, StringComparison.Ordinal);
        Assert.DoesNotContain(".TapAsync()", session.Lines.Draft(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("rejects")]
    [InlineData("ignores")]
    public async Task Keeps_the_tap_but_omits_its_line_when_the_engine_rejects_or_ignores_the_document_scope(
        string behavior
    )
    {
        var session = new TestLineHarness([Save with { FramePath = ["#frame"] }], resolve: expression =>
            behavior == "rejects" && expression.Kind == "custom"
                ? throw new InvalidOperationException("unsupported locator")
                : [Save.ToNode()]
        );
        var tapped = await session.RunAsync("tap", """{ "target": "n2" }""");
        Assert.Contains("done #tap", tapped, StringComparison.Ordinal);
        Assert.Contains("No test line:", tapped, StringComparison.Ordinal);
        Assert.True(session.Resolves > 0);
        Assert.DoesNotContain(".TapAsync()", session.Lines.Draft(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("<secret:apiKey>")]
    [InlineData("sk-live-0000")]
    public async Task Declines_a_sensitive_frame_selector_before_probing(string secret)
    {
        var session = new TestLineHarness([Save with { FramePath = ["#parent", $"[name=\"{secret}\"]"] }]);
        Assert.Contains(
            "No test line: a frame selector contains a secret",
            await session.RunAsync("tap", """{ "target": "n2" }"""),
            StringComparison.Ordinal
        );
        Assert.DoesNotContain(secret, session.Lines.Draft(), StringComparison.Ordinal);
        Assert.Equal(0, session.Resolves);
    }

    [Fact]
    public async Task Omits_multi_file_uploads_in_nested_frames_before_probing()
    {
        var field = new Fake("n42", "button", "Attach", Y: 80, FramePath: ["#outer", "#attachments"]);
        var session = new TestLineHarness([field]);
        var result = await session.RunAsync("upload", """{ "target": "n42", "files": ["a.png", "b.png"] }""");
        Assert.Contains(
            "No test line: replay cannot verify the destination of an upload inside a frame",
            result,
            StringComparison.Ordinal
        );
        Assert.Contains("// upload: no test line", session.Lines.Draft(), StringComparison.Ordinal);
        Assert.DoesNotContain("SetInputFilesAsync", session.Lines.Draft(), StringComparison.Ordinal);
        Assert.Equal(0, session.Resolves);
    }

    [Theory]
    [InlineData("admin.password")]
    [InlineData("apiKey")]
    public async Task Omits_a_nested_frame_fill_for_a_secret_before_probing(string name)
    {
        var field = new Fake("n41", "textbox", "Password", Y: 80, FramePath: ["#outer", "#login"]);
        var session = new TestLineHarness([field]);
        var result = await session.RunAsync("type_secret", $$"""{ "target": "n41", "name": "{{name}}" }""");
        Assert.Contains(
            "No test line: replay cannot verify the destination of a secret inside a frame",
            result,
            StringComparison.Ordinal
        );
        Assert.Contains("// type_secret: no test line", session.Lines.Draft(), StringComparison.Ordinal);
        Assert.DoesNotContain(".FillAsync(", session.Lines.Draft(), StringComparison.Ordinal);
        Assert.Equal(0, session.Resolves);
    }

    [Fact]
    public async Task Answers_an_action_with_its_line_after_the_lead_and_test_lines_collects_it()
    {
        var session = new TestLineHarness([Save]);
        var text = await session.RunAsync("tap", """{ "target": "n2" }""");
        Assert.Matches(
            @"^done #tap\nTest line: await Screen\.GetByRole\(""button"", ""Save""\)\.TapAsync\(\);\n\n",
            text
        );
        var draft = session.Lines.Draft();
        Assert.Contains(
            "\nawait Screen.GetByRole(\"button\", \"Save\").TapAsync();\n",
            draft,
            StringComparison.Ordinal
        );
        Assert.Contains("(1 lines)", draft, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Prints_no_line_for_an_action_on_another_tab_than_the_first_where_a_tests_screen_is_not()
    {
        int? tab = 2;
        var session = new TestLineHarness([Save], tab: () => tab);

        Assert.Matches(
            @"^done #tap\nNo test line: it ran on tab 2, and a test's screen and app stay on the first tab; take that tab from context\.screens\(\) and call it on that screen\.\n",
            await session.RunAsync("tap", """{ "target": "n2" }""")
        );
        Assert.Contains("No test line: it ran on tab 2", await session.RunAsync("back"), StringComparison.Ordinal);
        tab = 1;
        Assert.Contains(
            "Test line: await Screen.GetByRole(\"button\", \"Save\").TapAsync();",
            await session.RunAsync("tap", """{ "target": "n2" }"""),
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Falls_back_to_the_label_the_placeholder_and_the_text_in_that_order()
    {
        var email = new Fake("n3", "textbox", "Email", Placeholder: "you@example.test", Y: 40);

        // The live node reads as another role, so the role and name query reaches nothing and the next one is tried.
        var labelled = new TestLineHarness([email], [email with { Role = "generic", Placeholder = null }]);
        Assert.Equal(
            "Test line: await Screen.GetByLabel(\"Email\").FillAsync(\"Grace\");",
            NoteOf(await labelled.RunAsync("type", """{ "target": "n3", "text": "Grace" }"""))
        );
        var placeheld = new TestLineHarness([email], [email with { Role = "generic", Name = null }]);
        Assert.Equal(
            "Test line: await Screen.GetByPlaceholder(\"you@example.test\").FillAsync(\"Grace\");",
            NoteOf(await placeheld.RunAsync("type", """{ "target": "n3", "text": "Grace" }"""))
        );
        var texted = new TestLineHarness(
            [email with { Text = "Email" }],
            [email with { Role = "generic", Name = null, Placeholder = null, Text = "Email" }]
        );
        Assert.Equal(
            "Test line: await Screen.GetByText(\"Email\").FillAsync(\"Grace\");",
            NoteOf(await texted.RunAsync("type", """{ "target": "n3", "text": "Grace" }"""))
        );
    }

    [Fact]
    public async Task Names_the_test_id_of_a_control_with_nothing_else_to_name_it()
    {
        var star = new Fake("n4", "button", TestId: "star", Y: 80);
        var session = new TestLineHarness([Save, star]);
        Assert.Equal(
            "Test line: await Screen.GetByTestId(\"star\").TapAsync();",
            NoteOf(await session.RunAsync("tap", """{ "target": "n4" }"""))
        );
    }

    /// <summary>
    /// What upstream's table of matches answers where an <c>it</c> lists only role queries and test ids: a text, label, scoped, or
    /// visible-only query finds nothing.
    /// </summary>
    private static Func<LocatorExpression, IReadOnlyList<SemanticNode>> Matches(params Fake[] live) =>
        expression =>
            expression switch
            {
                { Parent: not null } or { Visible: true } => [],
                { Kind: "role" } => [.. live.Select(node => node.ToNode())],
                { Kind: "testid" } =>
                [
                    .. live.Where(node => node.TestId == expression.Value!.Text).Select(node => node.ToNode()),
                ],
                _ => [],
            };

    [Fact]
    public async Task Reads_the_test_id_off_a_live_container_the_engine_reads_the_text_inside_of_though_its_observation_shows_none()
    {
        var folders = new Fake("n60", "group", TestId: "folders", Y: 100);
        var mail = new Fake("n62", "group", TestId: "mail", Y: 300);
        var session = new TestLineHarness(
            [folders, mail],
            resolve: Matches(folders with { Text = "Inbox" }, mail with { Text = "Hello" })
        );
        Assert.Equal(
            "Test line: await Screen.GetByTestId(\"mail\").TapAsync();",
            NoteOf(await session.RunAsync("tap", """{ "target": "n62" }"""))
        );
    }

    [Fact]
    public async Task Prints_no_test_line_for_twin_rows_whose_live_text_adds_the_values_of_their_fields_rather_than_pick_one()
    {
        static Fake Row(string id, string testId, double y) =>
            new(id, "row", "Users", "Admin", testId, Y: y, Children: [new Fake($"{id}-admin", Text: "Admin", Y: y)]);
        var alice = Row("n68", "alice", 100);
        var bob = Row("n69", "bob", 140);
        var named = new TestLineHarness(
            [alice, bob],
            resolve: Matches(alice with { Text = "Alice Admin" }, bob with { Text = "Bob Admin" })
        );
        Assert.StartsWith(
            "No test line: ",
            NoteOf(await named.RunAsync("tap", """{ "target": "n68" }""")),
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Tells_apart_cards_by_the_text_they_show_after_the_live_screen_swapped_them()
    {
        var alice = new Fake(
            "n64",
            "article",
            Text: "Alice",
            TestId: "alice",
            Y: 100,
            Children: [new Fake("n65", Text: "Alice", Y: 100)]
        );
        var bob = new Fake(
            "n66",
            "article",
            Text: "Bob",
            TestId: "bob",
            Y: 140,
            Children: [new Fake("n67", Text: "Bob", Y: 140)]
        );
        var session = new TestLineHarness([alice, bob], resolve: Matches(bob with { Y = 100 }, alice with { Y = 140 }));
        Assert.Equal(
            "Test line: await Screen.GetByTestId(\"alice\").TapAsync();",
            NoteOf(await session.RunAsync("tap", """{ "target": "n64" }"""))
        );
    }

    [Fact]
    public async Task Finds_a_control_nothing_names_by_its_role_alone_and_says_when_a_node_has_nothing_to_find_it_by()
    {
        var quantity = new Fake("n40", "spinbutton", Y: 80);
        var only = new TestLineHarness([quantity, Save]);
        Assert.Equal(
            "Test line: await Screen.GetByRole(\"spinbutton\").FillAsync(\"10\"); // the only spinbutton on the screen, found by its role alone; a name or test id holds up better",
            NoteOf(await only.RunAsync("type", """{ "target": "n40", "text": "10" }"""))
        );
        // A node with no role GetByRole takes still has nothing to find it by.
        var bare = new TestLineHarness([new Fake("n46", Y: 200)]);
        Assert.Equal(
            "No test line: the node has no name, text, placeholder, or test id to find it by.",
            NoteOf(await bare.RunAsync("tap", """{ "target": "n46" }"""))
        );
    }

    [Fact]
    public async Task Never_prints_a_locator_whose_one_match_is_another_node()
    {
        var caption = new Fake("n9", Text: "Save", Y: 300);
        var session = new TestLineHarness([Save, caption], [caption]);
        var text = await session.RunAsync("tap", """{ "target": "n2" }""");
        Assert.Equal(
            "No test line: no locator from its role and name, label, placeholder, text, or test id finds it on the live screen; try locate.",
            NoteOf(text)
        );
        Assert.Contains(
            "// tap: no test line: no locator from its role and name",
            session.Lines.Draft(),
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Keeps_the_line_of_a_control_that_moved_since_the_observation_by_what_it_reads()
    {
        var session = new TestLineHarness([Save], [Save with { Y = 400 }]);
        Assert.Equal(
            "Test line: await Screen.GetByRole(\"button\", \"Save\").TapAsync();",
            NoteOf(await session.RunAsync("tap", """{ "target": "n2" }"""))
        );
    }

    [Fact]
    public async Task Narrows_twins_to_the_nodes_that_render_before_anything_else()
    {
        var hidden = new Fake("n5", Text: "Sale", Y: 500);
        var sale = new Fake("n6", Text: "Sale", Y: 120);
        var session = new TestLineHarness([hidden, sale], [hidden with { Hidden = true }, sale]);
        Assert.Equal(
            "Test line: await Screen.GetByText(\"Sale\", new TextMatchOptions { Visible = true }).TapAsync();",
            NoteOf(await session.RunAsync("tap", """{ "target": "n6" }"""))
        );
    }

    [Fact]
    public async Task Scopes_a_control_repeated_per_row_under_the_row_it_sits_in()
    {
        var rows = new Fake[]
        {
            new(
                "n10",
                "listitem",
                Y: 150,
                Children: [new Fake("n11", Text: "Offer A", Y: 150), new Fake("n12", "button", "Reserve", Y: 160)]
            ),
            new(
                "n20",
                "listitem",
                Y: 190,
                Children: [new Fake("n21", Text: "Offer B", Y: 190), new Fake("n22", "button", "Reserve", Y: 200)]
            ),
        };
        var session = new TestLineHarness([new Fake("n9", "list", Y: 140, Children: rows)]);
        Assert.Equal(
            "Test line: await Screen.GetByRole(\"listitem\").Filter(\"Offer B\").GetByRole(\"button\", \"Reserve\").TapAsync();",
            NoteOf(await session.RunAsync("tap", """{ "target": "n22" }"""))
        );
    }

    [Fact]
    public async Task Pins_twins_nothing_else_tells_apart_by_position_and_says_so_in_a_comment()
    {
        var first = new Fake("n30", "button", "Add", Y: 100);
        var second = new Fake("n31", "button", "Add", Y: 140);
        var session = new TestLineHarness([first, second]);
        Assert.Equal(
            "Test line: await Screen.GetByRole(\"button\", \"Add\").Nth(1).TapAsync(); // 2 of 2 matches, by position; a unique name or test id holds up better",
            NoteOf(await session.RunAsync("tap", """{ "target": "n31" }"""))
        );
        Assert.Contains(
            "GetByRole(\"button\", \"Add\").First().TapAsync();",
            NoteOf(await session.RunAsync("tap", """{ "target": "n30" }""")),
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Pins_a_twin_by_its_turn_not_its_old_box_after_the_page_shifted()
    {
        // A banner pushed every row down 40px: the second row's button now sits where the first one was.
        Fake[] observed =
        [
            .. new[] { 100, 140, 180 }.Select((y, index) => new Fake("n4" + index, "button", "Add", Y: y)),
        ];
        var session = new TestLineHarness(observed, [.. observed.Select(node => node with { Y = node.Y + 40 })]);
        Assert.Matches(
            @"^Test line: await Screen\.GetByRole\(""button"", ""Add""\)\.Nth\(1\)\.TapAsync\(\);",
            NoteOf(await session.RunAsync("tap", """{ "target": "n41" }"""))
        );
    }

    [Fact]
    public async Task Pins_a_twin_the_look_lists_out_of_the_observation_order_by_the_box_it_never_left()
    {
        var shadow = new Fake("n45", "button", "Keep", Y: 100);
        var light = new Fake("n46", "button", "Keep", Y: 140);
        var session = new TestLineHarness([shadow, light], [light, shadow]);
        Assert.Matches(
            @"^Test line: await Screen\.GetByRole\(""button"", ""Keep""\)\.Nth\(1\)\.TapAsync\(\);",
            NoteOf(await session.RunAsync("tap", """{ "target": "n45" }"""))
        );
    }

    [Fact]
    public async Task Partial_Pins_no_twin_that_both_moved_and_changed_places()
    {
        var first = new Fake("n47", "button", "Keep", Y: 100);
        var second = new Fake("n48", "button", "Keep", Y: 140);
        var session = new TestLineHarness([first, second], [second with { Y = 100 }, first with { Y = 300 }]);
        Assert.Equal(
            "No test line: it shares Screen.GetByRole(\"button\", \"Keep\") with 1 other nodes, and nothing on the screen tells it apart for certain.",
            NoteOf(await session.RunAsync("tap", """{ "target": "n47" }"""))
        );
    }

    [Fact]
    public async Task Pins_no_twin_when_the_live_screen_holds_another_number_of_them_than_the_observation_did()
    {
        Fake[] observed = [.. new[] { 100, 140 }.Select((y, index) => new Fake("n5" + index, "button", "Add", Y: y))];
        var appeared = new Fake("n59", "button", "Add", Y: 60);
        var session = new TestLineHarness(observed, [appeared, .. observed]);
        Assert.Equal(
            "No test line: it shares Screen.GetByRole(\"button\", \"Add\") with 2 other nodes, and nothing on the screen tells it apart for certain.",
            NoteOf(await session.RunAsync("tap", """{ "target": "n51" }"""))
        );
    }

    [Fact]
    public async Task Tries_a_bounded_number_of_locators_then_falls_back_to_the_position()
    {
        Fake[] cards =
        [
            .. new[] { 100, 140, 180 }.Select(
                (y, index) => new Fake("n7" + index, "button", "Open", "Open card", Placeholder: "Card", Y: y)
            ),
        ];
        var article = new Fake("n82", "article", "Board", Y: 90, Children: cards);
        var group = new Fake("n81", "group", "Lane", Y: 90, Children: [article]);
        var region = new Fake("n80", "region", "Work", Y: 90, Children: [group]);
        var session = new TestLineHarness([region]);
        Assert.Matches(
            @"^Test line: await Screen\.GetByRole\(""button"", ""Open""\)\.Nth\(1\)\.TapAsync\(\); // 2 of 3 matches",
            NoteOf(await session.RunAsync("tap", """{ "target": "n71" }"""))
        );
        Assert.Equal(10, session.Resolves);
    }

    [Fact]
    public async Task Partial_Writes_credentials_and_secrets_by_name_never_by_value()
    {
        var user = new Fake("n40", "textbox", "Username", Y: 40);
        var password = new Fake("n41", "textbox", "Password", Y: 80);
        var key = new Fake("n42", "textbox", "API key", Y: 120);
        var session = new TestLineHarness([user, password, key]);
        Assert.Equal(
            "Test line: await Screen.GetByRole(\"textbox\", \"Username\").FillAsync(Credentials.User(\"admin\").Username);",
            NoteOf(await session.RunAsync("type", """{ "target": "n40", "text": "ada@example.test" }"""))
        );
        Assert.Equal(
            "Test line: await Screen.GetByRole(\"textbox\", \"Password\").FillAsync(Credentials.User(\"admin\").Password);",
            NoteOf(await session.RunAsync("type_secret", """{ "target": "n41", "name": "admin.password" }"""))
        );
        Assert.Equal(
            "Test line: await Screen.GetByRole(\"textbox\", \"API key\").FillAsync(Secrets.Get(\"apiKey\"));",
            NoteOf(await session.RunAsync("type_secret", """{ "target": "n42", "name": "apiKey" }"""))
        );
        Assert.DoesNotContain("sk-live-0000", session.Lines.Draft(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Partial_Maps_each_verb_the_port_has_onto_the_locator_method_that_repeats_it()
    {
        var field = new Fake("n50", "textbox", "Notes", Y: 40);
        var plan = new Fake("n51", "combobox", "Plan", Y: 80);
        var terms = new Fake("n52", "checkbox", "Terms", Y: 120);
        var card = new Fake("n53", "listitem", Text: "Card", Y: 160);
        var done = new Fake("n54", "region", "Done", Y: 200);
        var session = new TestLineHarness([field, plan, terms, card, done, Save]);
        (string Line, string Tool, string Args)[] lines =
        [
            ("await Screen.GetByRole(\"button\", \"Save\").DoubleTapAsync();", "double_tap", """{ "target": "n2" }"""),
            ("await Screen.GetByRole(\"button\", \"Save\").LongPressAsync();", "long_press", """{ "target": "n2" }"""),
            (
                "await Screen.GetByRole(\"button\", \"Save\").SecondaryTapAsync();",
                "right_click",
                """{ "target": "n2" }"""
            ),
            ("await Screen.GetByRole(\"button\", \"Save\").HoverAsync();", "hover", """{ "target": "n2" }"""),
            (
                "await Screen.GetByText(\"Card\").DragToAsync(Screen.GetByRole(\"region\", \"Done\"));",
                "drag",
                """{ "target": "n53", "to": "n54" }"""
            ),
            (
                "await Screen.GetByRole(\"textbox\", \"Notes\").PressAsync(\"Enter\");",
                "press",
                """{ "target": "n50", "key": "Enter" }"""
            ),
            (
                "await Screen.GetByRole(\"combobox\", \"Plan\").SelectOptionAsync(\"Pro\");",
                "select",
                """{ "target": "n51", "value": "Pro" }"""
            ),
            ("await Screen.GetByRole(\"checkbox\", \"Terms\").CheckAsync();", "check", """{ "target": "n52" }"""),
            ("await Screen.GetByRole(\"checkbox\", \"Terms\").UncheckAsync();", "uncheck", """{ "target": "n52" }"""),
            ("await Screen.GetByRole(\"textbox\", \"Notes\").ClearAsync();", "clear", """{ "target": "n50" }"""),
            (
                "await Screen.GetByRole(\"button\", \"Save\").ScrollIntoViewAsync();",
                "scroll_to",
                """{ "target": "n2" }"""
            ),
            (
                "await Screen.NavigateAsync(\"/settings\");",
                "navigate",
                """{ "url": "http://127.0.0.1:4100/settings" }"""
            ),
            ("await Screen.BackAsync();", "back", "{}"),
        ];
        foreach (var (line, tool, args) in lines)
        {
            Assert.Equal("Test line: " + line, NoteOf(await session.RunAsync(tool, args)));
        }
    }

    [Fact]
    public async Task Prints_no_line_for_a_resize_naming_the_size_to_set_with_the_engine_fixture()
    {
        var session = new TestLineHarness([Save]);
        await session.RunAsync("resize_viewport", """{ "width": 390, "height": 844 }""");
        Assert.Contains(
            "// resize_viewport: no test line: set 390x844 with the engine fixture's viewport call",
            session.Lines.Draft(),
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Answers_an_upload_of_a_project_file_with_its_set_input_files_line()
    {
        var attach = new Fake("n62", "button", "Attach", Y: 120);
        var session = new TestLineHarness([attach]);
        Assert.Equal(
            "Test line: await Screen.GetByRole(\"button\", \"Attach\").SetInputFilesAsync(\"fixtures/photo.png\");",
            NoteOf(await session.RunAsync("upload", """{ "target": "n62", "files": ["fixtures/photo.png"] }"""))
        );
    }

    [Fact]
    public async Task Emits_tap_and_keyboard_type_for_type_with_target_and_replace_false_fill_for_replace_true_or_omitted_and_no_line_without_target()
    {
        var notes = new Fake("n772", "textbox", "Document", Y: 40);
        var cell = new Fake("n773", "gridcell", "Cell", Y: 80);
        var canvas = new Fake("n774", "image", "Pad", Y: 120);
        var session = new TestLineHarness([notes, cell, canvas]);
        var calls = new List<object?[]>();
        var type = TypeTool([notes, cell, canvas], calls);

        // One call through the session's wrapping: its test line, around the grammar tool running the same input.
        async Task<string> RunAsync(string? target, string value, bool? replace)
        {
            var session_ = new Dictionary<string, object?> { ["text"] = value };
            var grammar = new Dictionary<string, object?> { ["value"] = value };
            foreach (var arguments in new[] { session_, grammar })
            {
                if (target is not null)
                {
                    arguments["target"] = target;
                }

                if (replace is not null)
                {
                    arguments["replace"] = replace;
                }
            }

            return NoteOf(await session.RunAsync("type", JsonSerializer.Serialize(session_), async () => (
                        await type.ExecuteAsync(
                            new ModelToolCall
                            {
                                Id = "type",
                                Name = "type",
                                Arguments = JsonSerializer.SerializeToElement(grammar),
                            },
                            CancellationToken.None
                        )
                    ).Content));
        }

        Assert.Equal(
            "Test line: await Screen.GetByRole(\"textbox\", \"Document\").TapAsync(); await Screen.Keyboard.TypeAsync(\" + append\");",
            await RunAsync("n772", " + append", false)
        );
        Assert.Equal(
            "Test line: await Screen.GetByRole(\"gridcell\", \"Cell\").TapAsync(); await Screen.Keyboard.TypeAsync(\"X\");",
            await RunAsync("n773", "X", false)
        );
        Assert.Equal(
            "Test line: await Screen.GetByRole(\"image\", \"Pad\").TapAsync(); await Screen.Keyboard.TypeAsync(\"Y\");",
            await RunAsync("n774", "Y", false)
        );
        Assert.Equal(
            "Test line: await Screen.GetByRole(\"textbox\", \"Document\").FillAsync(\"fresh\");",
            await RunAsync("n772", "fresh", true)
        );
        Assert.Equal(
            "Test line: await Screen.GetByRole(\"textbox\", \"Document\").FillAsync(\"default\");",
            await RunAsync("n772", "default", null)
        );
        const string Focused =
            "No test line: the value went to the focused field; type into a listed node by id for a line.";
        Assert.Equal(Focused, await RunAsync(null, "focused", false));
        Assert.Equal(Focused, await RunAsync(null, "cleared", true));
        Assert.Equal(
            [
                ["tap", "n772"],
                ["typeText", " + append", false],
                ["tap", "n773"],
                ["typeText", "X", false],
                ["tap", "n774"],
                ["typeText", "Y", false],
                ["type", "n772", "fresh"],
                ["type", "n772", "default"],
                ["typeText", "focused", false],
                ["typeText", "cleared", true],
            ],
            calls
        );
    }

    // The grammar's type tool on a screen of the harness's nodes, whose actions record what ran.
    private static ToolLoopTool TypeTool(Fake[] screen, List<object?[]> calls)
    {
        Task Record(params object?[] call)
        {
            calls.Add(call);
            return Task.CompletedTask;
        }

        var observation = FakeExecutorContext.Screen with
        {
            Tree = new Fake("root", "document", "Page", Children: screen).ToNode(),
        };
        var context = FakeExecutorContext
            .Create(observe: () => observation)
            .On("TapAsync", args => Record("tap", ((ExecutorTarget)args[0]!).Id))
            .On("TypeAsync", args => Record("type", ((ExecutorTarget)args[0]!).Id, (string)args[1]!))
            .On("TypeTextAsync", args =>
                Record("typeText", (string)args[0]!, ((TypeTextOptions?)args[1])?.Replace == true)
            );
        return AgentTools.CreateGrammarTools(context.Context).Single(tool => tool.Definition.Name == "type");
    }

    [Fact]
    public async Task Says_why_a_keyboard_fallback_has_no_line()
    {
        var field = new Fake("n60", "textbox", "Notes", Y: 40);
        var canvas = new Fake("n61", "image", "Pad", Y: 80);
        var session = new TestLineHarness([field, canvas]);
        Assert.Equal(
            "No test line: the value went to the focused field; type into a listed node by id for a line.",
            NoteOf(await session.RunAsync("type", """{ "value": "x", "text": "x" }"""))
        );
        var fallback = await session.RunAsync("type", """{ "target": "n61", "text": "x" }""", () =>
            Task.FromResult(
                "#n61 is not an input; tapped it to focus it and typed through the keyboard.\n\nScreen changes"
            )
        );
        Assert.Matches(
            "is not an input; tapped it to focus it and typed through the keyboard",
            fallback.Split('\n')[0]
        );
        Assert.Matches(
            "^No test line: the node is not an input and took the value through the keyboard",
            NoteOf(fallback)
        );
    }

    [Fact]
    public async Task Partial_Says_why_an_action_has_no_line_for_no_node_a_scroll_a_modifier_a_stale_ref_and_a_sample_file()
    {
        var field = new Fake("n60", "textbox", "Notes", Y: 40);
        var attach = new Fake("n62", "button", "Attach", Y: 120);
        var session = new TestLineHarness([field, Save, attach]);
        Assert.Equal(
            "No test line: a sample file exists only for the agent; save a file in the project and upload its path for a line.",
            NoteOf(await session.RunAsync("upload", """{ "target": "n62", "files": ["sample:photo.png"] }"""))
        );
        Assert.Matches(
            @"^No test line: the key went to whatever had focus",
            NoteOf(await session.RunAsync("press", """{ "key": "Enter" }"""))
        );
        Assert.Equal(
            "No test line: a key pressed several times in one call has no one-line equivalent; press it once per call for lines.",
            NoteOf(await session.RunAsync("press", """{ "target": "n60", "key": "ArrowDown", "times": 3 }"""))
        );
        Assert.Matches(
            @"^No test line: a test action brings its node into view itself",
            NoteOf(await session.RunAsync("scroll", """{ "direction": "down" }"""))
        );
        Assert.Matches(
            @"^No test line: scrolling to a text has none",
            NoteOf(await session.RunAsync("scroll_to", """{ "text": "Row 40" }"""))
        );
        Assert.Matches(
            @"^No test line: the secret is neither",
            NoteOf(await session.RunAsync("type_secret", """{ "target": "n60", "name": "unknown" }"""))
        );
        Assert.Matches(
            @"^No test line: a locator tap takes no modifier keys",
            NoteOf(await session.RunAsync("tap", """{ "target": "n2", "modifiers": ["Shift"] }"""))
        );
        Assert.Matches(
            @"^No test line: a locator right click takes no modifier keys",
            NoteOf(await session.RunAsync("right_click", """{ "target": "n2", "modifiers": ["Shift"] }"""))
        );
        Assert.Equal(
            "No test line: the drop target: node n404 is not on the newest screen.",
            NoteOf(await session.RunAsync("drag", """{ "target": "n2", "to": "n404" }"""))
        );
        Assert.Equal(
            "No test line: node n404 is not on the newest screen.",
            NoteOf(await session.RunAsync("tap", """{ "target": "n404" }"""))
        );
    }

    [Fact]
    public async Task Prints_no_line_for_typed_text_that_holds_a_secret_value()
    {
        var field = new Fake("n60", "textbox", "Notes", Y: 40);
        var session = new TestLineHarness([field]);
        var text = await session.RunAsync("type", """{ "target": "n60", "text": "sk-live-0000" }""");
        Assert.Equal("No test line: the text holds a secret value; fill it with type_secret for a line.", NoteOf(text));
    }

    [Fact]
    public async Task Prints_and_records_nothing_for_an_action_that_failed()
    {
        var session = new TestLineHarness([Save]);
        await Assert.ThrowsAsync<ToolFailedException>(() =>
            session.RunAsync("tap", """{ "target": "n2" }""", () =>
                throw new ToolFailedException("tap n2 failed: ACTION_FAILED: covered by an overlay")
            )
        );
        Assert.Matches(@"^No test lines yet\.", session.Lines.Draft());
    }

    // Partial: upstream also sets platform: 'electron'; the port has no platform label, so only the declared verb is checked.
    [Fact]
    public async Task Partial_Drafts_screen_back_by_the_declared_verb_not_by_its_platform_label()
    {
        var session = new TestLineHarness([], verbs: [ExecutorVerb.Back]);
        await session.RunAsync("back");
        Assert.Contains("await Screen.BackAsync();", session.Lines.Draft(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Records_the_opening_of_the_app_as_App_OpenAsync_and_drafts_the_lines_in_order()
    {
        var session = new TestLineHarness([Save], hasAgent: true);
        session.Lines.Opened();
        await session.RunAsync("tap", """{ "target": "n2" }""");
        await session.RunAsync("scroll", """{ "direction": "down" }""");
        Assert.Equal(
            string.Join(
                '\n',
                "Draft test body from this session's actions, in order (2 lines):",
                "",
                "await App.OpenAsync();",
                "await Screen.GetByRole(\"button\", \"Save\").TapAsync();",
                "// scroll: no test line: a test action brings its node into view itself",
                "",
                "Split these lines into tests, one behavior each: its arrange lines, the act under test, then its checks together at the end. Every test needs a check of its outcome; add one where none is here. A check of a screen the flow later leaves belongs to its own test. Name a locator a test uses twice. Prefer Agent.ActAsync for user flows (keep Screen lines for low-level mechanics under test or a sign-in setup). Give the agent the steps for one test goal, and split into calls when a later step needs a known screen state, risks MaxSteps or MaxModelCalls budgets, or needs a middle step boundary. Wait for the intermediate screen state before continuing. See topic writing-tests, Structure."
            ),
            session.Lines.Draft()
        );
        var description = session.Lines.Tool().Description;
        Assert.Contains("Split the draft into tests, one behavior each", description, StringComparison.Ordinal);
        Assert.DoesNotContain("continue the existing test", description, StringComparison.Ordinal);
        Assert.DoesNotContain("pause point", description, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Omits_Agent_ActAsync_advice_from_the_draft_when_no_model_or_executor_is_configured()
    {
        var session = new TestLineHarness([Save], hasAgent: false);
        session.Lines.Opened();
        await session.RunAsync("tap", """{ "target": "n2" }""");
        var draft = session.Lines.Draft();
        Assert.Contains("Split these lines into tests, one behavior each", draft, StringComparison.Ordinal);
        Assert.DoesNotContain("Agent.ActAsync", draft, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Drafts_the_lines_after_a_test_the_session_ran_as_the_ones_that_continue_it()
    {
        var session = new TestLineHarness([Save], testRan: "Shop.ProfileTests.SavesTheName");
        await session.RunAsync("tap", """{ "target": "n2" }""");
        Assert.Equal(
            string.Join(
                '\n',
                "Test lines from this session's actions after test Shop.ProfileTests.SavesTheName stopped, in order (1 lines):",
                "",
                "await Screen.GetByRole(\"button\", \"Save\").TapAsync();",
                "",
                "Put them in that test where it stopped, in place of the line that failed or after its last step. Keep the test's checks together at its end, with one that checks its outcome. See topic writing-tests, Structure."
            ),
            session.Lines.Draft()
        );
        var description = session.Lines.Tool().Description;
        Assert.Contains("Use these lines to continue the existing test", description, StringComparison.Ordinal);
        Assert.DoesNotContain("split the draft into tests", description, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Refers_to_a_screen_rather_than_a_tab_when_the_observation_has_no_tabs()
    {
        var session = new TestLineHarness([Save], isPrimary: () => Task.FromResult<bool?>(false));

        var note = (await session.RunAsync("tap", """{ "target": "n2" }""")).Split('\n')[1];

        Assert.Equal(
            "No test line: it ran on another screen, not the test's pinned screen. Find the screen with context.screens().",
            note
        );
        Assert.DoesNotContain("tab", note, StringComparison.Ordinal);
    }
}
