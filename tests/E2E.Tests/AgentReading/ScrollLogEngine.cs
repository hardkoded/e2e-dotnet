// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.AgentReading;

/// <summary>A document engine that logs every scroll into view, and counts every viewport swipe and every list swipe.</summary>
internal sealed class ScrollLogEngine
{
    private readonly NodeTable _nodes = new();

    public ScrollLogEngine(DocumentWorld world)
    {
        var inner = E2E.Engine.DocumentEngine.Create(world);
        Engine = EngineDefinitionWrap.Wrap(inner, handle =>
        {
            var observe = handle.Observe!;
            var locate = handle.Locate!;
            var perform = handle.Perform!;
            return handle with
            {
                Observe = async (options, call) =>
                {
                    var snapshot = await observe(options, call).ConfigureAwait(false);
                    _nodes.Remember(snapshot);
                    return snapshot;
                },
                Locate = async (expression, call) =>
                {
                    var nodes = await locate(expression, call).ConfigureAwait(false);
                    _nodes.RememberLocated(nodes);
                    return nodes;
                },
                Perform = (nodeRef, action, call) =>
                {
                    switch (action)
                    {
                        case LocatorAction.ScrollIntoView:
                            var node = _nodes.Find(nodeRef);
                            ScrolledIntoView.Add(node?.Name ?? node?.Text);
                            break;
                        case LocatorAction.Swipe:
                            if (nodeRef.Id == _nodes.RootId)
                            {
                                ViewportSwipes++;
                            }
                            else
                            {
                                ListSwipes++;
                            }

                            break;
                    }

                    return perform(nodeRef, action, call);
                },
            };
        });
    }

    /// <summary>The engine, over the document engine's.</summary>
    public Engine<object> Engine { get; }

    /// <summary>The name, or the text of a node with no name, of each node brought into view.</summary>
    public List<string?> ScrolledIntoView { get; } = [];

    public int ViewportSwipes { get; private set; }

    public int ListSwipes { get; private set; }
}
