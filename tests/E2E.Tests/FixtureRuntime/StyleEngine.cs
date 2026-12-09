// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.FixtureRuntime;

/// <summary>
/// The fake engine of upstream's style-read tests (<c>defineEngine({ name: 'fake', observe, readStyle })</c>): one observation of the nodes
/// <see cref="Nodes"/> lists, and a <see cref="ReadStyle"/> that, when set, declares the computed-style capability.
/// </summary>
internal sealed class StyleEngine
{
    private int _generation;
    private readonly NodeTable _nodes = new();
    private EngineHandle? _handle;

    // Built on first use: the initializer that sets <see cref="ReadStyle"/> runs after the constructor.
    public EngineHandle Handle =>
        _handle ??= EngineManifest.DefineEngine(
            new EngineSpec
            {
                Name = "style",
                Version = "1",
                SpiVersion = EngineManifest.SpiVersion,
                Platform = "style",
                Observe = (context, options) =>
                {
                    var observation = Observed();
                    _nodes.Remember(EngineHandleWrap.SnapshotOf(observation));
                    return Task.FromResult(EngineHandleWrap.SnapshotOf(observation));
                },
                Locate = async (expression, context) =>
                {
                    var observation = Observed();
                    var resolved = E2E.LocatorResolver.Resolve(observation, expression, expression.IncludeHidden);
                    _nodes.RememberLocated(resolved);
                    return resolved;
                },
                Perform = (nodeRef, action, context) => throw new NotSupportedException(),
                Actions =
                [
                    .. EngineActionKinds.Locator.Where(kind =>
                        kind is not ("swipe" or "scrollIntoView" or "setInputFiles")
                    ),
                ],
                ReadStyle = ReadStyle is null
                    ? null
                    : (nodeRef, properties, context) =>
                        ReadStyle(
                            _nodes.Find(nodeRef)
                                ?? throw new EngineException(
                                    "NODE_STALE",
                                    $"node {nodeRef.Id} is not in the current observation."
                                ),
                            properties,
                            context
                        ),
                Session = new EngineSessionSpec { Open = (url, context) => Task.CompletedTask },
            }
        );

    /// <summary>The nodes the next observation lists, by its generation (1 for the first).</summary>
    public Func<int, IReadOnlyList<SemanticNode>> Nodes { get; init; } =
        _ => [new SemanticNode(new NodeRef("message", ""), Role: "status", Text: "Error")];

    /// <summary>Upstream's <c>readStyle</c>; null for an engine without the capability.</summary>
    public Func<
        SemanticNode,
        IReadOnlyList<string>,
        OperationContext,
        Task<IReadOnlyDictionary<string, string>>
    >? ReadStyle { get; init; }

    private Observation Observed() => new() { Route = "/", Roots = [.. Nodes(Interlocked.Increment(ref _generation))] };
}
