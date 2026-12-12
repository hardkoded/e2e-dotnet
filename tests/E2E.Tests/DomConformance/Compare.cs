// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;

namespace E2E.Tests.DomConformance;

/// <summary>One difference between two engines' semantics of a page (upstream's <c>Difference</c>).</summary>
/// <param name="Scope"><c>raw</c> for the reader's answer, <c>tree</c> for the host projection of it.</param>
/// <param name="Field">A field's path (<c>states.disabled</c>), <c>node</c> for a node only one side has, or <c>documents</c> for their count.</param>
/// <param name="Node">The node's <c>role "name"</c>.</param>
/// <param name="Under">The label of the node above it, which tells apart two nodes of one label.</param>
/// <param name="Reference">The reference's value of the field.</param>
/// <param name="Other">The other intake's value of the field.</param>
public sealed record Difference(string Scope, string Field, string Node, string Under, string Reference, string Other);

/// <summary>
/// The differences between two engines' semantics of one page, keyed without ids or positions so a list of them can be committed and
/// diffed on the next run, as the web engine's cross-check keeps its own (upstream's <c>compare.ts</c>; <c>CrosscheckExpectations</c>
/// reads and writes this suite's lists too).
/// </summary>
public static class Compare
{
    /// <summary>A raw node's <c>parent</c> is an index, which moves whenever a node before it is added: the parent's label is compared in its place.</summary>
    private static readonly HashSet<string> Positional = ["parent", "depth"];

    /// <summary>A field value that says nothing about a node: unset or off.</summary>
    private static readonly HashSet<string> Silent = ["null", "false", "\"\""];

    /// <summary>A field's own way of saying nothing: a box stands for any measured box, and the label's node already implies one.</summary>
    private static readonly Dictionary<string, string> SilentIn = new()
    {
        ["inputPurpose"] = "\"none\"",
        ["rect"] = "\"box\"",
        ["origin"] = "\"box\"",
    };

    /// <summary>A node's fields as paths, objects opened one level per key and arrays kept whole. Each value is JSON, so the string <c>"1"</c> is not the number <c>1</c>.</summary>
    private static Dictionary<string, string> FieldsOf(JsonObject node)
    {
        var fields = new Dictionary<string, string>(StringComparer.Ordinal);

        void Open(JsonNode? value, string path)
        {
            if (value is JsonObject inner)
            {
                foreach (var (key, each) in inner)
                {
                    Open(each, $"{path}.{key}");
                }
            }
            else
            {
                fields[path] = Normalize.Stringify(value);
            }
        }

        foreach (var (key, value) in node)
        {
            Open(value, key);
        }

        return fields;
    }

    /// <summary>Each node with its depth: a tree node carries it, a raw node's follows from its <c>parent</c> index.</summary>
    private static List<Placed> Place(IReadOnlyList<JsonObject> nodes)
    {
        var placed = new List<Placed>();
        var open = new List<Placed?>();
        foreach (var entry in nodes)
        {
            var depth =
                entry["depth"] is System.Text.Json.Nodes.JsonValue stated && stated.TryGetValue<int>(out var given)
                    ? given
                : entry["parent"] is System.Text.Json.Nodes.JsonValue parent && parent.TryGetValue<int>(out var index)
                    ? (index == -1 ? 0 : (index < placed.Count ? placed[index].Depth : 0) + 1)
                : 1;
            var node = new Placed(
                entry,
                Normalize.LabelOf(entry),
                depth,
                depth >= 1 && depth - 1 < open.Count ? open[depth - 1]?.Label ?? "none" : "none"
            );
            if (open.Count > depth)
            {
                open.RemoveRange(depth, open.Count - depth);
            }

            while (open.Count < depth)
            {
                open.Add(null);
            }

            open.Add(node);
            placed.Add(node);
        }

        return placed;
    }

    /// <summary>Pairs the nodes two engines both list, by the longest run of equal depth and label in document order.</summary>
    private static (List<(Placed, Placed)> Pairs, List<Placed> OnlyReference, List<Placed> OnlyOther) Align(
        List<Placed> reference,
        List<Placed> other
    )
    {
        static bool Same(Placed a, Placed b) => a.Depth == b.Depth && a.Label == b.Label;
        var lengths = new int[reference.Count + 1, other.Count + 1];
        for (var i = reference.Count - 1; i >= 0; i--)
        {
            for (var j = other.Count - 1; j >= 0; j--)
            {
                lengths[i, j] = Same(reference[i], other[j])
                    ? lengths[i + 1, j + 1] + 1
                    : Math.Max(lengths[i + 1, j], lengths[i, j + 1]);
            }
        }

        var pairs = new List<(Placed, Placed)>();
        var onlyReference = new List<Placed>();
        var onlyOther = new List<Placed>();
        int a = 0,
            b = 0;
        while (a < reference.Count && b < other.Count)
        {
            if (Same(reference[a], other[b]))
            {
                pairs.Add((reference[a++], other[b++]));
            }
            else if (lengths[a + 1, b] >= lengths[a, b + 1])
            {
                onlyReference.Add(reference[a++]);
            }
            else
            {
                onlyOther.Add(other[b++]);
            }
        }

        onlyReference.AddRange(reference.Skip(a));
        onlyOther.AddRange(other.Skip(b));
        return (pairs, onlyReference, onlyOther);
    }

    /// <summary>A field's value as a line shows it: a string bare, unless the other side reads the same once bare (a string against a number).</summary>
    private static string Shown(string? value, string? against)
    {
        if (value is null)
        {
            return "absent";
        }

        static string Bare(string json) =>
            JsonNode.Parse(json) is System.Text.Json.Nodes.JsonValue parsed && parsed.TryGetValue<string>(out var text)
                ? text
                : json;
        return against is not null && Bare(value) == Bare(against) ? value : Bare(value);
    }

    /// <summary>What a node only one side has says, beyond its label: a change to its text, value, or states must change the difference it is listed as.</summary>
    private static string SaysOf(Placed node)
    {
        var fields = FieldsOf(node.Entry)
            .Where(field =>
                !Positional.Contains(field.Key)
                && field.Key is not ("role" or "name")
                && !Silent.Contains(field.Value)
                && !(SilentIn.TryGetValue(field.Key, out var silent) && silent == field.Value)
            )
            .Select(field => $"{field.Key}={field.Value}");
        return string.Join(' ', [$"under {node.Parent}", .. fields]);
    }

    private static void CompareNodes(
        string scope,
        IReadOnlyList<JsonObject> reference,
        IReadOnlyList<JsonObject> other,
        List<Difference> into
    )
    {
        var (pairs, onlyReference, onlyOther) = Align(Place(reference), Place(other));
        foreach (var node in onlyReference)
        {
            into.Add(new Difference(scope, "node", node.Label, node.Parent, SaysOf(node), "no node"));
        }

        foreach (var node in onlyOther)
        {
            into.Add(new Difference(scope, "node", node.Label, node.Parent, "no node", SaysOf(node)));
        }

        foreach (var (ours, theirs) in pairs)
        {
            var a = FieldsOf(ours.Entry);
            var b = FieldsOf(theirs.Entry);
            if (ours.Parent != theirs.Parent)
            {
                into.Add(new Difference(scope, "parent", ours.Label, ours.Parent, ours.Parent, theirs.Parent));
            }

            foreach (var field in a.Keys.Union(b.Keys))
            {
                a.TryGetValue(field, out var left);
                b.TryGetValue(field, out var right);
                if (Positional.Contains(field) || left == right)
                {
                    continue;
                }

                into.Add(new Difference(scope, field, ours.Label, ours.Parent, Shown(left, right), Shown(right, left)));
            }
        }
    }

    /// <summary>
    /// Every difference between <paramref name="other"/> and <paramref name="reference"/>. The tree is built from the raw nodes, so a raw
    /// difference shows in it again; a tree difference is left out when the raw nodes already differ on that field of that node (the node
    /// of that label under that parent), which leaves what the projection itself did differently. The two values are not matched: the
    /// reader and the projection write the same value differently (an unset state is <c>null</c> in one and absent in the other).
    /// </summary>
    public static List<Difference> Run(Semantics reference, Semantics other)
    {
        var raw = new List<Difference>();
        if (reference.Documents.Count != other.Documents.Count)
        {
            raw.Add(
                new Difference(
                    "raw",
                    "documents",
                    "page",
                    "none",
                    reference.Documents.Count.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    other.Documents.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)
                )
            );
        }

        for (var index = 0; index < Math.Max(reference.Documents.Count, other.Documents.Count); index++)
        {
            CompareNodes(
                "raw",
                index < reference.Documents.Count ? reference.Documents[index] : [],
                index < other.Documents.Count ? other.Documents[index] : [],
                raw
            );
        }

        static string SameNode(Difference difference) => $"{difference.Field}\n{difference.Node}\n{difference.Under}";
        // Counted, so two nodes of one label under one parent each need a raw difference of their own.
        // A tree node carries no link to its raw node, so which of the two a count stands for is not known.
        var known = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var difference in raw)
        {
            known[SameNode(difference)] = known.GetValueOrDefault(SameNode(difference)) + 1;
        }

        var tree = new List<Difference>();
        CompareNodes("tree", reference.Tree, other.Tree, tree);
        var projected = tree.Where(difference =>
        {
            var left = known.GetValueOrDefault(SameNode(difference));
            known[SameNode(difference)] = left - 1;
            return left <= 0;
        });
        return [.. raw, .. projected];
    }

    private sealed record Placed(JsonObject Entry, string Label, int Depth, string Parent);
}
