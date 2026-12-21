// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.Core;

namespace E2E.Tests.AbandonedSuiteHook;

/// <summary>
/// Upstream's <c>tests/integration/abandoned-suite-hook.test.ts</c> (e2e-inc/e2e#2243). The two files are in-memory tests with a <c>File</c> each,
/// run by one worker, as upstream's <c>workers: 1</c> run of two modules is.
/// </summary>
public sealed class AbandonedSuiteHookTests
{
    [Fact]
    public async Task Aborts_the_engine_calls_of_an_afterAll_hook_that_resumes_in_the_next_file_after_the_hooks_that_followed_it()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Exception? lateFailure = null;
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        SuiteHook AfterAll(TestBody run) =>
            new()
            {
                Kind = "afterAll",
                Names = ["screen"],
                Fixtures = [],
                Fn = run,
            };
        // Hooks on both sides of the hanging one, so a passing hook enters its budget after the timeout in either run order.
        var passing = AfterAll(fixtures => OpenAsync(fixtures["screen"], "/hook"));
        var hanging = AfterAll(async fixtures =>
        {
            await release.Task;
            try
            {
                await OpenAsync(fixtures["screen"], "/late-hook");
            }
            catch (Exception ex)
            {
                // The late call is cut (upstream's `.catch(() => undefined)`); what matters is what the engine saw.
                lateFailure = ex;
            }

            finished.TrySetResult();
        });
        // A worker-isolation engine, as a device is: its fixtures reach suite hooks, and the next file runs on the same one.
        var engine = new CoreFakeEngine();
        var fixtures = new InMemoryEngineFixtures(["gadget"], EngineIsolation.Worker, () =>
            new Dictionary<string, object?> { ["gadget"] = engine.Gadget }
        );
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    EngineHandle = E2E.Engine.EngineHandleAdapter.ToHandle(engine),
                    EngineFixtures = fixtures,
                    Config = """{ "cleanupTimeout": 300 }""",
                    Tests =
                    [
                        new("has hooks", session => session.Screen.NavigateAsync("/body"))
                        {
                            File = "tests/a-hooks.e2e",
                            Scopes = [new InMemoryScope([], [passing, hanging, passing])],
                        },
                        new("next file", async session =>
                        {
                            await session.Screen.NavigateAsync("/next");
                            release.TrySetResult();
                            await finished.Task;
                        }) { File = "tests/b-next.e2e" },
                    ],
                }
            );
            Assert.Equal(E2E.Reports.ResultStatus.Passed, RunProject.ResultByTitle(outcome, "next file").Status);
            var late = engine
                .Operations.Where(operation => operation.Url?.EndsWith("/late-hook", StringComparison.Ordinal) == true)
                .ToList();
            // The suite's session is closed once the next file starts, so the late call is refused before reaching the engine.
            Assert.Empty(late);
        }
        finally
        {
            project.Cleanup();
        }
    }

    private static Task OpenAsync(object? app, string url) => ((Screen)app!).NavigateAsync(url);
}
