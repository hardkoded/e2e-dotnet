// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.ScriptedScreen;

/// <summary>
/// The engine over a <see cref="ScriptedScene"/>, for tests that run through a session: it opens the scene on
/// <c>open</c> and records every call the session's hooks make, in order.
/// </summary>
internal sealed class ScriptedEngine(ScriptedScene scene)
{
    /// <summary>The session hooks the app fixture reached, as <c>open &lt;url&gt;</c>, <c>back</c>, <c>restart</c>, and <c>reset</c>.</summary>
    public List<string> SessionCalls { get; } = [];

    private Engine<object>? _engine;

    /// <summary>This engine.</summary>
    public Engine<object> Engine => _engine ??= TestEngines.Of("scripted", Open, platform: "scripted");

    private EngineSessionHandle Open() =>
        new()
        {
            Observe = (_, _) => Task.FromResult(EngineHandleWrap.SnapshotOf(scene.Observe())),
            Locate = (expression, _) =>
                Task.FromResult<IReadOnlyList<SemanticNode>>(
                    E2E.LocatorResolver.Resolve(scene.Observe(), expression, expression.IncludeHidden)
                ),
            Perform = (nodeRef, action, _) =>
            {
                scene.Perform(nodeRef.Id, action);
                return Task.CompletedTask;
            },
            Actions = new EngineActions
            {
                Kinds = [.. EngineActionKinds.Locator.Where(kind => kind is not "setInputFiles")],
            },
            Keyboard = new EngineKeyboard
            {
                Type = (options, _) =>
                {
                    scene.Type(options.Text, options.Replace);
                    return Task.CompletedTask;
                },
                Press = (_, _) => Task.CompletedTask,
            },
            Navigate = (options, _) =>
            {
                SessionCalls.Add("open " + options.Url);
                scene.Open();
                return Task.CompletedTask;
            },
            Back = _ =>
            {
                SessionCalls.Add("back");
                return Task.CompletedTask;
            },
            Restart = _ =>
            {
                SessionCalls.Add("restart");
                return Task.CompletedTask;
            },
            Reset = _ =>
            {
                SessionCalls.Add("reset");
                return Task.CompletedTask;
            },
        };
}
