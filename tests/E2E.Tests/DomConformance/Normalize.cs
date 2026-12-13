// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Engine;

namespace E2E.Tests.DomConformance;

/// <summary>The semantics of one page: its raw documents and its tree, each node one JSON entry (upstream's <c>Semantics</c>).</summary>
public sealed record Semantics(IReadOnlyList<IReadOnlyList<JsonObject>> Documents, IReadOnlyList<JsonObject> Tree);

/// <summary>The boxes of one page, each node's under its label (upstream's <c>Normalized.boxes</c>).</summary>
public sealed record PageBoxes(IReadOnlyList<IReadOnlyList<JsonObject>> Documents, IReadOnlyList<JsonObject> Tree);

public sealed record Normalized(Semantics Semantics, PageBoxes Boxes);

/// <summary>
/// What of an observation is compared, and how (upstream's <c>normalize.ts</c>). An observation is split in two: its
/// <c>semantics</c>, which must be the same on every host and are diffed between engines, and its <c>boxes</c>, which belong to one
/// engine on one platform and are only ever compared with that engine's own earlier read.
/// <para>
/// Every normalization, with the reason it does not hide a difference in what a reader says about a page:
/// </para>
/// <list type="number">
/// <item>The fixture server's origin becomes <c>http://fixtures</c>. It listens on a free port, so the absolute <c>href</c> a link reads
/// changes with every run.</item>
/// <item>A box (<c>rect</c>, <c>origin</c>, a frame's <c>frameInset</c>) is <c>"box"</c> in the semantics and its numbers go to
/// <c>boxes</c>. Whether a node has a box is the reader's decision. The numbers are the layout engine's: they follow the host's fonts,
/// the browser, and the engine's launch.</item>
/// <item>A tree node's <c>ref</c> is dropped. Its id is a number the read stamped from a seed the session counts up; the tree's shape is
/// kept by each node's depth instead. Raw nodes carry no id: the reader answers ids in a list of their own, which is not compared.</item>
/// </list>
/// Nothing is rounded: a page read twice on one engine gives the same numbers, which the suite checks on every run.
/// </summary>
public static class Normalize
{
    private const string FixtureOrigin = "http://fixtures";

    private static readonly string[] BoxFields = ["rect", "origin", "frameInset"];

    private static readonly JsonSerializerOptions Wire = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>A value as JSON.stringify writes it.</summary>
    public static string Stringify(JsonNode? value) => value is null ? "null" : value.ToJsonString(Wire);

    /// <summary>Any value as the observation's JSON writes it, such as a node's <c>rect</c>.</summary>
    public static string Stringify(object? value) => JsonSerializer.Serialize(value, Wire);

    /// <summary><c>role "name"</c>, how a node is named wherever one is listed (upstream's <c>labelOf</c>).</summary>
    public static string LabelOf(JsonObject node) =>
        $"{(node["role"] is System.Text.Json.Nodes.JsonValue role && role.TryGetValue<string>(out var text) ? text : "none")} "
        + Stringify(
            node["name"] is System.Text.Json.Nodes.JsonValue name && name.TryGetValue<string>(out var named)
                ? named
                : ""
        );

    /// <summary>A node's label as the engine's own tree node says it.</summary>
    public static string LabelOf(SemanticNode node) =>
        $"{node.Role ?? "none"} {Stringify(System.Text.Json.Nodes.JsonValue.Create(node.Name ?? ""))}";

    private static (JsonObject Entry, JsonObject Boxes) Split(JsonObject node)
    {
        var entry = (JsonObject)node.DeepClone();
        var boxes = new JsonObject { ["node"] = LabelOf(node) };
        foreach (var field in BoxFields)
        {
            if (node[field] is not { } box)
            {
                continue;
            }

            entry[field] = "box";
            boxes[field] = box.DeepClone();
        }

        return (entry, boxes);
    }

    /// <summary>A tree node as an entry: every field the node reports, but its <c>ref</c> and its <c>children</c>.</summary>
    private static JsonObject EntryOf(SemanticNode node, int depth)
    {
        var json = (JsonObject)JsonSerializer.SerializeToNode(node, Wire)!;
        json.Remove("ref");
        json.Remove("children");
        var entry = new JsonObject { ["depth"] = depth };
        foreach (var (key, value) in json)
        {
            // Upstream's attributes is always a record; the contract leaves an empty one out, so it comes in where it would have been.
            if (key is "rect" or "origin" or "framePath" && !entry.ContainsKey("attributes"))
            {
                entry["attributes"] = new JsonObject();
            }

            entry[key] = value?.DeepClone();
        }

        if (!entry.ContainsKey("attributes"))
        {
            entry["attributes"] = new JsonObject();
        }

        return entry;
    }

    private static void Flatten(SemanticNode node, int depth, List<JsonObject> into)
    {
        into.Add(EntryOf(node, depth));
        foreach (var child in node.Children ?? [])
        {
            Flatten(child, depth + 1, into);
        }
    }

    /// <summary>Splits an observation into its semantics and its boxes, with the fixture server's <paramref name="origin"/> made <c>http://fixtures</c> (upstream's <c>normalize</c>).</summary>
    public static Normalized Run(IntakeObservation observation, string origin)
    {
        var documents = observation
            .Documents.Select(nodes => nodes.Select(node => Split((JsonObject)Rewrite(node, origin)!)).ToList())
            .ToList();
        var flat = new List<JsonObject>();
        foreach (var root in observation.Tree)
        {
            Flatten(root, 0, flat);
        }

        var tree = flat.Select(entry => Split((JsonObject)Rewrite(entry, origin)!)).ToList();
        return new Normalized(
            new Semantics(
                documents
                    .Select(nodes => (IReadOnlyList<JsonObject>)nodes.Select(each => each.Entry).ToList())
                    .ToList(),
                tree.Select(each => each.Entry).ToList()
            ),
            new PageBoxes(
                documents
                    .Select(nodes => (IReadOnlyList<JsonObject>)nodes.Select(each => each.Boxes).ToList())
                    .ToList(),
                tree.Select(each => each.Boxes).ToList()
            )
        );
    }

    private static JsonNode? Rewrite(JsonNode node, string origin) =>
        JsonNode.Parse(node.ToJsonString(Wire).Replace(origin, FixtureOrigin, StringComparison.Ordinal));

    /// <summary>A golden file's text: one node per line, so a changed node is one changed line (upstream's <c>serialize</c>).</summary>
    public static string Serialize(IReadOnlyList<IReadOnlyList<JsonObject>> documents, IReadOnlyList<JsonObject> tree)
    {
        static string Lines(IEnumerable<JsonObject> nodes, string indent) =>
            string.Join(",\n", nodes.Select(node => $"{indent}{Stringify(node)}"));
        var rendered = string.Join(",\n", documents.Select(nodes => $"    [\n{Lines(nodes, "      ")}\n    ]"));
        return $"{{\n  \"documents\": [\n{rendered}\n  ],\n  \"tree\": [\n{Lines(tree, "    ")}\n  ]\n}}\n";
    }

    /// <summary><see cref="Serialize(Semantics)"/> of the semantics of a page.</summary>
    public static string Serialize(Semantics semantics) => Serialize(semantics.Documents, semantics.Tree);

    /// <summary>The same, for a file that holds every page's boxes under its name (upstream's <c>serializePages</c>).</summary>
    public static string SerializePages(IEnumerable<KeyValuePair<string, PageBoxes>> pages) =>
        $"{{\n{string.Join(",\n", pages.Select(page => $"{Stringify(System.Text.Json.Nodes.JsonValue.Create(page.Key))}: {Serialize(page.Value.Documents, page.Value.Tree).TrimEnd()}"))}\n}}\n";
}
