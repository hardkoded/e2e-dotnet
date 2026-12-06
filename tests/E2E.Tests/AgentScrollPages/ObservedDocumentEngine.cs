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
internal sealed class ObservedDocumentEngine(
    DocumentWorld world,
    object sync,
    Action beforeObserve,
    Func<string?>? listId = null
) : IEngine
{
    private readonly DocumentEngine _inner = new(world);

    public string Platform => _inner.Platform;

    public string Version => _inner.Version;

    public string? FixtureName => ((IEngine)_inner).FixtureName;

    public EngineCapabilities Capabilities => _inner.Capabilities;

    public async Task<IEngineSession> StartAsync(EngineStartOptions options, CancellationToken cancellationToken)
    {
        return new Session(
            sync,
            beforeObserve,
            listId,
            await _inner.StartAsync(options, cancellationToken).ConfigureAwait(false)
        );
    }

    private sealed class Session(object sync, Action beforeObserve, Func<string?>? listId, IEngineSession inner)
        : IEngineSession
    {
        private readonly Dictionary<string, string> _engineIds = new(StringComparer.Ordinal);

        public string Route => inner.Route;

        public Task OpenAsync(string url, CancellationToken cancellationToken) =>
            inner.OpenAsync(url, cancellationToken);

        public async Task<IReadOnlyList<SemanticNode>> LocateAsync(
            LocatorExpression expression,
            TimeSpan timeout,
            CancellationToken cancellationToken
        ) =>
            [
                .. E2E.LocatorResolver.Resolve(
                    await ObserveAsync(cancellationToken),
                    expression,
                    expression.IncludeHidden
                ),
            ];

        public Task<Observation> ObserveAsync(CancellationToken cancellationToken)
        {
            lock (sync)
            {
                beforeObserve();
                var observed = inner.ObserveAsync(cancellationToken);
                return listId?.Invoke() is { } shown ? Renumbered(observed, shown) : observed;
            }
        }

        public Task PerformAsync(SemanticNode node, LocatorAction action, CancellationToken cancellationToken) =>
            inner.PerformAsync(
                _engineIds.TryGetValue(node.Ref.Id, out var own)
                    ? node with
                    {
                        Ref = node.Ref with { Id = own },
                    }
                    : node,
                action,
                cancellationToken
            );

        private Task<Observation> Renumbered(Task<Observation> observed, string shown)
        {
            var seen = observed.Result;
            IReadOnlyList<SemanticNode> Show(IReadOnlyList<SemanticNode> nodes) =>
                [
                    .. nodes.Select(node =>
                    {
                        if (node.Role != "list")
                        {
                            return node with { Children = node.Children is null ? null : Show(node.Children) };
                        }

                        _engineIds[shown] = node.Ref.Id;
                        return node with { Ref = node.Ref with { Id = shown } };
                    }),
                ];
            return Task.FromResult(
                new Observation
                {
                    Route = seen.Route,
                    Location = seen.Location,
                    Tabs = seen.Tabs,
                    Roots = Show(seen.Roots),
                    Truncated = seen.Truncated,
                    KeyboardVisible = seen.KeyboardVisible,
                    Viewport = seen.Viewport,
                }
            );
        }

        public Task PressAsync(string key, CancellationToken cancellationToken) =>
            inner.PressAsync(key, cancellationToken);

        public Task SwipeAsync(ScrollDirection direction, CancellationToken cancellationToken) =>
            inner.SwipeAsync(direction, cancellationToken);

        public ValueTask DisposeAsync() => inner.DisposeAsync();
    }
}
