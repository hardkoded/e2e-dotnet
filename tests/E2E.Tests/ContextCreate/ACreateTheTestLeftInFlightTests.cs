// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Tests.ScreenPinning;
using R = E2E.Reports;

namespace E2E.Tests.ContextCreate;

/// <summary>Upstream: packages/e2e/tests/integration/context-create.test.ts, describe('a create() the test left in flight').</summary>
public sealed class ACreateTheTestLeftInFlightTests
{
    [Fact]
    public async Task Has_closed_what_it_opened_before_the_next_test_starts()
    {
        var contextOpening = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var engine = new FakeScreensEngine(
            new FakeEngineBehavior
            {
                Navigation = true,
                Counter = true,
                // The made context's handle is still opening when the body ends, and ignores the cancellation, as a browser launch does.
                OnOpen = async index =>
                {
                    if (index == 1)
                    {
                        contextOpening.TrySetResult();
                        await Task.Delay(400);
                    }
                },
            }
        );
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = [new InMemoryTest("never awaits the context it makes", async session =>
                        {
                            await session.App.OpenAsync();
                            _ = session.Context.Context!.CreateAsync(new ContextOptions { Name = "late" });
                            // Until the context's engine has begun starting: a fixed pause can end first on a busy machine.
                            await contextOpening.Task.WaitAsync(TimeSpan.FromSeconds(30));
                        }), new InMemoryTest("runs next", session => session.App.OpenAsync())],
                    EngineDefinition = engine.Engine,
                    Config = """{ "cleanupTimeout": 5000 }""",
                }
            );

            var failed = RunProject.ResultByTitle(outcome, "never awaits the context it makes").Attempts[0];
            Assert.Equal("STEP_NOT_AWAITED", failed.Error?.Code);
            Assert.Equal(R.AttemptCleanup.Complete, failed.Cleanup);
            Assert.Equal(R.ResultStatus.Passed, RunProject.ResultByTitle(outcome, "runs next").Status);
            // The test's handle and the context's both open and close, and only then the next test opens its own.
            var events = engine.Events;
            Assert.Equal(
                ["close:0", "close:1", "open:0", "open:1", "start"],
                events.Take(5).OrderBy(name => name, StringComparer.Ordinal)
            );
            Assert.True(events.ToList().IndexOf("open:1") < events.ToList().IndexOf("close:1"));
            Assert.Equal(["open:2", "close:2", "dispose"], events.Skip(5));
        }
        finally
        {
            project.Cleanup();
        }
    }
}
