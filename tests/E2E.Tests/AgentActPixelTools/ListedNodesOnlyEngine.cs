// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.AgentActPixelTools;

/// <summary>
/// The engine of upstream's "node-taps-only" and "node-drags-only" fixtures: a fixed screen of listed nodes, one declared action
/// kind, and no pointer, so a point can only reach a node by its id. What the engine performed is read from <see cref="Performed"/>.
/// </summary>
internal sealed class ListedNodesOnlyEngine(string actionKind, SemanticNode[] roots)
{
    public List<string> Performed { get; } = [];

    /// <summary>The handle of this engine.</summary>
    public EngineHandle Handle =>
        EngineManifest.DefineEngine(
            new EngineSpec
            {
                Name = "fixture",
                Version = "1",
                SpiVersion = EngineManifest.SpiVersion,
                Platform = "fixture",
                Observe = (context, options) =>
                    Task.FromResult(
                        EngineHandleWrap.SnapshotOf(
                            new Observation
                            {
                                Route = "/",
                                Roots = [.. roots],
                                Viewport = new TraceViewport(1280, 720),
                            }
                        )
                    ),
                Locate = (expression, context) =>
                    Task.FromResult(
                        E2E.LocatorResolver.Resolve(
                            new Observation { Route = "/", Roots = [.. roots] },
                            expression,
                            expression.IncludeHidden
                        )
                    ),
                Perform = (nodeRef, action, context) =>
                {
                    Performed.Add(
                        action is LocatorAction.DragTo drag ? $"{nodeRef.Id} onto {drag.Target.Id}" : nodeRef.Id
                    );
                    return Task.CompletedTask;
                },
                Actions = [actionKind],
                Session = new EngineSessionSpec { Open = (url, context) => Task.CompletedTask },
            }
        );
}
