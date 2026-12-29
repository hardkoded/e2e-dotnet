// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Tests.ScreenPinning;
using R = E2E.Reports;

namespace E2E.Tests.ContextCreate;

/// <summary>Upstream: packages/e2e/tests/integration/context-create.test.ts, describe('an opening the test never awaited, which rejects while the test runs').</summary>
public sealed class AnOpeningTheTestNeverAwaitedWhichRejectsWhileTheTestRunsTests
{
    [Fact]
    public async Task Fails_the_test_with_what_the_opening_rejected_with()
    {
        var engine = new FakeScreensEngine(
            new FakeEngineBehavior
            {
                Navigation = true,
                Counter = true,
                // The first test's own handle opens, the context it made does not.
                OnOpen = index =>
                    index == 1 ? throw new InvalidOperationException("the context did not start") : Task.CompletedTask,
            }
        );
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = [new InMemoryTest("never awaits a context that fails to open", async session =>
                        {
                            await session.App.OpenAsync();
                            _ = session.Context.Context!.CreateAsync(new ContextOptions { Name = "late" });
                            // Long enough for the opening to have failed while the body still runs.
                            await Task.Delay(300);
                        })],
                    EngineDefinition = engine.Engine,
                    Config = """{ "cleanupTimeout": 5000 }""",
                }
            );

            var failed = RunProject.ResultByTitle(outcome, "never awaits a context that fails to open").Attempts[0];
            Assert.Equal(R.AttemptStatus.Failed, failed.Status);
            Assert.Contains("the context did not start", failed.Error?.Message, StringComparison.Ordinal);
        }
        finally
        {
            project.Cleanup();
        }
    }
}
