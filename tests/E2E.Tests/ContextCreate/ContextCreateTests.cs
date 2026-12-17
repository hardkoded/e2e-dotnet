// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using E2E.Engine;
using E2E.Tests.ScreenPinning;
using R = E2E.Reports;

namespace E2E.Tests.ContextCreate;

/// <summary>Upstream: packages/e2e/tests/integration/context-create.test.ts, the test outside any describe.</summary>
public sealed class ContextCreateTests
{
    [Fact]
    public async Task Restores_a_storage_Blob_on_a_test_context_and_observes_its_cancellation_signal()
    {
        var engine = new FakeScreensEngine(new FakeEngineBehavior { Navigation = true, Storage = true });
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions { Tests = [new InMemoryTest("restores a blob", async session =>
                        {
                            var context = session.Context.Context!;
                            using var controller = new CancellationTokenSource();
                            var other = await context.CreateAsync(
                                new ContextOptions
                                {
                                    Name = "guest",
                                    Storage = Blob.FromBytes(Encoding.UTF8.GetBytes("signed-in")),
                                    Signal = controller.Token,
                                }
                            );
                            await other.App.OpenAsync();
                            controller.Cancel();
                            try
                            {
                                await other.Screen.NavigateAsync("/after-abort");
                            }
                            // Upstream catches the CANCELLED error; a cancelled attempt signal surfaces here as a bare
                            // cancellation beside the ended session's CANCELLED error.
                            catch (OperationCanceledException)
                            {
                                return;
                            }
                            catch (E2EException cause) when (cause.Code == "CANCELLED")
                            {
                                return;
                            }

                            throw new InvalidOperationException("navigation still ran");
                        })], EngineHandle = engine.Handle }
            );

            var attempt = RunProject.ResultByTitle(outcome, "restores a blob").Attempts[0];
            Assert.True(attempt.Status == R.AttemptStatus.Passed, attempt.Error?.Code + ": " + attempt.Error?.Message);
            var restored = Assert.Single(engine.RestoredStates);
            Assert.Equal("signed-in", Encoding.UTF8.GetString(restored.Data));
        }
        finally
        {
            project.Cleanup();
        }
    }
}
