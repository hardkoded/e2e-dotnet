// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests;

/// <summary>
/// .NET-only test helper (#3088): maps an <see cref="Observation"/> to the snapshot a handle's <c>observe</c> answers with,
/// keeping each node's own ref id.
/// </summary>
internal static class EngineHandleWrap
{
    /// <summary>The snapshot of an observation whose nodes keep the ids they were minted with, as a handle's <c>observe</c> answers.</summary>
    public static EngineSnapshot SnapshotOf(Observation observation) =>
        EngineHandleAdapter.ToSnapshot(observation, node => node.Ref.Id);
}

/// <summary>
/// .NET-only test helper (#3088): the newest nodes a wrapping fake saw, by ref id, so a hook that takes a <see cref="NodeRef"/> reaches the
/// node it names, as an <see cref="IEngineSession"/> handed the node itself did.
/// </summary>
internal sealed class NodeTable
{
    private readonly object _gate = new();
    private readonly Dictionary<string, SemanticNode> _nodes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SemanticNode> _located = new(StringComparer.Ordinal);

    /// <summary>The root ref id of the newest snapshot remembered, or null before one.</summary>
    public string? RootId { get; private set; }

    public void Remember(EngineSnapshot snapshot)
    {
        lock (_gate)
        {
            RootId = snapshot.Root.Ref.Id;
            Remember(snapshot.Root);
        }
    }

    public void Remember(SemanticNode node)
    {
        lock (_gate)
        {
            RememberLocked(node);
        }
    }

    public void Remember(IEnumerable<SemanticNode> nodes)
    {
        lock (_gate)
        {
            foreach (var node in nodes)
            {
                RememberLocked(node);
            }
        }
    }

    /// <summary>
    /// Remembers a resolution's nodes as the located ones, superseding the resolution before it: a located ref stays resolvable to its
    /// node until the next resolution, whatever a later observation lists under the same id.
    /// </summary>
    public void RememberLocated(IEnumerable<SemanticNode> nodes)
    {
        lock (_gate)
        {
            _located.Clear();
            foreach (var node in nodes)
            {
                RememberLocatedLocked(node);
            }
        }
    }

    /// <summary>
    /// The node <paramref name="reference"/> names: the located node under its located revision, else the newest node minted under its id,
    /// or null when no observation or resolution listed it.
    /// </summary>
    public SemanticNode? Find(NodeRef reference)
    {
        lock (_gate)
        {
            if (reference.Revision.StartsWith('l') && _located.TryGetValue(reference.Id, out var located))
            {
                return located;
            }

            return _nodes.GetValueOrDefault(reference.Id);
        }
    }

    private void RememberLocatedLocked(SemanticNode node)
    {
        _located[node.Ref.Id] = node;
        RememberLocked(node);
    }

    private void RememberLocked(SemanticNode node)
    {
        _nodes[node.Ref.Id] = node;
        if (node.Children is { } children)
        {
            foreach (var child in children)
            {
                RememberLocked(child);
            }
        }
    }
}
