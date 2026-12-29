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
internal sealed class KeyboardDismissalEngine(bool? initial, IReadOnlyList<bool?>? reports = null)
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

    /// <summary>The engine whose handle drives this app.</summary>
    public Engine<object> Engine => TestEngines.Of("fake", Open, "custom", appIdentity: (_, _) => "fake");

    private EngineSessionHandle Open() =>
        new()
        {
            Observe = (_, _) => Task.FromResult(EngineHandleWrap.SnapshotOf(Observe())),
            Locate = (expression, _) =>
                Task.FromResult<IReadOnlyList<SemanticNode>>([
                    .. E2E.LocatorResolver.Resolve(Observe(), expression, expression.IncludeHidden),
                ]),
            Perform = (_, _, _) => Task.CompletedTask,
            Actions = new EngineActions
            {
                Kinds =
                [
                    .. EngineActionKinds.Locator.Where(kind =>
                        kind is not ("swipe" or "scrollIntoView" or "setInputFiles")
                    ),
                ],
            },
            PerformAt = (point, _, _) =>
            {
                TapAt(point.Y);
                return Task.CompletedTask;
            },
            PointerActions = new EnginePointerActions { Kinds = ["tap"] },
            Navigate = (_, _) => Task.CompletedTask,
            Keyboard = new EngineKeyboard
            {
                Dismiss = _ =>
                {
                    Dismiss();
                    return Task.CompletedTask;
                },
                Type = (_, _) => Task.CompletedTask,
                Press = (_, _) => Task.CompletedTask,
            },
        };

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
}
