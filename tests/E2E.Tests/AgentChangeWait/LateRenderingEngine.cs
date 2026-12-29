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
internal sealed class LateRenderingEngine
{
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

    /// <summary>The engine whose handle drives this app.</summary>
    public Engine<object> Engine => TestEngines.Of("fake", Open, "custom");

    private EngineSessionHandle Open() =>
        new()
        {
            Observe = (_, _) => Task.FromResult(EngineHandleWrap.SnapshotOf(Observe())),
            Locate = (expression, _) =>
                Task.FromResult<IReadOnlyList<SemanticNode>>([
                    .. E2E.LocatorResolver.Resolve(Observe(), expression, expression.IncludeHidden),
                ]),
            Perform = (reference, action, _) =>
            {
                Perform(reference.Id, action);
                return Task.CompletedTask;
            },
            Actions = new EngineActions
            {
                Kinds =
                [
                    .. EngineActionKinds.Locator.Where(kind =>
                        kind is not ("swipe" or "scrollIntoView" or "setInputFiles")
                    ),
                ],
            },
            Navigate = (_, _) => Task.CompletedTask,
        };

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

    private void Perform(string nodeId, LocatorAction action)
    {
        lock (_gate)
        {
            if (_firstEndedAt is { } ended && nodeId == "save" && action is LocatorAction.Tap)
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
}

/// <summary>Upstream's <c>cachedTrace</c> of <c>agent-change-wait.test.ts</c>: a read-only cache that always serves the entry as a hit.</summary>
internal sealed class ServedTraceCache(CacheEntry entry) : IStepCache
{
    public bool Writable => false;

    public CacheLookup Read(string key) => new() { Entry = entry };

    public int? Write(string key, CacheEntry entry) => null;

    public void Delete(string key) { }
}
