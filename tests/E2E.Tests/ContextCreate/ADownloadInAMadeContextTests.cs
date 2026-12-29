// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Reports;
using E2E.Tests.ScreenPinning;

namespace E2E.Tests.ContextCreate;

/// <summary>Upstream: packages/e2e/tests/integration/context-create.test.ts, describe('a download in a made context').</summary>
public sealed class ADownloadInAMadeContextTests
{
    [Fact]
    public async Task Is_kept_among_the_tests_artifacts_after_the_context_closed_under_its_name()
    {
        var engine = new FakeScreensEngine(new FakeEngineBehavior { Navigation = true });
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = [new InMemoryTest("keeps what the made context downloaded", async session =>
                        {
                            var other = await session.Context.Context!.CreateAsync(
                                new ContextOptions { Name = "other" }
                            );
                            await other.App.OpenAsync();
                            await engine.EmitDownloadAsync(1, "report body", "report.txt");
                            await other.CloseAsync();
                        })],
                    EngineDefinition = engine.Engine,
                }
            );
            var attempt = RunProject.ResultByTitle(outcome, "keeps what the made context downloaded").Attempts[0];
            Assert.Null(attempt.Error);
            var downloads = attempt.Artifacts.Where(artifact => artifact.Kind == ArtifactKind.Download).ToList();
            var download = Assert.Single(downloads);
            Assert.Equal("other", download.Actor);
            Assert.Equal("downloads/other-001.txt", string.Join('/', download.Path!.Split('/')[^2..]));
            Assert.Equal(
                "report body",
                await File.ReadAllTextAsync(Path.Combine(project.Dir, ".e2e", "results", download.Path))
            );
        }
        finally
        {
            project.Cleanup();
        }
    }
}
