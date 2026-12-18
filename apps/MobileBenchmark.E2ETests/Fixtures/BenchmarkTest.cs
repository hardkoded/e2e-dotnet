// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace MobileBenchmark.E2ETests.Fixtures;

/// <summary>
/// The suite's base class, the port of upstream's <c>tests/fixtures.ts</c>: <see cref="MobileAppTest"/> plus
/// <see cref="OpenScenarioAsync"/>. <see cref="MobileAppTest"/> installs the build once per run, which is upstream's
/// <c>build</c> fixture, and launches the app fresh before each test, which is upstream's <c>app.open()</c>.
/// </summary>
public abstract class BenchmarkTest : MobileAppTest
{
    /// <summary>The Login Form scenario's hardcoded account, which <c>Credentials.User("benchmark")</c> reads: upstream's <c>credentials.benchmark</c> of <c>e2e.config.ts</c>.</summary>
    [OneTimeSetUp]
    public void DeclareTheBenchmarkAccount()
    {
        Environment.SetEnvironmentVariable(
            "E2E_USER_BENCHMARK_USERNAME",
            Environment.GetEnvironmentVariable("E2E_USER_BENCHMARK_USERNAME") ?? "tester@tester.army"
        );
        Environment.SetEnvironmentVariable(
            "E2E_USER_BENCHMARK_PASSWORD",
            Environment.GetEnvironmentVariable("E2E_USER_BENCHMARK_PASSWORD") ?? "benchmark123"
        );
    }

    /// <summary>
    /// Opens one scenario from the home list. A row is found by its label, "&lt;name&gt;. " and the description. A scenario is
    /// up once its row has left the tree and its own header shows the route name (Bottom Tabs, the one route without a header, shows its home tab instead). The tap gets one more try when the
    /// list swallowed it, after a back when the row is already gone. <paramref name="launch"/> is upstream's third argument:
    /// a launch of the test's own, in place of the fresh launch <see cref="MobileAppTest"/> made before the test.
    /// </summary>
    protected async Task OpenScenarioAsync(string name, Func<Task>? launch = null)
    {
        if (launch is not null)
        {
            await launch().ConfigureAwait(false);
        }

        var row = Screen.GetByLabel($"{name}. ", exact: false);
        await Expect.That(row).ToBeVisibleAsync();
        var shown = name == "Bottom Tabs" ? Screen.GetByTestId("home-tab-content") : Screen.GetByText(name);
        await row.TapAsync();
        try
        {
            await Expect.That(row).ToBeHiddenAsync(TimeSpan.FromSeconds(10));
            await Expect.That(shown).ToBeVisibleAsync(timeout: TimeSpan.FromSeconds(10));
        }
        catch (TestException)
        {
            if (await row.IsHiddenAsync())
            {
                await MobileContext.BackAsync();
                await Expect.That(row).ToBeVisibleAsync();
            }

            await row.TapAsync();
            await Expect.That(row).ToBeHiddenAsync(TimeSpan.FromSeconds(10));
            await Expect.That(shown).ToBeVisibleAsync(timeout: TimeSpan.FromSeconds(10));
        }
    }

    /// <summary>
    /// Taps the tab with the given test id at the center of its box. The iOS runner refuses a tap on the tab node,
    /// whose touch point is covered by its interactive child, so the tap aims at the box's center point instead.
    /// </summary>
    protected async Task TapTabAtPointAsync(string testId)
    {
        var tab = Screen.GetByTestId(testId);
        var box = await tab.BoundingBoxAsync();
        if (box is null)
        {
            throw new InvalidOperationException($"tab {testId} has no box");
        }

        await Screen.TapAtAsync(new ScreenPoint(box.X + box.Width / 2, box.Y + box.Height / 2));
    }
}
