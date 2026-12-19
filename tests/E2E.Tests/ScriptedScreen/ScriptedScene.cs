// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.ScriptedScreen;

/// <summary>
/// The scripted screen behind upstream's scripted engine: a mutable semantic tree whose nodes react to actions
/// with hooks and whose script schedules mutations (<see cref="After"/>) so polling has something to wait for.
/// It plays the engine under a <see cref="E2E.Screen"/>: it answers observations from the live tree, applies
/// plausible in-memory semantics to each action, and records every action it performed.
/// The app is not open until <see cref="Open"/>, so an observation before that is <c>INVALID_STATE</c>.
/// </summary>
internal sealed class ScriptedScene : IDisposable
{
    private readonly List<ScriptedNode> _nodes;
    private readonly List<Timer> _timers = [];
    private readonly object _gate = new();
    private bool _opened;

    public ScriptedScene(Func<ScriptedScene, IEnumerable<ScriptedNode>> build)
    {
        _nodes = [.. build(this)];
        Screen = new Screen(
            _ => Task.FromResult(Observe()),
            (node, action, _) =>
            {
                Perform(node.Ref.Id, action);
                return Task.CompletedTask;
            },
            () => CancellationToken.None,
            () => { },
            TimeSpan.FromMilliseconds(500),
            TimeSpan.FromMilliseconds(500),
            typeText: (text, replace, _, _) =>
            {
                Type(text, replace);
                return Task.CompletedTask;
            }
        );
        Screen.Capabilities = EngineCapabilities.Keyboard;
    }

    public Screen Screen { get; }

    /// <summary>Every action the scene performed, as the node id and the action.</summary>
    public List<(string Id, LocatorAction Action)> Performs { get; } = [];

    /// <summary>Every keystroke call the scene received, as the text and whether it replaced the field's value.</summary>
    public List<(string Text, bool Replace)> Typed { get; } = [];

    /// <summary>
    /// Every action and keyboard call, in order, as <c>kind:id</c> for an action and <c>type:text</c> (<c>:replace</c> when it replaces) for a
    /// keystroke call: upstream's <c>log</c> of its in-memory engine.
    /// </summary>
    public List<string> Log { get; } = [];

    /// <summary>How many observations the scene answered: how often a locator resolved a node.</summary>
    public int Observations { get; private set; }

    /// <summary>Runs <paramref name="mutate"/> once, <paramref name="milliseconds"/> from now; disposing the scene cancels it.</summary>
    public void After(int milliseconds, Action mutate) =>
        _timers.Add(
            new Timer(
                _ =>
                {
                    lock (_gate)
                    {
                        mutate();
                    }
                },
                null,
                milliseconds,
                Timeout.Infinite
            )
        );

    public void Open() => _opened = true;

    public void Dispose()
    {
        foreach (var timer in _timers)
        {
            timer.Dispose();
        }
    }

    private SemanticNode ToSemantic(ScriptedNode node) =>
        new SemanticNode(
            new NodeRef(node.Id, ""),
            Role: node.Role,
            Name: node.Name,
            Text: node.Text,
            Value: node.Secure ? null : node.Value,
            TestId: node.TestId,
            InputPurpose: node.InputPurpose,
            Level: node.Level,
            States: new SemanticNodeStates(
                Checked: node.Checked ? true : null,
                Disabled: node.Disabled,
                Expanded: node.Expanded,
                Focused: node.Focused,
                Hidden: node.Hidden,
                Secure: node.Secure,
                Readonly: node.Readonly,
                Selected: node.Selected,
                Pressed: node.Pressed,
                // The empty a real engine reports on a locate: a node with a value by that value, any other by its trimmed text; none on a secure field.
                Empty: node.Secure ? null
                    : node.Value is null ? (node.Text ?? "").Trim() == ""
                    : node.Value == ""
            ),
            Attributes: node.Attributes,
            Rect: node.Rect,
            Children: node.Children.Where(Present).Select(ToSemantic).ToList()
        );

    private int _swipes;

    /// <summary>Whether the node is in the tree right now: revealed by enough viewport swipes.</summary>
    private bool Present(ScriptedNode node) => node.AppearsAfterSwipes <= Volatile.Read(ref _swipes);

    /// <summary>The viewport swipe: reveals what <see cref="ScriptedNode.AppearsAfterSwipes"/> hides. Upstream's <c>perform(root, swipe)</c>.</summary>
    public void Swipe()
    {
        lock (_gate)
        {
            Interlocked.Increment(ref _swipes);
            Log.Add("swipe:root");
        }
    }

    private IEnumerable<ScriptedNode> All(IEnumerable<ScriptedNode> level)
    {
        foreach (var node in level.Where(Present))
        {
            yield return node;
            foreach (var child in All(node.Children))
            {
                yield return child;
            }
        }
    }

    public Observation Observe()
    {
        lock (_gate)
        {
            Observations++;
            return ObserveLocked();
        }
    }

    private Observation ObserveLocked()
    {
        if (!_opened)
        {
            throw new EngineException(EngineErrorCodes.InvalidState, "no app is open; call app.open() first");
        }

        return new Observation
        {
            Route = "/",
            Roots = [.. _nodes.Where(Present).Select(ToSemantic)],
            Viewport = new TraceViewport(390, 844),
        };
    }

    public void Perform(string id, LocatorAction action)
    {
        lock (_gate)
        {
            PerformLocked(id, action);
        }
    }

    /// <summary>Types into the focused node, as the engine's keyboard does; nothing focused is <c>NOT_ACTIONABLE</c>.</summary>
    public void Type(string text, bool replace)
    {
        lock (_gate)
        {
            var node = All(_nodes).FirstOrDefault(entry => entry.Focused)
                ?? throw new EngineException(EngineErrorCodes.NotActionable, "nothing that takes keystrokes has focus");
            Typed.Add((text, replace));
            Log.Add("type:" + text + (replace ? ":replace" : ""));
            node.Value = (replace ? "" : node.Value ?? "") + text;
        }
    }

    private void PerformLocked(string id, LocatorAction action)
    {
        var node = All(_nodes).FirstOrDefault(entry => entry.Id == id)
            ?? throw new EngineException(EngineErrorCodes.NodeStale, "node " + id + " is no longer in the tree");
        Performs.Add((id, action));
        Log.Add(EngineActionKinds.Of(action) + ":" + id);
        Apply(node, action);
        node.On?.Invoke(action, node);
    }

    private void Apply(ScriptedNode node, LocatorAction action)
    {
        switch (action)
        {
            case LocatorAction.Fill fill:
                node.Value = fill.Value;
                break;
            case LocatorAction.Clear:
                node.Value = "";
                break;
            case LocatorAction.Check:
                node.Checked = true;
                break;
            case LocatorAction.Uncheck:
                node.Checked = false;
                break;
            case LocatorAction.Focus:
                Focus(node);
                break;
            case LocatorAction.Press { Key: "Backspace" }:
                node.Value = (node.Value ?? "")[..Math.Max(0, (node.Value ?? "").Length - 1)];
                break;
            case LocatorAction.Press { Key.Length: 1 } press:
                node.Value = (node.Value ?? "") + press.Key;
                break;
            case LocatorAction.Select select:
                var picked = (select.Option?.Index is { } at ? node.Options.ElementAtOrDefault(at) : null)
                    ?? node.Options.FirstOrDefault(option => option.Label == (select.Text ?? select.Option?.Label))
                    ?? node.Options.FirstOrDefault(option => option.Value == (select.Text ?? select.Option?.Value))
                    ?? throw new EngineException(
                        EngineErrorCodes.NotActionable,
                        "no option matches "
                            + (
                                select.Text
                                ?? select.Option?.Label
                                ?? select.Option?.Value
                                ?? select.Option?.Index?.ToString()
                            )
                            + " on "
                            + node.Id
                    );
                node.Value = picked.Value;
                break;
        }
    }

    private void Focus(ScriptedNode target)
    {
        foreach (var node in All(_nodes))
        {
            node.Focused = false;
        }

        target.Focused = true;
    }
}
