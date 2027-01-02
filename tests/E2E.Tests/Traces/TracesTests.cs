// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.CompilerServices;
using E2E.Engine;
using E2E.Internal;
using E2E.Tests.Core;
using E2E.Tests.RunEvents;
using E2E.Tests.ScreenTree;

namespace E2E.Tests.Traces;

/// <summary>
/// Upstream's <c>describe('traces')</c> (<c>tests/integration/traces.test.ts</c>), driven through a session over an engine that reports
/// its screens. The port has no runner, so a test's attempts are sessions with the attempt number set.
/// </summary>
[Collection(nameof(ConsoleCollection))]
public sealed class TracesTests : IDisposable
{
    private readonly List<string> _dirs = [];

    public void Dispose()
    {
        foreach (var dir in _dirs)
        {
            Directory.Delete(dir, recursive: true);
        }

        GC.SuppressFinalize(this);
    }

    // Partial: upstream also reads the page from the run's last event, which the port has no run to emit.
    [Fact]
    public async Task Keeps_each_steps_events_and_files_what_the_app_logged_under_the_step_it_happened_in_on_the_page()
    {
        var results = Results();
        const string title = "save > saves, then expects two buttons";
        await using (var session = await StartAsync(results, title, engine: new ReportingEngine(logs: true)))
        {
            // The suite opens the app in a beforeEach hook.
            session.Phase = StepPhase.BeforeEach;
            await session.Screen.NavigateAsync("/");
            session.Phase = null;
            await session.Screen.GetByRole("button", new() { Name = "Submit" }).TapAsync();
            var failure = await Assert.ThrowsAnyAsync<E2EException>(() =>
                Expect.That(session.Screen.GetByRole("button")).ToHaveCountAsync(2, TimeSpan.FromMilliseconds(300))
            );

            var (open, tap, count) = (session.StepRecords[0], session.StepRecords[1], session.StepRecords[2]);
            Assert.Equal(("screen.navigate", StepPhase.BeforeEach), (open.Api, open.Phase));
            Assert.Empty(open.Events);
            Assert.Null(tap.Phase);
            Assert.Equal(2, tap.Events.Count);
            var (request, acted) = (tap.Events[0], tap.Events[1]);
            Assert.Equal(
                (StepEventKind.Network, StepEventStatus.Failed, (int?)1),
                (request.Kind, request.Status, request.Count)
            );
            Assert.Equal(new StepEventNetwork("POST", "http://127.0.0.1:4100/api/save", 500), request.Network);
            Assert.Equal(
                (StepEventKind.Engine, "tap", StepEventStatus.Passed, "tap button \"Submit\""),
                (acted.Kind, acted.Name, acted.Status, acted.Detail)
            );

            // Launched before any step, the warning belongs to none; the failed request to the tap that sent it.
            Assert.Equal(
                [
                    (AppLogSource.Console, AppLogLevel.Warning, "booting", (int?)null),
                    (AppLogSource.Network, AppLogLevel.Error, "POST http://127.0.0.1:4100/api/save 500", tap.Index),
                ],
                session.AppLog.Select(entry => (entry.Source, entry.Level, entry.Text, entry.Step))
            );
            var polled = Assert.Single(count.Events);
            Assert.Equal(
                (StepEventKind.Poll, "expect", StepEventStatus.Failed),
                (polled.Kind, polled.Name, polled.Status)
            );
            Assert.Matches(@"^count 1 \(1 match\) x\d+$", polled.Detail!);
            Assert.True(polled.Count > 1);
            session.Complete(failure);
        }

        var page = ReadTrace(results, title)!;
        Assert.Contains("1. ✓ `screen.navigate` `/` (", page, StringComparison.Ordinal);
        Assert.Contains("in beforeEach)", page, StringComparison.Ordinal);
        Assert.Contains("   - ✗ `POST /api/save` 500 (0ms)", page, StringComparison.Ordinal);
        Assert.Contains("- step 2 · ✗ network error: `POST /api/save 500`", page, StringComparison.Ordinal);
        Assert.Contains("- before step 1 · ⚠ console warning: `booting`", page, StringComparison.Ordinal);
        Assert.Contains("   - tap button \"Submit\" (", page, StringComparison.Ordinal);
        Assert.Matches(@" {3}- expect gave up after \d+ reads in [\d.]+m?s: count 1 \(1 match\) x\d+", page);

        // The page quotes the last screen the test saw, as a file beside the attempt's others.
        Assert.Contains("3. ✗ `expect.toHaveCount` ", page, StringComparison.Ordinal);
        Assert.Contains("**ASSERTION_FAILED**", page, StringComparison.Ordinal);
        Assert.Contains("The screen as the agent reads it", page, StringComparison.Ordinal);
        Assert.Contains(
            "button \"Submit\"",
            page[page.IndexOf("```text\n#", StringComparison.Ordinal)..],
            StringComparison.Ordinal
        );
        Assert.Contains("- [screen](attempt-1/screen-at-failure.txt) `", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Keeps_the_screen_each_step_left_and_what_the_engine_said_the_attempt_ran_on_in_the_report_and_on_the_page()
    {
        var results = Results();
        const string title = "traces > saves";
        await using (var session = await StartAsync(results, title, RecordingMode.On, engine: new ReportingEngine()))
        {
            await session.Screen.NavigateAsync("/");
            await session.Screen.GetByRole("button", new() { Name = "Submit" }).TapAsync();
            await session.Screen.GetByRole("button", new() { Name = "Submit" }).TapAsync();

            Assert.Equal(
                new Dictionary<string, string> { ["device"] = "Pixel 9", ["os"] = "Android 16" },
                session.Environment
            );
            var steps = session.StepRecords;
            var first = steps[1].Screen!;
            var second = steps[2].Screen!;
            Assert.Equal(2, first.Nodes);
            Assert.Empty(first.Changes);
            Assert.Equal(1, second.Since);
            Assert.Equal(["added button \"Undo\""], second.Changes);
            session.Complete();
        }

        var page = ReadTrace(results, title)!;
        Assert.Contains("Ran on: device `Pixel 9` · os `Android 16`", page, StringComparison.Ordinal);
        Assert.Contains(
            "   - screen: 1 change since step 2 at `/`, 3 nodes\n     - `added button \"Undo\"`",
            page,
            StringComparison.Ordinal
        );

        // An attempt that keeps no trace asks the engine for no screens, and takes none from what the test observes.
        var untraced = new ReportingEngine(requestUrl: "https://app.test/api/save");
        await using var off = await StartAsync(
            results,
            "traces > saves, untraced",
            RecordingMode.Off,
            engine: untraced
        );
        await off.Screen.NavigateAsync("/");
        await off.Screen.GetByRole("button", new() { Name = "Submit" }).TapAsync();

        Assert.False(untraced.AskedForScreens);
        Assert.NotEmpty(off.StepRecords);
        Assert.All(off.StepRecords, step => Assert.Null(step.Screen));
        Assert.DoesNotContain(off.StepRecords.SelectMany(step => step.Events), item =>
            item.Kind == StepEventKind.Network
        );
        Assert.Contains(off.AppLog, line =>
            line.Source == AppLogSource.Network && line.Text == "POST https://app.test/api/save 500"
        );
    }

    [Fact]
    public async Task Renders_per_step_network_logs_with_2xx_metadata_folded_polls_failure_bodies_and_secret_redaction()
    {
        const string app = NetworkEmittingEngine.FakeAppUrl;
        var engine = NetworkEmittingEngine.Create(emit =>
        {
            emit(
                new EngineEvent.Network("GET", $"{app}/api/cart/super-secret-value?token=unregistered-query", 200)
                {
                    DurationMs = 14,
                    ResourceType = "fetch",
                    ContentType = "application/json",
                    ResponseBody = "{\"items\":[],\"secret\":\"super-secret-value\"}",
                }
            );
            for (var i = 0; i < 3; i++)
            {
                emit(new EngineEvent.Network("GET", $"{app}/api/poll", 200) { DurationMs = 9, ResourceType = "fetch" });
            }

            emit(
                new EngineEvent.Network("POST", $"{app}/api/orders", 422, "Unprocessable Entity")
                {
                    DurationMs = 63,
                    ResourceType = "fetch",
                    ContentType = "application/json",
                    ResponseBody = "{\"error\":\"coupon expired\",\"secret\":\"super-secret-value\"}",
                }
            );
        });
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = [new InMemoryTest("saves, then expects two buttons", async session =>
                        {
                            session.Phase = StepPhase.BeforeEach;
                            await session.Screen.NavigateAsync("/");
                            session.Phase = null;
                            await session.Screen.GetByRole("button", new() { Name = "Submit" }).TapAsync();
                            await Expect
                                .That(session.Screen.GetByRole("button"))
                                .ToHaveCountAsync(2, TimeSpan.FromMilliseconds(300));
                        })],
                    EngineDefinition = engine,
                    BaseUrl = app,
                    Config = """{ "secrets": { "apiKey": "super-secret-value" }, "actionTimeout": 300 }""",
                }
            );

            ReportSchema.AssertValidReport(outcome.Document!);
            var page = TraceOf(project);
            Assert.DoesNotContain("super-secret-value", page, StringComparison.Ordinal);
            Assert.DoesNotContain("unregistered-query", page, StringComparison.Ordinal);
            Assert.DoesNotContain("\"items\":[]", page, StringComparison.Ordinal);
            Assert.Contains("   - ⇄ `GET /api/cart/<secret:apiKey>` 200 (14ms)", page, StringComparison.Ordinal);
            Assert.Contains("   - ⇄ `GET /api/poll` 200 ×3 (9ms)", page, StringComparison.Ordinal);
            Assert.Contains("   - ⚠ `POST /api/orders` 422 (63ms)", page, StringComparison.Ordinal);
            Assert.Contains(
                "     - body: `{\"error\":\"coupon expired\",\"secret\":\"<secret:apiKey>\"}`",
                page,
                StringComparison.Ordinal
            );
            Assert.DoesNotContain("   - ⚠ network warning:", page, StringComparison.Ordinal);
            var attempt = outcome.Report.Run.Results[0].Attempts[0];
            Assert.Contains(attempt.AppLog!, line =>
                line.Source == E2E.Reports.AppLogSource.Network
                && line.Text == $"POST {app}/api/orders 422 Unprocessable Entity"
            );
            var orders = attempt
                .Steps.SelectMany(step => step.Events)
                .First(each => each.Network?.Url == $"{app}/api/orders");
            Assert.Equal("{\"error\":\"coupon expired\",\"secret\":\"<secret:apiKey>\"}", orders.Network!.ResponseBody);
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Fact]
    public async Task Keeps_a_4xx_body_in_a_passing_attempts_report_under_trace_on()
    {
        const string url = NetworkEmittingEngine.FakeAppUrl + "/api/orders";
        var engine = NetworkEmittingEngine.Create(emit =>
            emit(
                new EngineEvent.Network("POST", url, 422)
                {
                    ResourceType = "fetch",
                    ContentType = "application/json",
                    DurationMs = 20,
                    ResponseBody = "{\"error\":\"coupon expired\"}",
                }
            )
        );
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = [new InMemoryTest("submits an order the app rejects as expected", async session =>
                        {
                            await session.App.OpenAsync();
                            await session.Screen.GetByRole("button", new() { Name = "Submit" }).TapAsync();
                        })],
                    EngineDefinition = engine,
                    BaseUrl = NetworkEmittingEngine.FakeAppUrl,
                    Config = """{ "trace": "on" }""",
                }
            );

            ReportSchema.AssertValidReport(outcome.Document!);
            Assert.Equal(E2E.Reports.ResultStatus.Passed, outcome.Report.Run.Results[0].Status);
            var orders = outcome.Document!["run"]!["results"]![0]!["attempts"]![0]!["steps"]!
                .AsArray()
                .SelectMany(step => step!["events"]!.AsArray())
                .First(each => (string?)each!["kind"] == "network")!;
            var expected = new System.Text.Json.Nodes.JsonObject
            {
                ["method"] = "POST",
                ["url"] = url,
                ["status"] = 422,
                ["resourceType"] = "fetch",
                ["contentType"] = "application/json",
                ["responseBody"] = "{\"error\":\"coupon expired\"}",
            };
            Assert.True(
                System.Text.Json.Nodes.JsonNode.DeepEquals(expected, orders["network"]),
                orders["network"]!.ToJsonString()
            );
            Assert.Contains(
                "     - body: `{\"error\":\"coupon expired\"}`",
                TraceOf(project),
                StringComparison.Ordinal
            );
        }
        finally
        {
            project.Cleanup();
        }
    }

    private static string TraceOf(FixtureProject project) =>
        File.ReadAllText(Assert.Single(Directory.GetFiles(project.Dir, "trace.md", SearchOption.AllDirectories)));

    // Partial: upstream also reads the lead of the run's summary, which the port has no reporter for.
    [Fact]
    public async Task Names_the_step_whose_error_ended_the_test_on_the_page_not_an_earlier_failure_the_test_caught()
    {
        var results = Results();
        const string title = "banner > tolerates a missing banner, then expects two buttons";
        E2EException ended;
        StepRecord waitFor;
        StepRecord count;
        await using (var session = await StartAsync(results, title))
        {
            await session.Screen.NavigateAsync("/");
            try
            {
                await session
                    .Screen.GetByRole("button", new() { Name = "Banner" })
                    .WaitForAsync(new() { Timeout = TimeSpan.FromMilliseconds(100) });
            }
            catch (E2EException)
            {
                // the banner is optional
            }

            await session.Screen.GetByRole("button", new() { Name = "Submit" }).TapAsync();
            ended = await Assert.ThrowsAnyAsync<E2EException>(() =>
                Expect.That(session.Screen.GetByRole("button")).ToHaveCountAsync(2, TimeSpan.FromMilliseconds(300))
            );
            Assert.Equal("ASSERTION_FAILED", ended.Code);
            Assert.Equal(
                [
                    ("screen.navigate", StepStatus.Passed),
                    ("locator.waitFor", StepStatus.Failed),
                    ("locator.tap", StepStatus.Passed),
                    ("expect.toHaveCount", StepStatus.Failed),
                ],
                session.StepRecords.Select(step => (step.Api, step.Status))
            );
            waitFor = session.StepRecords[1];
            count = session.StepRecords[3];
            session.Complete(ended);
        }

        // The line and the lead are the assertion's; the caught step is listed, not named.
        Assert.NotEqual(waitFor.Source!.Line, count.Source!.Line);
        var page = ReadTrace(results, title)!;
        Assert.Contains($"Look at: `{count.Source.File}:{count.Source.Line}`", page, StringComparison.Ordinal);
        Assert.Contains("2. ✗ `locator.waitFor`", page, StringComparison.Ordinal);
        Assert.Contains("4. ✗ `expect.toHaveCount`", page, StringComparison.Ordinal);
    }

    // Partial: upstream reads the lead of the run's summary too, which the port has no reporter for.
    [Fact]
    public async Task Names_the_step_of_a_call_split_across_lines_whose_error_unwinds_through_the_line_above_its_call_site()
    {
        var results = Results();
        await using var session = await StartAsync(results, "split > split call");
        await session.Screen.NavigateAsync("/");
        var failure = await Assert.ThrowsAnyAsync<E2EException>(() =>
            Expect
                .That(session.Screen.GetByRole("button", new() { Name = "Submit" }))
                .ToHaveCountAsync(2, TimeSpan.FromMilliseconds(300))
        );

        var count = session.StepRecords[1];
        var error = ErrorSerializer.Serialize(failure, ProjectRoot());
        Assert.Equal(error.Source, count.Error?.Source);
        Assert.NotEqual(error.Source?.Line, count.Source?.Line);
        session.Complete(failure);
    }

    [Fact]
    public async Task Writes_no_page_for_a_passing_run_by_default()
    {
        var results = Results();
        await using (var session = await StartAsync(results, "save > saves"))
        {
            await session.Screen.NavigateAsync("/");
            await Expect.That(session.Screen.GetByRole("button")).ToHaveCountAsync(1, TimeSpan.FromMilliseconds(300));
            session.Complete();
        }

        Assert.Null(ReadTrace(results, "save > saves"));
    }

    [Fact]
    public async Task Clears_the_page_an_earlier_run_left_when_the_first_attempt_keeps_none()
    {
        var results = Results();
        await using (var failing = await StartAsync(results, "stale > test"))
        {
            await failing.Screen.NavigateAsync("/");
            failing.Complete(new TestException("TEST_FAILED", "nope"));
        }

        Assert.NotNull(ReadTrace(results, "stale > test"));

        await using (var passing = await StartAsync(results, "stale > test"))
        {
            await passing.Screen.NavigateAsync("/");
            passing.Complete();
        }

        Assert.Null(ReadTrace(results, "stale > test"));

        await using (var failing = await StartAsync(results, "stale > test"))
        {
            await failing.Screen.NavigateAsync("/");
            failing.Complete(new TestException("TEST_FAILED", "nope"));
        }

        await using (var off = await StartAsync(results, "stale > test", RecordingMode.Off))
        {
            await off.Screen.NavigateAsync("/");
            off.Complete(new TestException("TEST_FAILED", "nope"));
        }

        Assert.Null(ReadTrace(results, "stale > test"));
    }

    // .NET-only: upstream's runner keeps a test's attempts in one record, so its page tells them all. Here each attempt is a session.
    [Fact]
    public async Task Tells_a_flaky_test_on_one_page_across_its_attempts()
    {
        var results = Results();
        await using (var failing = await StartAsync(results, "flaky > test"))
        {
            await failing.Screen.NavigateAsync("/failed-attempt");
            failing.Complete(new TestException("TEST_FAILED", "nope"));
        }

        await using (var passing = await StartAsync(results, "flaky > test", attempt: 2))
        {
            await passing.Screen.NavigateAsync("/");
            passing.Complete();
        }

        var page = ReadTrace(results, "flaky > test");
        Assert.NotNull(page);
        // The page tells the failed attempt, which only the first attempt opened.
        Assert.Contains("/failed-attempt", page, StringComparison.Ordinal);
        Assert.Contains("Passed after 1 failed attempt", page, StringComparison.Ordinal);
        Assert.Matches(@"\n\n`[^\n]+` · flaky · ", page);
    }

    [Fact]
    public async Task Tells_a_test_that_failed_every_attempt_as_failed_the_same_way()
    {
        var results = Results();
        for (var attempt = 1; attempt <= 2; attempt++)
        {
            await using var session = await StartAsync(results, "twice > test", attempt: attempt);
            await session.Screen.NavigateAsync("/");
            session.Complete(new TestException("TEST_FAILED", "nope"));
        }

        Assert.Contains(
            "Failed the same way on both attempts: **TEST_FAILED**",
            ReadTrace(results, "twice > test"),
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Keeps_the_page_of_an_earlier_attempt_when_the_retry_that_follows_keeps_none()
    {
        var results = Results();
        for (var attempt = 1; attempt <= 3; attempt++)
        {
            await using var session = await StartAsync(results, "kept > test", RecordingMode.OnFirstRetry, attempt);
            await session.Screen.NavigateAsync("/");
            session.Complete(attempt < 3 ? new TestException("TEST_FAILED", "nope") : null);
        }

        // Under on-first-retry only the second attempt keeps a trace; the third passes and keeps none, yet the page tells all three.
        Assert.Contains("Passed after 2 failed attempts", ReadTrace(results, "kept > test"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Keeps_the_traces_the_mode_asks_for_none_under_off_a_passing_test_under_on_a_retry_under_trace_on_first_retry()
    {
        Assert.Equal([], await TracedAsync(RecordingMode.Off, retries: 0));
        Assert.Equal(["fails", "passes"], await TracedAsync(RecordingMode.On, retries: 0));
        Assert.Equal(["fails"], await TracedAsync(RecordingMode.OnFirstRetry, retries: 1));
        Assert.Equal([], await TracedAsync(RecordingMode.OnFirstRetry, retries: 0));
    }

    [Fact]
    public async Task Writes_each_tests_page_once_the_test_is_finished_a_serial_groups_with_its_last_member_where_a_later_test_of_the_same_run_reads_them_and_tells_the_same_again_when_the_run_ends()
    {
        var project = RunProject.CreateProject();
        try
        {
            var group = new InMemoryScope([], [], "group") { Serial = true };
            async Task FailsAsync(E2ESession session)
            {
                await session.App.OpenAsync();
                throw new InvalidOperationException("nope");
            }

            List<(string File, string Text)> during = [];
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    EngineDefinition = new CoreFakeEngine().Engine,
                    Tests =
                    [
                        new("fails first", FailsAsync),
                        new("fails in a group", FailsAsync) { Scopes = [group] },
                        new("is skipped after it", _ => Task.CompletedTask) { Scopes = [group] },
                        new("reads the pages of the tests before it", _ =>
                        {
                            during.AddRange(
                                Directory
                                    .GetFiles(
                                        Path.Combine(project.Dir, ".e2e", "results"),
                                        "trace.md",
                                        SearchOption.AllDirectories
                                    )
                                    .Select(file => (file, File.ReadAllText(file)))
                            );
                            return Task.CompletedTask;
                        }),
                    ],
                }
            );

            Assert.Equal(
                [
                    E2E.Reports.ResultStatus.Failed,
                    E2E.Reports.ResultStatus.Failed,
                    E2E.Reports.ResultStatus.Skipped,
                    E2E.Reports.ResultStatus.Passed,
                ],
                outcome.Report.Run.Results.Select(result => result.Status)
            );
            var told = during
                .Select(page => (During: page.Text.Split('\n'), After: File.ReadAllText(page.File).Split('\n')))
                .ToList();
            Assert.Equal(
                ["# ✗ fails first", "# ✗ group › fails in a group", "# ✗ group › is skipped after it"],
                told.Select(page => page.After[0]).Order(StringComparer.Ordinal)
            );
            foreach (var page in told)
            {
                Assert.EndsWith(
                    " · written while the run was still going; `report.json` has the whole run once it ends</sub>",
                    page.During[^2],
                    StringComparison.Ordinal
                );
                Assert.EndsWith(" · the whole run is in `report.json`</sub>", page.After[^2], StringComparison.Ordinal);
                Assert.Equal(page.During[..^2], page.After[..^2]);
            }
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Fact]
    public async Task Carries_on_when_a_page_cannot_be_written_while_the_run_is_going_one_notice_and_the_test_after_it_still_runs()
    {
        var project = RunProject.CreateProject();
        var original = Console.Error;
        await using var stderr = new StringWriter();
        Console.SetError(stderr);
        try
        {
            async Task FailsAsync(E2ESession session)
            {
                await session.App.OpenAsync();
                // Upstream puts a directory where each result's page goes; here the session says where its own goes.
                Directory.CreateDirectory(Path.Combine(session.TracePath, "in-the-way"));

                throw new InvalidOperationException("nope");
            }

            using var capture = new NoticeCapture();
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    EngineDefinition = new CoreFakeEngine().Engine,
                    Tests =
                    [
                        new("fails with its page path taken", FailsAsync),
                        new("fails the same way", FailsAsync),
                        new("runs after them", session => session.App.OpenAsync()),
                    ],
                }
            );

            Assert.Equal(
                [E2E.Reports.ResultStatus.Failed, E2E.Reports.ResultStatus.Failed, E2E.Reports.ResultStatus.Passed],
                outcome.Report.Run.Results.Select(result => result.Status)
            );
            Assert.Equal(RunStatus.Failed, outcome.Status);
            Assert.Equal(1, outcome.ExitCode);
            Assert.Empty(outcome.Report.Run.Errors);
            var notice = Assert.Single(capture.Notices);
            Assert.StartsWith(
                "a trace page could not be written while the run was going: ",
                notice.Message,
                StringComparison.Ordinal
            );
            var line = Assert.Single(stderr.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries));
            Assert.StartsWith("e2e: the trace pages could not be written: ", line, StringComparison.Ordinal);
        }
        finally
        {
            Console.SetError(original);
            project.Cleanup();
        }
    }

    /// <summary>The titles of the tests a run of 'passes' and 'fails' with <paramref name="retries"/> kept a trace page for under <paramref name="mode"/>.</summary>
    private async Task<List<string>> TracedAsync(RecordingMode mode, int retries)
    {
        var results = Results();
        foreach (var title in new[] { "passes", "fails" })
        {
            for (var attempt = 1; attempt <= retries + 1; attempt++)
            {
                await using var session = await StartAsync(results, title, mode, attempt);
                await session.Screen.NavigateAsync("/");
                if (title == "passes")
                {
                    session.Complete();
                    break;
                }

                session.Complete(new TestException("TEST_FAILED", "nope"));
            }
        }

        return
        [
            .. new[] { "passes", "fails" }
                .Where(title => ReadTrace(results, title) is not null)
                .Order(StringComparer.Ordinal),
        ];
    }

    private string Results()
    {
        // The output directory holds the results and the run's report.json beside them.
        var output = Path.Combine(Path.GetTempPath(), "e2e-traces-" + Guid.NewGuid().ToString("N"));
        var results = Path.Combine(output, "results");
        Directory.CreateDirectory(results);
        _dirs.Add(output);
        return results;
    }

    private static string ProjectRoot([CallerFilePath] string testFile = "") =>
        Path.GetDirectoryName(Path.GetDirectoryName(testFile))!;

    private static Task<E2ESession> StartAsync(
        string results,
        string title,
        RecordingMode mode = RecordingMode.RetainOnFailure,
        int attempt = 1,
        ReportingEngine? engine = null
    ) =>
        E2ESession.StartAsync(
            new E2ESessionOptions
            {
                Definition = (engine ?? new ReportingEngine()).Engine,
                TestTitle = title,
                BaseUrl = "http://127.0.0.1:4100",
                ActionTimeout = TimeSpan.FromMilliseconds(300),
                ProjectRoot = ProjectRoot(),
                ResultsDirectory = results,
                CacheEnabled = false,
                Trace = new ResolvedRecording(mode, RecordingSource.Target),
                Attempt = attempt,
            }
        );

    /// <summary>The trace page of the test titled <paramref name="title"/>, <c>trace.md</c> in its directory under <paramref name="results"/>, if one was written.</summary>
    private static string? ReadTrace(string results, string title)
    {
        var page = Path.Combine(results, AttemptReport.ResultSegmentOf(null, title, "document"), "trace.md");
        return File.Exists(page) ? File.ReadAllText(page) : null;
    }

    private sealed class ReportingEngine(bool logs = false, string? requestUrl = null)
    {
        private Action<EngineEvent>? _emit;
        private readonly string? _requestUrl = requestUrl ?? (logs ? "http://127.0.0.1:4100/api/save" : null);
        private int _taps;

        public bool AskedForScreens { get; private set; }

        /// <summary>This engine.</summary>
        public Engine<object> Engine =>
            new()
            {
                AppIdentity = (_, _) => "test-app",
                Name = "document",
                Version = "test",
                Platform = "document",
                Start = _ =>
                    Task.FromResult(
                        new EngineWorker
                        {
                            Open = open =>
                            {
                                AskedForScreens = open.Traced;
                                _emit = open.OnEvent;
                                _taps = 0;
                                if (logs)
                                {
                                    open.OnEvent?.Invoke(new EngineEvent.Console(AppLogLevel.Warning, "booting"));
                                }

                                return Task.FromResult(
                                    new EngineSessionHandle
                                    {
                                        Observe = (_, _) =>
                                            Task.FromResult(
                                                EngineHandleWrap.SnapshotOf(
                                                    Screen(_taps >= 2 ? ["Submit", "Undo"] : ["Submit"], "observe")
                                                )
                                            ),
                                        Locate = (expression, _) =>
                                            Task.FromResult<IReadOnlyList<SemanticNode>>(
                                                E2E.LocatorResolver.Resolve(
                                                    Screen(_taps >= 2 ? ["Submit", "Undo"] : ["Submit"], "observe"),
                                                    expression,
                                                    expression.IncludeHidden
                                                )
                                            ),
                                        Perform = (_, _, _) =>
                                        {
                                            _taps++;
                                            if (_requestUrl is not null)
                                            {
                                                _emit?.Invoke(new EngineEvent.Network("POST", _requestUrl, 500));
                                            }

                                            if (AskedForScreens)
                                            {
                                                _emit?.Invoke(
                                                    new EngineEvent.Snapshot(
                                                        EngineHandleWrap.SnapshotOf(
                                                            Screen(
                                                                _taps == 1 ? ["Submit"] : ["Submit", "Undo"],
                                                                $"t{_taps}"
                                                            )
                                                        )
                                                    )
                                                );
                                            }

                                            return Task.CompletedTask;
                                        },
                                        Actions = new EngineActions
                                        {
                                            Kinds =
                                            [
                                                .. EngineActionKinds.Locator.Where(kind =>
                                                    kind is not ("swipe" or "scrollIntoView" or "setInputFiles")
                                                ),
                                            ],
                                        },
                                        Navigate = (_, _) => Task.CompletedTask,
                                        Info = _ =>
                                            Task.FromResult<IReadOnlyDictionary<string, string>>(
                                                new Dictionary<string, string>
                                                {
                                                    ["device"] = "Pixel 9",
                                                    ["os"] = "Android 16",
                                                }
                                            ),
                                        Dispose = _ => Task.CompletedTask,
                                    }
                                );
                            },
                            Dispose = _ => Task.CompletedTask,
                        }
                    ),
            };

        private static Observation Screen(string[] names, string mint) =>
            new()
            {
                Route = "/",
                Roots =
                [
                    new SemanticNode(
                        new NodeRef("root", ""),
                        Role: "document",
                        Children:
                        [
                            .. names.Select(
                                (name, index) =>
                                    new SemanticNode(
                                        new NodeRef($"{(name == "Submit" ? "submit" : mint + "-" + index)}", ""),
                                        Role: "button",
                                        Name: name
                                    )
                            ),
                        ]
                    ),
                ],
            };
    }
}
