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
        var inner = E2E.Engine.EngineHandleAdapter.ToHandle(new DocumentEngine(world));
        Handle = EngineHandleWrap.Wrap(inner, spec => spec with { Observe = async (context, options) =>
                {
                    var snapshot = await inner.Observe!(context, options).ConfigureAwait(false);
                    _nodes.Remember(snapshot);
                    return snapshot;
                }, Locate = async (expression, context) =>
                {
                    var nodes = await inner.Locate!(expression, context).ConfigureAwait(false);
                    _nodes.RememberLocated(nodes);
                    return nodes;
                }, Perform = (nodeRef, action, context) =>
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

                    return inner.Perform!(nodeRef, action, context);
                } });
    }

    /// <summary>The handle of this engine, over the document engine's.</summary>
    public EngineHandle Handle { get; }

    /// <summary>The name, or the text of a node with no name, of each node brought into view.</summary>
    public List<string?> ScrolledIntoView { get; } = [];

    public int ViewportSwipes { get; private set; }

    public int ListSwipes { get; private set; }
}
