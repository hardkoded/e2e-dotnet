// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.Core;

/// <summary>
/// .NET-only: a minimal in-tree <see cref="IEngine"/> for what only that contract has: the host token each launch hands its engine,
/// <c>SharedEngines</c>, and <c>EngineHandleAdapter</c>. Every other test runs on <see cref="CoreFakeEngine"/>. #3735 removes it with <see cref="IEngine"/>.
/// </summary>
internal sealed class LegacyFakeEngine(IReadOnlyList<SemanticNode>? scene = null) : IEngine, IPreparableEngine
{
    private readonly IReadOnlyList<SemanticNode> _scene = scene
        ?? [new SemanticNode(new NodeRef("submit", ""), Role: "button", Name: "Submit")];

    public string Name => "fake";

    public string Platform => "fake";

    public string Version => "1";

    public EngineCapabilities Capabilities =>
        EngineCapabilities.Observation | EngineCapabilities.Actions | EngineCapabilities.Location;

    public string AppIdentity(EngineAppDeclaration app, string projectRoot) => app.Url ?? "test-app";

    /// <summary>The target and host id each session's start was given, in order.</summary>
    public List<(string? TargetName, string? HostId)> InitInfos { get; } = [];

    /// <summary>The host id of each prepare, start, and finish the engine saw, in order.</summary>
    public List<string?> HostIds { get; } = [];

    public List<(SemanticNode Node, LocatorAction Action)> Performed { get; } = [];

    public Task<EnginePrepareResult> PrepareAsync(EnginePrepareInfo info, CancellationToken cancellationToken)
    {
        HostIds.Add(info.HostId);
        return Task.FromResult(new EnginePrepareResult());
    }

    public Task FinishAsync(EngineFinishInfo info, CancellationToken cancellationToken)
    {
        HostIds.Add(info.HostId);
        return Task.CompletedTask;
    }

    public Task<IEngineSession> StartAsync(EngineStartOptions options, CancellationToken cancellationToken)
    {
        InitInfos.Add((options.TargetName, options.HostId));
        HostIds.Add(options.HostId);
        return Task.FromResult<IEngineSession>(new Session(this));
    }

    private sealed class Session(LegacyFakeEngine owner) : IEngineSession
    {
        public string Route => "/";

        public Task OpenAsync(string url, CancellationToken cancellationToken) => Task.CompletedTask;

        public async Task<IReadOnlyList<SemanticNode>> LocateAsync(
            LocatorExpression expression,
            TimeSpan timeout,
            CancellationToken cancellationToken
        ) =>
            [
                .. E2E.LocatorResolver.Resolve(
                    await ObserveAsync(cancellationToken),
                    expression,
                    expression.IncludeHidden
                ),
            ];

        public Task<Observation> ObserveAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new Observation { Route = Route, Roots = owner._scene });

        public Task PerformAsync(SemanticNode node, LocatorAction action, CancellationToken cancellationToken)
        {
            owner.Performed.Add((node, action));
            return Task.CompletedTask;
        }

        public Task PressAsync(string key, CancellationToken cancellationToken) => Task.CompletedTask;

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
