// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.FixtureRuntime;

/// <summary>
/// An in-memory engine that answers a screenshot with a PNG blob, the <c>artifacts: { screenshot }</c> of upstream's <c>defineEngine</c> in
/// <c>fixture-runtime.test.ts</c>, and a password field to fill.
/// </summary>
internal sealed class ScreenshotArtifactEngine
{
    private int _screenshots;

    /// <summary>How many times an <c>screen.screenshot</c> asked the engine for a capture.</summary>
    public int Screenshots => Volatile.Read(ref _screenshots);

    /// <summary>Forgets the captures counted so far.</summary>
    public void ClearScreenshots() => Volatile.Write(ref _screenshots, 0);

    /// <summary>What the fill wrote into the field, or null before one.</summary>
    public string? Filled { get; private set; }

    private Observation Observed() =>
        new()
        {
            Route = "/",
            Roots =
            [
                new SemanticNode(new NodeRef("echo", ""), Role: "status", Text: Filled ?? ""),
                new SemanticNode(
                    new NodeRef("password", ""),
                    Role: "textbox",
                    States: new SemanticNodeStates(Secure: true)
                ),
            ],
        };

    /// <summary>The handle of this engine.</summary>
    public EngineHandle Handle =>
        EngineManifest.DefineEngine(
            new EngineSpec
            {
                AppIdentity = (_, _) => "test-app",
                Name = "fake",
                Version = "1",
                Platform = "fake",
                Observe = (context, options) => Task.FromResult(EngineHandleWrap.SnapshotOf(Observed())),
                Locate = (expression, context) =>
                    Task.FromResult(E2E.LocatorResolver.Resolve(Observed(), expression, expression.IncludeHidden)),
                Perform = (nodeRef, action, context) =>
                {
                    if (action is LocatorAction.Fill fill)
                    {
                        Filled = fill.Value;
                    }

                    return Task.CompletedTask;
                },
                Actions =
                [
                    .. EngineActionKinds.Locator.Where(kind =>
                        kind is not ("swipe" or "scrollIntoView" or "setInputFiles")
                    ),
                ],
                Session = new EngineSessionSpec { Open = (url, context) => Task.CompletedTask },
                Artifacts = new EngineArtifactsSpec
                {
                    Screenshot = (_, _) =>
                    {
                        Interlocked.Increment(ref _screenshots);
                        return Task.FromResult(Blob.FromBytes([0x89, 0x50, 0x4E, 0x47], "image/png"));
                    },
                },
            }
        );
}
