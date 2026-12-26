// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.ScriptedScreen;

/// <summary>
/// .NET-only: a <see cref="ScriptedScene"/> as an engine that <see cref="Launch.LaunchAsync{TWorkerData}(Engine{TWorkerData}, LaunchOptions?, CancellationToken)"/> takes,
/// declaring the actions of a mobile engine (tap, swipe, select) the way upstream's fake engine does with <c>platform: 'ios'</c> and
/// <c>actions: ['tap', 'swipe', 'selectOption']</c>. A viewport swipe reveals what <see cref="ScriptedNode.AppearsAfterSwipes"/> hides.
/// </summary>
internal sealed class ScriptedSceneEngine(ScriptedScene scene)
{
    public Engine<object> Engine { get; } =
        new()
        {
            Name = "ios",
            Version = "1",
            Platform = "ios",
            AppIdentity = (_, _) => "test-app",
            Start = _ =>
                Task.FromResult(
                    new EngineWorker { Open = _ => Task.FromResult(Handle(scene)), Dispose = _ => Task.CompletedTask }
                ),
        };

    private static EngineSessionHandle Handle(ScriptedScene scene) =>
        new()
        {
            Observe = (_, call) =>
            {
                call.Signal.ThrowIfCancellationRequested();
                return Task.FromResult(EngineHandleAdapter.ToSnapshot(scene.Observe(), node => node.Ref.Id));
            },
            Locate = (expression, call) =>
            {
                call.Signal.ThrowIfCancellationRequested();
                return Task.FromResult<IReadOnlyList<SemanticNode>>(
                    LocatorResolver.Resolve(scene.Observe(), expression, expression.IncludeHidden)
                );
            },
            Perform = (nodeRef, action, call) =>
            {
                call.Signal.ThrowIfCancellationRequested();
                if (nodeRef.Id == EngineHandleAdapter.RootId)
                {
                    if (action is LocatorAction.Swipe)
                    {
                        scene.Swipe();
                        return Task.CompletedTask;
                    }

                    return Task.FromException(
                        new EngineException("NODE_STALE", "the screen root takes only a swipe or a scrollTo.")
                    );
                }

                scene.Perform(nodeRef.Id, action);
                return Task.CompletedTask;
            },
            Actions = new EngineActions { Kinds = ["tap", "swipe", "selectOption"] },
            Navigate = (_, call) =>
            {
                call.Signal.ThrowIfCancellationRequested();
                scene.Open();
                return Task.CompletedTask;
            },
            Dispose = _ => Task.CompletedTask,
        };
}
