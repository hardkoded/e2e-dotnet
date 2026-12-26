// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;
using Recorder = E2E.Cache.TraceRecorder;

namespace E2E.Tests.RelocateWithin;

/// <summary>
/// Ports <c>relocate-within.test.ts</c>'s "container keys". The prose is <see cref="AgentActions.DescribeAction"/>, upstream's <c>describeAction</c>.
/// The relocation case of "relocates a same-named control by its row instead of diverging as ambiguous" and the windowed list run through <see cref="E2E.Agent.Find"/>, the
/// descriptor match replay uses today.
/// </summary>
public sealed class ContainerKeysTests
{
    private static int _next;

    private static SemanticNode Node(
        string role,
        string? name = null,
        string? text = null,
        params SemanticNode[] children
    ) =>
        new SemanticNode(
            new NodeRef("n" + Interlocked.Increment(ref _next), ""),
            Role: role,
            Name: name,
            Text: text,
            Children: children
        );

    private static PreparedObservation Screen(params SemanticNode[] roots) =>
        global::E2E.Tests.TraceReplay.TestHost.Prepare(
            new Observation { Route = "/", Roots = [.. (roots).Select(n => n)] },
            Redactor.None
        );

    private static string? KeyOf(SemanticNode root, SemanticNode node) => KeyOfEngine(root, node.Ref.Id);

    private static string? KeyOfEngine(SemanticNode root, string reference) =>
        AgentActions.ContainerKey(
            LocatorResolver.Walk([root]).Single(candidate => candidate.Ref.Id == reference),
            AgentActions.ParentsOf([root]),
            Redactor.None
        );

    /// <summary>A two-row table: identical "Delete" buttons told apart only by their row.</summary>
    private static (SemanticNode Table, SemanticNode Cell1, SemanticNode Delete1, SemanticNode Delete2) Table()
    {
        var cell1 = Node("cell", text: "Budget draft");
        var delete1 = Node("button", "Delete");
        var delete2 = Node("button", "Delete");
        var row1 = Node("row", null, null, cell1, delete1);
        var row2 = Node("row", null, null, Node("cell", text: "Vendor list"), delete2);
        return (Node("table", "Documents", null, row1, row2), cell1, delete1, delete2);
    }

    [Fact]
    public void Names_the_row_a_control_sits_in_by_the_rows_first_text()
    {
        var (table, cell1, delete1, delete2) = Table();

        Assert.Equal("Budget draft", KeyOf(table, delete1));
        Assert.Equal("Vendor list", KeyOf(table, delete2));
        // The cell itself is the row's key: nothing to add.
        Assert.Null(KeyOf(table, cell1));
    }

    [Fact]
    public void Records_the_key_with_the_action_and_reads_it_back_in_the_prose()
    {
        var (_, _, delete1, _) = Table();

        var recorded = new Recorder(() => Redactor.None).Record("tap", delete1, within: "Budget draft");

        Assert.Equal("Budget draft", recorded.Within);
        Assert.Equal("tap button \"Delete\" in \"Budget draft\"", AgentActions.DescribeAction(recorded, Redactor.None));
    }

    [Fact]
    public void Masks_a_secret_learned_after_the_look_and_still_finds_the_row_by_its_complete_key()
    {
        const string token = "tok_live_9f8e7d6c5b4a3210fedcba9876543210";
        var cell = Node("cell", text: "Deploy key " + new string('x', 61) + " " + token + " rotated");
        var button = Node("button", "Delete");
        var row = Node("row", null, null, cell, button);
        var tree = Node("table", "Keys", null, row);
        // Observed before the secret resolved: the tree holds it as the app shows it.
        var within = AgentActions.ContainerKey(button, AgentActions.ParentsOf([tree]), Redactor.None);
        Assert.Contains(token, within, StringComparison.Ordinal);

        var ledger = Redactor.For([Secret.Create("deployToken", token)]);
        var target = Recorder.DescribeTarget(button, ledger, within);
        Assert.Equal("Deploy key " + new string('x', 61) + " <secret:deployToken> rotated", target.Within);
        // The twins were counted on the key as seen, so the recording that keeps this cannot replay (TraceRecorder).
        Assert.True(AgentActions.UnsafeTarget(within, null, ledger));
        Assert.DoesNotContain(token[..6], System.Text.Json.JsonSerializer.Serialize(target), StringComparison.Ordinal);
        // Replay reads the row with the secret known, and its key comes out the same.
        var live = Screen(tree);
        Assert.Equal(new RelocationResult.Found(button.Ref.Id), Relocate.RelocateDescriptor(target, live, ledger));
    }

    private static string? Within(SemanticNode root, SemanticNode node) => KeyOfEngine(root, node.Ref.Id);

    private static IdScope? ScopeOf(SemanticNode root, SemanticNode node, string? within) =>
        Relocate.RecordingIdScope(node, within, Screen(root), Redactor.None);

    // Upstream's describeAction({ name: 'tap', node, within, idScope }).target: what the recorder stores for a tap.
    private static RecordedTarget Key(SemanticNode node, string? within, IdScope? idScope) =>
        Recorder.TargetOf(new Recorder(() => Redactor.None).Record("tap", node, within: within, idScope: idScope));

    private static RelocationResult Find(RecordedTarget key, SemanticNode root) =>
        Relocate.RelocateDescriptor(key, Screen(root), Redactor.None);

    private static void AssertFound(SemanticNode node, RelocationResult result) =>
        Assert.Equal(new RelocationResult.Found(node.Ref.Id), result);

    private static void AssertFailed(RelocationResult result) => Assert.IsType<RelocationResult.Failed>(result);

    [Fact]
    public void Keeps_a_leading_action_button_with_its_own_row_after_reordering_including_an_icon_label()
    {
        var (_, cell1, delete1, delete2) = Table();
        var cell2 = Node("cell", text: "Vendor list");
        var row1 = Node("row", null, null, delete1 with { Text = "\u00d7" }, cell1);
        var row2 = Node("row", null, null, delete2 with { Text = "\u00d7" }, cell2);
        var table = Node("table", "Documents", null, row1, row2);

        var within = Within(table, delete1);

        Assert.Equal("Budget draft", within);
        var reordered = table with { Children = [row2, row1] };
        AssertFound(
            delete1,
            Find(
                new RecordedTarget
                {
                    Role = "button",
                    Name = "Delete",
                    Within = within,
                },
                reordered
            )
        );
    }

    [Fact]
    public void Uses_an_unlabelled_wrapper_ID_only_while_it_wraps_one_button()
    {
        var button = new SemanticNode(new NodeRef("b", ""), Role: "button", Name: "Checkout (3)");
        static SemanticNode Wrapper(params SemanticNode[] children) =>
            new(new NodeRef("w", ""), TestId: "checkout", Children: children);
        var key = Key(button, null, ScopeOf(Wrapper(button), button, null));
        Assert.Equal(
            ("button", "checkout", "Checkout (3)", null, null),
            (key.Role, key.WithinTestId, key.ActionLabel, key.Name, key.TestId)
        );

        var renamed = button with { Name = "Checkout (5)" };
        var page = Wrapper(renamed);
        AssertFailed(Find(key, page));
        var literal = key.Copy();
        literal.ActionLabel = "Checkout ({integer})";
        AssertFailed(Find(literal, page));
        var counter = new RecordedTarget
        {
            Role = "button",
            WithinTestId = "checkout",
            ActionLabelPattern = "Checkout ({integer})",
        };
        AssertFound(renamed, Find(counter, page));
        var elsewhere = counter.Copy();
        elsewhere.Within = "Other cart";
        AssertFailed(Find(elsewhere, page));
        AssertFailed(Find(key, Wrapper(button with { Name = "Refund" })));
        AssertFailed(Find(key, Wrapper(renamed, renamed with { Ref = new NodeRef("other", "") })));
    }

    [Theory]
    [InlineData("link")]
    [InlineData("checkbox")]
    [InlineData("menuitem")]
    [InlineData("other")]
    public void Vetoes_a_reused_ID_when_the_label_changes(string role)
    {
        var control = new SemanticNode(new NodeRef("l", ""), Role: role, Name: "Open Budget", TestId: "open");

        var key = Key(control, null, ScopeOf(control, control, null));

        AssertFound(control, Find(key, control));
        AssertFailed(Find(key, control with { Name = "Open Forecast" }));
    }

    [Theory]
    [InlineData("row", "Actions")]
    [InlineData(
        "row",
        "Actions Actions Actions Actions Actions Actions Actions Actions Actions Actions Actions Actions "
    )]
    [InlineData("row", "")]
    [InlineData("group", "")]
    public void Checks_the_title_of_a_recycled_row_even_with_unique_IDs(string role, string groupName)
    {
        var confirm = new SemanticNode(new NodeRef("b", ""), Role: "button", Name: "Archive", TestId: "archive");
        SemanticNode Page(string name, string? group = null)
        {
            var label = group ?? groupName;
            var title = new SemanticNode(new NodeRef("t", ""), Role: "button", Name: name);
            var menu = new SemanticNode(
                new NodeRef("m", ""),
                Role: "group",
                Name: label,
                TestId: "menu",
                Children: [confirm]
            );
            var status = new SemanticNode(new NodeRef("a", ""), Role: "text", Text: "Active");
            var shared = new SemanticNode(new NodeRef("s", ""), Role: "button", Name: "Delete");
            return new SemanticNode(
                new NodeRef("r", ""),
                Role: role,
                Name: role == "group" ? name : null,
                TestId: "item",
                Children: [status, shared, title, label.Length > 0 ? menu : confirm]
            );
        }

        var page = Page("Budget");
        var within = Within(page, confirm);
        var key = Key(confirm, within, ScopeOf(page, confirm, within));

        AssertFound(confirm, Find(key, page));
        AssertFailed(Find(key, Page("Forecast")));
        AssertFailed(Find(key, Page("Budget", "Actions for Forecast")));
    }

    [Fact]
    public void Keeps_a_row_found_when_a_sibling_count_changes_but_not_when_a_numbered_title_does()
    {
        static (SemanticNode Row, SemanticNode Archive) Page(
            string likes,
            string title = "Budget post",
            string extra = "Share"
        )
        {
            var label = new SemanticNode(new NodeRef("t", ""), Role: "text", Text: title);
            string[] names = ["Archive", likes, "(" + likes[5..] + ") comments", "\u00d7", extra];
            var buttons = names
                .Select((name, index) => new SemanticNode(new NodeRef("b" + index, ""), Role: "button", Name: name))
                .ToArray();
            return (
                new SemanticNode(new NodeRef("r", ""), Role: "listitem", Children: [label, .. buttons]),
                buttons[0]
            );
        }

        var (row, archive) = Page("Like 12");
        var within = Within(row, archive);
        Assert.Equal("[\"Share\",\"Budget post\"]", within);
        var key = new RecordedTarget
        {
            Role = "button",
            Name = "Archive",
            Within = within,
        };
        AssertFound(archive, Find(key, Page("Like 1.3K").Row));
        AssertFailed(Find(key, Page("Like 12", "Forecast post").Row));

        foreach (var (first, second) in new[] { ("Invoice 1042", "Invoice 1043"), ("Invoice 42", "Invoice 43") })
        {
            var (invoice, action) = Page("Like 12", "Active", first);
            var invoiceKey = key.Copy();
            invoiceKey.Within = Within(invoice, action);
            AssertFailed(Find(invoiceKey, Page("Like 12", "Active", second).Row));
        }
    }

    [Theory]
    [InlineData("article", "heading")]
    [InlineData("article", "text")]
    [InlineData("row", "text")]
    public void Names_a_large_record_by_its_title_so_its_target_stays_recordable(string role, string titleRole)
    {
        var title = new SemanticNode(new NodeRef("t", ""), Role: titleRole, Name: "Trail Shoe");
        var buttons = Enumerable
            .Range(0, 25)
            .Select(index => new SemanticNode(
                new NodeRef("b" + index, ""),
                Role: "button",
                Name: "Colour option " + (char)(65 + index)
            ))
            .ToArray();
        var card = new SemanticNode(new NodeRef("a", ""), Role: role, Children: [title, .. buttons]);

        var within = Within(card, buttons[0]);

        Assert.Equal("Trail Shoe", Key(buttons[0], within, null).Within);
        Assert.False(AgentActions.UnsafeTarget(within, null, Redactor.None));
    }

    [Theory]
    [InlineData("region", "heading")]
    [InlineData("group", "heading")]
    [InlineData("region", "text")]
    [InlineData("group", "text")]
    public void Keeps_the_document_title_in_a_section_with_a_shared_label(string role, string titleRole)
    {
        var button = new SemanticNode(new NodeRef("b", ""), Role: "button", Name: "Archive", TestId: "archive");
        SemanticNode Page(string name)
        {
            var title = new SemanticNode(new NodeRef("h", ""), Role: titleRole, Name: name);
            return new SemanticNode(new NodeRef("s", ""), Role: role, Name: "Documents", Children: [title, button]);
        }

        var page = Page("Budget");
        var within = Within(page, button);
        var key = Key(button, within, ScopeOf(page, button, within));

        AssertFound(button, Find(key, page));
        AssertFailed(Find(key, Page("Forecast")));
    }

    [Fact]
    public void Keeps_a_confirmation_in_its_original_dialog_even_when_its_ID_is_unique()
    {
        var confirm = new SemanticNode(new NodeRef("b", ""), Role: "button", Name: "Confirm", TestId: "confirm");
        SemanticNode Page(string text) =>
            new(
                new NodeRef("d", ""),
                Role: "dialog",
                Children: [confirm, new SemanticNode(new NodeRef("m", ""), Role: "text", Text: text)]
            );

        var page = Page("Archive Budget?");
        var within = Within(page, confirm);
        var key = Key(confirm, within, ScopeOf(page, confirm, within));

        AssertFound(confirm, Find(key, page));
        AssertFailed(Find(key, Page("Archive Forecast?")));
    }

    [Fact]
    public void Requires_the_button_label_even_at_an_explicitly_recorded_position()
    {
        var refund = new SemanticNode(new NodeRef("Refund", ""), Role: "button", Name: "Refund", TestId: "shared");
        var pay = new SemanticNode(new NodeRef("Pay", ""), Role: "button", Name: "Pay", TestId: "shared");
        var page = Node("generic", null, null, refund, pay);
        var key = new RecordedTarget
        {
            Role = "button",
            TestId = "shared",
            Position = new TracePosition { Index = 0, Of = 2 },
            ActionLabel = "Pay",
        };

        AssertFailed(Find(key, page));
        key.ActionLabel = "Refund";
        AssertFound(refund, Find(key, page));
    }

    [Fact]
    public void Records_a_calculator_key_independently_of_the_display_but_honors_an_explicit_scope()
    {
        var button = new SemanticNode(new NodeRef("b", ""), Role: "button", Name: "7", TestId: "Seven");
        var display = new SemanticNode(new NodeRef("d", ""), Role: "text", Text: "9");
        var group = new SemanticNode(new NodeRef("g", ""), Role: "group", Children: [display, button]);

        var key = Key(button, "9", ScopeOf(group, button, "9"));

        Assert.Equal(("button", "Seven", "7", null), (key.Role, key.TestId, key.ActionLabel, key.Within));
        var scoped = key.Copy();
        scoped.Within = "0";
        AssertFailed(Find(scoped, group));
        AssertFound(button, Find(key, group));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Stops_when_the_recorded_row_is_recycled_or_disappears(bool scopedByTestId)
    {
        var (_, cell1, delete1, delete2) = Table();
        var cell2 = Node("cell", text: "Vendor list");
        delete1 = delete1 with { TestId = "delete" };
        delete2 = delete2 with { TestId = "delete" };
        var row1 = Node("row", null, null, cell1, delete1) with { TestId = scopedByTestId ? "document-1" : null };
        var row2 = Node("row", null, null, cell2, delete2) with { TestId = scopedByTestId ? "document-2" : null };
        var table = Node("table", "Documents", null, row1, row2);

        var within = Within(table, delete1);
        var target = Key(delete1, within, ScopeOf(table, delete1, within));

        Assert.Equal(
            ("button", "delete", "Delete", "Budget draft", scopedByTestId ? "document-1" : null),
            (target.Role, target.TestId, target.ActionLabel, target.Within, target.WithinTestId)
        );
        AssertFound(delete1, Find(target, table));
        var recycled = row1 with { Children = [cell2, delete1] };
        AssertFailed(Find(target, table with { Children = [recycled, row2] }));
        AssertFailed(Find(target, table with { Children = [row2] }));
    }

    [Fact]
    public void Refuses_a_duplicated_ID_even_if_only_one_copy_still_has_the_recorded_role()
    {
        var (_, cell1, delete1, delete2) = Table();
        var copy = cell1 with { TestId = "delete" };
        var row = Node("row", null, null, copy, delete1 with { TestId = "delete" }, delete2);

        var result = Find(new RecordedTarget { Role = "button", TestId = "delete" }, row);

        Assert.Equal(RelocationFailure.TargetAmbiguous, Assert.IsType<RelocationResult.Failed>(result).Failure);
    }

    [Fact]
    public void Relocates_a_same_named_control_by_its_row_instead_of_diverging_as_ambiguous()
    {
        var (table, _, _, delete2) = Table();
        var screen = Screen(table);

        // The match is the prepared (redacted) node of the screen, so it is the same node by its ref, not the same object.
        Assert.Same(
            screen.Nodes[delete2.Ref.Id],
            Assert.Single(E2E.Agent.Find(screen, "button", "Delete", null, null, Redactor.None, "Vendor list"))
        );
        Assert.Equal(2, E2E.Agent.Find(screen, "button", "Delete", null, null, Redactor.None).Count);
        // The row is gone: not found, never the other row's button.
        Assert.Empty(E2E.Agent.Find(screen, "button", "Delete", null, null, Redactor.None, "Offsite plan"));
    }

    [Fact]
    public void Ignores_an_exact_test_id_in_another_row_before_falling_back_to_the_name()
    {
        var cell1 = Node("cell", text: "Budget draft");
        var delete1 = Node("button", "Delete") with { TestId = "delete" };
        var delete2 = Node("button", "Delete");
        var row1 = Node("row", null, null, cell1, delete1);
        var row2 = Node("row", null, null, Node("cell", text: "Vendor list"), delete2);
        var screen = Screen(Node("table", "Documents", null, row1, row2));

        var target = new RecordedTarget
        {
            Role = "button",
            Name = "Delete",
            TestId = "delete",
            Within = "Vendor list",
        };

        Assert.Equal(
            new RelocationResult.Found(delete2.Ref.Id),
            Relocate.RelocateDescriptor(target, screen, Redactor.None)
        );
    }

    [Fact]
    public void Keys_an_icon_button_by_its_rows_own_label_when_the_row_has_no_other_text_and_finds_it_after_the_rows_reorder()
    {
        // <li>Alpha <button><svg/></button></li>: the list item is named from its content, the button by nothing.
        static (SemanticNode List, SemanticNode Alpha) List(params string[] order)
        {
            SemanticNode? alpha = null;
            var items = order
                .Select(label =>
                {
                    var button = Node("button");
                    if (label == "Alpha")
                    {
                        alpha = button;
                    }

                    return Node("listitem", label, null, button);
                })
                .ToArray();
            return (Node("list", null, null, items), alpha!);
        }

        var (recorded, recordedAlpha) = List("Alpha", "Beta");
        var within = KeyOf(recorded, recordedAlpha);
        Assert.Equal("Alpha", within);
        var position = Relocate.DescribePosition(recordedAlpha, within, Screen(recorded), Redactor.None);
        Assert.Equal((0, 1), (position?.Index, position?.Of));

        var (live, liveAlpha) = List("Beta", "Alpha");

        var found = Relocate.RelocateDescriptor(
            new RecordedTarget
            {
                Role = "button",
                Within = within,
                Position = position,
            },
            Screen(live),
            Redactor.None
        );
        Assert.Equal(new RelocationResult.Found(liveAlpha.Ref.Id), found);
    }

    [Fact]
    public void Does_not_key_a_row_of_a_windowed_list_by_whichever_twin_row_is_rendered_first()
    {
        // An Android FlatList: an unnamed group of group rows, the rendered window moving with the scroll.
        static (SemanticNode List, Dictionary<int, (SemanticNode Row, SemanticNode Text)> Rows) List(int first)
        {
            var rows = new Dictionary<int, (SemanticNode, SemanticNode)>();
            for (var n = first; n < first + 14; n++)
            {
                var label = "Row " + n.ToString("D4", System.Globalization.CultureInfo.InvariantCulture);
                var text = Node("text", text: label);
                rows[n] = (
                    new SemanticNode(
                        new NodeRef("row-" + n, ""),
                        Role: "group",
                        Name: label,
                        TestId: "row-" + n,
                        Children: [text]
                    ),
                    text
                );
            }

            return (Node("group", null, null, rows.Values.Select(row => row.Item1).ToArray()), rows);
        }

        var (recorded, recordedRows) = List(500);
        Assert.Null(KeyOf(recorded, recordedRows[512].Row));
        Assert.Null(KeyOf(recorded, recordedRows[512].Text));
        // A control inside a row is still keyed by its row.
        var (table, _, delete1, _) = Table();
        Assert.Equal("Budget draft", KeyOf(table, delete1));

        var (live, liveRows) = List(501);
        var liveScreen = Screen(live);
        Assert.Same(
            liveScreen.Nodes[liveRows[512].Row.Ref.Id],
            Assert.Single(E2E.Agent.Find(liveScreen, "group", "Row 0512", "row-512", null, Redactor.None))
        );
    }

    [Fact]
    public void Keys_a_control_by_its_nearest_container_only_so_rows_with_no_text_of_their_own_share_no_outer_label()
    {
        var button = Node("button");
        var group = Node("group", null, null, button);
        var region = Node("region", null, null, Node("generic", text: "Shipping address"), group);
        Assert.Null(KeyOf(region, button));

        // A row whose first text is the link itself names it already: the list around it says nothing more.
        var link = Node("link", "Beta");
        var item = Node("listitem", "Beta", null, link);
        var outer = Node("region", null, null, item);
        Assert.Null(KeyOf(outer, link));
    }
}
