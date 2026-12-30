// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Reports;
using E2E.Tests.Core;

namespace E2E.Tests.CliRun;

/// <summary>
/// Upstream: packages/e2e/tests/integration/cli-run.test.ts, describe('the run command through the CLI'). Partial: only the timeout-flags <c>it</c> is
/// ported here, against <c>Runner.RunAsync</c> with <see cref="RunOptions.ActionTimeout"/> and <see cref="RunOptions.AssertionTimeout"/>, since the port has
/// no <c>e2e run</c> command and no child-process worker: the "worker resolves the config again" part has no counterpart. The other <c>it</c>s need
/// the CLI, a worker process, or shards (not ported).
/// </summary>
public sealed class TheRunCommandThroughTheCliTests
{
    [Fact]
    public async Task Partial_Fails_a_wrong_locator_and_a_wrong_expectation_at_the_timeout_flags_not_the_configs_and_a_calls_own_timeout_still_wins()
    {
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    EngineHandle = E2E.Engine.EngineHandleAdapter.ToHandle(new CoreFakeEngine(scene: [], locate: true)),
                    Config = """{ "actionTimeout": 30000, "assertionTimeout": 30000, "retries": 0 }""",
                    ActionTimeout = 400,
                    AssertionTimeout = 300,
                    Tests = [new("taps a button that is not there", async session =>
                        {
                            await session.Screen.NavigateAsync("/");
                            await session.Screen.GetByRole("button", "Submit now").TapAsync();
                        }), new("expects a heading that is not there", async session =>
                        {
                            await session.Screen.NavigateAsync("/");
                            await Expect.That(session.Screen.GetByRole("heading", "Welcome")).ToBeVisibleAsync();
                        }), new("taps with its own timeout", async session =>
                        {
                            await session.Screen.NavigateAsync("/");
                            await session
                                .Screen.GetByRole("button", "Submit now")
                                .TapAsync(new ActionOptions { Timeout = TimeSpan.FromMilliseconds(1_500) });
                        })],
                }
            );

            Assert.Equal(1, outcome.ExitCode);

            // The failed step of the test titled `title`, with the error its attempt ended on.
            (E2E.Reports.ReportError? Error, ReportStep Step) Failed(string title)
            {
                var attempt = RunProject.ResultByTitle(outcome, title).Attempts.LastOrDefault();
                var step = attempt?.Steps.FirstOrDefault(candidate =>
                    candidate.Status != E2E.Reports.StepStatus.Passed
                );
                return attempt is null || step is null
                    ? throw new InvalidOperationException($"no failed step in {title}")
                    : (attempt.Error, step);
            }

            var tap = Failed("taps a button that is not there");
            Assert.Equal("LOCATOR_NOT_FOUND", tap.Error?.Code);
            Assert.True(tap.Error?.Details?.WaitedMs >= 400);
            Assert.True(tap.Step.DurationMs < 5_000);

            var assertion = Failed("expects a heading that is not there");
            Assert.Equal("ASSERTION_FAILED", assertion.Error?.Code);
            Assert.True(assertion.Step.DurationMs >= 300);
            Assert.True(assertion.Step.DurationMs < 5_000);

            var own = Failed("taps with its own timeout");
            Assert.Equal("LOCATOR_NOT_FOUND", own.Error?.Code);
            Assert.True(own.Error?.Details?.WaitedMs >= 1_500);
            Assert.True(own.Step.DurationMs < 5_000);
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Fact]
    public async Task Partial_Shares_live_device_reservations_and_capacity_between_two_worker_processes()
    {
        var prepares = new List<IReadOnlyList<string>>();
        var phoneEngine = new CoreFakeEngine
        {
            OnPrepare = info =>
            {
                lock (prepares)
                {
                    prepares.Add([.. info.ReservedResources]);
                }
            },
            OnPrepareResult = info => new EnginePrepareResult
            {
                ReservedResources = [new[] { "A", "B", "C" }.First(id => !info.ReservedResources.Contains(id))],
            },
        };
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = [new("checkout", async session =>
                        {
                            var context = session.Context.Context!;
                            var buyer = session.LaunchAsync(new TestLaunchOptions { Name = "buyer", Target = "phone" });
                            var seller = session.LaunchAsync(
                                new TestLaunchOptions { Name = "seller", Target = "phone" }
                            );
                            foreach (var opened in await Task.WhenAll(buyer, seller))
                            {
                                await opened.CloseAsync();
                            }

                            var guest = await session.LaunchAsync(
                                new TestLaunchOptions { Name = "guest", Target = "phone" }
                            );
                            await guest.CloseAsync();
                        }) { Targets = ["site"] }, new("reserve phone", session => session.App.OpenAsync()) { Targets = ["phone"] }],
                    TargetEngines = new Dictionary<string, InMemoryTargetEngine>(StringComparer.Ordinal)
                    {
                        ["site"] = new(Engine: new CoreFakeEngine(state: true)),
                        ["phone"] = new(Engine: phoneEngine),
                    },
                    Config = """
                    {
                      "cache": "off",
                      "targets": [
                        { "name": "site", "app": { "url": "https://counter.test" } },
                        { "name": "phone", "app": { "url": "https://counter.test" } }
                      ]
                    }
                    """,
                    BaseUrl = "https://counter.test",
                }
            );

            Assert.Equal(0, outcome.ExitCode);
            var checkout = RunProject.ResultByTitle(outcome, "checkout").Attempts[0];
            Assert.True(checkout.Status == AttemptStatus.Passed, checkout.Error?.Code + ": " + checkout.Error?.Message);
            // The phone's run-level prepare (before any target runs) saw nothing; the two live guest hosts saw its A, the second also the first's B;
            // the later guest saw A again once both closed. Partial: no worker processes, no capacity limit, and the guests' metadata is not read.
            Assert.Equal(
                [
                    [],
                    ["A"],
                    ["A", "B"],
                    ["A"],
                ],
                prepares
            );
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Fact]
    public async Task Partial_Shares_live_device_reservations_with_a_target_that_runs_an_engine_handle()
    {
        var prepares = new List<IReadOnlyList<string>>();
        var phoneEngine = new CoreFakeEngine
        {
            OnPrepare = info =>
            {
                lock (prepares)
                {
                    prepares.Add([.. info.ReservedResources]);
                }
            },
            OnPrepareResult = info => new EnginePrepareResult
            {
                ReservedResources = [new[] { "A", "B", "C" }.First(id => !info.ReservedResources.Contains(id))],
            },
        };
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = [new("checkout", async session =>
                        {
                            var context = session.Context.Context!;
                            var buyer = session.LaunchAsync(new TestLaunchOptions { Name = "buyer", Target = "phone" });
                            var seller = session.LaunchAsync(
                                new TestLaunchOptions { Name = "seller", Target = "phone" }
                            );
                            foreach (var opened in await Task.WhenAll(buyer, seller))
                            {
                                await opened.CloseAsync();
                            }

                            var guest = await session.LaunchAsync(
                                new TestLaunchOptions { Name = "guest", Target = "phone" }
                            );
                            await guest.CloseAsync();
                        }) { Targets = ["site"] }, new("reserve phone", session => session.App.OpenAsync()) { Targets = ["phone"] }],
                    TargetEngines = new Dictionary<string, InMemoryTargetEngine>(StringComparer.Ordinal)
                    {
                        ["site"] = new(Engine: new CoreFakeEngine(state: true)),
                        ["phone"] = new(Handle: E2E.Engine.EngineHandleAdapter.ToHandle(phoneEngine)),
                    },
                    Config = """
                    {
                      "cache": "off",
                      "targets": [
                        { "name": "site", "app": { "url": "https://counter.test" } },
                        { "name": "phone", "app": { "url": "https://counter.test" } }
                      ]
                    }
                    """,
                    BaseUrl = "https://counter.test",
                }
            );

            Assert.Equal(0, outcome.ExitCode);
            var checkout = RunProject.ResultByTitle(outcome, "checkout").Attempts[0];
            Assert.True(checkout.Status == AttemptStatus.Passed, checkout.Error?.Code + ": " + checkout.Error?.Message);
            // The phone's run-level prepare (before any target runs) saw nothing; the two live guest hosts saw its A, the second also the first's B;
            // the later guest saw A again once both closed. Partial: no worker processes, no capacity limit, and the guests' metadata is not read.
            Assert.Equal(
                [
                    [],
                    ["A"],
                    ["A", "B"],
                    ["A"],
                ],
                prepares
            );
        }
        finally
        {
            project.Cleanup();
        }
    }
}
