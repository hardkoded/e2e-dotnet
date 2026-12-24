// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.ScriptedScreen;

/// <summary>
/// .NET-only: a <see cref="ScriptedScene"/> as an <see cref="IEngine"/> that <see cref="Launch.LaunchAsync(IEngine, LaunchOptions?, CancellationToken)"/> takes,
/// declaring the actions of a mobile engine (tap, swipe, select) the way upstream's fake engine does with <c>platform: 'ios'</c> and
/// <c>actions: ['tap', 'swipe', 'selectOption']</c>. A viewport swipe reveals what <see cref="ScriptedNode.AppearsAfterSwipes"/> hides.
/// </summary>
internal sealed class ScriptedSceneEngine(ScriptedScene scene) : IEngine
{
    public string AppIdentity(EngineAppDeclaration app, string projectRoot) => "test-app";

    public string Platform => "ios";

    public string Version => "1";

    public IReadOnlyCollection<string> ActionKinds => ["tap", "swipe", "selectOption"];

    public EngineCapabilities Capabilities =>
        EngineCapabilities.Observation
        | EngineCapabilities.Actions
        | EngineCapabilities.Location
        | EngineCapabilities.Scroll;

    public Task<IEngineSession> StartAsync(EngineStartOptions options, CancellationToken cancellationToken) =>
        Task.FromResult<IEngineSession>(new Session(scene));

    private sealed class Session(ScriptedScene scene) : IEngineSession
    {
        public string Route => "/";

        public Task OpenAsync(string url, CancellationToken cancellationToken)
        {
            scene.Open();
            return Task.CompletedTask;
        }

        public Task<Observation> ObserveAsync(CancellationToken cancellationToken) => Task.FromResult(scene.Observe());

        public Task PerformAsync(SemanticNode node, LocatorAction action, CancellationToken cancellationToken)
        {
            scene.Perform(node.Ref.Id, action);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<SemanticNode>> LocateAsync(
            LocatorExpression expression,
            TimeSpan timeout,
            CancellationToken cancellationToken
        ) =>
            Task.FromResult<IReadOnlyList<SemanticNode>>(
                E2E.LocatorResolver.Resolve(scene.Observe(), expression, expression.IncludeHidden)
            );

        public Task SwipeAsync(LocatorAction.Swipe swipe, CancellationToken cancellationToken)
        {
            scene.Swipe();
            return Task.CompletedTask;
        }

        public Task PressAsync(string key, CancellationToken cancellationToken) => Task.CompletedTask;

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
