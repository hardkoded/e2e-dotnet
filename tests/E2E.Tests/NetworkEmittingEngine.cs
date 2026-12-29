// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests;

/// <summary>
/// Upstream's <c>createFakeEngine({ platform: 'web', perform })</c> (<c>tests/helpers/fake-engine.ts</c>) as a run's engine: one
/// <c>Submit</c> button, and a tap that runs <c>perform</c> with what reports the engine's events (<c>fake.emit</c>).
/// </summary>
internal static class NetworkEmittingEngine
{
    public const string FakeAppUrl = "http://127.0.0.1:4599";

    public static Engine<object> Create(Action<Action<EngineEvent>> perform) =>
        TestEngines.Of(
            "fake",
            open =>
            {
                var emit = open.OnEvent!;
                return new EngineSessionHandle
                {
                    Observe = (_, _) => Task.FromResult(EngineHandleWrap.SnapshotOf(Screen())),
                    Locate = (expression, _) =>
                        Task.FromResult<IReadOnlyList<SemanticNode>>(
                            E2E.LocatorResolver.Resolve(Screen(), expression, expression.IncludeHidden)
                        ),
                    Perform = (_, _, _) =>
                    {
                        perform(emit);
                        return Task.CompletedTask;
                    },
                    Actions = new EngineActions
                    {
                        Kinds =
                        [
                            .. EngineActionKinds.Locator.Where(kind =>
                                kind is not ("swipe" or "scrollIntoView" or "setInputFiles")
                            ),
                        ],
                    },
                    Navigate = (_, _) => Task.CompletedTask,
                };
            },
            platform: "web"
        );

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
