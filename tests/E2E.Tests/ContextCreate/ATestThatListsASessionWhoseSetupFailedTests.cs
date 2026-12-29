// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Tests.ScreenPinning;
using R = E2E.Reports;

namespace E2E.Tests.ContextCreate;

/// <summary>Upstream: packages/e2e/tests/integration/context-create.test.ts, describe('a test that lists a session whose setup failed').</summary>
public sealed class ATestThatListsASessionWhoseSetupFailedTests
{
    [Fact]
    public async Task Is_skipped_as_one_that_starts_from_that_session_is()
    {
        var engine = new FakeScreensEngine(
            new FakeEngineBehavior
            {
                Navigation = true,
                Counter = true,
                Storage = true,
            }
        );
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests =
                    [
                        new InMemoryTest("signs the reviewer in", _ =>
                            throw new InvalidOperationException("the sign-in page is down")
                        )
                        {
                            Saves = ["reviewer"],
                        },
                        new InMemoryTest("needs the reviewer for a second context", async session =>
                        {
                            await session.Context.Context!.CreateAsync(
                                new ContextOptions { Name = "reviewer", Session = "reviewer" }
                            );
                        }) { Sessions = ["reviewer"] },
                    ],
                    EngineDefinition = engine.Engine,
                }
            );

            var result = RunProject.ResultByTitle(outcome, "needs the reviewer for a second context");
            Assert.Equal(R.ResultStatus.Skipped, result.Status);
            Assert.Equal(R.SkipCause.SetupFailed, result.Skip?.Cause);
            Assert.Equal("setup for session \"reviewer\" failed", result.Skip?.Reason);
            // Nothing restored a session or made a context: no handle beyond the setup test's own.
            Assert.Empty(engine.RestoredStates);
            Assert.True(engine.Stats().Opens <= 1);
        }
        finally
        {
            project.Cleanup();
        }
    }
}
