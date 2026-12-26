// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Tests.AgentAct;
using E2E.Tests.ScreenPinning;
using E2E.Tests.TraceCacheReplay;
using R = E2E.Reports;

namespace E2E.Tests.ContextCreate;

/// <summary>
/// Upstream: packages/e2e/tests/integration/context-create.test.ts, describe('a made context\'s own checks, and a name taken again'): what a made context's
/// agent recorded is saved when a check of the test's record confirmed it, and a name taken again keys apart from its first.
/// </summary>
public sealed class AMadeContextsOwnChecksAndANameTakenAgainTests(
    AMadeContextsOwnChecksAndANameTakenAgainTests.TheRun run
) : IClassFixture<AMadeContextsOwnChecksAndANameTakenAgainTests.TheRun>
{
    private static Context ContextOf(E2ESession session) => session.Context.Context!;

    private static IReadOnlyList<InMemoryTest> Suite() =>
        [new InMemoryTest("only the made context checks what its agent did", async session =>
            {
                var reviewer = await ContextOf(session).CreateAsync(new ContextOptions { Name = "reviewer" });
                await reviewer.App.OpenAsync();
                await reviewer.Agent.ActAsync("increment the counter");
                await Expect.That(reviewer.Screen.GetByRole("status", "Count")).ToHaveTextAsync("1");
            }), new InMemoryTest("nothing checks what the made context's agent did", async session =>
            {
                var reviewer = await ContextOf(session).CreateAsync(new ContextOptions { Name = "reviewer" });
                await reviewer.App.OpenAsync();
                await reviewer.Agent.ActAsync("increment the counter");
            }), new InMemoryTest("makes a context again under a closed one's name", async session =>
            {
                var first = await ContextOf(session).CreateAsync(new ContextOptions { Name = "Guest" });
                await first.App.OpenAsync();
                await first.Agent.ActAsync("increment the counter");
                await Expect.That(first.Screen.GetByRole("status", "Count")).ToHaveTextAsync("1");
                await first.CloseAsync();
                var again = await ContextOf(session).CreateAsync(new ContextOptions { Name = "guest" });
                await again.App.OpenAsync();
                await again.Agent.ActAsync("increment the counter");
                await Expect.That(again.Screen.GetByRole("status", "Count")).ToHaveTextAsync("1");
            })];

    private (string? Actor, R.CacheWrite? Write)[] ActsOf(string title)
    {
        var attempt = RunProject.ResultByTitle(run.Outcome, title).Attempts[0];
        Assert.True(attempt.Status == R.AttemptStatus.Passed, attempt.Error?.Code + ": " + attempt.Error?.Message);
        return
        [
            .. attempt
                .Steps.Where(step => step.Api == "agent.act")
                .Select(step => ((string?)step.Actor, step.Cache?.Write)),
        ];
    }

    [Fact]
    public void Saves_a_recording_that_only_a_check_of_the_made_context_confirmed_and_none_that_nothing_confirmed()
    {
        Assert.Equal([("reviewer", R.CacheWrite.Saved)], ActsOf("only the made context checks what its agent did"));
        Assert.Equal(
            [("reviewer", R.CacheWrite.Unconfirmed)],
            ActsOf("nothing checks what the made context's agent did")
        );
    }

    [Fact]
    public void Keys_the_second_context_of_a_name_apart_from_the_first_whatever_the_case_its_recordings_and_its_video()
    {
        const string title = "makes a context again under a closed one's name";
        Assert.Equal([("Guest", R.CacheWrite.Saved), ("guest", R.CacheWrite.Saved)], ActsOf(title));
        var recorded = TraceCacheFlows
            .ReadEntries(run.CacheDirectory)
            .Select(item => (item.Entry.Actor, item.Entry.CallIndex))
            .OrderBy(entry => entry.Actor, StringComparer.Ordinal)
            .ThenBy(entry => entry.CallIndex)
            .ToList();
        Assert.Equal([("Guest", 0), ("guest~2", 0), ("reviewer", 0)], recorded);
        var videos = RunProject
            .ResultByTitle(run.Outcome, title)
            .Attempts[0]
            .Artifacts.Where(artifact => artifact.Kind == R.ArtifactKind.Video && artifact.Actor is not null)
            .Select(video => (video.Actor, Path.GetFileName(video.Path)))
            .ToList();
        Assert.Equal([("Guest", "Guest.webm"), ("guest", "guest~2.webm")], videos);
    }

    // .NET-only: upstream shares one SoftFailures between an attempt's contexts, and no upstream `it` checks it.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_soft_check_that_failed_on_a_made_context_fails_the_test_and_keeps_what_it_had_not_checked_from_being_saved(
        bool closed
    )
    {
        var engine = new FakeScreensEngine(new FakeEngineBehavior { Navigation = true, Counter = true });
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = [new InMemoryTest("soft on the made context", async session =>
                        {
                            var reviewer = await ContextOf(session)
                                .CreateAsync(new ContextOptions { Name = "reviewer" });
                            await reviewer.App.OpenAsync();
                            await reviewer.Agent.ActAsync("increment the counter");
                            await Expect.Soft(reviewer.Screen.GetByRole("status", "Count")).ToHaveTextAsync("9");
                            await Expect.That(reviewer.Screen.GetByRole("status", "Count")).ToBeVisibleAsync();
                            if (closed)
                            {
                                await reviewer.CloseAsync();
                            }
                        })],
                    EngineHandle = engine.Handle,
                    Config = """{ "actionTimeout": 300, "assertionTimeout": 300, "cache": { "mode": "read-write" } }""",
                    Agents = new Dictionary<string, AgentOptions>
                    {
                        ["default"] = new AgentOptions { Executor = IncrementExecutor.Create(new ExecutorCalls()) },
                    },
                }
            );

            var attempt = RunProject.ResultByTitle(outcome, "soft on the made context").Attempts[0];
            Assert.Equal(R.AttemptStatus.Failed, attempt.Status);
            Assert.Equal("ASSERTION_FAILED", attempt.Error?.Code);
            Assert.StartsWith("1 soft assertion failed", attempt.Error?.Message);
            var act = Assert.Single(attempt.Steps, step => step.Api == "agent.act");
            Assert.Equal(R.CacheWrite.Unconfirmed, act.Cache?.Write);
        }
        finally
        {
            project.Cleanup();
        }
    }

    // .NET-only: no upstream `it` checks a soft failure beside a body that then throws or skips (upstream's `execute.ts`).
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task A_soft_check_stays_reported_when_the_body_then_throws_or_skips(bool made, bool skips)
    {
        var engine = new FakeScreensEngine(new FakeEngineBehavior { Navigation = true, Counter = true });
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = [new InMemoryTest("soft then stops", async session =>
                        {
                            var screen = session.Screen;
                            if (made)
                            {
                                var reviewer = await ContextOf(session)
                                    .CreateAsync(new ContextOptions { Name = "reviewer" });
                                await reviewer.App.OpenAsync();
                                screen = reviewer.Screen;
                            }
                            else
                            {
                                await session.App.OpenAsync();
                            }

                            await Expect.Soft(screen.GetByRole("status", "Count")).ToHaveTextAsync("9");
                            throw skips ? new SkipException("later") : new InvalidOperationException("hard");
                        })],
                    EngineHandle = engine.Handle,
                    Config = """{ "actionTimeout": 300, "assertionTimeout": 300 }""",
                }
            );

            var attempt = RunProject.ResultByTitle(outcome, "soft then stops").Attempts[0];
            Assert.Equal(R.AttemptStatus.Failed, attempt.Status);
            if (skips)
            {
                Assert.StartsWith("1 soft assertion failed", attempt.Error?.Message);
            }
            else
            {
                Assert.Equal("hard", attempt.Error?.Message);
                var soft = Assert.Single(attempt.SecondaryErrors);
                Assert.StartsWith("1 soft assertion failed", soft.Message);
            }
        }
        finally
        {
            project.Cleanup();
        }
    }

    /// <summary>The run of the suite, once for the class (upstream's <c>beforeAll</c>).</summary>
    public sealed class TheRun : IAsyncLifetime
    {
        private FixtureProject _project = null!;

        internal RunOutcome Outcome { get; private set; } = null!;

        internal string CacheDirectory => Path.Combine(_project.Dir, ".e2e", "cache");

        public async Task InitializeAsync()
        {
            var engine = new FakeScreensEngine(
                new FakeEngineBehavior
                {
                    Navigation = true,
                    Video = true,
                    Counter = true,
                }
            );
            _project = RunProject.CreateProject();
            Outcome = await RunProject.RunExistingAsync(
                _project,
                new RunProjectOptions
                {
                    Tests = Suite(),
                    EngineHandle = engine.Handle,
                    Config =
                        """{ "video": "on", "actionTimeout": 300, "assertionTimeout": 300, "cache": { "mode": "read-write" } }""",
                    Agents = new Dictionary<string, AgentOptions>
                    {
                        ["default"] = new AgentOptions { Executor = IncrementExecutor.Create(new ExecutorCalls()) },
                    },
                }
            );
        }

        public Task DisposeAsync()
        {
            _project.Cleanup();
            return Task.CompletedTask;
        }
    }
}
