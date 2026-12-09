// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.FixtureRuntime;

/// <summary>
/// An in-memory engine that keeps one screenshot artifact, the <c>artifacts: { screenshot }</c> of upstream's <c>defineEngine</c> in
/// <c>fixture-runtime.test.ts</c>, and a password field to fill. The file name is fixed, as upstream's fake engine names it.
/// </summary>
internal sealed class ScreenshotArtifactEngine(string artifact)
{
    private string? _artifactsDir;

    /// <summary>The labels each <c>app.screenshot</c> handed the engine.</summary>
    public List<string?> Labels { get; } = [];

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
                Name = "fake",
                Version = "1",
                SpiVersion = EngineManifest.SpiVersion,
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
                    Screenshot = (label, context, _) =>
                    {
                        Labels.Add(label);
                        var absolute = Path.Combine(_artifactsDir!, artifact);
                        Directory.CreateDirectory(Path.GetDirectoryName(absolute)!);
                        File.WriteAllBytes(absolute, [0x89, 0x50, 0x4E, 0x47]);
                        return Task.FromResult(artifact);
                    },
                },
                StartAttempt = context =>
                {
                    _artifactsDir = context.ArtifactsDir;
                    return Task.CompletedTask;
                },
            }
        );
}
