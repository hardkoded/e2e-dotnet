// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.OpenSession;

/// <summary>
/// An in-memory engine for the host tests: one button, a PNG blob, and a hook for the action a test holds. Upstream's
/// <c>createFakeEngine</c> (<c>tests/helpers/fake-engine.ts</c>).
/// </summary>
internal sealed class HostFakeEngine
{
    /// <summary>Runs inside every action; a wait on the token cancels with the session. Upstream's <c>perform</c> option.</summary>
    public Func<LocatorAction, CancellationToken, Task>? OnPerform { get; init; }

    /// <summary>The engine under test: one object for the fake's life, as core keys what it started on the engine.</summary>
    public Engine<object> Engine =>
        field ??= new Engine<object>
        {
            Name = "fake",
            Version = "1",
            Platform = "web",
            AppIdentity = (_, _) => "test-app",
            Start = _ =>
                Task.FromResult(
                    new EngineWorker { Open = _ => Task.FromResult(OpenHandle()), Dispose = _ => Task.CompletedTask }
                ),
        };

    private EngineSessionHandle OpenHandle() =>
        new()
        {
            Observe = (_, _) => Task.FromResult(EngineHandleWrap.SnapshotOf(Observe())),
            Locate = (expression, _) =>
                Task.FromResult<IReadOnlyList<SemanticNode>>([
                    .. E2E.LocatorResolver.Resolve(Observe(), expression, expression.IncludeHidden),
                ]),
            Perform = (_, action, call) => OnPerform?.Invoke(action, call.Signal) ?? Task.CompletedTask,
            Actions = new EngineActions { Kinds = [.. EngineActionKinds.Locator] },
            Artifacts = new EngineArtifacts
            {
                Screenshot = (_, _) => Task.FromResult(Blob.FromBytes([0x89, 0x50, 0x4E, 0x47], "image/png")),
            },
            Dispose = _ => Task.CompletedTask,
        };

    private static Observation Observe() =>
        new() { Route = "/", Roots = [new SemanticNode(new NodeRef("submit", ""), Role: "button", Name: "Submit")] };
}
