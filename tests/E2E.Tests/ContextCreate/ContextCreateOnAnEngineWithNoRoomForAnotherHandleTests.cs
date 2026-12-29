// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Tests.ScreenPinning;
using R = E2E.Reports;

namespace E2E.Tests.ContextCreate;

/// <summary>Upstream: packages/e2e/tests/integration/context-create.test.ts, describe('context.create() on an engine with no room for another handle').</summary>
public sealed class ContextCreateOnAnEngineWithNoRoomForAnotherHandleTests
{
    [Fact]
    public async Task Fails_with_the_engines_own_error_as_the_engine_worded_it()
    {
        string? unsupported = null;
        var engine = new FakeScreensEngine(
            new FakeEngineBehavior
            {
                Navigation = true,
                Counter = true,
                MaxHandles = 1,
            }
        );
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = [new InMemoryTest("asks an engine that hosts one context", async session =>
                        {
                            await session.App.OpenAsync();
                            try
                            {
                                await session.Context.Context!.CreateAsync(new ContextOptions { Name = "reviewer" });
                            }
                            catch (E2EException cause)
                            {
                                unsupported = cause.Code + ": " + cause.Message;
                                throw;
                            }
                        })],
                    EngineDefinition = engine.Engine,
                }
            );

            Assert.Equal(
                R.ResultStatus.Failed,
                RunProject.ResultByTitle(outcome, "asks an engine that hosts one context").Status
            );
            Assert.Equal("UNSUPPORTED_CAPABILITY: the fake engine holds at most 1 handles at once", unsupported);
        }
        finally
        {
            project.Cleanup();
        }
    }
}
