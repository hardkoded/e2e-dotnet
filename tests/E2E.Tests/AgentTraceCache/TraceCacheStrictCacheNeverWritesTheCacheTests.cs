// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Reports;

namespace E2E.Tests.AgentTraceCache;

/// <summary>Upstream: packages/e2e/tests/integration/agent-trace-cache.test.ts, describe('trace cache: --strict-cache never writes the cache').</summary>
public sealed class TraceCacheStrictCacheNeverWritesTheCacheTests
{
    private static RunProjectOptions Options(
        TwoTapCounter.ExecutorRecord record,
        bool strictCache,
        IReadOnlyList<InMemoryTest>? tests = null
    ) =>
        TwoTapCounter.RunOptions(record) with
        {
            Config = """{ "cache": { "mode": "read-write" }, "retries": 1 }""",
            StrictCache = strictCache,
            Tests = tests ?? TwoTapCounter.Suite(),
        };

    [Fact]
    public async Task Replays_on_a_retry_and_leaves_the_entry_exactly_as_recorded_when_the_first_attempt_fails()
    {
        var project = RunProject.CreateProject();
        var cacheDirectory = Path.Combine(project.Dir, ".e2e", "cache");
        var failOnce = Path.Combine(project.Dir, "fail-once");

        // The suite fails its first attempt, after the step, when the marker file exists.
        IReadOnlyList<InMemoryTest> suite = [new InMemoryTest(TwoTapCounter.Title, async session =>
            {
                await session.Screen.NavigateAsync("/");
                await session.Agent.ActAsync(TwoTapCounter.Instruction);
                if (File.Exists(failOnce))
                {
                    File.Delete(failOnce);
                    throw new InvalidOperationException("the first attempt fails before anything verified the step");
                }

                await Expect.That(session.Screen.GetByRole("status")).ToHaveTextAsync("2");
            })];
        try
        {
            var recording = await RunProject.RunExistingAsync(
                project,
                Options(new TwoTapCounter.ExecutorRecord(), false, suite)
            );
            Assert.Equal(0, recording.ExitCode);
            var recorded = TwoTapCounter.FileState(cacheDirectory);
            var entry = RecordingFiles.KeyOf(Directory.GetFiles(cacheDirectory, RecordingFiles.Pattern).Single());

            await File.WriteAllTextAsync(failOnce, "");
            var strict = new TwoTapCounter.ExecutorRecord();
            var outcome = await RunProject.RunExistingAsync(project, Options(strict, true, suite));
            Assert.Equal(0, outcome.ExitCode);
            var attempts = RunProject.ResultByTitle(outcome, TwoTapCounter.Title).Attempts;
            Assert.Equal([AttemptStatus.Failed, AttemptStatus.Passed], attempts.Select(attempt => attempt.Status));
            Assert.Equal(0, strict.Calls);
            foreach (var attempt in attempts)
            {
                var cached = Assert.Single(attempt.Steps, step => step.Api == "agent.act").Cache!;
                Assert.Equal(
                    (E2E.Reports.CacheMode.SelfFinalized, 2, 2, entry),
                    (cached.Mode, cached.ReplayedActions, cached.TotalActions, cached.Entry)
                );
            }

            Assert.Equal(recorded, TwoTapCounter.FileState(cacheDirectory));
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Fact]
    public async Task Partial_Fails_a_never_recorded_step_with_REPLAY_MISSING_on_every_attempt_without_running_or_recording_it()
    {
        var project = RunProject.CreateProject();
        try
        {
            var strict = new TwoTapCounter.ExecutorRecord();
            var outcome = await RunProject.RunExistingAsync(project, Options(strict, true));
            Assert.Equal(2, outcome.ExitCode);
            Assert.Equal(0, strict.Calls);
            var attempts = RunProject.ResultByTitle(outcome, TwoTapCounter.Title).Attempts;
            // Partial: upstream expects one attempt, since a configuration failure consumes no retry. The port has no retry policy
            // (isRetryEligible): the in-memory run retries any failure, so the test checks every attempt instead.
            foreach (var attempt in attempts)
            {
                var step = Assert.Single(attempt.Steps, candidate => candidate.Api == "agent.act");
                Assert.Equal("REPLAY_MISSING", step.Error?.Code);
                Assert.Contains(
                    "this step has no recording, and cache.strict hands no step to the agent; record it with a read-write run without --strict-cache and commit the new entry under .e2e/cache",
                    step.Error?.Message,
                    StringComparison.Ordinal
                );
                Assert.Equal(
                    (E2E.Reports.CacheMode.Missed, E2E.Reports.CacheMissReason.NoEntry, 0),
                    (step.Cache?.Mode, step.Cache?.Reason, step.Cache?.ReplayedActions)
                );
            }

            Assert.False(Directory.Exists(Path.Combine(project.Dir, ".e2e", "cache")));
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Fact]
    public async Task Fails_the_step_of_an_executor_that_declares_cache_off_without_running_it()
    {
        var project = RunProject.CreateProject();
        try
        {
            var record = new TwoTapCounter.ExecutorRecord();
            var uncached = Options(record, true) with
            {
                Agents = new Dictionary<string, AgentOptions>
                {
                    ["default"] = new AgentOptions { Executor = TwoTapCounter.Executor(record, ExecutorCache.Off) },
                },
            };
            var outcome = await RunProject.RunExistingAsync(project, uncached);
            Assert.Equal(2, outcome.ExitCode);
            Assert.Equal(0, record.Calls);
            var step = Assert.Single(
                RunProject.ResultByTitle(outcome, TwoTapCounter.Title).Attempts[0].Steps,
                candidate => candidate.Api == "agent.act"
            );
            Assert.Equal("REPLAY_MISSING", step.Error?.Code);
            Assert.Contains(
                "executor \"two-tap-executor\" declares cache: 'off'",
                step.Error?.Message,
                StringComparison.Ordinal
            );
        }
        finally
        {
            project.Cleanup();
        }
    }
}
