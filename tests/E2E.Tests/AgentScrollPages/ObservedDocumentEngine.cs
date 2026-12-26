// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.AgentScrollPages;

/// <summary>
/// A document engine that runs a callback before every observation it answers, as upstream's fake engine's <c>observe</c> hook
/// does. The callback and the read take <c>sync</c> together, since the scene is turned by timers on other threads. <c>listId</c>, when
/// it gives an id, is the id the observation shows the list under (the document engine numbers its nodes by place, where a device may
/// number them anew on every screen); an action on that id is carried out on the list.
/// </summary>
internal sealed class ObservedDocumentEngine
{
    private readonly Dictionary<string, string> _engineIds = new(StringComparer.Ordinal);

    public ObservedDocumentEngine(DocumentWorld world, object sync, Action beforeObserve, Func<string?>? listId = null)
    {
        var inner = E2E.Engine.DocumentEngine.Create(world);

        SemanticNode Renumbered(SemanticNode node, string shown)
        {
            if (node.Role == "list")
            {
                _engineIds[shown] = node.Ref.Id;
                return node with { Ref = node.Ref with { Id = shown } };
            }

            return node with
            {
                Children = node.Children is null ? null : [.. node.Children.Select(child => Renumbered(child, shown))],
            };
        }

        Engine = EngineDefinitionWrap.Wrap(inner, handle =>
        {
            var observe = handle.Observe!;
            var locate = handle.Locate!;
            var perform = handle.Perform!;
            return handle with
            {
                Observe = (options, call) =>
                {
                    lock (sync)
                    {
                        beforeObserve();
                        var snapshot = observe(options, call).GetAwaiter().GetResult();
                        return Task.FromResult(
                            listId?.Invoke() is { } shown
                                ? snapshot with
                                {
                                    Root = Renumbered(snapshot.Root, shown),
                                }
                                : snapshot
                        );
                    }
                },
                Locate = (expression, call) =>
                {
                    lock (sync)
                    {
                        beforeObserve();
                        var nodes = locate(expression, call).GetAwaiter().GetResult();
                        IReadOnlyList<SemanticNode> shownNodes = listId?.Invoke() is { } shown
                            ? [.. nodes.Select(node => Renumbered(node, shown))]
                            : nodes;
                        return Task.FromResult(shownNodes);
                    }
                },
                Perform = (nodeRef, action, call) =>
                    perform(
                        _engineIds.TryGetValue(nodeRef.Id, out var own) ? nodeRef with { Id = own } : nodeRef,
                        action,
                        call
                    ),
            };
        });
    }

    /// <summary>The engine, over the document engine's.</summary>
    public Engine<object> Engine { get; }
}
