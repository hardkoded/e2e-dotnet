// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;
using E2E.Tests.ScreenPinning;
using R = E2E.Reports;

namespace E2E.Tests.StepTimeoutZero;

/// <summary>
/// Upstream: packages/e2e/tests/integration/step-timeout-zero.test.ts, describe('timeout: 0 on an engine with no session deadline'). A step's
/// <c>timeout: 0</c> sets no deadline of its own. In an <c>@e2e-dev/core</c> context or a made one, which have no test deadline, the engine still gets a
/// finite budget, no longer than the longest timer the runtime holds. The port's counter page is the testbed's <c>/speed</c> (status "Count", button
/// "Increment"), where upstream's fixture app names its status "Counter". The first two <c>it</c>s are partial: the port's longest budget is <c>Time.Unbounded</c> (a day), where upstream hands the engine <c>MAX_TIMER_MS</c>, and <c>bounds the named client by the test deadline</c> is not ported (the port has no named client in <c>e2e run</c> to bound by the test deadline). Real browser <c>it</c>s are <c>[Trait("TestCategory", "RealModel")]</c>.
/// </summary>
public sealed class TimeoutZeroOnAnEngineWithNoSessionDeadlineTests
{
    private static readonly LaunchApp FakeApp = new() { Url = "https://counter.test" };

    private static readonly ActionOptions NoDeadline = new() { Timeout = TimeSpan.Zero };

    /// <summary>Every budget the engine got is finite, and the <c>timeout: 0</c> tap's locate got the longest budget the port hands an engine, <see cref="global::E2E.Internal.Time.Unbounded"/> (upstream's <c>MAX_TIMER_MS</c>).</summary>
    private static void ExpectFiniteBudgets(IEnumerable<FakeOperation> operations)
    {
        var budgets = operations
            .Where(operation => operation.Method == "locate")
            .Select(operation => operation.Timeout)
            .ToList();
        foreach (var budget in budgets)
        {
            Assert.NotNull(budget);
            Assert.True(budget <= global::E2E.Internal.Time.Unbounded);
        }

        Assert.Contains((TimeSpan?)global::E2E.Internal.Time.Unbounded, budgets);
    }

    [Fact]
    public async Task Partial_Sends_the_fake_engine_a_finite_budget_from_an_E2E_Dev_Core_context()
    {
        var fake = new FakeScreensEngine(new FakeEngineBehavior { Navigation = true, Counter = true });
        var dir = Directory.CreateTempSubdirectory("e2e-timeout-zero-").FullName;
        try
        {
            await using var context = await Launch.LaunchAsync(
                fake.Engine,
                new LaunchOptions
                {
                    App = FakeApp,
                    Cwd = dir,
                    Env = new Dictionary<string, string?>(),
                }
            );
            await context.Screen.NavigateAsync("/");
            await context.Screen.GetByRole("button", "Increment").TapAsync(NoDeadline);
            Assert.Equal("1", await context.Screen.GetByRole("status", "Count").TextContentAsync());

            ExpectFiniteBudgets(fake.Operations);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task Partial_Sends_the_fake_engine_a_finite_budget_from_a_context_create_context_in_e2e_run()
    {
        var fake = new FakeScreensEngine(new FakeEngineBehavior { Navigation = true, Counter = true });
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = [new InMemoryTest("taps with timeout 0 in a made context", async session =>
                        {
                            await session.App.OpenAsync();
                            var guest = await session.Context.Context!.CreateAsync(
                                new ContextOptions { Name = "guest" }
                            );
                            await guest.Screen.NavigateAsync("/");
                            await guest.Screen.GetByRole("button", "Increment").TapAsync(NoDeadline);
                            await Expect.That(guest.Screen.GetByRole("status", "Count")).ToHaveTextAsync("1");
                        })],
                    EngineDefinition = fake.Engine,
                }
            );

            var attempt = RunProject.ResultByTitle(outcome, "taps with timeout 0 in a made context").Attempts[0];
            Assert.Equal(R.AttemptStatus.Passed, attempt.Status);
            // The made context is the attempt's second handle: its operations are the ones outside the test's own attempt.
            ExpectFiniteBudgets(fake.Operations.Where(operation => operation.AttemptId != attempt.Id));
        }
        finally
        {
            project.Cleanup();
        }
    }

    /// <summary>The port's fixture app: upstream's counter page, served by <see cref="TinySite"/>.</summary>
    private const string CounterPage = """
        <!doctype html><title>Counter</title>
        <button id="increment">Increment</button>
        <output role="status" aria-label="Counter">0</output>
        <script>
          let count = 0;
          document.getElementById('increment').addEventListener('click', () => {
            count += 1;
            document.querySelector('output').textContent = String(count);
          });
        </script>
        """;

    [Fact]
    [Trait("TestCategory", "RealModel")]
    public async Task Taps_in_a_real_browser_from_an_E2E_Dev_Core_context()
    {
        using var site = await TinySite.StartAsync(CounterPage);
        var dir = Directory.CreateTempSubdirectory("e2e-timeout-zero-").FullName;
        try
        {
            await using var context = await Launch.LaunchAsync(
                WebEngine.Create(new WebEngineOptions { Headless = true }),
                new LaunchOptions
                {
                    App = new LaunchApp { Url = site.Url },
                    Cwd = dir,
                    Env = new Dictionary<string, string?>(),
                }
            );
            await context.Screen.NavigateAsync("/");
            await context.Screen.GetByRole("button", "Increment").TapAsync(NoDeadline);
            Assert.Equal("1", await context.Screen.GetByRole("status", "Counter").TextContentAsync());
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    [Trait("TestCategory", "RealModel")]
    public async Task Taps_in_a_real_browser_from_a_context_create_context_in_e2e_run()
    {
        using var site = await TinySite.StartAsync(CounterPage);
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = [new InMemoryTest("taps with timeout 0 in a made context", async session =>
                        {
                            await session.App.OpenAsync();
                            var guest = await session.Context.Context!.CreateAsync(
                                new ContextOptions { Name = "guest" }
                            );
                            await guest.Screen.NavigateAsync("/");
                            await guest.Screen.GetByRole("button", "Increment").TapAsync(NoDeadline);
                            await Expect.That(guest.Screen.GetByRole("status", "Counter")).ToHaveTextAsync("1");
                        })],
                    EngineDefinition = WebEngine.Create(new WebEngineOptions { Headless = true }),
                    BaseUrl = site.Url,
                    Config = """{ "cache": { "mode": "off" }, "timeout": 60000 }""",
                }
            );

            var result = RunProject.ResultByTitle(outcome, "taps with timeout 0 in a made context");
            Assert.Null(result.Attempts[0].Error);
            Assert.Equal(R.ResultStatus.Passed, result.Status);
        }
        finally
        {
            project.Cleanup();
        }
    }
}
