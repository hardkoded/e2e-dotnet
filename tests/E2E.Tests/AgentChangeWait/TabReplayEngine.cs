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
internal sealed class TabReplayEngine
{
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
            Perform = (reference, _, _) =>
            {
                Perform(reference.Id);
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
            Screens = new EngineScreens
            {
                List = _ => Task.FromResult(Screens()),
                Focus = (_, _) =>
                {
                    Activate();
                    return Task.CompletedTask;
                },
                Close = (_, _) => Task.CompletedTask,
            },
        };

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

    private void Perform(string nodeId)
    {
        lock (_gate)
        {
            if (nodeId == "save")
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
}
