// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.AppLogsInARun;

/// <summary>
/// Upstream's <c>describe('app.logs and app.errors in a run')</c> (<c>packages/e2e/tests/integration/app-logs.test.ts</c>): each retry, serial
/// group member, and named client reads only its own entries, while the report's app log keeps the trace's.
/// </summary>
public sealed class AppLogsAndAppErrorsInARunTests(AppLogsAndAppErrorsInARunTests.TheRun run)
    : IClassFixture<AppLogsAndAppErrorsInARunTests.TheRun>
{
    private static AppLogFacts _facts = new();
    private static int _tries;

    private sealed record Read(string[] Logs, string[] Errors);

    private sealed class AppLogFacts
    {
        public List<Read> Retries { get; } = [];

        public Read? First { get; set; }

        public Read? Second { get; set; }

        public Read? Own { get; set; }

        public Read? Made { get; set; }
    }

    private static string Level(E2E.AppLogLevel level) =>
        level switch
        {
            E2E.AppLogLevel.Debug => "debug",
            E2E.AppLogLevel.Info => "info",
            E2E.AppLogLevel.Warning => "warning",
            E2E.AppLogLevel.Error => "error",
            _ => level.ToString().ToLowerInvariant(),
        };

    private static async Task<Read> ReadAsync(App app)
    {
        return new Read(
            [
                .. (await app.Logs.SnapshotAsync().ConfigureAwait(false)).Select(entry =>
                    Level(entry.Level) + " " + entry.Text
                ),
            ],
            [
                .. (await app.Errors.SnapshotAsync().ConfigureAwait(false)).Select(error =>
                    error.Name + ": " + error.Message
                ),
            ]
        );
    }

    /// <summary>An engine whose every handle logs as it opens and on every navigation; a made context opens a handle of its own.</summary>
    private static Engine<object> LoggingEngine() =>
        new()
        {
            AppIdentity = (_, _) => "test-app",
            Name = "logging",
            Version = "1.0.0",
            Platform = "custom",
            Start = _ =>
                Task.FromResult(
                    new EngineWorker
                    {
                        Open = open =>
                        {
                            var emit = open.OnEvent!;
                            emit(new EngineEvent.Console(E2E.AppLogLevel.Debug, "started"));
                            emit(new EngineEvent.System(E2E.AppLogLevel.Warning, "[engine] handle ready"));
                            return Task.FromResult(
                                new EngineSessionHandle
                                {
                                    Logs = true,
                                    Errors = true,
                                    Observe = (_, _) =>
                                        Task.FromResult(
                                            new EngineSnapshot(
                                                new SemanticNode(new NodeRef("root", ""), Role: "document"),
                                                new E2E.Reports.ViewportSize { Width = 1280, Height = 720 }
                                            )
                                        ),
                                    Navigate = (options, _) =>
                                    {
                                        var pathname = new Uri(
                                            new Uri("http://127.0.0.1:4599"),
                                            options.Url
                                        ).AbsolutePath;
                                        emit(new EngineEvent.Console(E2E.AppLogLevel.Warning, $"opened {pathname}"));
                                        emit(
                                            new EngineEvent.PageError(
                                                Text: $"failed {pathname}",
                                                Error: new ErrorParts("RangeError", $"failed {pathname}", "")
                                            )
                                        );
                                        return Task.CompletedTask;
                                    },
                                    Dispose = _ => Task.CompletedTask,
                                }
                            );
                        },
                        Dispose = _ => Task.CompletedTask,
                    }
                ),
        };

    private static IReadOnlyList<InMemoryTest> Suite()
    {
        var members = new InMemoryScope([], [], "members") { Serial = true };
        return [new InMemoryTest("starts each retry with none", async session =>
            {
                _tries++;
                await session.Screen.NavigateAsync("/try-" + _tries).ConfigureAwait(false);
                _facts.Retries.Add(await ReadAsync(session.App).ConfigureAwait(false));
                if (_tries == 1)
                {
                    throw new InvalidOperationException("the first try fails");
                }
            }) { Retries = 1 }, new InMemoryTest("first member", async session =>
            {
                await session.Screen.NavigateAsync("/one").ConfigureAwait(false);
                _facts.First = await ReadAsync(session.App).ConfigureAwait(false);
            }) { Scopes = [members] }, new InMemoryTest("second member", async session =>
            {
                await session.Screen.NavigateAsync("/two").ConfigureAwait(false);
                _facts.Second = await ReadAsync(session.App).ConfigureAwait(false);
            }) { Scopes = [members] }, new InMemoryTest("reads its own context only", async session =>
            {
                await session.Screen.NavigateAsync("/own").ConfigureAwait(false);
                var made = await session
                    .Context.Context!.CreateAsync(new ContextOptions { Name = "made" })
                    .ConfigureAwait(false);
                await made.Screen.NavigateAsync("/made").ConfigureAwait(false);
                _facts.Own = await ReadAsync(session.App).ConfigureAwait(false);
                _facts.Made = await ReadAsync(made.App).ConfigureAwait(false);
            })];
    }

    [Fact]
    public void Starts_each_retry_with_none_of_the_attempt_before()
    {
        var result = RunProject.ResultByTitle(run.Outcome, "starts each retry with none");

        Assert.Equal(E2E.Reports.ResultStatus.Flaky, result.Status);
        Assert.Equal(2, _facts.Retries.Count);
        Assert.Equal(["debug started", "warning opened /try-1"], _facts.Retries[0].Logs);
        Assert.Equal(["RangeError: failed /try-1"], _facts.Retries[0].Errors);
        Assert.Equal(["debug started", "warning opened /try-2"], _facts.Retries[1].Logs);
        Assert.Equal(["RangeError: failed /try-2"], _facts.Retries[1].Errors);
    }

    [Fact]
    public void Gives_each_serial_group_member_what_the_app_did_while_that_member_ran()
    {
        Assert.NotNull(_facts.First);
        Assert.Equal(["debug started", "warning opened /one"], _facts.First.Logs);
        Assert.Equal(["RangeError: failed /one"], _facts.First.Errors);
        Assert.NotNull(_facts.Second);
        Assert.Equal(["warning opened /two"], _facts.Second.Logs);
        Assert.Equal(["RangeError: failed /two"], _facts.Second.Errors);
    }

    [Fact]
    public void Keeps_a_made_contexts_entries_apart_from_the_tests_own()
    {
        var result = RunProject.ResultByTitle(run.Outcome, "reads its own context only");

        Assert.Equal(E2E.Reports.ResultStatus.Passed, result.Status);
        Assert.NotNull(_facts.Own);
        Assert.Equal(["debug started", "warning opened /own"], _facts.Own.Logs);
        Assert.Equal(["RangeError: failed /own"], _facts.Own.Errors);
        Assert.NotNull(_facts.Made);
        Assert.Equal(["debug started", "warning opened /made"], _facts.Made.Logs);
        Assert.Equal(["RangeError: failed /made"], _facts.Made.Errors);
    }

    [Fact]
    public void Keeps_the_traces_app_log_as_before_system_lines_in_debug_entries_out()
    {
        var attempt = RunProject.ResultByTitle(run.Outcome, "reads its own context only").Attempts[0];

        Assert.Equal(
            ["system warning [engine] handle ready", "console warning opened /own", "error error failed /own"],
            (attempt.AppLog ?? [])
                .Select(line =>
                    $"{line.Source.ToString().ToLowerInvariant()} {line.Level.ToString().ToLowerInvariant()} {line.Text}"
                )
                .ToArray()
        );
        Assert.Equal(
            new (string? Actor, string Kind, string Api)[]
            {
                (null, "resource", "app.logs.snapshot"),
                (null, "resource", "app.errors.snapshot"),
                ("made", "resource", "app.logs.snapshot"),
                ("made", "resource", "app.errors.snapshot"),
            },
            attempt
                .Steps.Where(step => step.Api.EndsWith(".snapshot", StringComparison.Ordinal))
                .Select(step => ((string?)step.Actor, step.Kind.ToString().ToLowerInvariant(), step.Api))
                .ToArray()
        );
        ReportSchema.AssertValidReport(run.Outcome.Document!);
    }

    /// <summary>The run of the suite, once for the class (upstream's <c>beforeAll</c>).</summary>
    public sealed class TheRun : IAsyncLifetime
    {
        private FixtureProject _project = null!;

        internal RunOutcome Outcome { get; private set; } = null!;

        public async Task InitializeAsync()
        {
            _facts = new AppLogFacts();
            _tries = 0;
            _project = RunProject.CreateProject();
            Outcome = await RunProject
                .RunExistingAsync(
                    _project,
                    new RunProjectOptions
                    {
                        Tests = Suite(),
                        EngineDefinition = LoggingEngine(),
                        BaseUrl = "http://127.0.0.1:4599",
                        NoCache = true,
                    }
                )
                .ConfigureAwait(false);
        }

        public Task DisposeAsync()
        {
            _project.Cleanup();
            return Task.CompletedTask;
        }
    }
}
