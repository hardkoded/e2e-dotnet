// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;

namespace E2E.Tests.TraceTemplate;

/// <summary>
/// Upstream's <c>templateParams</c> is <see cref="CacheKeys.TemplateParams"/>, applied to the serialized params by
/// <see cref="CacheKeys.Project"/>.
/// </summary>
public sealed class TemplateParamsAndTheKeyTests
{
    [Fact]
    public void Puts_a_placeholder_where_each_unique_value_was_and_leaves_everything_else_literal()
    {
        var projected = CacheKeys.Project(
            new Dictionary<string, object?>
            {
                ["name"] = Values.Unique("E2E abc"),
                ["qty"] = 2,
                ["s"] = Secret.Create("admin", "hunter2-pw", "password"),
                ["owner"] = new Dictionary<string, object?> { ["tags"] = new object[] { "vip", Values.Unique("new") } },
            }
        );

        Assert.True(
            JsonNode.DeepEquals(
                JsonNode.Parse(
                    "{\"name\":\"{{param:fill:/name}}\",\"qty\":2,\"s\":{\"kind\":\"secret\",\"name\":\"admin\",\"purpose\":\"password\"},\"owner\":{\"tags\":[\"vip\",\"{{param:fill:/owner/tags/1}}\"]}}"
                ),
                projected
            )
        );
        Assert.True(JsonNode.DeepEquals(new JsonObject(), CacheKeys.Project(null)));
    }

    private static string Key(string name, string plan, bool marked = true) =>
        CacheKeys.ParamsDigest(
            new Dictionary<string, object?> { ["name"] = marked ? Values.Unique(name) : name, ["plan"] = plan }
        );

    [Fact]
    public void Keys_two_calls_apart_only_by_what_they_did_not_mark()
    {
        Assert.Equal(Key("E2E abc", "pro"), Key("E2E xyz", "pro"));
        Assert.NotEqual(Key("E2E abc", "pro"), Key("E2E abc", "starter"));

        Assert.NotEqual(
            Key("E2E abc", "pro"),
            CacheKeys.ParamsDigest(new Dictionary<string, object?> { ["name"] = "{{param:/name}}", ["plan"] = "pro" })
        );

        // Marking is part of the shape: the same values, marked and unmarked, are two entries.
        Assert.NotEqual(Key("E2E abc", "pro"), Key("E2E abc", "pro", marked: false));
    }

    [Fact]
    public void Escapes_a_pipe_in_templateParams_pointers_while_leaving_keys_without_a_pipe_unchanged()
    {
        var templates = new List<ParamTemplate>
        {
            new("/x|slug", "Beta"),
            new(CacheKeys.ParamPointer(CacheKeys.ParamPointer("", "a|b"), "name"), "Nested"),
            new("/p%25q", "Delta"),
            new("/name", "Alpha"),
        };
        var projected = new JsonObject
        {
            ["x|slug"] = "Beta",
            ["a|b"] = new JsonObject { ["name"] = "Nested" },
            ["p%25q"] = "Delta",
            ["name"] = "Alpha",
        };

        Assert.True(
            JsonNode.DeepEquals(
                JsonNode.Parse(
                    "{\"x|slug\":\"{{param:fill:/x~2slug}}\",\"a|b\":{\"name\":\"{{param:fill:/a~2b/name}}\"},\"p%25q\":\"{{param:fill:/p%25q}}\",\"name\":\"{{param:fill:/name}}\"}"
                ),
                CacheKeys.TemplateParams(projected, templates)
            )
        );
    }
}
