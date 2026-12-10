// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Internal;
using E2E.Tests.Core;

namespace E2E.Tests.ExpectPollScope;

/// <summary>
/// Upstream: packages/e2e/tests/integration/expect-poll-scope.test.ts, describe('toPass defaults in a project'). The run is the in-memory one, so the
/// report is not a report document and its schema is not checked.
/// </summary>
public sealed class ToPassDefaultsInAProjectTests
{
    private static SuiteHook Hook(string kind, Func<Task> run) =>
        new()
        {
            Kind = kind,
            Names = [],
            Fixtures = [],
            Fn = _ => run(),
        };

    private static async Task<Exception?> Caught(Func<Task> run)
    {
        try
        {
            await run();
            return null;
        }
        catch (Exception error)
        {
            return error;
        }
    }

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

    [Fact]
    public async Task Lets_a_beforeAll_poll_read_finish_past_the_original_hook_deadline()
    {
        var scope = new InMemoryScope([Hook("beforeAll", async () =>
                {
                    var reads = 0;
                    await Expect
                        .Poll(async () =>
                        {
                            await Task.CompletedTask;
                            if (++reads == 1)
                            {
                                TestTimeout.SetRunningTestTimeout(null, TimeSpan.FromSeconds(10));
                            }

                            await Task.Delay(1_400);
                            return true;
                        })
                        .ToBeAsync(true);
                    Expect.That(reads).ToBe(1);
                })], []);
        var outcome = await RunAsync(
            """{ "timeout": 1000 }""",
            new InMemoryTest("runs after the extended hook", _ => Task.CompletedTask) { Scopes = [scope] }
        );
        Assert.Empty(outcome.Report.Run.Errors);
        Assert.Equal(
            E2E.Reports.ResultStatus.Passed,
            RunProject.ResultByTitle(outcome, "runs after the extended hook").Status
        );
    }

    [Fact]
    public async Task Reads_the_config_and_applies_call_overrides_independently()
    {
        // beforeAll and afterAll read the same defaults as the bodies: toPass 200 ms, assertionTimeout 75 ms.
        async Task ReadsTheConfig()
        {
            var pass = await Caught(() =>
                Expect.That(new Action(() => throw new InvalidOperationException("not ready"))).ToPassAsync()
            );
            Assert.Contains("timed out after 200 ms", pass?.Message);
        }

        var scope = new InMemoryScope([Hook("beforeAll", async () =>
                {
                    await ReadsTheConfig();
                    var poll = await Caught(() => Expect.Poll(() => false).ToBeAsync(true));
                    Assert.Contains("timed out after 75 ms", poll?.Message);
                })], [Hook("afterAll", ReadsTheConfig)]);
        var tries = 0;
        var otherTries = 0;
        var outcome = await RunAsync(
            """{ "assertionTimeout": 75, "toPass": { "timeout": 200, "intervals": [5000] } }""",
            new InMemoryTest("uses the config timeout", _ =>
                Expect.That(() => Expect.That(false).ToBe(true)).ToPassAsync()
            )
            {
                Scopes = [scope],
            },
            new InMemoryTest("overrides the timeout and keeps the config intervals", _ =>
                Expect
                    .That(() => Expect.That(Interlocked.Increment(ref tries)).ToBe(2))
                    .ToPassAsync(new PassOptions { Timeout = TimeSpan.FromMilliseconds(350) })
            ),
            new InMemoryTest("overrides the intervals", _ =>
                Expect
                    .That(() => Expect.That(Interlocked.Increment(ref otherTries)).ToBe(2))
                    .ToPassAsync(new PassOptions { Intervals = [TimeSpan.FromMilliseconds(10)] })
            )
        );
        var failed = RunProject.ResultByTitle(outcome, "uses the config timeout").Attempts[0].Error;
        Assert.Equal("ASSERTION_FAILED", failed?.Code);
        Assert.Contains("timed out after 200 ms", failed?.Message);
        var overridden = RunProject
            .ResultByTitle(outcome, "overrides the timeout and keeps the config intervals")
            .Attempts[0]
            .Error;
        Assert.Equal("ASSERTION_FAILED", overridden?.Code);
        Assert.Equal("expect(...).toPass() timed out after 350 ms\nlast: expected 1 to be 2", overridden?.Message);
        Assert.Equal(
            E2E.Reports.ResultStatus.Passed,
            RunProject.ResultByTitle(outcome, "overrides the intervals").Status
        );
        Assert.Empty(outcome.Report.Run.Errors);
    }

    [Fact]
    public async Task Uses_the_hook_deadline_for_toPass_without_a_timeout_in_beforeAll_and_afterAll()
    {
        var never = () => Expect.That(() => new TaskCompletionSource().Task).ToPassAsync();
        var outcome = await RunAsync(
            """{ "timeout": 200, "cleanupTimeout": 200 }""",
            new InMemoryTest("blocked by its beforeAll", _ => Task.CompletedTask)
            {
                Scopes = [new InMemoryScope([Hook("beforeAll", never)], [], "beforeAll deadline")],
            },
            new InMemoryTest("passes before its afterAll", _ => Task.CompletedTask)
            {
                Scopes = [new InMemoryScope([], [Hook("afterAll", never)], "afterAll deadline")],
            }
        );
        var errors = outcome.Report.Run.Errors.Select(error => (error.Code, error.Phase, error.Message)).ToList();
        Assert.Contains(
            (
                "HOOK_FAILED",
                (E2E.Reports.ErrorPhase?)E2E.Reports.ErrorPhase.BeforeAll,
                "beforeAll failed: beforeAll hook timed out"
            ),
            errors
        );
        Assert.Contains(
            (
                "HOOK_FAILED",
                (E2E.Reports.ErrorPhase?)E2E.Reports.ErrorPhase.AfterAll,
                "afterAll failed: afterAll hook timed out"
            ),
            errors
        );
        Assert.Equal(
            E2E.Reports.ResultStatus.Passed,
            RunProject.ResultByTitle(outcome, "passes before its afterAll").Status
        );
    }

    [Theory]
    [InlineData("beforeAll")]
    [InlineData("afterAll")]
    public async Task Reports_the_last_failed_toPass_try_when_a_hook_times_out(string kind)
    {
        var tries = 0;
        var hook = Hook(kind, () => Expect
                .That(async () =>
                {
                    if (Interlocked.Increment(ref tries) == 1)
                    {
                        throw new InvalidOperationException("db not ready");
                    }

                    await new TaskCompletionSource().Task;
                })
                .ToPassAsync());
        var scope = kind == "beforeAll" ? new InMemoryScope([hook], []) : new InMemoryScope([], [hook]);
        var outcome = await RunAsync(
            """{ "timeout": 200, "cleanupTimeout": 200 }""",
            new InMemoryTest("runs with a suite hook", _ => Task.CompletedTask) { Scopes = [scope] }
        );
        var error = Assert.Single(outcome.Report.Run.Errors);
        Assert.Equal("HOOK_FAILED", error.Code);
        Assert.Matches(
            new Regex(
                $"^{kind} failed: {kind} hook timed out\\n.*\\nlast: db not ready\\z",
                RegexOptions.Singleline,
                TimeSpan.FromSeconds(5)
            ),
            error.Message
        );
    }
}
