// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests;

/// <summary>
/// Upstream's <c>createFakeEngine({ platform: 'web', perform })</c> (<c>tests/helpers/fake-engine.ts</c>) as a run's engine handle: one
/// <c>Submit</c> button, and a tap that runs <c>perform</c> with what reports the engine's events (<c>fake.emit</c>).
/// </summary>
internal static class NetworkEmittingEngine
{
    public const string FakeAppUrl = "http://127.0.0.1:4599";

    public static EngineHandle Create(Action<Action<EngineEvent>> perform)
    {
        Action<EngineEvent>? emit = null;
        return EngineManifest.DefineEngine(
            new EngineSpec
            {
                AppIdentity = (_, _) => "test-app",
                Name = "fake",
                Version = "1",
                Platform = "web",
                Observe = (_, _) => Task.FromResult(EngineHandleWrap.SnapshotOf(Screen())),
                Locate = (expression, _) =>
                    Task.FromResult<IReadOnlyList<SemanticNode>>(
                        E2E.LocatorResolver.Resolve(Screen(), expression, expression.IncludeHidden)
                    ),
                Perform = (_, _, _) =>
                {
                    perform(emit!);
                    return Task.CompletedTask;
                },
                Actions =
                [
                    .. EngineActionKinds.Locator.Where(kind =>
                        kind is not ("swipe" or "scrollIntoView" or "setInputFiles")
                    ),
                ],
                Session = new EngineSessionSpec { Open = (_, _) => Task.CompletedTask },
                StartAttempt = context =>
                {
                    emit = context.OnEvent;
                    return Task.CompletedTask;
                },
            }
        );
    }

    private static Observation Screen() =>
        new()
        {
            Route = "/",
            Roots =
            [
                new SemanticNode(
                    new NodeRef("root", ""),
                    Role: "document",
                    Children: [new SemanticNode(new NodeRef("go", ""), Role: "button", Name: "Submit")]
                ),
            ],
        };
}
