// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Tests.Core;

namespace E2E.Tests.ExpectPollScope;

/// <summary>
/// Upstream: packages/e2e/tests/integration/expect-poll-scope.test.ts, describe('expect.poll defaults in a project'). The run is the in-memory one,
/// so the report is not a report document and its schema is not checked.
/// </summary>
public sealed class ExpectPollDefaultsInAProjectTests
{
    private static SuiteHook Suite(string kind, Func<Task> run) =>
        new()
        {
            Kind = kind,
            Names = [],
            Fixtures = [],
            Fn = _ => run(),
        };

    private static TestHook Each(string kind, Func<Task> run) =>
        new()
        {
            Kind = kind,
            Names = [],
            Fixtures = [],
            Fn = _ => run(),
        };

    private static async Task<RunOutcome> RunAsync(string config, params InMemoryTest[] tests)
    {
        var project = RunProject.CreateProject();
        try
        {
            return await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    EngineHandle = E2E.Engine.EngineHandleAdapter.ToHandle(new CoreFakeEngine()),
                    Config = config,
                    Tests = tests,
                }
            );
        }
        finally
        {
            project.Cleanup();
        }
    }

#pragma warning disable CS0618 // The deprecated Interval option is one of the calls this test covers.
    [E2E.SlopwatchSuppress("SW003", "The poll is expected to time out; the read count is what the test checks")]
    private static async Task LogReadsAsync(string phase, List<string> log, PollOptions? options = null)
    {
        var reads = 0;
        try
        {
            await Expect
                .Poll(
                    () =>
                    {
                        reads += 1;
                        return reads;
                    },
                    options
                )
                .ToBeAsync(2);
        }
        catch (TestException)
        {
            // The poll is expected to time out; the read count is what the test checks.
        }

        log.Add(phase + " " + reads);
    }
#pragma warning restore CS0618

#pragma warning disable CS0618 // The deprecated Interval option is one of the calls this test covers.
    [Theory]
    [InlineData(", \"poll\": { \"intervals\": [5000] }", 1)]
    [InlineData("", 2)]
    public async Task Uses_the_configured_or_default_intervals_in_the_body_and_every_hook_under_the_intervals_of_a_call(
        string poll,
        int reads
    )
    {
        var log = new List<string>();
        var scope = new InMemoryScope(
            [Suite("beforeAll", () => LogReadsAsync("beforeAll", log))],
            [Suite("afterAll", () => LogReadsAsync("afterAll", log))]
        )
        {
            BeforeEach = [Each("beforeEach", () => LogReadsAsync("beforeEach", log))],
            AfterEach = [Each("afterEach", () => LogReadsAsync("afterEach", log))],
        };
        var outcome = await RunAsync(
            $$"""{ "expect": { "timeout": 1000{{poll}} } }""",
            new InMemoryTest("polls", async _ =>
            {
                await LogReadsAsync("body", log);
                await LogReadsAsync(
                    "call intervals",
                    log,
                    new PollOptions { Intervals = [TimeSpan.FromMilliseconds(10)] }
                );
                await LogReadsAsync("call interval", log, new PollOptions { Interval = TimeSpan.FromMilliseconds(10) });
            }) { Scopes = [scope] }
        );
        Assert.Empty(outcome.Report.Run.Errors);
        Assert.Equal(E2E.Reports.ResultStatus.Passed, RunProject.ResultByTitle(outcome, "polls").Status);
        Assert.Equal(
            [
                $"beforeAll {reads}",
                $"beforeEach {reads}",
                $"body {reads}",
                "call intervals 2",
                "call interval 2",
                $"afterEach {reads}",
                $"afterAll {reads}",
            ],
            log
        );
    }
#pragma warning restore CS0618
}
