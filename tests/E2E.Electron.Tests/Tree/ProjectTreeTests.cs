// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;
using static E2E.Electron.Tests.Tree.TreeTestHelpers;

namespace E2E.Electron.Tests.Tree;

/// <summary>Ported from <c>describe('projectTree')</c> in upstream's <c>packages/electron/tests/unit/tree.test.ts</c>.</summary>
public sealed class ProjectTreeTests
{
    [Fact]
    public void Names_the_root_after_the_document_and_sizes_it_to_the_viewport()
    {
        var root = Project(ProjectionMode.Tree).Root;
        Assert.Equal(new NodeRef("window", ""), root.Ref);
        Assert.Equal("document", root.Role);
        Assert.Equal("Sign In", root.Name);
        Assert.Equal(new BoundingBox(0, 0, 640, 688), root.Rect);
    }

    [Fact]
    public void Reports_a_password_field_as_secure_with_no_value_and_no_text()
    {
        var root = Project(ProjectionMode.Node).Root;
        var password = Find(root, node => node.TestId == "password");
        Assert.True(password.States?.Secure);
        Assert.Null(password.Value);
        Assert.Null(password.Text);
        Assert.Null(password.Children);
        Assert.Equal("password", password.InputPurpose);
        var json = JsonSerializer.Serialize(root);
        Assert.DoesNotContain("hunter2", json, StringComparison.Ordinal);
        Assert.DoesNotContain("•", json, StringComparison.Ordinal);
    }

    [Fact]
    public void Reads_a_text_field_value_from_the_DOM_and_a_select_from_its_chosen_option()
    {
        var root = Project(ProjectionMode.Tree).Root;
        var username = Find(root, node => node.TestId == "username");
        Assert.Equal("textbox", username.Role);
        Assert.Equal("Username", username.Name);
        Assert.Equal("ada", username.Value);
        Assert.Equal("username", username.InputPurpose);
        Assert.Equal("ada", username.Attributes!["placeholder"]);
        Assert.Equal("username", username.Attributes["autocomplete"]);
        var plan = Find(root, node => node.TestId == "plan");
        Assert.Equal("combobox", plan.Role);
        Assert.Equal("Plan", plan.Name);
        Assert.Equal("Pro", plan.Value);
    }

    [Fact]
    public void Reports_empty_for_a_locator_only_a_field_by_its_value_anything_else_by_its_text()
    {
        var node = Project(ProjectionMode.Node).Root;
        Assert.False(Find(node, candidate => candidate.TestId == "username").States?.Empty);
        Assert.False(Find(node, candidate => candidate.TestId == "status").States?.Empty);
        Assert.Null(Find(node, candidate => candidate.TestId == "password").States?.Empty);
        Assert.Null(Find(Project(ProjectionMode.Tree).Root, candidate => candidate.TestId == "username").States?.Empty);
    }

    [Fact]
    public void Reads_a_checkbox_value_for_a_locator_only_as_the_value_attribute_or_on()
    {
        Assert.Equal("on", Find(Project(ProjectionMode.Node).Root, node => node.Role == "checkbox").Value);
        Assert.Null(Find(Project(ProjectionMode.Tree).Root, node => node.Role == "checkbox").Value);
    }

    [Fact]
    public void Maps_boxes_from_device_pixels_in_the_document_to_CSS_pixels_in_the_viewport()
    {
        var root = Project(ProjectionMode.Tree).Root;
        var add = Find(root, node => node.Role == "button" && node.Name == "Add one");
        // Playwright measured the same button at x 24, y 339.1171875, 65.6640625 by 21.5 in this scroll position.
        Assert.Equal(new BoundingBox(24, 339.1171875, 65.6640625, 21.5), add.Rect);
    }

    [Fact]
    public void Folds_a_text_run_that_is_the_only_content_into_its_node_and_keeps_runs_beside_other_children_as_nodes()
    {
        var root = Project(ProjectionMode.Tree).Root;
        var signIn = Find(root, node => node.Role == "button" && node.Name == "Sign in");
        Assert.Equal("Sign in", signIn.Text);
        Assert.Null(signIn.Children);
        var form = Find(root, node => node.Role == "form");
        Assert.Null(form.Text);
        Assert.Equal(
            ["Username", "Password", "Remember me", "Plan"],
            form.Children!.Where(child => child.Role is null).Select(child => child.Text)
        );
    }

    [Fact]
    public void Gives_a_locator_the_text_of_a_node_with_its_descendants()
    {
        var root = Project(ProjectionMode.Node).Root;
        var counter = Find(root, node => node.Role == "region" && node.Name == "Counter");
        Assert.Equal("Counter Add one 0", counter.Text);
    }

    [Fact]
    public void Shows_a_link_as_the_web_engine_does_origin_and_path_the_rest_elided()
    {
        string[] hrefs =
        [
            "https://example.com/p?token=abc#f",
            "data:text/csv;base64,U0VDUkVU",
            "javascript:run(\"secret\")",
            "mailto:ada@example.com",
            "settings.html?tab=2",
        ];
        List<string> strings = ["#document", "BODY", "A", "href", .. hrefs];
        var document = new SnapshotDocument
        {
            Nodes = new SnapshotNodes
            {
                BackendNodeId = [1, 2, .. hrefs.Select((_, at) => 10 + at)],
                NodeName = [0, 1, .. hrefs.Select(_ => 2)],
                ParentIndex = [-1, 0, .. hrefs.Select(_ => 1)],
                Attributes =
                [
                    [],
                    [],
                    .. hrefs.Select((_, at) => (IReadOnlyList<int>)[3, 4 + at]),
                ],
            },
            Layout = new SnapshotLayout
            {
                NodeIndex = [.. hrefs.Select((_, at) => 2 + at)],
                Bounds = [.. hrefs.Select(_ => (IReadOnlyList<double>)[0, 0, 10, 10])],
            },
        };
        List<AXNode> ax =
        [
            new AXNode
            {
                NodeId = "root",
                Ignored = false,
                Role = new AXValue("RootWebArea"),
                ChildIds = [.. hrefs.Select((_, at) => at.ToString())],
                BackendDOMNodeId = 1,
            },
            .. hrefs.Select(
                (_, at) =>
                    new AXNode
                    {
                        NodeId = at.ToString(),
                        Ignored = false,
                        Role = new AXValue("link"),
                        Name = new AXValue($"Link {at}"),
                        ParentId = "root",
                        BackendDOMNodeId = 10 + at,
                    }
            ),
        ];
        var root = ProjectRoot(document, strings, ProjectionMode.Tree, ax, baseUrl: "https://app.example/index.html");
        Assert.Equal(
            [
                "https://example.com/p?…#…",
                "data:…",
                "javascript:…",
                "mailto:ada@example.com",
                "https://app.example/settings.html?…",
            ],
            root.Children!.Select(link => link.Attributes?["href"])
        );
    }

    [Fact]
    public void Keeps_attribute_values_whole_for_the_harness_to_redact_however_long()
    {
        var @long = $"{new string('x', 500)}secret-value-crossing-the-limit";
        List<string> strings = ["#document", "BODY", "INPUT", "placeholder", @long];
        var document = new SnapshotDocument
        {
            Nodes = new SnapshotNodes
            {
                BackendNodeId = [1, 2, 3],
                NodeName = [0, 1, 2],
                ParentIndex = [-1, 0, 1],
                Attributes =
                [
                    [],
                    [],
                    [3, 4],
                ],
            },
            Layout = new SnapshotLayout
            {
                NodeIndex = [2],
                Bounds =
                [
                    [0, 0, 100, 20],
                ],
            },
        };
        List<AXNode> ax =
        [
            RootAx(["3"]),
            new AXNode
            {
                NodeId = "3",
                Ignored = false,
                Role = new AXValue("textbox"),
                Name = new AXValue("Field"),
                ParentId = "1",
                BackendDOMNodeId = 3,
            },
        ];
        var root = ProjectRoot(document, strings, ProjectionMode.Tree, ax);
        Assert.Equal(@long, root.Children![0].Attributes?["placeholder"]);
    }

    [Fact]
    public void Keeps_every_attribute_for_a_locator_and_only_the_model_facing_ones_in_an_observation()
    {
        var tree = Find(Project(ProjectionMode.Tree).Root, node => node.TestId == "username");
        var node = Find(Project(ProjectionMode.Node).Root, candidate => candidate.TestId == "username");
        Assert.Equal(["autocomplete", "placeholder"], (tree.Attributes?.Keys ?? []).Order(StringComparer.Ordinal));
        Assert.Equal("username", node.Attributes!["name"]);
        Assert.Equal("username", node.Attributes["data-testid"]);
        Assert.Equal("ada", node.Attributes["placeholder"]);
    }

    [Fact]
    public void Reads_headings_with_their_level_and_checkbox_states()
    {
        var root = Project(ProjectionMode.Tree).Root;
        Assert.Equal(2, Find(root, node => node.Role == "heading" && node.Name == "Counter").Level);
        Assert.False(Find(root, node => node.Role == "checkbox").States?.Checked);
    }

    [Fact]
    public void Marks_nodes_with_no_box_hidden_such_as_the_options_of_a_closed_select_which_read_their_labels_as_text()
    {
        var root = Project(ProjectionMode.Node).Root;
        var option = Find(root, node => node.Role == "option" && node.Name == "Team");
        Assert.True(option.States?.Hidden);
        Assert.Equal("Team", option.Text);
    }

    [Fact]
    public void Answers_the_contract_locator_semantics_through_resolveExpression()
    {
        var root = Project(ProjectionMode.Node).Root;
        var byRole = LocatorResolver.ResolveExpression(
            LocatorExpression.ForRole("button", TextMatch.FromString("Sign in"), new RoleOptions()),
            [root],
            null
        );
        Assert.Equal(["sign-in"], byRole.Select(node => node.TestId));
        var byText = LocatorResolver.ResolveExpression(
            LocatorExpression.For("text", TextMatch.FromString("Not signed in"), new TextMatchOptions(), "value"),
            [root],
            null
        );
        Assert.Equal(["status"], byText.Select(node => node.TestId));
        var byPlaceholder = LocatorResolver.ResolveExpression(
            LocatorExpression.For("placeholder", TextMatch.FromString("ada"), new TextMatchOptions(), "value"),
            [root],
            null
        );
        Assert.Equal(["username"], byPlaceholder.Select(node => node.TestId));
    }

    [Fact]
    public void Keeps_a_container_a_locator_selected_which_the_tree_would_leave_out()
    {
        var label = Captured.Ax.First(node => Fields.StringOf(node.Role) == "LabelText");
        var id = $"1.{label.BackendDOMNodeId}";
        Assert.DoesNotContain(All(Project(ProjectionMode.Tree).Root), node => node.Ref.Id == id);
        var kept = Find(
            Project(ProjectionMode.Node, keep: new HashSet<int> { label.BackendDOMNodeId!.Value }).Root,
            node => node.Ref.Id == id
        );
        Assert.Equal("generic", kept.Role);
        Assert.Equal("Username", kept.Text);
        Assert.Equal(["Username", "username"], kept.Children!.Select(child => child.TestId ?? child.Text));
    }

    [Fact]
    public void Keeps_for_a_locator_a_container_with_text_of_its_own_beside_other_content_the_whole_sentence_is_found_on_it()
    {
        var label = Captured.Ax.First(node => Fields.StringOf(node.Role) == "LabelText");
        var kept = Find(Project(ProjectionMode.Node).Root, node => node.Ref.Id == $"1.{label.BackendDOMNodeId}");
        Assert.Equal("generic", kept.Role);
        Assert.Equal("Username", kept.Text);
    }

    [Fact]
    public void Reads_the_text_of_a_label_that_names_a_checkbox_which_Chromium_leaves_out_of_its_tree()
    {
        Assert.DoesNotContain(Captured.Ax, node =>
            Fields.StringOf(node.Role) == "StaticText" && Fields.StringOf(node.Name) == "Remember me"
        );
        var run = Find(Project(ProjectionMode.Tree).Root, node => node.Text == "Remember me");
        Assert.Null(run.States?.Hidden);
        Assert.True(run.Rect!.Width > 0);
    }

    [Fact]
    public void Reads_an_element_the_tree_leaves_out_by_the_rules_every_element_reads_by()
    {
        List<string> strings =
        [
            "#document",
            "BODY",
            "SELECT",
            "OPTION",
            "INPUT",
            "data-testid",
            "pick",
            "value",
            "a",
            "b",
            "user",
            "autocomplete",
            "username",
        ];
        var document = new SnapshotDocument
        {
            Nodes = new SnapshotNodes
            {
                BackendNodeId = [1, 2, 3, 4, 5, 6],
                NodeName = [0, 1, 2, 3, 3, 4],
                ParentIndex = [-1, 0, 1, 2, 2, 1],
                Attributes =
                [
                    [],
                    [],
                    [5, 6],
                    [7, 8],
                    [7, 9],
                    [5, 10, 11, 12],
                ],
                OptionSelected = new RareBooleans([4]),
                InputValue = new RareStrings([5], [8]),
            },
            Layout = new SnapshotLayout { NodeIndex = [], Bounds = [] },
        };
        var root = ProjectRoot(document, strings, ProjectionMode.Node);
        var pick = Find(root, node => node.TestId == "pick");
        Assert.Equal("generic", pick.Role);
        Assert.Equal("b", pick.Value);
        Assert.True(pick.States?.Hidden);
        Assert.False(pick.States?.Readonly);
        var user = Find(root, node => node.TestId == "user");
        Assert.Equal("a", user.Value);
        Assert.Equal("username", user.InputPurpose);
        Assert.True(user.States?.Hidden);
        Assert.False(user.States?.Empty);
    }

    [Fact]
    public void Takes_a_control_the_tree_leaves_out_as_disabled_inside_a_disabled_fieldset_outside_its_first_legend()
    {
        List<string> strings =
        [
            "#document",
            "BODY",
            "FIELDSET",
            "LEGEND",
            "INPUT",
            "disabled",
            "",
            "hidden",
            "data-testid",
            "in-legend",
            "inside",
        ];
        var document = new SnapshotDocument
        {
            Nodes = new SnapshotNodes
            {
                BackendNodeId = [1, 2, 3, 4, 5, 6],
                NodeName = [0, 1, 2, 3, 4, 4],
                ParentIndex = [-1, 0, 1, 2, 3, 2],
                Attributes =
                [
                    [],
                    [],
                    [5, 6, 7, 6],
                    [],
                    [8, 9],
                    [8, 10],
                ],
            },
            Layout = new SnapshotLayout { NodeIndex = [], Bounds = [] },
        };
        var root = ProjectRoot(document, strings, ProjectionMode.Node);
        Assert.True(Find(root, node => node.TestId == "inside").States?.Disabled);
        Assert.False(Find(root, node => node.TestId == "in-legend").States?.Disabled);
    }

    [Fact]
    public void Shows_a_checkbox_with_no_box_through_a_label_that_draws_it_but_not_through_an_invisible_label_or_one_in_another_tree()
    {
        // As Chromium captures it: no node for a shadow root, every node inside one marked with its type, and the root's
        // children parented to the host.
        // #document > BODY > [LABEL for=shown (box), INPUT#shown, LABEL for=ghost (box, visibility hidden), INPUT#ghost,
        //   LABEL for=inner (box), DIV host > {INPUT#inner}, DIV host > {DIV > LABEL for=pair (box), DIV > INPUT#pair}]
        List<string> strings =
        [
            "#document",
            "BODY",
            "LABEL",
            "INPUT",
            "DIV",
            "for",
            "shown",
            "ghost",
            "inner",
            "id",
            "type",
            "checkbox",
            "data-testid",
            "hidden",
            "visible",
            "open",
            "pair",
        ];
        var document = new SnapshotDocument
        {
            Nodes = new SnapshotNodes
            {
                BackendNodeId = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14],
                NodeName = [0, 1, 2, 3, 2, 3, 2, 4, 3, 4, 4, 2, 4, 3],
                ParentIndex = [-1, 0, 1, 1, 1, 1, 1, 1, 7, 1, 9, 10, 9, 12],
                Attributes =
                [
                    [],
                    [],
                    [5, 6],
                    [9, 6, 10, 11, 12, 6],
                    [5, 7],
                    [9, 7, 10, 11, 12, 7],
                    [5, 8],
                    [],
                    [9, 8, 10, 11, 12, 8],
                    [],
                    [],
                    [5, 16],
                    [],
                    [9, 16, 10, 11, 12, 16],
                ],
                ShadowRootType = new RareStrings([8, 10, 11, 12, 13], [15, 15, 15, 15, 15]),
            },
            Layout = new SnapshotLayout
            {
                NodeIndex = [2, 4, 6, 11],
                Bounds =
                [
                    [0, 0, 50, 10],
                    [0, 20, 50, 10],
                    [0, 40, 50, 10],
                    [0, 60, 50, 10],
                ],
                Styles =
                [
                    [14],
                    [13],
                    [14],
                    [14],
                ],
            },
        };
        var root = ProjectRoot(document, strings, ProjectionMode.Node);
        Assert.Null(Find(root, node => node.TestId == "shown").States?.Hidden);
        Assert.True(Find(root, node => node.TestId == "ghost").States?.Hidden);
        // A document label names no element inside a shadow tree.
        Assert.True(Find(root, node => node.TestId == "inner").States?.Hidden);
        // A label and a checkbox in one shadow tree, under different parents, are in the same tree.
        Assert.Null(Find(root, node => node.TestId == "pair").States?.Hidden);
    }

    [Fact]
    public void Reads_a_native_checkbox_as_checked_by_its_own_state_though_Chromiums_tree_says_mixed_for_an_indeterminate_one()
    {
        List<string> strings = ["#document", "BODY", "INPUT", "type", "checkbox", "data-testid", "indeterminate"];
        var document = new SnapshotDocument
        {
            Nodes = new SnapshotNodes
            {
                BackendNodeId = [1, 2, 3],
                NodeName = [0, 1, 2],
                ParentIndex = [-1, 0, 1],
                Attributes =
                [
                    [],
                    [],
                    [3, 4, 5, 6],
                ],
                InputChecked = new RareBooleans([2]),
            },
            Layout = new SnapshotLayout
            {
                NodeIndex = [2],
                Bounds =
                [
                    [0, 0, 10, 10],
                ],
            },
        };
        List<AXNode> ax =
        [
            RootAx(["3"]),
            new AXNode
            {
                NodeId = "3",
                Ignored = false,
                Role = new AXValue("checkbox"),
                BackendDOMNodeId = 3,
                Properties = [new AXProperty("checked", new AXValue("mixed"))],
            },
        ];
        var root = ProjectRoot(document, strings, ProjectionMode.Node, ax);
        Assert.True(Find(root, node => node.TestId == "indeterminate").States?.Checked);
    }

    [Fact]
    public void Takes_a_control_the_tree_leaves_out_as_disabled_under_aria_disabled_and_an_option_in_a_disabled_optgroup()
    {
        List<string> strings =
        [
            "#document",
            "BODY",
            "DIV",
            "BUTTON",
            "SELECT",
            "OPTGROUP",
            "OPTION",
            "aria-disabled",
            "true",
            "false",
            "data-testid",
            "marked",
            "unmarked",
            "disabled",
            "",
            "grouped",
        ];
        var document = new SnapshotDocument
        {
            Nodes = new SnapshotNodes
            {
                BackendNodeId = [1, 2, 3, 4, 5, 6, 7, 8, 9],
                NodeName = [0, 1, 2, 3, 2, 3, 4, 5, 6],
                ParentIndex = [-1, 0, 1, 2, 2, 4, 1, 6, 7],
                Attributes =
                [
                    [],
                    [],
                    [7, 8],
                    [10, 11],
                    [7, 9],
                    [10, 12],
                    [],
                    [13, 14],
                    [10, 15],
                ],
            },
            Layout = new SnapshotLayout { NodeIndex = [], Bounds = [] },
        };
        var root = ProjectRoot(document, strings, ProjectionMode.Node);
        Assert.True(Find(root, node => node.TestId == "marked").States?.Disabled);
        // A nearer aria-disabled="false" enables it again.
        Assert.False(Find(root, node => node.TestId == "unmarked").States?.Disabled);
        Assert.True(Find(root, node => node.TestId == "grouped").States?.Disabled);
        Assert.False(Find(root, node => node.TestId == "grouped").States?.Selected);
    }

    [Fact]
    public void Reads_a_hidden_option_the_tree_leaves_out_as_selected_by_its_own_state()
    {
        List<string> strings = ["#document", "BODY", "SELECT", "OPTION", "data-testid", "first", "second"];
        var document = new SnapshotDocument
        {
            Nodes = new SnapshotNodes
            {
                BackendNodeId = [1, 2, 3, 4, 5],
                NodeName = [0, 1, 2, 3, 3],
                ParentIndex = [-1, 0, 1, 2, 2],
                Attributes =
                [
                    [],
                    [],
                    [],
                    [4, 5],
                    [4, 6],
                ],
                OptionSelected = new RareBooleans([3]),
            },
            Layout = new SnapshotLayout { NodeIndex = [], Bounds = [] },
        };
        var root = ProjectRoot(document, strings, ProjectionMode.Node);
        Assert.True(Find(root, node => node.TestId == "first").States?.Selected);
        Assert.False(Find(root, node => node.TestId == "second").States?.Selected);
    }

    [Fact]
    public void Takes_a_widget_of_the_apps_own_the_tree_leaves_out_as_disabled_by_its_aria_disabled()
    {
        List<string> strings =
        [
            "#document",
            "BODY",
            "DIV",
            "role",
            "button",
            "aria-disabled",
            "true",
            "data-testid",
            "save",
        ];
        var document = new SnapshotDocument
        {
            Nodes = new SnapshotNodes
            {
                BackendNodeId = [1, 2, 3],
                NodeName = [0, 1, 2],
                ParentIndex = [-1, 0, 1],
                Attributes =
                [
                    [],
                    [],
                    [3, 4, 5, 6, 7, 8],
                ],
            },
            Layout = new SnapshotLayout { NodeIndex = [], Bounds = [] },
        };
        var root = ProjectRoot(document, strings, ProjectionMode.Node);
        Assert.True(Find(root, node => node.TestId == "save").States?.Disabled);
    }

    [Fact]
    public void Takes_an_element_the_tree_leaves_out_as_disabled_by_its_own_aria_disabled_and_a_link_by_one_above_it()
    {
        // #document > BODY > [A href aria-disabled=true #own, SPAN aria-disabled=true #plain, DIV aria-disabled=true > [A href #inherited, SPAN #text]]
        List<string> strings =
        [
            "#document",
            "BODY",
            "A",
            "SPAN",
            "DIV",
            "href",
            "/next",
            "aria-disabled",
            "true",
            "data-testid",
            "own",
            "plain",
            "inherited",
            "text",
        ];
        var document = new SnapshotDocument
        {
            Nodes = new SnapshotNodes
            {
                BackendNodeId = [1, 2, 3, 4, 5, 6, 7],
                NodeName = [0, 1, 2, 3, 4, 2, 3],
                ParentIndex = [-1, 0, 1, 1, 1, 4, 4],
                Attributes =
                [
                    [],
                    [],
                    [5, 6, 7, 8, 9, 10],
                    [7, 8, 9, 11],
                    [7, 8],
                    [5, 6, 9, 12],
                    [9, 13],
                ],
            },
            Layout = new SnapshotLayout { NodeIndex = [], Bounds = [] },
        };
        var root = ProjectRoot(document, strings, ProjectionMode.Node);
        Assert.True(Find(root, node => node.TestId == "own").States?.Disabled);
        Assert.True(Find(root, node => node.TestId == "plain").States?.Disabled);
        Assert.True(Find(root, node => node.TestId == "inherited").States?.Disabled);
        // aria-disabled above it reaches a widget only: text takes no disabled state.
        Assert.Null(Find(root, node => node.TestId == "text").States?.Disabled);
    }

    [Fact]
    public void Takes_the_aria_disabled_above_an_element_the_tree_leaves_out_only_for_a_role_it_applies_to_as_the_web_reads_it()
    {
        // #document > BODY > DIV aria-disabled=true > [DIV role=heading, DIV role=none, DIV role=button, TABLE > TBODY > TR, HR]
        List<string> strings =
        [
            "#document",
            "BODY",
            "DIV",
            "TABLE",
            "TBODY",
            "TR",
            "HR",
            "aria-disabled",
            "true",
            "role",
            "heading",
            "none",
            "button",
            "data-testid",
            "title",
            "plain",
            "widget",
            "row",
            "rule",
        ];
        var document = new SnapshotDocument
        {
            Nodes = new SnapshotNodes
            {
                BackendNodeId = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10],
                NodeName = [0, 1, 2, 2, 2, 2, 3, 4, 5, 6],
                ParentIndex = [-1, 0, 1, 2, 2, 2, 2, 6, 7, 2],
                Attributes =
                [
                    [],
                    [],
                    [7, 8],
                    [9, 10, 13, 14],
                    [9, 11, 13, 15],
                    [9, 12, 13, 16],
                    [],
                    [],
                    [13, 17],
                    [13, 18],
                ],
            },
            Layout = new SnapshotLayout { NodeIndex = [], Bounds = [] },
        };
        var root = ProjectRoot(document, strings, ProjectionMode.Node);
        Assert.Null(Find(root, node => node.TestId == "title").States?.Disabled);
        Assert.Null(Find(root, node => node.TestId == "plain").States?.Disabled);
        Assert.True(Find(root, node => node.TestId == "widget").States?.Disabled);
        Assert.True(Find(root, node => node.TestId == "row").States?.Disabled);
        Assert.True(Find(root, node => node.TestId == "rule").States?.Disabled);
    }

    [Fact]
    public void Reads_the_role_an_inherited_aria_disabled_needs_as_the_web_does_the_first_valid_role_token_and_a_cells_role_from_its_table()
    {
        // #document > BODY > DIV aria-disabled=true > [
        //   DIV role="x-foo button" #listed,
        //   TABLE role=grid > TBODY > TR > TD #gridcell,
        //   TABLE > TBODY > TR > TD #cell,
        //   TABLE > TR > TH #lone,
        //   TABLE > TBODY > [TR > TH #header, TR > TD],
        // ]
        List<string> strings =
        [
            "#document",
            "BODY",
            "DIV",
            "TABLE",
            "TBODY",
            "TR",
            "TD",
            "TH",
            "aria-disabled",
            "true",
            "role",
            "x-foo button",
            "grid",
            "data-testid",
            "listed",
            "gridcell",
            "cell",
            "lone",
            "header",
        ];
        var document = new SnapshotDocument
        {
            Nodes = new SnapshotNodes
            {
                BackendNodeId = [.. Enumerable.Range(1, 21)],
                NodeName = [0, 1, 2, 2, 3, 4, 5, 6, 3, 4, 5, 6, 3, 5, 7, 3, 4, 5, 7, 5, 6],
                NodeType = [9, .. Enumerable.Repeat(1, 20)],
                ParentIndex = [-1, 0, 1, 2, 2, 4, 5, 6, 2, 8, 9, 10, 2, 12, 13, 2, 15, 16, 17, 16, 19],
                Attributes =
                [
                    [],
                    [],
                    [8, 9],
                    [10, 11, 13, 14],
                    [10, 12],
                    [],
                    [],
                    [13, 15],
                    [],
                    [],
                    [],
                    [13, 16],
                    [],
                    [],
                    [13, 17],
                    [],
                    [],
                    [],
                    [13, 18],
                    [],
                    [],
                ],
            },
            Layout = new SnapshotLayout { NodeIndex = [], Bounds = [] },
        };
        var root = ProjectRoot(document, strings, ProjectionMode.Node);
        // `x-foo` is no WAI-ARIA role: the element is a button.
        Assert.True(Find(root, node => node.TestId == "listed").States?.Disabled);
        // A grid's cell is a gridcell, which aria-disabled reaches; a plain table's is a cell, which it does not.
        Assert.True(Find(root, node => node.TestId == "gridcell").States?.Disabled);
        Assert.Null(Find(root, node => node.TestId == "cell").States?.Disabled);
        // A header alone in a table of one row has no role; in a table of two rows it is a column header.
        Assert.Null(Find(root, node => node.TestId == "lone").States?.Disabled);
        Assert.True(Find(root, node => node.TestId == "header").States?.Disabled);
    }

    [Fact]
    public void Reads_a_hidden_treeitem_and_option_the_tree_leaves_out_as_checked_by_their_aria_checked_as_check_does()
    {
        List<string> strings =
        [
            "#document",
            "BODY",
            "DIV",
            "role",
            "treeitem",
            "option",
            "aria-checked",
            "true",
            "false",
            "data-testid",
            "item",
            "choice",
        ];
        var document = new SnapshotDocument
        {
            Nodes = new SnapshotNodes
            {
                BackendNodeId = [1, 2, 3, 4],
                NodeName = [0, 1, 2, 2],
                ParentIndex = [-1, 0, 1, 1],
                Attributes =
                [
                    [],
                    [],
                    [3, 4, 6, 7, 9, 10],
                    [3, 5, 6, 8, 9, 11],
                ],
            },
            Layout = new SnapshotLayout { NodeIndex = [], Bounds = [] },
        };
        var root = ProjectRoot(document, strings, ProjectionMode.Node);
        Assert.True(Find(root, node => node.TestId == "item").States?.Checked);
        Assert.False(Find(root, node => node.TestId == "choice").States?.Checked);
    }

    [Fact]
    public void Reads_a_hidden_editing_host_the_tree_leaves_out_by_its_text_and_an_invisible_one_as_empty_as_innerText_does()
    {
        // #document > BODY > [DIV contenteditable #hidden > [#text "Hello ", B > #text "world"], DIV contenteditable #invisible (box, visibility hidden) > #text "Hi"]
        List<string> strings =
        [
            "#document",
            "BODY",
            "DIV",
            "B",
            "#text",
            "contenteditable",
            "",
            "data-testid",
            "hidden",
            "invisible",
            "Hello ",
            "world",
            "Hi",
            "hidden",
        ];
        var document = new SnapshotDocument
        {
            Nodes = new SnapshotNodes
            {
                BackendNodeId = [1, 2, 3, 4, 5, 6, 7, 8],
                NodeName = [0, 1, 2, 4, 3, 4, 2, 4],
                NodeType = [9, 1, 1, 3, 1, 3, 1, 3],
                NodeValue = [-1, -1, -1, 10, -1, 11, -1, 12],
                ParentIndex = [-1, 0, 1, 2, 2, 4, 1, 6],
                Attributes =
                [
                    [],
                    [],
                    [5, 6, 7, 8],
                    [],
                    [],
                    [],
                    [5, 6, 7, 9],
                    [],
                ],
            },
            Layout = new SnapshotLayout
            {
                NodeIndex = [6, 7],
                Bounds =
                [
                    [0, 0, 50, 10],
                    [0, 0, 20, 10],
                ],
                Styles =
                [
                    [13],
                    [13],
                ],
            },
        };
        var root = ProjectRoot(document, strings, ProjectionMode.Node);
        Assert.Equal("Hello world", Find(root, node => node.TestId == "hidden").Value);
        Assert.Equal("", Find(root, node => node.TestId == "invisible").Value);
    }

    [Fact]
    public void Shows_an_element_with_no_box_of_its_own_while_something_inside_it_is_rendered_and_hides_one_whose_box_has_no_size()
    {
        List<string> strings = ["#document", "BODY", "UL", "LI", "DIV", "P"];
        var document = new SnapshotDocument
        {
            Nodes = new SnapshotNodes
            {
                BackendNodeId = [1, 2, 3, 4, 5, 6, 7],
                NodeName = [0, 1, 2, 3, 4, 5, 2],
                ParentIndex = [-1, 0, 1, 2, 1, 4, 1],
            },
            Layout = new SnapshotLayout
            {
                NodeIndex = [3, 4, 5],
                Bounds =
                [
                    [0, 0, 100, 20],
                    [0, 20, 100, 0],
                    [0, 20, 100, 20],
                ],
            },
        };
        List<AXNode> ax =
        [
            RootAx(["3", "5", "7"]),
            Ax(3, "list", "Contents"),
            Ax(5, "group", "Collapsed"),
            Ax(7, "list", "Empty"),
        ];
        var root = ProjectRoot(document, strings, ProjectionMode.Tree, ax);
        Assert.Equal(
            [("Contents", false), ("Collapsed", true), ("Empty", true)],
            root.Children!.Select(node => (node.Name, node.States?.Hidden == true))
        );
    }

    [Fact]
    public void Shows_a_checkbox_with_no_box_while_a_label_of_its_own_draws_it_as_the_web_does()
    {
        List<string> strings =
        [
            "#document",
            "BODY",
            "LABEL",
            "INPUT",
            "BUTTON",
            "type",
            "checkbox",
            "for",
            "far",
            "id",
        ];
        // Four checkboxes: inside a shown label, inside a label that holds a button too, named by `for`, and with no label.
        var document = new SnapshotDocument
        {
            Nodes = new SnapshotNodes
            {
                BackendNodeId = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10],
                NodeName = [0, 1, 2, 3, 2, 3, 4, 2, 3, 3],
                ParentIndex = [-1, 0, 1, 2, 1, 4, 4, 1, 1, 1],
                Attributes =
                [
                    [],
                    [],
                    [],
                    [5, 6],
                    [],
                    [5, 6],
                    [],
                    [7, 8],
                    [5, 6, 9, 8],
                    [5, 6],
                ],
            },
            Layout = new SnapshotLayout
            {
                NodeIndex = [2, 3, 4, 5, 6, 7, 8, 9],
                Bounds =
                [
                    [0, 0, 80, 20],
                    [0, 0, 0, 0],
                    [0, 20, 80, 20],
                    [0, 20, 0, 0],
                    [40, 20, 40, 20],
                    [0, 40, 80, 20],
                    [0, 60, 0, 0],
                    [0, 80, 0, 0],
                ],
            },
        };
        List<AXNode> ax =
        [
            RootAx(["4", "6", "9", "10"]),
            Ax(4, "checkbox", "Wrapped"),
            Ax(6, "checkbox", "Beside a button"),
            Ax(9, "checkbox", "Named by for"),
            Ax(10, "checkbox", "Bare"),
        ];
        var root = ProjectRoot(document, strings, ProjectionMode.Tree, ax);
        Assert.Equal(
            [("Wrapped", false), ("Beside a button", true), ("Named by for", false), ("Bare", true)],
            root.Children!.Select(node => (node.Name, node.States?.Hidden == true))
        );
    }

    [Fact]
    public void Caps_an_observation_and_never_a_locator_read()
    {
        var buttons = Enumerable.Range(2, 6000).ToList();
        List<AXNode> ax =
        [
            RootAx([.. buttons.Select(id => id.ToString())]),
            .. buttons.Select(id => Ax(id, "button", $"Button {id}")),
        ];
        var empty = new SnapshotDocument
        {
            Nodes = new SnapshotNodes(),
            Layout = new SnapshotLayout { NodeIndex = [], Bounds = [] },
        };
        var observed = E2E.Electron.Tree.ProjectTree(
            ax,
            new DomSnapshot(empty, []),
            PlainGeometry,
            Options(ProjectionMode.Tree)
        );
        Assert.True(observed.Truncated);
        Assert.Equal(5000, observed.Root.Children!.Count);
        var located = E2E.Electron.Tree.ProjectTree(
            ax,
            new DomSnapshot(empty, []),
            PlainGeometry,
            Options(ProjectionMode.Node)
        );
        Assert.False(located.Truncated);
        Assert.Equal(6000, located.Root.Children!.Count);
    }

    [Fact]
    public void Stops_at_the_node_cap_and_says_the_tree_is_incomplete()
    {
        var capped = Project(ProjectionMode.Tree, maxNodes: 10);
        Assert.True(capped.Truncated);
        Assert.True(All(capped.Root).Count <= 11);
        Assert.False(Project(ProjectionMode.Tree).Truncated);
    }
}
