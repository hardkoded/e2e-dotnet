// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.AgentChangeWait;

/// <summary>
/// Upstream's inline fake of <c>dismissAndTap</c> in <c>agent-change-wait.test.ts</c>: a Save button that drops from y=300 to
/// y=600 once the keyboard is no longer visible or unknown, and stays hidden or follows the scripted reports after the keyboard
/// is dismissed. <see cref="Captures"/> counts the observations taken after dismissal, before the tap lands; <see cref="TappedY"/>
/// is where the tap at the Save button landed.
/// </summary>
internal sealed class KeyboardDismissalEngine(bool? initial, IReadOnlyList<bool?>? reports = null) : IEngine
{
    private const long RenderDelayMs = 400;

    private readonly IReadOnlyList<bool?> _reports = reports ?? [];
    private readonly object _gate = new();
    private bool _dismissed;
    private long _loweredAt;
    private double? _tappedY;
    private int _captures;

    /// <summary>How many observations were taken after the keyboard dismissal, before the tap landed.</summary>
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

    /// <summary>The y coordinate the tap landed at; null until the tap ran.</summary>
    public double? TappedY
    {
        get
        {
            lock (_gate)
            {
                return _tappedY;
            }
        }
    }

    public string Platform => "custom";

    public string Version => "1";

    public string Name => "fake";

    public EngineCapabilities Capabilities =>
        EngineCapabilities.Observation | EngineCapabilities.Actions | EngineCapabilities.Keyboard;

    public IReadOnlyCollection<string> PointerActionKinds => ["tap"];

    public bool CanDismissKeyboard => true;

    public string AppIdentity(EngineAppDeclaration app, string projectRoot) => "fake";

    public Task<IEngineSession> StartAsync(EngineStartOptions options, CancellationToken cancellationToken) =>
        Task.FromResult<IEngineSession>(new Session(this));

    private Observation Observe()
    {
        lock (_gate)
        {
            var after = _captures < _reports.Count ? _reports[_captures] : false;
            var visible = _dismissed ? after : initial;
            if (_dismissed && _tappedY is null)
            {
                _captures += 1;
            }

            var now = Environment.TickCount64;
            if (visible != false)
            {
                _loweredAt = now + RenderDelayMs;
            }

            var y = now < _loweredAt ? 300.0 : 600.0;
            List<SemanticNode> nodes =
            [
                new SemanticNode(
                    new NodeRef("save", ""),
                    Role: "button",
                    Name: "Save",
                    Rect: new BoundingBox(0, y, 100, 40)
                ),
            ];
            if (_tappedY is not null)
            {
                nodes.Add(new SemanticNode(new NodeRef("done", ""), Role: "status", Text: "Done"));
            }

            return new Observation
            {
                Route = LateRenderingEngine.EditorRoute,
                Roots = nodes,
                Viewport = new TraceViewport(1280, 720),
                KeyboardVisible = visible,
            };
        }
    }

    private void Dismiss()
    {
        lock (_gate)
        {
            _dismissed = true;
        }
    }

    private void TapAt(double y)
    {
        lock (_gate)
        {
            _tappedY = y;
        }
    }

    private sealed class Session(KeyboardDismissalEngine owner) : IEngineSession
    {
        public string Route => LateRenderingEngine.EditorRoute;

        public IReadOnlyCollection<string> PointerActionKinds => ["tap"];

        public bool CanDismissKeyboard => true;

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

        public Task PerformAsync(SemanticNode node, LocatorAction action, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task PerformAtAsync(Point point, PointerAction action, CancellationToken cancellationToken)
        {
            owner.TapAt(point.Y);
            return Task.CompletedTask;
        }

        public Task PressAsync(string key, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task TypeTextAsync(string text, bool replace, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task DismissKeyboardAsync(CancellationToken cancellationToken)
        {
            owner.Dismiss();
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
