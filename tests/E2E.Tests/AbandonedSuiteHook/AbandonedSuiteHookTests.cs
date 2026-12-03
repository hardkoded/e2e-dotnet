// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.Core;

namespace E2E.Tests.AbandonedSuiteHook;

/// <summary>Upstream: packages/e2e/tests/integration/abandoned-suite-hook.test.ts. Partial: the in-memory run has one virtual file, so the hooks' scope is left by the next test, not by the next file.</summary>
public sealed class AbandonedSuiteHookTests
{
    [Fact]
    public async Task Partial_Aborts_the_engine_calls_of_an_afterAll_hook_that_resumes_in_the_next_file_after_the_hooks_that_followed_it()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        SuiteHook AfterAll(TestBody run) =>
            new()
            {
                Kind = "afterAll",
                Names = ["app"],
                Fixtures = [],
                Fn = run,
            };
        // Hooks on both sides of the hanging one, so a passing hook enters its budget after the timeout in either run order.
        var passing = AfterAll(fixtures => OpenAsync(fixtures["app"], "/hook"));
        var hanging = AfterAll(async fixtures =>
        {
            await release.Task;
            // Upstream's `.catch(() => undefined)` only keeps the hook from failing; the finished signal is sent either way.
            try
            {
                await OpenAsync(fixtures["app"], "/late-hook");
            }
            finally
            {
                finished.TrySetResult();
            }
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
                    Engine = engine,
                    EngineFixtures = fixtures,
                    Config = """{ "cleanupTimeout": 300 }""",
                    Tests =
                    [
                        new("has hooks", _ => Task.CompletedTask)
                        {
                            Scopes = [new InMemoryScope([], [passing, hanging, passing])],
                        },
                        new("next file", async _ =>
                        {
                            release.TrySetResult();
                            await finished.Task;
                        }),
                    ],
                }
            );
            Assert.Equal(E2E.Reports.ResultStatus.Passed, RunProject.ResultByTitle(outcome, "next file").Status);
            var late = engine
                .Operations.Where(operation => operation.Url?.EndsWith("/late-hook", StringComparison.Ordinal) == true)
                .ToList();
            Assert.Equal([true], late.Select(operation => operation.AbortedAtCall));
        }
        finally
        {
            project.Cleanup();
        }
    }

    private static Task OpenAsync(object? app, string url) => ((App)app!).OpenAsync(url);
}
