// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Serialization;

namespace E2E.Electron;

/// <summary>A <c>DOMSnapshot</c> rare-string table: <c>Value[i]</c> is the string index for node <c>Index[i]</c>. Upstream's <c>RareStrings</c>.</summary>
internal sealed record RareStrings(
    [property: JsonPropertyName("index")] IReadOnlyList<int> Index,
    [property: JsonPropertyName("value")] IReadOnlyList<int> Value
);

/// <summary>The node tables of one <c>DOMSnapshot.captureSnapshot</c> document the engine reads. The <c>nodes</c> of upstream's <c>SnapshotDocument</c>.</summary>
internal sealed record SnapshotNodes
{
    [JsonPropertyName("nodeName")]
    public IReadOnlyList<int>? NodeName { get; init; }

    [JsonPropertyName("attributes")]
    public IReadOnlyList<IReadOnlyList<int>>? Attributes { get; init; }

    [JsonPropertyName("parentIndex")]
    public IReadOnlyList<int>? ParentIndex { get; init; }

    /// <summary>For every node inside a shadow root, that root's type: <c>open</c>, <c>closed</c>, or <c>user-agent</c>.</summary>
    [JsonPropertyName("shadowRootType")]
    public RareStrings? ShadowRootType { get; init; }
}

/// <summary>The node indexes of one document's layout tree. The <c>layout</c> of upstream's <c>SnapshotDocument</c>.</summary>
internal sealed record SnapshotLayout
{
    [JsonPropertyName("nodeIndex")]
    public required IReadOnlyList<int> NodeIndex { get; init; }
}

/// <summary>The fields of one <c>DOMSnapshot.captureSnapshot</c> document the engine reads. Upstream's <c>SnapshotDocument</c>.</summary>
internal sealed record SnapshotDocument
{
    [JsonPropertyName("nodes")]
    public required SnapshotNodes Nodes { get; init; }

    [JsonPropertyName("layout")]
    public required SnapshotLayout Layout { get; init; }
}

/// <summary>
/// The constants of upstream's <c>snapshot.ts</c>. .NET-only holder name: C# has no free functions.
/// </summary>
internal static class Snapshot
{
    /// <summary>Elements a screenshot paints over besides a secure field's value: the nested documents the engine does not read. Upstream's <c>MASKED_TAGS</c>.</summary>
    public static readonly IReadOnlyList<string> MaskedTags = ["IFRAME", "FRAME", "WEBVIEW", "EMBED", "OBJECT"];
}

/// <summary>
/// One <c>DOMSnapshot.captureSnapshot</c> document, read for the one question only the DevTools protocol answers: what a closed shadow
/// root holds that a screenshot must paint over. Pure: the capture reads the snapshot, this answers from it. Upstream's <c>DomSnapshot</c>.
/// </summary>
internal sealed class DomSnapshot
{
    private readonly IReadOnlyList<string> _strings;
    private readonly IReadOnlyList<int> _names;
    private readonly IReadOnlyList<int> _parents;
    private readonly IReadOnlyList<IReadOnlyList<int>> _attributePairs;
    private readonly HashSet<int> _closedShadow;
    private readonly HashSet<int> _rendered;

    /// <summary>Indexes the document.</summary>
    public DomSnapshot(SnapshotDocument document, IReadOnlyList<string> strings)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(strings);
        var nodes = document.Nodes;
        _strings = strings;
        _names = nodes.NodeName ?? [];
        _parents = nodes.ParentIndex ?? [];
        _attributePairs = nodes.Attributes ?? [];
        _rendered = [.. document.Layout.NodeIndex];
        var types = nodes.ShadowRootType;
        _closedShadow = [];
        if (types is not null)
        {
            for (var at = 0; at < types.Index.Count; at++)
            {
                if (Str(types.Value[at]) == "closed")
                {
                    _closedShadow.Add(types.Index[at]);
                }
            }
        }
    }

    /// <summary>
    /// How many rendered elements a screenshot must paint over and a selector cannot reach: password inputs and nested documents inside a
    /// closed shadow root, at any depth. The snapshot enters every shadow root, whoever attached it and whenever. Every other such element
    /// in the document, open shadow roots included, a selector mask covers. Upstream's <c>unmaskableCount</c>.
    /// </summary>
    public int UnmaskableCount()
    {
        if (_closedShadow.Count == 0)
        {
            return 0;
        }

        var count = 0;
        for (var index = 0; index < _names.Count; index++)
        {
            if (!_rendered.Contains(index))
            {
                continue;
            }

            var name = Str(_names[index]) ?? "";
            if (!IsPassword(name, index) && !Snapshot.MaskedTags.Contains(name))
            {
                continue;
            }

            for (var at = index; at >= 0; at = (uint)at < (uint)_parents.Count ? _parents[at] : -1)
            {
                if (_closedShadow.Contains(at))
                {
                    count++;
                    break;
                }
            }
        }

        return count;
    }

    private string? Str(int index) => (uint)index < (uint)_strings.Count ? _strings[index] : null;

    private bool IsPassword(string name, int index)
    {
        if (name != "INPUT")
        {
            return false;
        }

        var pairs = (uint)index < (uint)_attributePairs.Count ? _attributePairs[index] : [];
        for (var at = 0; at + 1 < pairs.Count; at += 2)
        {
            if (string.Equals(Str(pairs[at]), "type", StringComparison.OrdinalIgnoreCase))
            {
                return string.Equals(Str(pairs[at + 1]), "password", StringComparison.OrdinalIgnoreCase);
            }
        }

        return false;
    }
}
