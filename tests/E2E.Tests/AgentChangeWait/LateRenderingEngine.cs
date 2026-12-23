// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.AgentChangeWait;

/// <summary>Upstream's <c>Field</c> of <c>agent-change-wait.test.ts</c>: the editor field the fake app shows.</summary>
internal sealed record Field(
    string Role = "textbox",
    bool Focused = false,
    bool? Expanded = null,
    bool Readonly = false
);

/// <summary>
/// Upstream's <c>app</c> and <c>FakeApp</c> of <c>agent-change-wait.test.ts</c>: an app with one text field and a Save button. <c>reacts</c> decides
/// whether the first action renders a "Saved" status <see cref="RenderDelay"/> after it returns; a tap on Save renders a "Done" status so a cached
/// replay can verify its end anchor. The editor reports <c>Expanded</c> and <c>Readonly</c> only when the field says so, which
/// <see cref="DocumentEngine"/> cannot do.
/// </summary>
internal sealed class LateRenderingEngine : IEngine
{
    public string AppIdentity(EngineAppDeclaration app, string projectRoot) => "test-app";

    /// <summary>How long after an action the fake app renders its effect: well inside the change wait, well past a held-still look.</summary>
    public static readonly TimeSpan RenderDelay = TimeSpan.FromMilliseconds(400);

    /// <summary>The route the fake app reports and the trace records (upstream's <c>EDITOR_URL</c>).</summary>
    public const string EditorRoute = "/editor";

    private readonly Func<LocatorAction, bool> _reacts;
    private readonly SemanticNode _editor;
    private readonly object _gate = new();
    private long? _renderedAt;
    private bool _savedObserved;
    private bool _done;
    private long? _firstEndedAt;
    private long _followUpDelayMs;
    private bool _savedBeforeFollowUp;

    public LateRenderingEngine(Field field, Func<LocatorAction, bool> reacts)
    {
        _reacts = reacts;
        _editor = new SemanticNode(
            new NodeRef("editor", ""),
            Role: field.Role,
            Text: "release approved",
            States: new SemanticNodeStates(
                Focused: field.Focused ? true : null,
                Expanded: field.Expanded,
                Readonly: field.Readonly ? true : null
            )
        );
    }

    /// <summary>Milliseconds between the first action returning and the second action starting (upstream's <c>betweenMs</c>).</summary>
    public long BetweenMs
    {
        get
        {
            lock (_gate)
            {
                return _followUpDelayMs;
            }
        }
    }

    /// <summary>Whether the delayed "Saved" status had already been observed when the second action started (upstream's <c>sawSavedBeforeFollowUp</c>).</summary>
    public bool SawSavedBeforeFollowUp
    {
        get
        {
            lock (_gate)
            {
                return _savedBeforeFollowUp;
            }
        }
    }

    public string Platform => "custom";

    public string Version => "1";

    public string Name => "fake";

    public EngineCapabilities Capabilities => EngineCapabilities.Observation | EngineCapabilities.Actions;

    public Task<IEngineSession> StartAsync(EngineStartOptions options, CancellationToken cancellationToken) =>
        Task.FromResult<IEngineSession>(new Session(this));

    private static long Now => Environment.TickCount64;

    private Observation Observe()
    {
        lock (_gate)
        {
            List<SemanticNode> nodes =
            [
                _editor,
                new SemanticNode(new NodeRef("save", ""), Role: "button", Name: "Save"),
            ];
            if (_renderedAt is { } at && Now >= at)
            {
                _savedObserved = true;
                nodes.Add(new SemanticNode(new NodeRef("status", ""), Role: "status", Text: "Saved"));
            }

            if (_done)
            {
                nodes.Add(new SemanticNode(new NodeRef("done", ""), Role: "status", Text: "Done"));
            }

            return new Observation { Route = EditorRoute, Roots = nodes };
        }
    }

    private void Perform(SemanticNode node, LocatorAction action)
    {
        lock (_gate)
        {
            if (_firstEndedAt is { } ended && node.Ref.Id == "save" && action is LocatorAction.Tap)
            {
                _followUpDelayMs = Now - ended;
                _savedBeforeFollowUp = _savedObserved;
                _done = true;
                return;
            }

            if (_reacts(action))
            {
                _renderedAt = Now + (long)RenderDelay.TotalMilliseconds;
            }

            _firstEndedAt = Now;
        }
    }

    private sealed class Session(LateRenderingEngine owner) : IEngineSession
    {
        public string Route => EditorRoute;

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
            owner.Perform(node, action);
            return Task.CompletedTask;
        }

        public Task PressAsync(string key, CancellationToken cancellationToken) =>
            PerformAsync(owner._editor, new LocatorAction.Press(key), cancellationToken);

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}

/// <summary>Upstream's <c>cachedTrace</c> of <c>agent-change-wait.test.ts</c>: a read-only cache that always serves the entry as a hit.</summary>
internal sealed class ServedTraceCache(CacheEntry entry) : IStepCache
{
    public bool Writable => false;

    public CacheLookup Read(string key) => new() { Entry = entry };

    public int? Write(string key, CacheEntry entry) => null;

    public void Delete(string key) { }
}
