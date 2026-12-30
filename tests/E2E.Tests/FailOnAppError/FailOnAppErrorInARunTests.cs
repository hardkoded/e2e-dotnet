// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Tests.Store;
using static E2E.Tests.FailOnAppError.FailOnAppErrorKit;

namespace E2E.Tests.FailOnAppError;

/// <summary>
/// Upstream's <c>describe('failOnAppError in a run')</c> (<c>packages/e2e/tests/integration/fail-on-app-error.test.ts</c>): through the
/// in-memory runner, a test whose app threw an error nothing caught fails with <c>APP_ERROR</c> when the config or its own option turns it on.
/// </summary>
[Collection(ProcessEnvironment.Name)]
public sealed class FailOnAppErrorInARunTests : IDisposable
{
    private static readonly InMemoryTest[] Suite =
    [
        new("passes on a quiet page", session => session.Screen.NavigateAsync("/quiet")),
        new("fails on a page that throws", session => session.Screen.NavigateAsync("/boom")),
        new("fails on an error in a client it launched", async session =>
        {
            await session.Screen.NavigateAsync("/quiet");
            var made = await session.LaunchAsync(new TestLaunchOptions { Name = "made" });
            await made.Screen.NavigateAsync("/boom-made");
            await made.CloseAsync();
        }),
        new("fails on an error a client it left open throws as it closes", async session =>
        {
            await session.Screen.NavigateAsync("/quiet");
            var made = await session.LaunchAsync(new TestLaunchOptions { Name = "left-open" });
            await made.Screen.NavigateAsync("/throws-on-close");
        }),
        new("keeps its own failure", async session =>
        {
            await session.Screen.NavigateAsync("/boom");
            throw new InvalidOperationException("the test failed first");
        }),
        new("retries", session =>
            session.Screen.NavigateAsync(Interlocked.Increment(ref _tries) == 1 ? "/boom" : "/quiet")
        )
        {
            Retries = 1,
        },
        new("marked to fail", session => session.Screen.NavigateAsync("/boom")) { ExpectedFailure = "planted bug" },
        new("redacts a secret", session => session.Screen.NavigateAsync("/boom-secret")),
        new("redacts a key set after the error", async session =>
        {
            await session.Screen.NavigateAsync("/boom-late");
            Environment.SetEnvironmentVariable("OPENAI_API_KEY", LateKey);
        }),
        new("counts every error", session => session.Screen.NavigateAsync("/boom-many")),
        new("counts an error in afterEach", session => session.Screen.NavigateAsync("/quiet"))
        {
            Scopes =
            [
                new InMemoryScope([], [])
                {
                    AfterEach =
                    [
                        new TestHook
                        {
                            Kind = "afterEach",
                            Names = ["screen"],
                            Fn = fixtures => ((Screen)fixtures["screen"]!).NavigateAsync("/boom-teardown"),
                        },
                    ],
                },
            ],
        },
        new("shows the screen the app threw on", session => session.Screen.NavigateAsync("/boom-screen"))
        {
            Scopes =
            [
                new InMemoryScope([], [])
                {
                    AfterEach =
                    [
                        new TestHook
                        {
                            Kind = "afterEach",
                            Names = ["screen"],
                            Fn = fixtures => ((Screen)fixtures["screen"]!).NavigateAsync("/torn-down"),
                        },
                    ],
                },
            ],
        },
        new("member that opts out", session => session.Screen.NavigateAsync("/boom-member"))
        {
            FailOnAppError = false,
            Scopes = [new InMemoryScope([], [], "members") { Serial = true, FailOnAppError = true }],
        },
        new("member after it", session => session.Screen.NavigateAsync("/quiet"))
        {
            Scopes = [new InMemoryScope([], [], "members") { Serial = true, FailOnAppError = true }],
        },
        new("member that throws", session => session.Screen.NavigateAsync("/boom-last"))
        {
            Scopes = [new InMemoryScope([], [], "members") { Serial = true, FailOnAppError = true }],
        },
    ];

    private static int _tries;

    private readonly string? _providerKey = Environment.GetEnvironmentVariable("OPENAI_API_KEY");

    public void Dispose() => Environment.SetEnvironmentVariable("OPENAI_API_KEY", _providerKey);

    [Fact]
    public async Task Fails_a_test_whose_app_threw_in_its_own_context_a_client_it_launched_or_afterEach_and_passes_one_whose_app_did_not()
    {
        _tries = 0;
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = Suite,
                    EngineDefinition = new ThrowingEngine().Definition,
                    Config = $$"""
                    {
                      "cache": "off",
                      "failOnAppError": true,
                      "secrets": { "token": "{{SecretToken}}" }
                    }
                    """,
                    BaseUrl = "https://counter.test",
                }
            );

            var own = ErrorOf(outcome, "fails on a page that throws");
            Assert.NotNull(own);
            Assert.Equal("APP_ERROR", own!.Code);
            Assert.Equal("test", own.Category.ToString().ToLowerInvariant());
            Assert.Equal(E2E.Reports.ErrorPhase.Body, own.Phase);
            Assert.Equal(
                $"the app threw an error nothing caught, and failOnAppError is on: \"TypeError: failed /boom\"{Hint}",
                own.Message
            );
            Assert.Equal(
                E2E.Reports.ResultStatus.Passed,
                RunProject.ResultByTitle(outcome, "passes on a quiet page").Status
            );
            Assert.Contains(
                "\"TypeError: failed /boom-made\"",
                ErrorOf(outcome, "fails on an error in a client it launched")?.Message
            );
            Assert.Contains(
                "\"TypeError: thrown as it closed\"",
                ErrorOf(outcome, "fails on an error a client it left open throws as it closes")?.Message
            );
            var afterEach = ErrorOf(outcome, "counts an error in afterEach");
            Assert.NotNull(afterEach);
            Assert.Equal(E2E.Reports.ErrorPhase.AfterEach, afterEach!.Phase);
            Assert.Contains("\"TypeError: failed /boom-teardown\"", afterEach.Message);
            Assert.NotNull(outcome.Report);
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Fact]
    public async Task Keeps_the_failure_the_test_met_first_passes_a_test_marked_to_fail_for_it_and_retries()
    {
        _tries = 0;
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = Suite,
                    EngineDefinition = new ThrowingEngine().Definition,
                    Config = """{ "cache": "off", "failOnAppError": true }""",
                    BaseUrl = "https://counter.test",
                }
            );

            var kept = RunProject.ResultByTitle(outcome, "keeps its own failure");
            Assert.Equal("ERROR", kept.Attempts[0].Error?.Code);
            Assert.Equal("the test failed first", kept.Attempts[0].Error?.Message);
            Assert.Empty(kept.Attempts[0].SecondaryErrors);
            var marked = RunProject.ResultByTitle(outcome, "marked to fail");
            Assert.Equal(E2E.Reports.ResultStatus.Passed, marked.Status);
            Assert.Equal("planted bug", marked.Attempts[0].ExpectedFailure?.Reason);
            Assert.Equal("APP_ERROR", marked.Attempts[0].ExpectedFailure?.Error?.Code);
            var retries = RunProject.ResultByTitle(outcome, "retries");
            Assert.Equal(["APP_ERROR", null], retries.Attempts.Select(attempt => attempt.Error?.Code));
            Assert.Equal(E2E.Reports.ResultStatus.Flaky, retries.Status);
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Fact]
    public async Task Passes_a_covered_expected_failure_without_retrying_or_failing_the_run()
    {
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests =
                    [
                        new("marked to fail", session => session.Screen.NavigateAsync("/boom"))
                        {
                            ExpectedFailure = "planted bug",
                        },
                    ],
                    EngineDefinition = new ThrowingEngine().Definition,
                    Config = """{ "cache": "off", "failOnAppError": true }""",
                    BaseUrl = "https://counter.test",
                }
            );

            Assert.Equal(0, outcome.ExitCode);
            Assert.Equal(RunStatus.Passed, outcome.Status);
            var marked = RunProject.ResultByTitle(outcome, "marked to fail");
            Assert.Equal(E2E.Reports.ResultStatus.Passed, marked.Status);
            Assert.Single(marked.Attempts);
            Assert.Equal("APP_ERROR", marked.Attempts[0].ExpectedFailure?.Error?.Code);
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Fact]
    public async Task Passes_a_serial_member_marked_to_fail_for_an_app_error()
    {
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests =
                    [
                        new("marked serial member", session => session.Screen.NavigateAsync("/boom"))
                        {
                            ExpectedFailure = "planted bug",
                            Scopes = [new InMemoryScope([], [], "marked") { Serial = true, FailOnAppError = true }],
                        },
                    ],
                    EngineDefinition = new ThrowingEngine().Definition,
                    Config = """{ "cache": "off", "failOnAppError": true }""",
                    BaseUrl = "https://counter.test",
                }
            );

            Assert.Equal(0, outcome.ExitCode);
            Assert.Equal(RunStatus.Passed, outcome.Status);
            var members = outcome.Report.Run.SerialGroups[0].Attempts[0].Members;
            Assert.Equal(E2E.Reports.AttemptStatus.Passed, members[0].Status);
            Assert.Null(members[0].Error);
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Fact]
    public async Task Redacts_a_configured_secret_and_a_provider_key_set_after_the_error_arrived()
    {
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = Suite,
                    EngineDefinition = new ThrowingEngine().Definition,
                    Config = $$"""
                    {
                      "cache": "off",
                      "failOnAppError": true,
                      "secrets": { "token": "{{SecretToken}}" }
                    }
                    """,
                    BaseUrl = "https://counter.test",
                }
            );

            Assert.Contains("\"TypeError: leaked <secret:token>\"", ErrorOf(outcome, "redacts a secret")?.Message);
            Assert.DoesNotContain(
                SecretToken,
                ErrorOf(outcome, "redacts a secret")?.Message ?? "",
                StringComparison.Ordinal
            );
            var late = ErrorOf(outcome, "redacts a key set after the error");
            Assert.NotNull(late);
            Assert.Equal("APP_ERROR", late!.Code);
            Assert.StartsWith(
                "the app threw an error nothing caught, and failOnAppError is on: \"TypeError: leaked ",
                late.Message,
                StringComparison.Ordinal
            );
            Assert.DoesNotContain(LateKey, late.Message, StringComparison.Ordinal);
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Fact]
    public async Task Counts_every_error_beyond_the_500_app_errors_keeps_and_quotes_the_first()
    {
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = Suite,
                    EngineDefinition = new ThrowingEngine().Definition,
                    Config = """{ "cache": "off", "failOnAppError": true }""",
                    BaseUrl = "https://counter.test",
                }
            );

            Assert.Equal(
                $"the app threw 600 errors nothing caught, and failOnAppError is on: \"TypeError: error 0\"; \"TypeError: error 1\"; \"TypeError: error 2\"; and 597 more{Hint}",
                ErrorOf(outcome, "counts every error")?.Message
            );
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Fact]
    public async Task Shows_the_screen_the_app_threw_on_in_the_failure_evidence_before_teardown_navigates_away()
    {
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = Suite,
                    EngineDefinition = new ThrowingEngine().Definition,
                    Config = """{ "cache": "off", "failOnAppError": true }""",
                    BaseUrl = "https://counter.test",
                }
            );

            var attempt = RunProject.ResultByTitle(outcome, "shows the screen the app threw on").Attempts[0];
            Assert.Equal("APP_ERROR", attempt.Error?.Code);
            Assert.Matches(@"/boom-screen$", attempt.Failure?.Url);
            Assert.Matches(
                @"/boom-teardown$",
                RunProject.ResultByTitle(outcome, "counts an error in afterEach").Attempts[0].Failure?.Url
            );
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Fact]
    public async Task Checks_each_serial_group_member_on_its_own()
    {
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = Suite,
                    EngineDefinition = new ThrowingEngine().Definition,
                    Config = """{ "cache": "off", "failOnAppError": true }""",
                    BaseUrl = "https://counter.test",
                }
            );

            var members = outcome.Report.Run.SerialGroups[0].Attempts[0].Members;
            Assert.Null(members[0].Error);
            Assert.Null(members[1].Error);
            Assert.Contains("\"TypeError: failed /boom-last\"", members[2].Error?.Message);
        }
        finally
        {
            project.Cleanup();
        }
    }
}
