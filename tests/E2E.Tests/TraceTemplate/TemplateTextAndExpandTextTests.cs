// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Internal;

namespace E2E.Tests.TraceTemplate;

/// <summary>Upstream's <c>templateText</c> and <c>expandText</c>: <see cref="CacheKeys.TemplateText"/> and <see cref="CacheKeys.ExpandText"/>.</summary>
public sealed class TemplateTextAndExpandTextTests
{
    private static List<ParamTemplate> Templates(string name, string full) => [new("/name", name), new("/full", full)];

    private static Dictionary<string, string> Filled(IEnumerable<ParamTemplate> templates) =>
        templates.ToDictionary(template => template.Pointer, template => template.Value);

    [Fact]
    public void Round_trips_claims_the_longer_value_first_and_never_templates_inside_a_placeholder()
    {
        var recorded = Templates("name", "Ada name");
        var templated = CacheKeys.TemplateText("tap \"Ada name\" then \"name\" in the name column", recorded);

        Assert.Equal("tap \"{{param:/full}}\" then \"{{param:/name}}\" in the {{param:/name}} column", templated);
        Assert.Equal(
            "tap \"Ada name\" then \"name\" in the name column",
            CacheKeys.ExpandText(templated, Filled(recorded))
        );
        Assert.Equal(
            "tap \"Grace Hopper\" then \"Grace\" in the Grace column",
            CacheKeys.ExpandText(templated, Filled(Templates("Grace", "Grace Hopper")))
        );

        // A value that is part of a slot ("ull" in "full") is not found inside the slot written a moment earlier.
        Assert.Equal("{{param:/full}}", CacheKeys.TemplateText("Ada", [new("/full", "Ada"), new("/x", "ull")]));
    }

    [Fact]
    public void Refuses_to_expand_a_placeholder_the_current_call_did_not_mark()
    {
        Assert.Null(CacheKeys.ExpandText("tap \"{{param:/name}}\"", new Dictionary<string, string>()));
        Assert.Null(
            CacheKeys.ExpandText("tap \"{{param:/name}}\"", new Dictionary<string, string> { ["/title"] = "x" })
        );
        Assert.Equal("no placeholders", CacheKeys.ExpandText("no placeholders", new Dictionary<string, string>()));
    }

    private static List<ParamTemplate> Pointers(params (string Key, string Value)[] keys) =>
        [.. keys.Select(key => new ParamTemplate(CacheKeys.ParamPointer("", key.Key), key.Value))];

    [Fact]
    public void Escapes_a_pipe_as_tilde_2_in_placeholder_pointers_so_keys_with_a_pipe_tilde_2_and_percent_round_trip_alongside_encoded_short_keys()
    {
        var templates = Pointers(
            ("x|slug", "Beta Original"),
            ("x", "Alpha Original"),
            ("a|b|uri", "Multi Pipe"),
            ("x~2slug", "Literal Tilde Two"),
            ("p%25q", "Percent Key"),
            ("p%7Cq", "Encoded Pipe Key"),
            ("p%q", "Short Percent")
        );
        templates.Add(
            new ParamTemplate(CacheKeys.ParamPointer(CacheKeys.ParamPointer("", "a|b"), "name"), "Nested Pipe")
        );
        var templated = CacheKeys.TemplateText(
            "type \"Beta Original\", \"beta-original\", \"Alpha Original\", \"alpha-original\", \"Multi Pipe\", \"Literal Tilde Two\", \"Percent Key\", \"Encoded Pipe Key\", \"Short Percent\", \"Nested Pipe\"",
            templates
        );
        Assert.Equal(
            "type \"{{param:/x~2slug}}\", \"{{param:/x~2slug|slug}}\", \"{{param:/x}}\", \"{{param:/x|slug}}\", \"{{param:/a~2b~2uri}}\", \"{{param:/x~02slug}}\", \"{{param:/p%25q}}\", \"{{param:/p%7Cq}}\", \"{{param:/p%q}}\", \"{{param:/a~2b/name}}\"",
            templated
        );
        var next = Pointers(
            ("x|slug", "Gamma Updated"),
            ("x", "Delta Updated"),
            ("a|b|uri", "Next Pipe"),
            ("x~2slug", "Next Tilde Two"),
            ("p%25q", "Next Percent Key"),
            ("p%7Cq", "Next Encoded Pipe"),
            ("p%q", "Next Short Percent")
        );
        next.Add(
            new ParamTemplate(CacheKeys.ParamPointer(CacheKeys.ParamPointer("", "a|b"), "name"), "Next Nested Pipe")
        );
        Assert.Equal(
            "type \"Gamma Updated\", \"gamma-updated\", \"Delta Updated\", \"delta-updated\", \"Next Pipe\", \"Next Tilde Two\", \"Next Percent Key\", \"Next Encoded Pipe\", \"Next Short Percent\", \"Next Nested Pipe\"",
            CacheKeys.ExpandText(templated, Filled(next))
        );
    }

    [Theory]
    [InlineData("x|}", "x|")]
    [InlineData("x}}tail", "x")]
    [InlineData("x}}}", "x")]
    [InlineData("x\ny", "x")]
    [InlineData("x\ry", "x")]
    [InlineData("x\u2028y", "x")]
    [InlineData("x\u2029y", "x")]
    public void Replays_the_current_raw_and_encoded_values_for_key(string key, string sibling)
    {
        List<ParamTemplate> Params(string marked, string neighbour) =>
            ActParams
                .ValidateParams(
                    new Dictionary<string, object?>
                    {
                        [key] = Values.Unique(marked),
                        [sibling] = Values.Unique(neighbour),
                    },
                    "agent.act"
                )
                .Templates;
        var recorded = CacheKeys.TemplateText(
            "Beta Original / beta-original / Alpha Original",
            Params("Beta Original", "Alpha Original")
        );
        Assert.Equal(
            "Gamma Updated / gamma-updated / Delta Updated",
            CacheKeys.ExpandText(recorded, Filled(Params("Gamma Updated", "Delta Updated")))
        );
    }

    [Fact]
    public void Keeps_an_ordinary_internal_brace_and_distinguishes_a_literal_tilde_3_from_an_escaped_brace()
    {
        var (projected, templates) = ActParams.ValidateParams(
            new Dictionary<string, object?>
            {
                ["a}b"] = Values.Unique("Internal"),
                ["a~3"] = Values.Unique("Tilde"),
                ["a}"] = Values.Unique("Brace"),
            },
            "agent.act"
        );
        Assert.True(
            JsonNode.DeepEquals(
                JsonNode.Parse(
                    "{\"a}b\":\"{{param:fill:/a}b}}\",\"a~3\":\"{{param:fill:/a~03}}\",\"a}\":\"{{param:fill:/a~3}}\"}"
                ),
                CacheKeys.TemplateParams(projected, templates)
            )
        );
        Assert.Equal(
            "Brace / Tilde / Internal",
            CacheKeys.ExpandText(CacheKeys.TemplateText("Brace / Tilde / Internal", templates), Filled(templates))
        );
    }

    [Fact]
    public void Rejects_inherited_Object_prototype_names_as_placeholder_encodings()
    {
        var values = new Dictionary<string, string> { ["/x"] = "Delta" };
        Assert.Null(CacheKeys.ExpandText("{{param:/x|toString}}", values));
        Assert.Null(CacheKeys.ExpandText("{{param:/x|constructor}}", values));
    }
}
