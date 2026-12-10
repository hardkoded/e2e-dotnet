// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests;

/// <summary>
/// .NET-only test helper (#3088): a wrapping fake declares its changed hooks over the spec of the handle it wraps, as upstream's
/// <c>defineEngine({ ...inner, observe })</c> does, instead of restating every hook the inner engine declared.
/// </summary>
internal static class EngineHandleWrap
{
    /// <summary>The spec <paramref name="inner"/> was built from, hook for hook.</summary>
    public static EngineSpec SpecOf(EngineHandle inner) =>
        new()
        {
            Name = inner.Name,
            Version = inner.Version,
            SpiVersion = inner.SpiVersion,
            Platform = inner.Platform,
            Workers = inner.Workers,
            Observe = inner.Observe,
            ReadStyle = inner.ReadStyle,
            ViewportIntersection = inner.ViewportIntersection,
            Locate = inner.Locate,
            Perform = inner.Perform,
            Actions = inner.Actions,
            TapModifiers = inner.TapModifiers,
            SelectsDevice = inner.SelectsDevice,
            GrantsAllPermissions = inner.GrantsAllPermissions,
            LaunchArgumentValues = inner.LaunchArgumentValues,
            FileApps = inner.FileApps,
            FullPageScreenshots = inner.FullPageScreenshots,
            Isolation = inner.Isolation,
            PerformAt = inner.PerformAt,
            PointerActions = inner.PointerActions,
            Keyboard = inner.Keyboard,
            Screens = inner.Screens,
            Members = inner.Members,
            Sibling = inner.Sibling,
            Session = inner.Session,
            State = inner.State,
            Artifacts = inner.Artifacts,
            Secrets = inner.Secrets,
            ValidateApp = inner.ValidateApp,
            Prepare = inner.Prepare,
            Finish = inner.Finish,
            Doctor = inner.Doctor,
            Init = inner.Init,
            StartAttempt = inner.StartAttempt is null
                ? null
                : context =>
                {
                    BindStart(inner, context);
                    return inner.StartAttempt(context);
                },
            SettleAttempt = inner.SettleAttempt,
            EndAttempt = inner.EndAttempt,
            Dispose = inner.Dispose,
            Fixtures = inner.Fixtures,
        };

    /// <summary>
    /// Binds an adapter handle over an in-tree engine to its attempt's start, as the harness binds the handle it built itself, so the
    /// inner engine starts with the attempt's sinks and its refs keep the ids it minted. A handle that is not an adapter's is untouched.
    /// </summary>
    public static void BindStart(EngineHandle inner, EngineAttemptContext context)
    {
        EngineHandleAdapter.TryBindStart(
            inner,
            new EngineStartOptions
            {
                AttemptId = context.AttemptId,
                ArtifactsDir = context.ArtifactsDir,
                ResolveSecret = context.ResolveSecret,
                AppLog = context.AppLog,
                Navigation = context.Navigation,
                Environment = context.Environment,
            },
            screen: context.Screen is null ? null : observation => context.Screen(SnapshotOf(observation))
        );
    }

    /// <summary>The handle over <paramref name="inner"/> with <paramref name="modify"/> applied to its spec.</summary>
    public static EngineHandle Wrap(EngineHandle inner, Func<EngineSpec, EngineSpec> modify) =>
        EngineManifest.DefineEngine(modify(SpecOf(inner)));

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
