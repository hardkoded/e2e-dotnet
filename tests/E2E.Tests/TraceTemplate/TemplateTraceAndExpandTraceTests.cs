// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Engine;
using static E2E.Tests.StepCache.StepCachePipelineTests;

namespace E2E.Tests.TraceTemplate;

/// <summary>
/// Upstream's <c>templateTrace</c> and <c>expandTrace</c> are <see cref="CacheKeys.TemplateTrace"/> and <see cref="CacheKeys.ExpandTrace"/>,
/// called on a <see cref="CacheEntry"/>. The port records action summaries and the verdict summary like upstream.
/// </summary>
public sealed class TemplateTraceAndExpandTraceTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private static List<ParamTemplate> Name(string value) => [new("/name", value)];

    private static Dictionary<string, string> Filled(IEnumerable<ParamTemplate> templates) =>
        templates.ToDictionary(template => template.Pointer, template => template.Value);

    /// <summary>The entry as JSON, so two entries compare by what they hold.</summary>
    private static string Json(object? value) => JsonSerializer.Serialize(value, Web);

    private static StepInputs Inputs(string value, string instruction = "Create {name}") =>
        new(Name(value), instruction, new JsonObject { ["name"] = value });

    private static Dictionary<string, SemanticNode> NoNodes => new(StringComparer.Ordinal);

    private static Dictionary<string, SemanticNode> Nodes(params SemanticNode[] nodes) =>
        nodes.ToDictionary(node => node.Ref.Id, StringComparer.Ordinal);

    private static SemanticNode Node(
        string id,
        string? role = null,
        string? name = null,
        string? text = null,
        string? value = null,
        string? testId = null,
        string? placeholder = null,
        params SemanticNode[] children
    ) =>
        new(
            new NodeRef(id, "r"),
            Role: role,
            Name: name,
            Text: text,
            Value: value,
            TestId: testId,
            Attributes: placeholder is null ? null : new Dictionary<string, string> { ["placeholder"] = placeholder },
            Children: children.Length == 0 ? null : children
        );

    private static RecordedTarget Target(
        string? role = null,
        string? name = null,
        string? text = null,
        string? value = null,
        string? testId = null,
        string? placeholder = null,
        string? within = null,
        List<string>? states = null
    ) =>
        new()
        {
            Role = role,
            Name = name,
            Text = text,
            Value = value,
            TestId = testId,
            Placeholder = placeholder,
            Within = within,
            States = states,
        };

    private static RecordedAction Fill(string role, string name, string? param = null, string? within = null) =>
        new()
        {
            Kind = "fill",
            Summary = "fill " + name,
            Role = role,
            Name = name,
            Param = param,
            Within = within,
        };

    private static RecordedAction Select(string role, string name, string value) =>
        new()
        {
            Kind = "select",
            Summary = "select " + value,
            Role = role,
            Name = name,
            Value = value,
        };

    /// <summary>Upstream's <c>trace(name)</c> of <c>trace-template.test.ts</c>, as the port records it.</summary>
    private static CacheEntry Recording(string name) =>
        new()
        {
            Schema = FileStepCache.SchemaVersion,
            Actions =
            [
                new RecordedAction
                {
                    Kind = "fill",
                    Summary = "type param \"/name\"",
                    Role = "textbox",
                    Name = "Name",
                    Param = "/name",
                },
                new RecordedAction
                {
                    Kind = "fill",
                    Summary = "fill secret \"admin\"",
                    Role = "textbox",
                    Name = "Password",
                    Value = "<secret:admin>",
                },
            ],
            Summary = $"created {name}",
            Route = "/companies",
            EndRoute = "/companies/123",
            Appeared = [new RecordedTarget { Role = "heading", Name = name }],
        };

    private static CacheEntry With(
        CacheEntry entry,
        List<RecordedTarget>? appeared = null,
        List<RecordedTarget>? gone = null,
        List<RecordedAction>? actions = null
    )
    {
        var copy = entry.Copy();
        copy.Appeared = appeared ?? copy.Appeared;
        copy.Gone = gone ?? copy.Gone;
        copy.Actions = actions ?? copy.Actions;
        return copy;
    }

    private static CacheEntry? Templated(
        CacheEntry entry,
        StepInputs inputs,
        Dictionary<string, SemanticNode>? start = null
    ) => CacheKeys.TemplateTrace(entry, inputs, start ?? NoNodes).Trace;

    private static CacheEntry? Expanded(CacheEntry entry, StepInputs inputs) =>
        CacheKeys.ExpandTrace(entry, inputs).Trace;

    private static List<RecordedTarget> Appeared(CacheEntry entry) => entry.Appeared;

    [Fact]
    public void Keeps_the_verdict_literal_and_updates_only_new_evidence_for_the_bound_input()
    {
        var company = Recording("Acme Corp");

        var recorded = Templated(company, Inputs("Acme Corp"))!;

        Assert.Equal(Json(company.Actions), Json(recorded.Actions));
        Assert.Equal(Json(new[] { Target("heading", "{{param:/name}}") }), Json(recorded.Appeared));
        var expected = Recording("Globex");
        expected.Summary = "created Acme Corp";
        Assert.Equal(Json(expected), Json(Expanded(recorded, Inputs("Globex"))));
        Assert.Null(Expanded(recorded, Inputs("Globex") with { Templates = [] }));
    }

    [Fact]
    public void Rejects_a_save_that_leaves_the_current_or_original_pending_item_on_screen()
    {
        static SemanticNode Pending(string company) => Node("draft", text: "Pending " + company);
        var saved = Node("result", "status", "Saved");
        SemanticNode[] fields =
        [
            .. new[] { "Address", "Street", "Contact", "Company", "Country", "Region", "Postal code" }.Select(text =>
                Node(text, text: text)
            ),
        ];
        var start = Nodes([Pending("Alpha"), .. fields]);
        var (appeared, gone) = Anchors.Describe(start, Nodes(saved), false);
        var recording = Templated(With(Recording("Alpha"), appeared, gone), Inputs("Alpha"), start)!;
        var entry = TraceRead.ReadTraceEntry(recording);
        Assert.NotNull(entry);

        var replay = Expanded(entry, Inputs("Beta"))!;
        var before = Nodes([Pending("Beta"), .. fields]);

        Assert.Null(Anchors.Mismatch(replay, Nodes(saved), before));
        foreach (var company in (string[])["Beta", "Alpha"])
        {
            var mismatch = Anchors.Mismatch(replay, Nodes(saved, Pending(company)), before);
            Assert.Equal(["Pending " + company], mismatch!.Present.Select(anchor => anchor.Text));
        }
    }

    [Theory]
    [InlineData("Alpha", "Alpha", "Alpha customers")]
    [InlineData("Ada@Example.org", "ada@example.org", "Customers")]
    [InlineData("Cafe\u0301", "Caf\u00e9", "Customers")]
    public void Skips_a_receipt_when_its_text_cannot_be_reliably_bound(string value, string shown, string heading)
    {
        var start = Nodes(Node("title", "heading", heading));
        var receipt = Target("alert", "Saved " + shown);

        Assert.Null(Templated(With(Recording(value), [receipt]), Inputs(value), start));
    }

    [Theory]
    [InlineData("link", "Client1234567", "Client7654321")]
    [InlineData("button", "Alpha", "Beta")]
    [InlineData("status", "Client1234567", "Client7654321")]
    public void Requires_the_new_value_in_a_receipt_even_when_the_form_disappears(
        string role,
        string original,
        string current
    )
    {
        var start = Nodes(Node("submit", "button", "Save"));
        Dictionary<string, SemanticNode> Receipt(string value, string time) =>
            Nodes(Node("receipt", role, $"Saved {value} at {time}", testId: "receipt"));
        var (appeared, gone) = Anchors.Describe(start, Receipt(original, "12:04:31"), false, Name(original));
        var recorded = Templated(With(Recording(original), appeared, gone), Inputs(original), start)!;
        var replay = Expanded(TraceRead.ReadTraceEntry(recorded)!, Inputs(current))!;
        var live = Receipt(current, "12:05:12");

        Assert.Null(Anchors.Mismatch(replay, live, start, Name(current)));
        Assert.Equal(
            Json(replay.Appeared),
            Json(Anchors.Mismatch(replay, Receipt(original, "12:05:12"), start, Name(current))!.Missing)
        );
        Assert.False(Anchors.Evidenced(replay, live, [], Name(current)));
    }

    [Fact]
    public void Requires_the_current_result_ID_even_when_the_old_result_has_the_same_label()
    {
        static RecordedTarget Result(string value) =>
            Target("textbox", "Result", testId: "result-" + value, placeholder: "Search " + value);
        var recorded = Templated(With(Recording("Alpha"), [Result("Alpha")]), Inputs("Alpha"))!;
        var replay = Expanded(recorded, Inputs("Beta"))!;
        Assert.Equal(Json(new[] { Result("Beta") }), Json(replay.Appeared));
        var stale = Nodes(Node("1", "textbox", "Result", testId: "result-Alpha", placeholder: "Search Beta"));

        Assert.Equal(Json(replay.Appeared), Json(Anchors.Mismatch(replay, stale, NoNodes, Name("Beta"))!.Missing));
    }

    [Fact]
    public void Refuses_oversized_recordings_and_expansions_that_would_clip_the_outcome()
    {
        CacheEntry Title(string label) => With(Recording("Alpha"), [Target("heading", label)]);
        Assert.Null(Templated(Title(new string('x', 290) + " Alpha"), Inputs("Alpha")));
        var longPath = Recording("Alpha");
        longPath.EndRoute = "/" + new string('x', 4086) + "/Alpha";
        Assert.Null(Templated(longPath, Inputs("Alpha")));
        var recorded = Templated(Title("Alpha was saved"), Inputs("Alpha"))!;
        Assert.Null(Expanded(recorded, Inputs(new string('B', 300))));
    }

    [Fact]
    public void Checks_bound_IDs_without_treating_sibling_buttons_or_clock_changes_as_evidence()
    {
        static RecordedTarget Edit(string company) => Target("button", "Edit", testId: "edit-" + company);
        static RecordedTarget Created(string company, string time) =>
            Target(testId: "created-" + company, text: "Today " + time);
        var recorded = Templated(
            With(Recording("Alpha"), [Created("Alpha", "10:18")], [Edit("Alpha")]),
            Inputs("Alpha")
        )!;
        var replay = Expanded(recorded, Inputs("Beta"))!;
        static Dictionary<string, SemanticNode> Screen(params string[] companies) =>
            Nodes([
                Node("created", testId: "created-Beta", text: "Today 10:42"),
                .. companies.Select(id => Node(id, "button", "Edit", testId: "edit-" + id)),
            ]);

        Assert.Null(Anchors.Mismatch(replay, Screen("Other"), NoNodes, Name("Beta")));
        foreach (var company in (string[])["Alpha", "Beta"])
        {
            Assert.Single(Anchors.Mismatch(replay, Screen(company), NoNodes, Name("Beta"))!.Present);
        }
    }

    [Fact]
    public void Binds_announcement_text_and_collapsed_field_values_without_changing_the_input()
    {
        static List<RecordedTarget> Result(string company) =>
            [
                Target("textbox", "Name", value: company),
                Target("textbox", "Receipt", value: "Created " + company),
                Target("alert", text: "Created " + company),
                Target("alertdialog", "Created " + company),
            ];
        var form = With(Recording("Alpha Team"), Result("Alpha Team"));
        var recorded = Templated(form, Inputs("Alpha  Team"))!;
        Assert.Equal(Json(Result("Beta Team")), Json(Appeared(Expanded(recorded, Inputs("Beta   Team"))!)));
        Assert.Null(Expanded(With(recorded, form.Appeared), Inputs("Beta Team")));
        var plain = Templated(form, Inputs("Alpha Team"))!;
        Assert.Equal(Json(Result("Beta Team")), Json(Appeared(Expanded(plain, Inputs("Beta   Team"))!)));
    }

    [Fact]
    public void Rebinds_editable_text_and_search_results_when_the_new_value_overlaps_a_role()
    {
        static List<RecordedTarget> Echoes(string value) =>
            [
                Target("textbox", "Name", text: value, value: value),
                Target("searchbox", "Filter results", value: value),
                Target("combobox", "City results", value: value),
            ];
        var recorded = Templated(With(Recording("Alice"), Echoes("Alice")), Inputs("Alice"))!;

        Assert.Equal(Json(Echoes("Bo")), Json(Appeared(Expanded(recorded, Inputs("Bo"))!)));
        Assert.Null(Expanded(recorded, Inputs("Name")));
    }

    [Theory]
    [InlineData("combobox")]
    [InlineData("listbox")]
    public void Keeps_the_fixed_selection_when_the_typed_city_changes(string role)
    {
        static RecordedTarget City(string? value = null) => Target("combobox", "City", value: value);
        RecordedTarget Origin(string? value = null) => Target(role, "Origin", value: value);
        var option = Target("option", "Warsaw", states: ["selected"]);
        var previous = Target("option", "Berlin");
        static StepInputs Step(string value) => Inputs(value, "Fill City with {name} and select Warsaw as Origin");
        var form = With(
            Recording("Warsaw"),
            [City("Warsaw"), Origin("Warsaw"), option, previous],
            [Target("option", "Berlin", states: ["selected"])],
            [Fill("combobox", "City", "/name"), Select(role, "Origin", "Warsaw")]
        );

        var recorded = Templated(form, Step("Warsaw"))!;

        Assert.NotNull(recorded);
        var expected = Json(new[] { City("Paris"), Origin("Warsaw"), option, previous });
        Assert.Equal(expected, Json(Expanded(recorded, Step("Paris"))!.Appeared));
        var fromBerlin = Templated(With(form, [City("Berlin"), .. form.Appeared.Skip(1)]), Step("Berlin"))!;
        Assert.Equal(expected, Json(Expanded(fromBerlin, Step("Paris"))!.Appeared));
        var edited = With(recorded, [Origin("{{param:/name}}")]);
        Assert.Null(Expanded(edited, Step("Paris")));
    }

    [Fact]
    public void Verifies_each_Name_in_its_own_form_after_the_two_values_change()
    {
        static Dictionary<string, SemanticNode> Forms(string billing, string shipping)
        {
            var nodes = new List<SemanticNode>();
            foreach (var scope in (string[])["Billing", "Shipping"])
            {
                var field = Node(scope, "textbox", "Name", value: scope == "Billing" ? billing : shipping);
                var legend = Node(scope + "-legend", "text", text: scope);
                var group = Node(scope + "-group", "group", scope, children: [legend, field]);
                nodes.AddRange([group, legend, field]);
            }

            return Nodes([.. nodes]);
        }

        static StepInputs Step(string billing, string shipping) =>
            new(
                [new("/billing", billing), new("/shipping", shipping)],
                "Fill Name in Billing with {billing} and Name in Shipping with {shipping}",
                new JsonObject { ["billing"] = billing, ["shipping"] = shipping }
            );
        var start = Forms("", "");
        var (appeared, _) = Anchors.Describe(start, Forms("Alpha", "Beta"), false, Step("Alpha", "Beta").Templates);
        var recorded = Templated(
            With(
                Recording("Alpha"),
                appeared,
                actions:
                [
                    Fill("textbox", "Name", "/billing", "Billing"),
                    Fill("textbox", "Name", "/shipping", "Shipping"),
                ]
            ),
            Step("Alpha", "Beta"),
            start
        )!;
        var replay = Expanded(recorded, Step("Gamma", "Delta"))!;

        Assert.Null(Anchors.Mismatch(replay, Forms("Gamma", "Delta"), start));
        Assert.Equal(2, Anchors.Mismatch(replay, Forms("Delta", "Gamma"), start)!.Missing.Count);
    }

    [Fact]
    public void Keeps_the_form_scope_fixed_and_refuses_a_scope_the_step_never_named()
    {
        static List<RecordedTarget> Result(string value, string? within = null) =>
            [Target("group", value), Target("textbox", "Name", value: value, within: within ?? value)];
        var scoped = With(
            Recording("Acme"),
            Result("Acme"),
            actions: [Fill("textbox", "Name", "/name", "Billing"), Recording("Acme").Actions[1]]
        );
        static StepInputs Billing(string value) =>
            Inputs(value) with
            {
                Params = new JsonObject { ["name"] = value, ["form"] = "Billing" },
            };

        Assert.Null(Templated(scoped, Inputs("Acme")));
        var recorded = Templated(scoped, Billing("Acme"))!;
        // A container key is kept whole, past the 80 characters it was once cut at.
        var company = new string('x', 79) + "AB";
        var replay = Expanded(recorded, Billing(company))!;
        Assert.Equal(Json(scoped.Actions), Json(replay.Actions));
        Assert.Equal(Json(Result(company)), Json(replay.Appeared));
        Assert.Null(Expanded(recorded, Billing("Billing")));
    }

    [Fact]
    public void Skips_a_trace_when_a_fresh_input_was_copied_as_a_literal_or_used_to_decide_a_plan()
    {
        static StepInputs Budget(string value) => Inputs(value, "Enter {name} and choose the best plan within budget");
        var form = Recording("20");
        var copied = Fill("textbox", "Budget");
        copied.Value = "20";
        var choice = Select("combobox", "Plan", "Starter");

        Assert.Null(Templated(With(form, actions: [copied]), Budget("20")));
        Assert.Null(Templated(With(form, actions: [.. form.Actions, choice]), Budget("20")));
        Assert.Null(Expanded(With(form, actions: [.. form.Actions, choice]), Budget("40")));
    }

    [Fact]
    public void Refuses_to_template_a_recording_whose_text_already_spells_a_placeholder()
    {
        var odd = Recording("Acme Corp");
        odd.Summary = "typed {{param:/name}} literally";

        Assert.Null(Templated(odd, Inputs("Acme Corp")));
    }

    private static bool Collide(string json, params (string Pointer, string Value)[] templates) =>
        CacheKeys.TemplatesCollide(
            JsonNode.Parse(json)!.AsObject(),
            [.. templates.Select(template => new ParamTemplate(template.Pointer, template.Value))]
        );

    [Fact]
    public void Reports_a_unique_value_that_another_param_spells_in_any_of_its_spellings_as_a_collision()
    {
        (string, string)[] title = [("/title", "Daily")];

        // The repro: a run-unique title that happened to equal the plain choice.
        Assert.True(Collide("""{"title":"Daily","frequency":"Daily"}""", title));

        // Spelled inside a plain value, at any depth, and as a number.
        Assert.True(Collide("""{"title":"Daily","plan":{"label":"Daily digest"}}""", title));
        Assert.True(Collide("""{"id":"42","tags":[7,42]}""", ("/id", "42")));

        // A plain value that is the encoded form of the marked one, and the other way round: a URL
        // spells the plain choice `a b` as `a%20b`, which a marked `a%20b` would claim.
        Assert.True(Collide("""{"q":"a b","path":"/x/a%20b"}""", ("/q", "a b")));
        Assert.True(Collide("""{"title":"a%20b","choice":"a b"}""", ("/title", "a%20b")));
        Assert.True(Collide("""{"title":"a+b","choice":"a b"}""", ("/title", "a+b")));
        Assert.True(Collide("""{"title":"acme-co","name":"Acme Co"}""", ("/title", "acme-co")));

        // A boolean flag spelled in a URL as `true`.
        Assert.True(Collide("""{"title":"true","enabled":true}""", ("/title", "true")));
        Assert.False(Collide("""{"title":"true","enabled":false,"note":null}""", ("/title", "true")));

        // Two marked params with one spelling collide as before.
        Assert.True(Collide("""{"name":"Acme","slug":"Acme"}""", ("/name", "Acme"), ("/slug", "Acme")));

        // Distinct values do not, nor does a plain value spelled inside the marked one.
        Assert.False(Collide("""{"title":"Cabin xyz","frequency":"Daily"}""", ("/title", "Cabin xyz")));
        Assert.False(Collide("""{"label":"Pine Way","street":"Way"}""", ("/label", "Pine Way")));
        Assert.False(Collide("""{"title":"Daily"}""", title));
        Assert.False(CacheKeys.TemplatesCollide(null, []));
    }

    [Fact]
    public void Spells_the_form_encoding_as_a_form_submission_does_and_skips_the_encodings_of_a_value_that_has_none()
    {
        Assert.Equal(
            "?q={{param:/q|form}}",
            CacheKeys.TemplateText("?q=Ada%27s+%28new%29+shop%7E%21", [new("/q", "Ada's (new) shop~!")])
        );

        // An unpaired surrogate cannot be percent-encoded; the value itself still templates and staging does not throw.
        var odd = "bad \ud800 value";
        Assert.Equal("typed {{param:/v}}", CacheKeys.TemplateText("typed " + odd, [new("/v", odd)]));
        Assert.Null(CacheKeys.ExpandText("{{param:/v|uri}}", new Dictionary<string, string> { ["/v"] = odd }));
    }

    [Fact]
    public void Templates_the_location_paths_too_in_every_spelling_a_URL_gives_the_value_so_a_value_in_the_URL_follows_the_run()
    {
        var moved = Recording("Acme & Co");
        moved.EndRoute = "/companies/Acme%20%26%20Co?search=Acme+%26+Co&name=Acme & Co";

        var recorded = Templated(moved, Inputs("Acme & Co"))!;

        Assert.Equal(
            "/companies/{{param:/name|uri}}?search={{param:/name|form}}&name={{param:/name}}",
            recorded.EndRoute
        );
        Assert.Equal(
            "/companies/Globex%20Inc?search=Globex+Inc&name=Globex Inc",
            Expanded(recorded, Inputs("Globex Inc"))?.EndRoute
        );

        // A value no encoding changes has one spelling and one placeholder.
        Assert.Equal(
            "/tags/{{param:/tag}}?q={{param:/tag}}",
            CacheKeys.TemplateText("/tags/vip?q=vip", [new("/tag", "vip")])
        );
    }

    [Fact]
    public void Spells_a_value_as_the_slug_an_app_derives_for_a_record_path_and_fills_it_back_the_same_way()
    {
        List<ParamTemplate> templates = [new("/name", "E2E abc Company")];

        Assert.Equal(
            "/companies/{{param:/name|slug}}?q={{param:/name|uri}}",
            CacheKeys.TemplateText("/companies/e2e-abc-company?q=E2E%20abc%20Company", templates)
        );
        Assert.Equal(
            "/companies/ada-s-shop-co",
            CacheKeys.ExpandText("/companies/{{param:/name|slug}}", Filled([new("/name", "Ada's Shop & Co")]))
        );

        // A value whose slug is empty has no slug spelling.
        Assert.Equal("x {{param:/v}} y", CacheKeys.TemplateText("x -- y", [new("/v", "--")]));
    }

    [Fact]
    public void Spells_a_multi_line_value_on_one_line_as_the_screen_shows_it_and_fills_it_back_the_same_way()
    {
        List<ParamTemplate> templates = [new("/address", "Ada Lovelace\n12 Example Street\nE2E 1")];

        Assert.Equal(
            "Saved: {{param:/address|flat}}",
            CacheKeys.TemplateText("Saved: Ada Lovelace 12 Example Street E2E 1", templates)
        );
        Assert.Equal("{{param:/address}}", CacheKeys.TemplateText("Ada Lovelace\n12 Example Street\nE2E 1", templates));

        // A textarea keeps `\r\n` as `\n`, so a value joined with `\r\n` shows on one line too.
        Assert.Equal(
            "Saved: {{param:/address|flat}}",
            CacheKeys.TemplateText(
                "Saved: Ada Lovelace 12 Example Street E2E 1",
                [new("/address", "Ada Lovelace\r\n12 Example Street\r\nE2E 1")]
            )
        );
        Assert.Equal(
            "Saved: Grace Hopper 7 Navy Way E2E 2",
            CacheKeys.ExpandText(
                "Saved: {{param:/address|flat}}",
                Filled([new("/address", " Grace Hopper\n\n 7 Navy Way\tE2E 2 ")])
            )
        );
    }

    [Fact]
    public void Refuses_a_placeholder_whose_encoding_it_does_not_know()
    {
        Assert.Null(CacheKeys.ExpandText("/x/{{param:/name|base64}}", Filled(Name("Acme"))));
        Assert.Equal("/x/Acme", CacheKeys.ExpandText("/x/{{param:/name}}", Filled(Name("Acme"))));
    }

    /// <summary>
    /// No upstream <c>it</c>: the page itself spells a placeholder, so an end anchor could not be told from a slot. Upstream's
    /// <c>templateTrace</c> refuses it for any mapped text; this runs the port's step cache to see that it writes no recording.
    /// </summary>
    [Fact]
    public async Task Writes_no_recording_for_a_step_whose_page_spells_a_placeholder()
    {
        static Task Form(TestContext ctx) =>
            Expect.That(ctx.Screen.GetByRole("status", "Company form")).ToBeVisibleAsync();
        var spelling = new DocumentWorld()
            .Map("/home", page => page.Heading("Home"))
            .Map("/companies/create", page =>
            {
                page.Status("Company form");
                page.Heading("Saved {{param:/x}}");
            });
        var anchored = CoreTests.TempCache();

        var shown = await StepAsync(
            spelling,
            new FileStepCache(anchored),
            "/home",
            Form,
            Script(ModelResponses.Call("navigate", new { url = "/companies/create" })),
            null
        );

        Assert.Null(shown.Error);
        Assert.Empty(Directory.Exists(anchored) ? Directory.GetFiles(anchored, "*.json") : []);
    }

    /// <summary>No upstream <c>it</c>: upstream's <c>readTraceEntry</c> shapes the entry, and the port reads it as JSON, where a list can hold a null.</summary>
    [Fact]
    public async Task Misses_an_entry_whose_anchor_list_holds_a_null()
    {
        var world = new DocumentWorld()
            .Map("/home", page => page.Heading("Home"))
            .Map("/companies/create", page => page.Status("Company form"));
        static Task Form(TestContext ctx) =>
            Expect.That(ctx.Screen.GetByRole("status", "Company form")).ToBeVisibleAsync();
        var directory = CoreTests.TempCache();
        var recorded = await StepAsync(
            world,
            new FileStepCache(directory),
            "/home",
            Form,
            Script(ModelResponses.Call("navigate", new { url = "/companies/create" })),
            null
        );
        Assert.Null(recorded.Error);
        var file = Assert.Single(Directory.GetFiles(directory, "*.json"));
        var json = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file))!.AsObject();
        json["appeared"] = new System.Text.Json.Nodes.JsonArray((System.Text.Json.Nodes.JsonNode?)null);
        File.WriteAllText(file, json.ToJsonString());

        var replay = await StepAsync(
            world,
            new FileStepCache(directory),
            "/home",
            Form,
            Script(ModelResponses.Call("navigate", new { url = "/companies/create" })),
            null
        );

        Assert.Null(replay.Error);
        Assert.Equal(("missed", "invalid-entry"), (replay.Cache?.Mode, replay.Cache?.Reason));
    }
}
