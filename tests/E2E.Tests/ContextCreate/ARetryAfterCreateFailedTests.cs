// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Tests.AgentAct;
using E2E.Tests.ScreenPinning;
using E2E.Tests.TraceCacheReplay;
using R = E2E.Reports;

namespace E2E.Tests.ContextCreate;

/// <summary>Upstream: packages/e2e/tests/integration/context-create.test.ts, describe('a retry after launch() failed').</summary>
public sealed class ARetryAfterCreateFailedTests
{
    [Fact]
    public async Task Reserves_the_name_when_the_engine_started_recording_before_client_setup_failed()
    {
        const string title = "failed setup";
        string? rejected = null;
        string? retried = null;
        var engine = new FakeScreensEngine(
            new FakeEngineBehavior
            {
                Video = true,
                ReplayProfile = overrides =>
                    overrides is null ? null : throw new InvalidOperationException("profile rejected"),
            }
        );
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = [new InMemoryTest(title, async session =>
                        {
                            var context = session.Context.Context!;
                            rejected = (
                                await Assert.ThrowsAnyAsync<Exception>(() =>
                                    context.CreateAsync(
                                        new ContextOptions
                                        {
                                            Name = "alice",
                                            Overrides = new Dictionary<string, string> { ["locale"] = "invalid" },
                                        }
                                    )
                                )
                            ).Message;
                            retried = (
                                await Assert.ThrowsAnyAsync<Exception>(() =>
                                    context.CreateAsync(new ContextOptions { Name = "alice" })
                                )
                            ).Message;
                        })],
                    EngineDefinition = engine.Engine,
                    Config = """{ "video": "on", "cache": { "mode": "read-write" } }""",
                }
            );
            var attempt = RunProject.ResultByTitle(outcome, title).Attempts[0];
            Assert.True(attempt.Status == R.AttemptStatus.Passed, attempt.Error?.Code + ": " + attempt.Error?.Message);
            Assert.Contains("profile rejected", rejected, StringComparison.Ordinal);
            Assert.Contains("already used the name", retried, StringComparison.Ordinal);
            Assert.Single(attempt.Artifacts, artifact =>
                artifact.Actor == "alice" && artifact.Kind == R.ArtifactKind.Video
            );
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Fact]
    public async Task Saves_recordings_and_video_only_for_the_client_that_opened()
    {
        const string title = "retries a failed opening with the same name";
        string? retried = null;
        var engine = new FakeScreensEngine(
            new FakeEngineBehavior
            {
                Navigation = true,
                Video = true,
                Counter = true,

                // The test's own handle opens, the first context's does not, the second's does.
                OnOpen = index =>
                    index == 1 ? throw new InvalidOperationException("the browser did not start") : Task.CompletedTask,
            }
        );
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = [new InMemoryTest(title, async session =>
                        {
                            Context alice;
                            try
                            {
                                alice = await session.Context.Context!.CreateAsync(
                                    new ContextOptions { Name = "alice" }
                                );
                            }
                            catch (E2EException cause)
                            {
                                retried = cause.Message;
                                alice = await session.Context.Context!.CreateAsync(
                                    new ContextOptions { Name = "alice" }
                                );
                            }

                            await alice.App.OpenAsync();
                            await alice.Agent.ActAsync("increment the counter");
                            await Expect.That(alice.Screen.GetByRole("status", "Count")).ToHaveTextAsync("1");
                        })],
                    EngineDefinition = engine.Engine,
                    Config =
                        """{ "video": "on", "actionTimeout": 300, "assertionTimeout": 300, "cache": { "mode": "read-write" } }""",
                    Agents = new Dictionary<string, AgentOptions>
                    {
                        ["default"] = new AgentOptions { Executor = IncrementExecutor.Create(new ExecutorCalls()) },
                    },
                }
            );
            var attempt = RunProject.ResultByTitle(outcome, title).Attempts[0];
            Assert.True(attempt.Status == R.AttemptStatus.Passed, attempt.Error?.Code + ": " + attempt.Error?.Message);
            Assert.Contains("the browser did not start", retried, StringComparison.Ordinal);
            Assert.Equal(
                ["alice"],
                TraceCacheFlows
                    .ReadEntries(Path.Combine(project.Dir, ".e2e", "cache"))
                    .Select(item => item.Entry.Actor)
                    .ToList()
            );
            Assert.Equal(
                ["alice.webm"],
                attempt
                    .Artifacts.Where(artifact => artifact.Kind == R.ArtifactKind.Video && artifact.Actor is not null)
                    .Select(artifact => Path.GetFileName(artifact.Path))
                    .ToList()
            );
        }
        finally
        {
            project.Cleanup();
        }
    }
}
