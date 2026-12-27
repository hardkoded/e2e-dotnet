// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Engine;
using E2E.Internal;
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

    private static SemanticNode Node(
        string id,
        string? role = null,
        string? name = null,
        string? text = null,
        string? testId = null,
        params SemanticNode[] children
    ) =>
        new(
            new NodeRef(id, "r"),
            Role: role,
            Name: name,
            Text: text,
            TestId: testId,
            Children: children.Length == 0 ? null : children
        );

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
            Verify =
            [
                new ReplayCheck
                {
                    Role = "heading",
                    Name = name,
                    Check = "visible",
                },
            ],
        };

    private static CacheEntry With(
        CacheEntry entry,
        List<ReplayCheck>? verify = null,
        List<RecordedAction>? actions = null
    )
    {
        var copy = entry.Copy();
        copy.Verify = verify ?? copy.Verify;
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

    [Fact]
    public void Keeps_the_verdict_literal_and_updates_only_new_evidence_for_the_bound_input()
    {
        var company = Recording("Acme Corp");

        var recorded = Templated(company, Inputs("Acme Corp"))!;

        Assert.Equal(Json(company.Actions), Json(recorded.Actions));
        Assert.Equal(
            Json(
                new[]
                {
                    new ReplayCheck
                    {
                        Role = "heading",
                        Name = "{{param:/name}}",
                        Check = "visible",
                    },
                }
            ),
            Json(recorded.Verify)
        );
        var expected = Recording("Globex");
        expected.Summary = "created Acme Corp";
        Assert.Equal(Json(expected), Json(Expanded(recorded, Inputs("Globex"))));
        Assert.Null(Expanded(recorded, Inputs("Globex") with { Templates = [] }));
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
    public void Binds_a_form_named_in_the_step_by_its_container_label_heading_or_row_text()
    {
        CacheEntry FormIn(string container, SemanticNode[] children, string? label = null)
        {
            var field = Node("f", role: "textbox", name: "Name");
            var parent = Node("p", role: container, name: label, children: [.. children, field]);
            List<SemanticNode> nodes = [parent, field, .. children];
            var within = AgentActions.ContainerKey(field, AgentActions.ParentsOf(nodes), Redactor.None)!;
            var form = Recording("Acme Corp");
            form.Actions =
            [
                new RecordedAction
                {
                    Kind = "fill",
                    Summary = "type",
                    Role = "textbox",
                    Name = "Name",
                    Within = within,
                    Param = "/name",
                },
            ];
            return form;
        }

        var billing = FormIn("region", [Node("h", role: "heading", name: "Billing Address")], "Billing");
        var line = FormIn("row", [Node("t", role: "text", text: "Line 1"), Node("b", role: "button", name: "Remove")]);
        StepInputs Naming(string instruction) => Inputs("Acme Corp") with { Instruction = instruction };
        foreach (
            var (form, instruction) in new[]
            {
                (billing, "Enter {name} under Billing"),
                (line, "Enter {name} on Line 1"),
            }
        )
        {
            var recorded = Templated(form, Naming(instruction));
            Assert.NotNull(recorded);
            Assert.Equal(Json(form.Actions), Json(recorded!.Actions));
            Assert.Null(Templated(form, Naming("Enter {name}")));
        }
    }

    private static CacheEntry Saved(string value)
    {
        var entry = Recording(value);
        var second = entry.Actions[1].Copy();
        second.OnPath = $"/drafts/{value}";
        entry.Actions = [entry.Actions[0], second];
        entry.Verify =
        [
            new ReplayCheck
            {
                Role = "status",
                Check = "exact",
                Expected = $"Created {value}!",
            },
        ];
        return entry;
    }

    [Theory]
    [InlineData("User-9f3a1c2e", "User-4b7d2e9a")]
    [InlineData("Acme-3f9a2b1c", "Acme-7c1d5e8f")]
    [InlineData("Acme-1b9d6bcd-bbfd-4b2d-9b5d-ab8dfbbd4bed", "Acme-7d444840-9dc0-41d1-b245-5ffdce74fad2")]
    public void Replays_a_unique_value_that_looks_like_a_token(string first, string next)
    {
        var recorded = Templated(Saved(first), Inputs(first))!;
        Assert.DoesNotContain(
            first,
            Json(new object?[] { recorded.Actions, recorded.Verify }),
            StringComparison.Ordinal
        );
        Assert.Equal(Json(recorded.Verify), Json(Checks.ReadChecks(recorded.Verify)));
        var replayed = Expanded(recorded, Inputs(next))!;
        Assert.Equal(Json(Saved(next).Actions), Json(replayed.Actions));
        Assert.Equal(Json(Saved(next).Verify), Json(replayed.Verify));
        var leaked = Saved(first);
        leaked.Verify = [new ReplayCheck { Text = $"{first} aB3dE6gH9jK2", Check = "visible" }];
        Assert.Null(Templated(leaked, Inputs(first)));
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
        Assert.Empty(Directory.Exists(anchored) ? Directory.GetFiles(anchored, RecordingFiles.Pattern) : []);
    }
}
