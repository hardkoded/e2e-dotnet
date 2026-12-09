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

    private EngineHandle? _handle;

    /// <summary>The handle of this engine.</summary>
    public EngineHandle Handle =>
        _handle ??= EngineManifest.DefineEngine(
            new EngineSpec
            {
                Name = "scripted",
                Version = "1",
                SpiVersion = EngineManifest.SpiVersion,
                Platform = "scripted",
                Observe = (context, options) => Task.FromResult(EngineHandleWrap.SnapshotOf(scene.Observe())),
                Locate = (expression, context) =>
                    Task.FromResult<IReadOnlyList<SemanticNode>>(
                        E2E.LocatorResolver.Resolve(scene.Observe(), expression, expression.IncludeHidden)
                    ),
                Perform = (nodeRef, action, context) =>
                {
                    scene.Perform(nodeRef.Id, action);
                    return Task.CompletedTask;
                },
                Actions = [.. EngineActionKinds.Locator.Where(kind => kind is not "setInputFiles")],
                Keyboard = new EngineKeyboardSpec
                {
                    Type = (text, replace, context) =>
                    {
                        scene.Type(text, replace);
                        return Task.CompletedTask;
                    },
                    Press = (key, context) => Task.CompletedTask,
                },
                Session = new EngineSessionSpec
                {
                    Open = (url, context) =>
                    {
                        SessionCalls.Add("open " + url);
                        scene.Open();
                        return Task.CompletedTask;
                    },
                    Back = context =>
                    {
                        SessionCalls.Add("back");
                        return Task.CompletedTask;
                    },
                    Restart = context =>
                    {
                        SessionCalls.Add("restart");
                        return Task.CompletedTask;
                    },
                    Reset = context =>
                    {
                        SessionCalls.Add("reset");
                        return Task.CompletedTask;
                    },
                },
            }
        );
}
