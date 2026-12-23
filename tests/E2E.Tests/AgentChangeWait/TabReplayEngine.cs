// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.AgentChangeWait;

/// <summary>
/// Upstream's inline fake of <c>tabReplay</c> in <c>agent-change-wait.test.ts</c>: the same Save button exists on every tab, and only
/// the active tab tells them apart. Switching tabs sets <c>switched</c>, which starts counting the observations after the switch; a
/// delayed "Saved" status renders once the wait reaches six captures. <see cref="Captures"/> is how many observations the wait took after
/// the switch, before the Save button ended the flow.
/// </summary>
internal sealed class TabReplayEngine : IEngine
{
    public string AppIdentity(EngineAppDeclaration app, string projectRoot) => "test-app";

    private const int DefaultTabs = 3;

    private readonly int? _initial;
    private readonly IReadOnlyList<int?> _observed;
    private readonly bool _popup;
    private readonly IReadOnlyList<int>? _counts;
    private readonly bool _loading;
    private readonly object _gate = new();
    private bool _switched;
    private bool _done;
    private int _captures;

    public TabReplayEngine(
        int? initial,
        IReadOnlyList<int?> observed,
        bool popup = false,
        IReadOnlyList<int>? counts = null,
        bool loading = false
    )
    {
        _initial = initial;
        _observed = observed;
        _popup = popup;
        _counts = counts;
        _loading = loading;
    }

    /// <summary>How many observations were taken after the tab switch, before the Save button ended the flow.</summary>
    public int Captures
    {
        get
        {
            lock (_gate)
            {
                return _captures;
            }
        }
    }

    public string Platform => "custom";

    public string Version => "1";

    public string Name => "fake";

    public EngineCapabilities Capabilities =>
        EngineCapabilities.Observation | EngineCapabilities.Actions | EngineCapabilities.SwitchTab;

    bool IEngine.AddressesScreens => true;

    public Task<IEngineSession> StartAsync(EngineStartOptions options, CancellationToken cancellationToken) =>
        Task.FromResult<IEngineSession>(new Session(this));

    private int TabCount =>
        _counts is not null && _captures - 1 >= 0 && _captures - 1 < _counts.Count
            ? _counts[_captures - 1]
            : DefaultTabs;

    private Observation Observe()
    {
        lock (_gate)
        {
            if (_switched && !_done)
            {
                _captures += 1;
            }

            // A delayed render ends the wait in the controls even if focus never arrives.
            var active = _switched ? _observed[Math.Min(_captures, _observed.Count) - 1] : _initial;
            var count = TabCount;
            List<SemanticNode> nodes = [new SemanticNode(new NodeRef("save", ""), Role: "button", Name: "Save")];
            if (_popup)
            {
                nodes.Add(new SemanticNode(new NodeRef("open", ""), Role: "button", Name: "Open"));
            }

            if (_loading && _switched && _captures <= 2)
            {
                return new Observation
                {
                    Route = LateRenderingEngine.EditorRoute,
                    Roots = [new SemanticNode(new NodeRef("doc", ""), Role: "document")],
                    Tabs = new EngineTabs(count, 1),
                };
            }

            if (_captures >= 6)
            {
                nodes.Add(new SemanticNode(new NodeRef("saved", ""), Role: "status", Text: "Saved"));
            }

            if (_done)
            {
                nodes.Add(new SemanticNode(new NodeRef("done", ""), Role: "status", Text: "Done"));
            }

            return new Observation
            {
                Route = LateRenderingEngine.EditorRoute,
                Roots = nodes,
                Tabs = active is { } activeTab ? new EngineTabs(count, activeTab) : null,
            };
        }
    }

    private void Perform(SemanticNode node)
    {
        lock (_gate)
        {
            if (node.Ref.Id == "save")
            {
                _done = true;
            }
        }
    }

    private void Activate()
    {
        lock (_gate)
        {
            _switched = true;
        }
    }

    private static IReadOnlyList<EngineScreen> Screens() =>
        [.. new[] { "one", "two", "three" }.Select((id, index) => new EngineScreen(id, id, index == 0, index == 0))];

    private sealed class Session(TabReplayEngine owner) : IEngineSession
    {
        public string Route => LateRenderingEngine.EditorRoute;

        public Task OpenAsync(string url, CancellationToken cancellationToken) => Task.CompletedTask;

        public async Task<IReadOnlyList<SemanticNode>> LocateAsync(
            LocatorExpression expression,
            TimeSpan timeout,
            CancellationToken cancellationToken
        ) =>
            [
                .. E2E.LocatorResolver.Resolve(
                    await ObserveAsync(cancellationToken).ConfigureAwait(false),
                    expression,
                    expression.IncludeHidden
                ),
            ];

        public Task<Observation> ObserveAsync(CancellationToken cancellationToken) => Task.FromResult(owner.Observe());

        public Task PerformAsync(SemanticNode node, LocatorAction action, CancellationToken cancellationToken)
        {
            owner.Perform(node);
            return Task.CompletedTask;
        }

        public Task PressAsync(string key, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<IReadOnlyList<EngineScreen>> ScreensAsync(
            OperationContext context,
            CancellationToken cancellationToken
        ) => Task.FromResult(Screens());

        public Task ActivateScreenAsync(string id, OperationContext context, CancellationToken cancellationToken)
        {
            owner.Activate();
            return Task.CompletedTask;
        }

        public Task CloseScreenAsync(string id, OperationContext context, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
