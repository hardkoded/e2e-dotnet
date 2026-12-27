// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.AgentTraceCache;

/// <summary>Upstream runs a test project through the runner. The port runs the same test body in a session.</summary>
public sealed class TraceCacheUnconfirmedTracesAreWithheldAndPoisonedEntriesEvictedTests
{
    [Fact]
    public async Task Teardown_steps_passing_after_the_failure_cannot_confirm_the_implicated_trace()
    {
        var directory = BillingSession.TempCache();
        var failed = false;
        await using (var session = await BillingSession.StartAsync(directory, () => { }, attempt: 1, () => failed))
        {
            await session.Screen.NavigateAsync("/settings/billing");
            await session.Agent.ActAsync("upgrade the workspace to the Pro plan");
            failed = true;

            // The teardown passes after the body failed.
            await session.Agent.AssertAsync("the invoice preview shows a prorated amount");
            await Expect.That(session.Screen.GetByRole("status", "Pro")).ToBeVisibleAsync();
            session.Complete(new TestException("TEST_FAILED", "the body failed before teardown"));
        }

        Assert.Equal(0, BillingSession.CachedEntries(directory));
    }

    [Fact]
    public async Task Evicts_a_previously_good_entry_once_its_flow_is_implicated_in_a_failure()
    {
        var directory = BillingSession.TempCache();
        await BillingSession.RecordAsync(directory);
        Assert.Single(BillingSession.Entries(directory));

        // Same instruction, stricter assertion: the replay finishes the step, the assertion fails.
        var calls = 0;
        await using (var session = await BillingSession.StartAsync(directory, () => calls++, attempt: 1))
        {
            await session.Screen.NavigateAsync("/settings/billing");
            await session.Agent.ActAsync("upgrade the workspace to the Pro plan");
            var error = await Assert.ThrowsAsync<TestException>(() =>
                Expect
                    .That(session.Screen.GetByRole("status", "Enterprise"))
                    .ToBeVisibleAsync(timeout: TimeSpan.FromMilliseconds(100))
            );
            session.Complete(error);
        }

        Assert.Equal(0, calls);
        Assert.Empty(BillingSession.Entries(directory));
    }

    [Fact]
    public async Task Evicts_an_entry_a_soft_check_failed_on_although_a_later_check_passed()
    {
        var project = RunProject.CreateProject();
        try
        {
            await RunProject.RunExistingAsync(project, TwoTapCounter.RunOptions(new TwoTapCounter.ExecutorRecord()));
            var outcome = await RunSuiteAsync(project, async session =>
            {
                await session.Screen.NavigateAsync("/");
                await session.Agent.ActAsync(TwoTapCounter.Instruction);
                await Expect
                    .Soft(session.Screen.GetByRole("status"))
                    .ToHaveTextAsync("3", timeout: TimeSpan.FromMilliseconds(500));
                await Expect.That(session.Screen.GetByRole("status")).ToBeVisibleAsync();
            });

            Assert.Equal(E2E.Reports.CacheWrite.Evicted, TwoTapCounter.ActStep(outcome).Cache?.Write);
            Assert.Empty(Directory.GetFiles(Path.Combine(project.Dir, ".e2e", "cache"), RecordingFiles.Pattern));
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Theory]
    [InlineData("ran after a soft failure and was checked afterwards", true)]
    [InlineData("was checked before a soft failure", false)]
    public async Task Saves_a_step_that(string when, bool failsFirst)
    {
        _ = when;
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunSuiteAsync(project, async session =>
            {
                async Task SoftFailureAsync() =>
                    await Expect
                        .Soft(session.Screen.GetByRole("status"))
                        .ToHaveTextAsync("9", timeout: TimeSpan.FromMilliseconds(500));

                await session.Screen.NavigateAsync("/");
                if (failsFirst)
                {
                    await SoftFailureAsync();
                }

                await session.Agent.ActAsync(TwoTapCounter.Instruction);
                await Expect.That(session.Screen.GetByRole("status")).ToHaveTextAsync("2");
                if (!failsFirst)
                {
                    await SoftFailureAsync();
                }
            });

            Assert.Equal(1, outcome.ExitCode);
            Assert.Equal(E2E.Reports.CacheWrite.Saved, TwoTapCounter.ActStep(outcome).Cache?.Write);
        }
        finally
        {
            project.Cleanup();
        }
    }

    // .NET-only: a soft toPass throws the poll's error, not the error of the step that failed inside it.
    [Fact]
    public async Task Saves_a_step_that_ran_after_a_soft_to_pass_failure()
    {
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunSuiteAsync(project, async session =>
            {
                await session.Screen.NavigateAsync("/");
                await Expect
                    .Soft(
                        session.Screen,
                        (Func<Task>)(
                            () =>
                                Expect
                                    .That(session.Screen.GetByRole("status"))
                                    .ToHaveTextAsync("9", timeout: TimeSpan.FromMilliseconds(100))
                        )
                    )
                    .ToPassAsync(new PassOptions { Timeout = TimeSpan.FromMilliseconds(300) });
                await session.Agent.ActAsync(TwoTapCounter.Instruction);
                await Expect.That(session.Screen.GetByRole("status")).ToHaveTextAsync("2");
            });

            Assert.Equal(1, outcome.ExitCode);
            Assert.Equal(E2E.Reports.CacheWrite.Saved, TwoTapCounter.ActStep(outcome).Cache?.Write);
        }
        finally
        {
            project.Cleanup();
        }
    }

    private static Task<RunOutcome> RunSuiteAsync(FixtureProject project, Func<E2ESession, Task> body) =>
        RunProject.RunExistingAsync(
            project,
            TwoTapCounter.RunOptions(new TwoTapCounter.ExecutorRecord()) with
            {
                Tests = [new InMemoryTest(TwoTapCounter.Title, body)],
            }
        );

    [Fact]
    public async Task Keeps_a_recording_whose_only_check_is_a_screenshot_comparison_the_run_ignores()
    {
        var directory = BillingSession.TempCache();
        for (var run = 1; run <= 2; run++)
        {
            var calls = 0;
            await using (
                var session = await BillingSession.StartAsync(
                    directory,
                    () => calls++,
                    attempt: 1,
                    ignoreSnapshots: true
                )
            )
            {
                await session.Screen.NavigateAsync("/settings/billing");
                await session.Agent.ActAsync("upgrade the workspace to the Pro plan");
                await Expect.That(session.Screen).ToHaveScreenshotAsync("billing.png");
                session.Complete();

                // The replay is still checked by nothing else, and its entry stays.
                if (run == 2)
                {
                    Assert.Equal(0, calls);
                }
            }

            Assert.Single(BillingSession.Entries(directory));
        }
    }
}
