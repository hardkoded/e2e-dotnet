// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;
using ArtifactKind = E2E.Reports.ArtifactKind;
using ArtifactRecord = E2E.Reports.ArtifactRecord;

namespace E2E.Tests.ScreenPolicy;

/// <summary>The suite and <c>runOn</c> of upstream's <c>screen-policy.test.ts</c> (<c>packages/e2e/tests/integration</c>).</summary>
internal sealed class ScreenPolicyRun
{
    private ScreenPolicyRun(RunOutcome outcome, IReadOnlyList<int> imageParts)
    {
        Outcome = outcome;
        ImageParts = imageParts;
    }

    public RunOutcome Outcome { get; }

    /// <summary>The images each model call carried, in order.</summary>
    public IReadOnlyList<int> ImageParts { get; }

    public E2E.Reports.ReportAttempt FirstAttempt(string title) => RunProject.ResultByTitle(Outcome, title).Attempts[0];

    public IReadOnlyList<ArtifactRecord> Screenshots() =>
        [
            .. Outcome
                .Report.Run.Results.SelectMany(result => result.Attempts)
                .SelectMany(attempt => attempt.Artifacts)
                .Where(artifact => artifact.Kind == ArtifactKind.Screenshot),
        ];

    public static async Task<(ScreenPolicyRun Run, FixtureProject Project)> RunOnAsync(
        string appUrl = "https://counter.test",
        bool unaskedPixels = false,
        Exception? observeFailure = null
    )
    {
        var imageParts = new List<int>();
        var turns = new Dictionary<string, int>(StringComparer.Ordinal);
        var model = new ScriptedModel(request =>
        {
            imageParts.Add(request.Messages.Sum(message => message.Images?.Count ?? 0));
            var turn = turns["act"] = turns.GetValueOrDefault("act") + 1;
            return turn == 1
                ? ModelResponses.Call("screenshot", new { })
                : ModelResponses.Call("complete_step", new { status = "passed", summary = "tapped Submit" });
        });
        var png = ImageOps.EncodePng(new RgbaImage(1, 1, new byte[4]));
        var engine = TestEngines.Of(
            "fake",
            () =>
                new EngineSessionHandle
                {
                    Observe = (options, _) =>
                    {
                        if (observeFailure is not null)
                        {
                            throw observeFailure;
                        }

                        var snapshot = new EngineSnapshot(
                            new SemanticNode(
                                new NodeRef("root", ""),
                                Role: "document",
                                Children: [new SemanticNode(new NodeRef("submit", ""), Role: "button", Name: "Submit")]
                            ),
                            new E2E.Reports.ViewportSize { Width = 1, Height = 1 }
                        );
                        return Task.FromResult(
                            options?.Pixels == true || unaskedPixels
                                ? snapshot with
                                {
                                    Pixels = new ObservationPixels(png, "image/png", 0, 0, 1),
                                }
                                : snapshot
                        );
                    },
                    Locate = (_, _) =>
                        Task.FromResult<IReadOnlyList<SemanticNode>>([
                            new SemanticNode(new NodeRef("submit", ""), Role: "button", Name: "Submit"),
                        ]),
                    Perform = (_, _, _) => Task.CompletedTask,
                    Actions = new EngineActions { Kinds = ["tap"] },
                    Navigate = (_, _) => Task.CompletedTask,
                    Artifacts = new EngineArtifacts
                    {
                        Screenshot = (_, _) => Task.FromResult(Blob.FromBytes(png, "image/png")),
                    },
                },
            platform: "web",
            version: "1.0.0",
            appIdentity: (_, _) => "fake-app"
        );
        List<InMemoryTest> tests = [new("a locator reads the screen", async session =>
            {
                await session.App.OpenAsync();
                await Expect.That(session.Screen.GetByRole("button", "Submit")).ToBeVisibleAsync();
                await session.Screen.GetByRole("button", "Submit").TapAsync();
            }), new("the agent acts", async session =>
            {
                await session.App.OpenAsync();
                await session.Agent.ActAsync("Tap Submit");
            }), new("a failure", async session =>
            {
                await session.App.OpenAsync();
                await session.Screen.GetByRole("button", "Submit").TapAsync();
                throw new InvalidOperationException("failed on purpose");
            })];
        var project = RunProject.CreateProject();
        var outcome = await RunProject.RunExistingAsync(
            project,
            new RunProjectOptions
            {
                Tests = tests,
                EngineDefinition = engine,
                BaseUrl = appUrl,
                Config = """{ "trace": "on" }""",
                Agents = new Dictionary<string, AgentOptions> { ["default"] = new() { Model = model } },
            }
        );
        return (new ScreenPolicyRun(outcome, imageParts), project);
    }
}
