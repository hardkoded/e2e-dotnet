// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.ScreenPinning;

/// <summary>
/// In-memory tabs or windows for the fake engine's <c>screens</c> capability (upstream's <c>createFakeScreens</c>, <c>tests/helpers/fake-screens.ts</c>):
/// one screen titled <c>Main</c> to start with, others as the test opens them the way an app would, through <see cref="Add"/>. Each has content of its
/// own, which the fake engine reads and acts on for the screen a call names (<see cref="Resolve"/>).
/// </summary>
internal sealed class FakeScreens
{
    private readonly bool _opens;
    private readonly Action<string, EngineCall, string?> _record;
    private readonly List<(string Id, string Title)> _open = [("screen-1", "Main")];
    private readonly object _gate = new();
    private string _first = "screen-1";
    private string _active = "screen-1";
    private int _minted = 1;
    private Func<IReadOnlyList<EngineScreen>, IReadOnlyList<EngineScreen>> _answer = listed => listed;

    /// <summary>The first screen of the fake is the one the harness names <see cref="OperationContext.FirstScreen"/>; <paramref name="record"/> is told every call with the operation it arrived with.</summary>
    public FakeScreens(bool opens, Action<string, EngineCall, string?> record)
    {
        _opens = opens;
        _record = record;
    }

    /// <summary>The <c>screens</c> member the engine declares.</summary>
    public EngineScreens Hooks(string? attemptId) =>
        new()
        {
            List = call =>
            {
                _record("screens.list", call, attemptId);
                return Task.FromResult(Answer());
            },
            Focus = (target, call) =>
            {
                _record($"screens.activate({target.Id})", call, attemptId);
                lock (_gate)
                {
                    _active = Held(target.Id).Id;
                }

                return Task.CompletedTask;
            },
            Close = (target, call) =>
            {
                _record($"screens.close({target.Id})", call, attemptId);
                lock (_gate)
                {
                    var closing = Held(target.Id);
                    _open.Remove(closing);
                    if (_active == closing.Id)
                    {
                        _active = _open.Count == 0 ? "" : _open[^1].Id;
                    }
                }

                return Task.CompletedTask;
            },
            Open = _opens
                ? call =>
                {
                    _record("screens.open", call, attemptId);
                    var id = Add("");
                    return Task.FromResult(List().First(each => each.Id == id));
                }
                : null,
        };

    /// <summary>Opens a screen as the app would, a popup or a second window, and returns its id.</summary>
    public string Add(string title)
    {
        lock (_gate)
        {
            _minted++;
            var id = $"screen-{_minted}";
            // With none open, the one that opens is the first and the active one, as a browser's next tab is.
            if (_open.Count == 0)
            {
                _first = id;
                _active = id;
            }

            _open.Add((id, title));
            return id;
        }
    }

    /// <summary>The open screens, in the order they opened.</summary>
    public IReadOnlyList<EngineScreen> List()
    {
        lock (_gate)
        {
            return
            [
                .. _open.Select(each => new EngineScreen(each.Id, each.Title, each.Id == _active, each.Id == _first)),
            ];
        }
    }

    /// <summary>
    /// The open screen a call goes to: the one <paramref name="screen"/> names (<see cref="OperationContext.FirstScreen"/>, or an id), else the active
    /// one. <c>ACTION_FAILED</c> for one that has closed, as the contract says, never another in its place.
    /// </summary>
    public EngineScreen Resolve(string? screen)
    {
        lock (_gate)
        {
            var id = Held(screen ?? _active).Id;
            return List().First(each => each.Id == id);
        }
    }

    /// <summary>Changes what the engine answers <c>screens.list</c> with from now on: another order, a screen left out, an id the contract refuses.</summary>
    public void Relist(Func<IReadOnlyList<EngineScreen>, IReadOnlyList<EngineScreen>> answer) => _answer = answer;

    private IReadOnlyList<EngineScreen> Answer() => _answer(List());

    private (string Id, string Title) Held(string id)
    {
        var found = _open.FirstOrDefault(each => each.Id == (id == OperationContext.FirstScreen ? _first : id));
        return found.Id is null ? throw new TestException("ACTION_FAILED", $"no open screen has the id {id}") : found;
    }
}
