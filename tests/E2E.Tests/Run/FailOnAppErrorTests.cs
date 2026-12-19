// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Reports;
using E2E.Tests.Core;
using E2E.Tests.ScreenPinning;

namespace E2E.Tests.Run;

/// <summary>
/// Upstream's <c>describe('failOnAppError in a run')</c> (<c>packages/e2e/tests/integration/fail-on-app-error.test.ts</c>): through the
/// in-memory runner, a test whose app threw an error nothing caught fails with <c>APP_ERROR</c> when the config or its own option turns
/// it on. Partial: the multi-target tests are run one target at a time, since the port's in-memory runner runs one target, and the
/// <c>launch()</c> refusal is <c>Context.CreateAsync</c>'s (the port has no <c>launch()</c> fixture), checked in <c>MadeContexts</c>' tests.
/// </summary>
public sealed class FailOnAppErrorTests
{
    private const string Secret = "tok-secret-4242";
    private const string LateKey = "sk-late-provider-key-0123456789";
    private const string Hint =
        ". Read them with app.errors of the context that threw them, or set failOnAppError: false on a test that expects them";

    /// <summary>
    /// An engine whose app throws on every page under <c>/boom</c>, and once as a handle closes after <c>/throws-on-close</c>; a context
    /// the test creates opens a handle of its own.
    /// </summary>
    internal sealed class ThrowingEngine
    {
        private readonly HashSet<int> _throwsOnClose = [];
        private readonly Dictionary<string, string> _errorsByPath = new(StringComparer.Ordinal)
        {
            ["/boom-secret"] = $"leaked {Secret}",
            ["/boom-late"] = $"leaked {LateKey}",
        };

        public ThrowingEngine(bool errors = true)
        {
            CoreFakeEngine engine = null!;
            engine = new CoreFakeEngine(errors: errors, logs: errors, trackUrl: true)
            {
                OnOpenUrl = (index, url) =>
                {
                    var pathname = Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.AbsolutePath : url;
                    if (pathname == "/throws-on-close")
                    {
                        _throwsOnClose.Add(index);
                    }

                    if (!pathname.StartsWith("/boom", StringComparison.Ordinal))
                    {
                        return Task.CompletedTask;
                    }

                    var message = _errorsByPath.GetValueOrDefault(pathname) ?? $"failed {pathname}";
                    var count = pathname == "/boom-many" ? 600 : 1;
                    for (var each = 0; each < count; each += 1)
                    {
                        Emit(engine, index, count == 1 ? message : $"error {each}");
                    }

                    return Task.CompletedTask;
                },
                OnClose = index =>
                {
                    if (_throwsOnClose.Contains(index))
                    {
                        Emit(engine, index, "thrown as it closed");
                    }

                    return Task.CompletedTask;
                },
            };
            Engine = engine;
        }

        public CoreFakeEngine Engine { get; }

        public EngineHandle Handle => EngineHandleAdapter.ToHandle(Engine);

        private static void Emit(CoreFakeEngine engine, int index, string message) =>
            engine.Emit(
                index,
                new AppLogEntry(
                    AppLogSource.Error,
                    AppLogLevel.Error,
                    message,
                    Error: new ErrorParts("TypeError", message, $"TypeError: {message}\n    at page (app.js:1:1)")
                )
            );
    }

    private static E2E.Reports.ReportError? ErrorOf(RunOutcome outcome, string title) =>
        RunProject.ResultByTitle(outcome, title).Attempts[0].Error;

    private static readonly InMemoryTest[] Suite =
    [
        new("passes on a quiet page", session => session.Screen.NavigateAsync("/quiet")),
        new("fails on a page that throws", session => session.Screen.NavigateAsync("/boom")),
        new("fails on an error in a client it launched", async session =>
        {
            await session.Screen.NavigateAsync("/quiet");
            var made = await session.Context.Context!.CreateAsync(new ContextOptions { Name = "made" });
            await made.Screen.NavigateAsync("/boom-made");
            await made.CloseAsync();
        }),
        new("fails on an error a client it left open throws as it closes", async session =>
        {
            await session.Screen.NavigateAsync("/quiet");
            var made = await session.Context.Context!.CreateAsync(new ContextOptions { Name = "left-open" });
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

    [Fact]
    public async Task Fails_a_test_whose_app_threw_in_its_own_context_a_client_it_created_or_afterEach_and_passes_one_whose_app_did_not()
    {
        _tries = 0;
        var providerKey = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = Suite,
                    EngineHandle = new ThrowingEngine().Handle,
                    Config = $$"""
                    {
                      "cache": "off",
                      "failOnAppError": true,
                      "secrets": { "token": "{{Secret}}" }
                    }
                    """,
                    BaseUrl = "https://counter.test",
                }
            );

            var thrown = ErrorOf(outcome, "fails on a page that throws");
            Assert.NotNull(thrown);
            Assert.Equal("APP_ERROR", thrown!.Code);
            Assert.Equal("test", thrown.Category.ToString().ToLowerInvariant());
            Assert.Equal(ErrorPhase.Body, thrown.Phase);
            Assert.Equal(
                $"the app threw an error nothing caught, and failOnAppError is on: \"TypeError: failed /boom\"{Hint}",
                thrown.Message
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
            Assert.Equal(ErrorPhase.AfterEach, afterEach!.Phase);
            Assert.Contains("\"TypeError: failed /boom-teardown\"", afterEach.Message);
            Assert.NotNull(outcome.Report);
        }
        finally
        {
            Environment.SetEnvironmentVariable("OPENAI_API_KEY", providerKey);
            project.Cleanup();
        }
    }

    [Fact]
    public async Task Keeps_the_failure_the_test_met_first_and_retries()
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
                    EngineHandle = new ThrowingEngine().Handle,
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
    public async Task Redacts_a_configured_secret_and_a_provider_key_set_after_the_error_arrived()
    {
        var providerKey = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = Suite,
                    EngineHandle = new ThrowingEngine().Handle,
                    Config = $$"""
                    {
                      "cache": "off",
                      "failOnAppError": true,
                      "secrets": { "token": "{{Secret}}" }
                    }
                    """,
                    BaseUrl = "https://counter.test",
                }
            );

            Assert.Contains("\"TypeError: leaked <secret:token>\"", ErrorOf(outcome, "redacts a secret")?.Message);
            Assert.DoesNotContain(
                Secret,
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
            Environment.SetEnvironmentVariable("OPENAI_API_KEY", providerKey);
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
                    EngineHandle = new ThrowingEngine().Handle,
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
                    EngineHandle = new ThrowingEngine().Handle,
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
    public async Task Refuses_a_test_that_asks_it_of_an_engine_that_reports_no_errors()
    {
        const string noErrors =
            "target \"web\" (engine fake) reports no uncaught app errors: the handle it opened declares no errors, and";
        InMemoryTest[] tests =
        [
            new("asks for it", session => session.Screen.NavigateAsync("/boom")) { FailOnAppError = true },
            new("opts out", session => session.Screen.NavigateAsync("/boom")) { FailOnAppError = false },
            new("throws", session => session.Screen.NavigateAsync("/boom")),
        ];
        var project = RunProject.CreateProject();
        try
        {
            var plain = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = tests,
                    EngineHandle = new ThrowingEngine(errors: false).Handle,
                    Config = """{ "cache": "off", "failOnAppError": false }""",
                    BaseUrl = "https://counter.test",
                }
            );
            Assert.Equal(
                $"{noErrors} test \"asks for it\" in tests/act.e2e turns failOnAppError on in its own or its group's options; turn it off there, or keep the test off this target with its targets or platforms option",
                ErrorOf(plain, "asks for it")?.Message
            );
            Assert.Equal("UNSUPPORTED_CAPABILITY", ErrorOf(plain, "asks for it")?.Code);
            Assert.Equal(E2E.Reports.ResultStatus.Passed, RunProject.ResultByTitle(plain, "opts out").Status);
            Assert.Equal(E2E.Reports.ResultStatus.Passed, RunProject.ResultByTitle(plain, "throws").Status);

            var strict = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = tests,
                    EngineHandle = new ThrowingEngine(errors: false).Handle,
                    Config = """{ "cache": "off", "failOnAppError": true }""",
                    BaseUrl = "https://counter.test",
                }
            );
            Assert.Equal(
                $"{noErrors} test \"asks for it\" in tests/act.e2e turns failOnAppError on in its own or its group's options; turn it off there, or keep the test off this target with its targets or platforms option",
                ErrorOf(strict, "asks for it")?.Message
            );
            Assert.Equal(
                $"{noErrors} failOnAppError is on for it in the config; set failOnAppError on the targets whose engine reports errors instead, or failOnAppError: false on this one",
                ErrorOf(strict, "throws")?.Message
            );
            Assert.Equal(E2E.Reports.ResultStatus.Passed, RunProject.ResultByTitle(strict, "opts out").Status);
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Fact]
    public async Task A_targets_own_failOnAppError_wins_over_the_config_and_a_tests_over_both()
    {
        InMemoryTest[] tests =
        [
            new("default", session => session.Screen.NavigateAsync("/boom")),
            new("opts out", session => session.Screen.NavigateAsync("/boom")) { FailOnAppError = false },
            new("turns on", session => session.Screen.NavigateAsync("/boom")) { FailOnAppError = true },
        ];
        var project = RunProject.CreateProject();
        try
        {
            // The target opts out, the config asks for it: the target wins by default, and a test can still turn it on.
            var targetOff = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = tests,
                    EngineHandle = new ThrowingEngine().Handle,
                    Config =
                        """{ "cache": "off", "failOnAppError": true, "targets": [{ "name": "web", "app": { "url": "https://counter.test" }, "failOnAppError": false }] }""",
                    BaseUrl = "https://counter.test",
                }
            );
            Assert.Equal(E2E.Reports.ResultStatus.Passed, RunProject.ResultByTitle(targetOff, "default").Status);
            Assert.Equal(E2E.Reports.ResultStatus.Passed, RunProject.ResultByTitle(targetOff, "opts out").Status);
            Assert.Equal("APP_ERROR", ErrorOf(targetOff, "turns on")?.Code);

            // The target asks for it, the config does not: the target wins, and a test can turn it off.
            var targetOn = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = tests,
                    EngineHandle = new ThrowingEngine().Handle,
                    Config =
                        """{ "cache": "off", "failOnAppError": false, "targets": [{ "name": "web", "app": { "url": "https://counter.test" }, "failOnAppError": true }] }""",
                    BaseUrl = "https://counter.test",
                }
            );
            Assert.Equal("APP_ERROR", ErrorOf(targetOn, "default")?.Code);
            Assert.Equal(E2E.Reports.ResultStatus.Passed, RunProject.ResultByTitle(targetOn, "opts out").Status);
            Assert.Equal("APP_ERROR", ErrorOf(targetOn, "turns on")?.Code);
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
                    EngineHandle = new ThrowingEngine().Handle,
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
