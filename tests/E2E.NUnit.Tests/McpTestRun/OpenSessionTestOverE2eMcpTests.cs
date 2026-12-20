// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.RegularExpressions;
using E2E.Cli.Mcp;
using E2E.Engine;
using E2E.NUnit.Tests.EngineContract;
using static E2E.NUnit.Tests.Helpers;

namespace E2E.NUnit.Tests.McpTestRun;

/// <summary>
/// <c>describe('open_session {test}')</c> &gt; <c>describe('over e2e mcp')</c> of <c>tests/integration/mcp-test-run.test.ts</c> (e2e-inc/e2e#1315).
/// "opens a failing test with its code, line, code frame, and nearest nodes, on the screen it failed on" runs through <see cref="SessionHost"/> and checks the opening text, the code frame, the nearest nodes, and the session going on from the failure. The other ported <c>it</c>s are <c>Partial_</c>: seven run <see cref="NUnitSessionTestRunner"/>, the seam <c>e2e mcp</c> uses, and the eighth loads the assembly through <c>SessionTests.Load</c>; none runs the MCP server
/// (the server path was checked by hand; <c>McpSessionTest/SessionTestsTests</c> covers the loading and the refusals, and
/// <c>McpTestOutcome/TestOutcomeTests</c> the opening text). "tells the engine a session that runs a test first is a test run, not a live session"
/// is <c>Partial_</c> too: it opens through <see cref="SessionHost"/> in process on <see cref="InitFactsFixture"/>, whose handle records what its
/// <c>init</c> was handed through <see cref="AppContext"/> data (the test assembly loads again in a load context of its own on the open), and checks
/// the port's opening text rather than upstream's <c>passed</c> wording; what it hands over is the fixture's own engine handle, where upstream's test
/// runs on the host's fake engine. The first opens through <see cref="SessionHost"/> in process and checks the opening text, the session line, the <c>Screen:</c> line, and an <c>observe</c> of the screen (#2363); it leaves out <c>afterEach</c> at <c>close_session</c> (hooks run before the
/// hand-over) and upstream's <c>passed</c> wording (the port says <c>ended without failing</c>). The third
/// has no <c>file:line</c>, no target, no serial group, no several agents, and refuses a saved session before the run, where upstream also refuses the
/// setup test. The fourth ("compares a screenshot against the baseline an earlier session wrote") runs a fixture twice through the runner and
/// checks the first outcome fails with <c>no stored screenshot</c> and the second passes; it does not check the opening text or name the test
/// as <c>file:line</c>. Three more run the same seam and leave out the text and the server too (#1410): "reports a beforeAll failure as the outcome, once"
/// checks the outcome (no session, <c>HOOK_FAILED</c>, phase <c>beforeAll</c>, nothing to end), and not <c>0 steps ran</c> or <c>No screen to show</c>;
/// "fails a test on a promise it left rejected, and keeps serving" checks the failure, the close's report, and the operator's warning of the
/// seam's <see cref="StrayRejections"/>, and not the opening text; "keeps a body its timeout cut short from driving the session" runs a fixture with a
/// 5 s timeout (upstream's is 1 s, and the port's clock once started before the engine launched (it now starts after it, as upstream's does), so the first page must open inside it). It checks the
/// <c>TEST_TIMEOUT</c> failure, the step count, and the screen the session observes after its body timed out, but not the opening text; NUnit awaits the body, so the outcome
/// lands after it, and not at the timeout. "runs the test files as they are now when the session opens again" is <c>Partial_</c>: it loads the test assembly twice through
/// <c>SessionTests.Load</c> and checks the second load is a new one, not the server's open twice (an assembly loads once per server; hardkoded/e2e-dotnet#1411). It also checks, through <see cref="SessionHost"/> in process, the
/// <c>test_lines</c> of the session it opens: the draft that continues the test, its tool description, and the draft of a fresh session (hardkoded/e2e-dotnet#2331); the test is not rewritten between opens, so the rewritten-file half stays as the assembly check.
/// Not ported, with the issue that extracts what each needs:
/// "records a session's agent steps for the next session and for e2e run" (describe 'the replay cache'; ported in part as `TheReplayCacheTests`, which lacks the `e2e run` half until the run seam of #1336),
/// the two <c>test.fail</c> <c>it</c>s ("tells a test that
/// failed as test.fail expected, and one that passed unexpectedly", "does not cover a beforeAll failure with test.fail") are ported in part, as
/// <c>Partial_</c> tests: the mark is NUnit's <c>[Property("E2E.Fail", reason)]</c> (or set in the body), and the run's own verdict is not inverted (see COMPATIBILITY.md).
/// They check the outcome and not the opening text. The unit <c>it</c> in <c>mcp-test-lines.test.ts</c> ("drafts the lines after
/// a test the session ran as the ones that continue it") is <c>McpTestLines/SessionTestLinesTests</c> in E2E.Cli.Tests.
/// </summary>
public sealed class OpenSessionTestOverE2eMcpTests
{
    [Test]
    public async Task Partial_Leaves_a_passing_test_on_its_final_screen_and_runs_its_afterEach_at_close_session()
    {
        var dir = Directory.CreateTempSubdirectory("e2e-opening-text-").FullName;
        var sessions = SessionsSideBySideTests.Host(dir);
        try
        {
            var name = typeof(SessionFixture).FullName + "." + nameof(SessionFixture.Opens_the_browser_page);
            var opened = await sessions.OpenAsync(new E2E.Cli.Mcp.OpenSessionOptions { Test = name });
            Assert.That(
                opened,
                Does.Match(
                    "^Test \""
                        + Regex.Escape(name)
                        + "\" ended without failing after \\S+; 1 step ran\\.\n"
                        + "The session is on the screen the test ended on\\.\n"
                        + "Session "
                )
            );
            Assert.That(opened, Does.Match(@"\n\nScreen: revision b\d+, path /browser, \d+ nodes, not listed\..*\z"));
            // The screen is the test's last, not the app URL opened afresh.
            Assert.That(await ObserveAsync(sessions, opened), Does.Contain("Loads"));
        }
        finally
        {
            // One throw must not skip the next disposal.
            try
            {
                await sessions.CloseAllAsync("done");
            }
            finally
            {
                sessions.Dispose();
                Directory.Delete(dir, recursive: true);
            }
        }
    }

    [Test]
    public async Task Opens_a_failing_test_with_its_code_line_code_frame_and_nearest_nodes_on_the_screen_it_failed_on()
    {
        // The project root is where the test sources are, as the fixture's own config has it, so the frame finds the line.
        var dir = SourceDirectory();
        var sessions = SessionsSideBySideTests.Host(dir);
        try
        {
            var name = typeof(SessionFixture).FullName + "." + nameof(SessionFixture.Fails_on_the_browser_page);
            var opened = await sessions.OpenAsync(new E2E.Cli.Mcp.OpenSessionOptions { Test = name });
            var lines = opened.Split('\n');
            Assert.That(
                lines[0],
                Does.Match("^Test \"" + Regex.Escape(name) + "\" failed after \\S+; \\d+ steps? ran\\.$")
            );
            Assert.That(lines[1], Does.Match("^LOCATOR_NOT_FOUND: .*Go to abut, soon"));
            Assert.That(lines[2], Does.Match(@"^At .*OpenSessionTestOverE2eMcpTests\.cs:\d+:\d+$"));
            Assert.That(opened, Does.Match(@"\n  \s*\d+\|"));
            Assert.That(opened, Does.Contain(".TapAsync(new ActionOptions"));
            Assert.That(
                opened,
                Does.Match(
                    @"\nOn screen, closest to what the locator asked for:\n {2}#[a-z]\d+ button ""Go to about, soon"".*\n"
                )
            );
            Assert.That(
                opened,
                Does.Match(
                    @"\n  \d+\. ✗ locator\.tap .*LOCATOR_NOT_FOUND \(.*OpenSessionTestOverE2eMcpTests\.cs:\d+\)\n"
                )
            );
            Assert.That(
                opened,
                Does.Contain(
                    "To run the fixed test from the start, close_session, then open_session {test: \"" + name + "\"}."
                )
            );
            Assert.That(opened, Does.Match(@"\n\nScreen: revision b\d+, path /[^,]*, \d+ nodes, not listed\."));

            // The session goes on as a session from the failure.
            var id = SessionId(opened);
            Assert.That(
                Text(await sessions.CallAsync(id, "observe", null, CancellationToken.None)),
                Does.Contain("button \"Go to about, soon\"")
            );
            Assert.That(
                Text(
                    await sessions.CallAsync(
                        id,
                        "locate",
                        JsonDocument.Parse("""{ "role": "button", "name": "Go to about, soon" }""").RootElement,
                        CancellationToken.None
                    )
                ),
                Does.Contain("1 node matches")
            );
        }
        finally
        {
            // One throw must not skip the next disposal.
            try
            {
                await sessions.CloseAllAsync("done");
            }
            finally
            {
                sessions.Dispose();
            }
        }
    }

    private static async Task<string> ObserveAsync(SessionHost sessions, string opened)
    {
        var id = Regex.Match(opened, @"^Session (\S+) open", RegexOptions.Multiline).Groups[1].Value;
        Assert.That(id, Is.Not.Empty, opened);
        using var args = JsonDocument.Parse("{}");
        var result = await sessions.CallAsync(id, "observe", args.RootElement, CancellationToken.None);
        return string.Join(
            "\n",
            result.Content.OfType<ModelContextProtocol.Protocol.TextContentBlock>().Select(part => part.Text)
        );
    }

    private static string SourceDirectory([System.Runtime.CompilerServices.CallerFilePath] string path = "") =>
        Path.GetDirectoryName(path)!;

    [Test]
    [NonParallelizable]
    public async Task Partial_Tells_the_engine_a_session_that_runs_a_test_first_is_a_test_run_not_a_live_session()
    {
        var dir = Directory.CreateTempSubdirectory("e2e-test-run-is-a-test-run-").FullName;
        // The fixture runs in the load context the host loaded the assembly into, so it reaches this driver through AppContext data.
        var inits = new List<EngineInitInfo>();
        AppContext.SetData(InitFactsFixture.InitsKey, inits);
        var sessions = SessionsSideBySideTests.Host(dir);
        try
        {
            var name = typeof(InitFactsFixture).FullName + "." + nameof(InitFactsFixture.Taps_a_node);
            var opened = await sessions.OpenAsync(new E2E.Cli.Mcp.OpenSessionOptions { Test = name });
            Assert.That(opened, Does.StartWith("Test \"" + name + "\" ended without failing after "));
            await sessions.CloseAllAsync("done");

            List<EngineInitInfo> seen;
            lock (inits)
            {
                seen = [.. inits];
            }

            Assert.That(seen, Has.Count.EqualTo(1));
        }
        finally
        {
            // One throw must not skip the next disposal.
            try
            {
                await sessions.CloseAllAsync("done");
            }
            finally
            {
                sessions.Dispose();
                AppContext.SetData(InitFactsFixture.InitsKey, null);
                Directory.Delete(dir, recursive: true);
            }
        }
    }

    [Test]
    public void Partial_Refuses_a_name_that_selects_no_test_several_or_one_a_session_cannot_run_alone_before_anything_boots()
    {
        var runner = new NUnitSessionTestRunner();
        var assembly = typeof(SessionFixture).Assembly;

        Assert.That(runner.Select(assembly, "No.Such.Test"), Is.Empty);
        var several = runner.Select(assembly, typeof(SessionFixture).FullName!);
        Assert.That(
            several.Select(test => test.FullName),
            Is.EquivalentTo([
                typeof(SessionFixture).FullName + "." + nameof(SessionFixture.Opens_the_browser_page),
                typeof(SessionFixture).FullName + "." + nameof(SessionFixture.Fails_on_the_browser_page),
                typeof(SessionFixture).FullName + "." + nameof(SessionFixture.Starts_from_a_saved_session),
            ])
        );
        var saved = runner.Select(
            assembly,
            typeof(SessionFixture).FullName + "." + nameof(SessionFixture.Starts_from_a_saved_session)
        );
        Assert.That(saved, Has.Count.EqualTo(1));
        Assert.That(
            saved[0].Unsupported,
            Is.EqualTo(
                "test \""
                    + typeof(SessionFixture).FullName
                    + ".Starts_from_a_saved_session\" starts from session \"member\", which a setup test saves first; a session does not run setup tests yet, so run it with dotnet test"
            )
        );
        Assert.That(
            runner
                .Select(
                    assembly,
                    typeof(SessionFixture).FullName + "." + nameof(SessionFixture.Opens_the_browser_page)
                )[0]
                .Unsupported,
            Is.Null
        );
    }

    [Test]
    public async Task Partial_Tells_a_test_that_failed_as_test_fail_expected_and_one_that_passed_unexpectedly()
    {
        var dir = Directory.CreateTempSubdirectory("e2e-expected-failure-").FullName;
        try
        {
            // A host closes for good at close_session, so each test opens on a host of its own.
            var first = SessionsSideBySideTests.Host(dir);
            try
            {
                var expected = await first.OpenAsync(
                    new E2E.Cli.Mcp.OpenSessionOptions
                    {
                        Test = typeof(ExpectedFailureFixture).FullName + ".Counter_gap",
                    }
                );
                Assert.That(
                    expected,
                    Does.StartWith(
                        "Test \"" + typeof(ExpectedFailureFixture).FullName + ".Counter_gap\" failed as expected after "
                    )
                );
                Assert.That(
                    expected,
                    Does.Contain("\nExpected to fail: the counter starts at one\nASSERTION_FAILED: ")
                );
                Assert.That(expected, Does.Contain("\nSteps:"));
            }
            finally
            {
                await first.CloseAllAsync("done");
                first.Dispose();
            }

            var second = SessionsSideBySideTests.Host(dir);
            try
            {
                var fixedGap = await second.OpenAsync(
                    new E2E.Cli.Mcp.OpenSessionOptions { Test = typeof(ExpectedFailureFixture).FullName + ".Fixed_gap" }
                );
                Assert.That(
                    fixedGap,
                    Does.StartWith("Test \"" + typeof(ExpectedFailureFixture).FullName + ".Fixed_gap\" failed after ")
                );
                Assert.That(
                    fixedGap,
                    Does.Contain(
                        "\nExpected to fail: the home page is broken\nUNEXPECTED_PASS: test is marked test.fail (\"the home page is broken\") but passed"
                    )
                );
            }
            finally
            {
                await second.CloseAllAsync("done");
                second.Dispose();
            }
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Test]
    public async Task Fails_the_test_when_its_body_ends_and_reports_what_the_app_threw_after_it_at_close_session_a_client_the_test_left_open_closing_included()
    {
        var dir = Directory.CreateTempSubdirectory("e2e-fail-on-app-error-").FullName;
        var sessions = AppErrorsHost(dir);
        var fixture = typeof(FailOnAppErrorSessionFixture).FullName!;
        try
        {
            var throws = fixture + ".Throws";
            var opened = await sessions.OpenAsync(new E2E.Cli.Mcp.OpenSessionOptions { Test = throws });
            Assert.That(
                opened.Split('\n')[0],
                Does.Match("^Test \"" + Regex.Escape(throws) + "\" failed after \\S+; \\d+ steps? ran\\.$")
            );
            Assert.That(
                opened,
                Does.Contain(
                    "\nAPP_ERROR: the app threw an error nothing caught, and failOnAppError is on: \"TypeError: failed /boom\"."
                )
            );
            await sessions.CloseAsync("done");

            foreach (var (method, title) in new[] { ("Opts_out", "opts out"), ("Stays_quiet", "stays quiet") })
            {
                var quietName = fixture + "." + method;
                var quiet = await sessions.OpenAsync(new E2E.Cli.Mcp.OpenSessionOptions { Test = quietName });
                Assert.That(quiet, Does.StartWith("Test \"" + quietName + "\" ended without failing"));
                var closed = await sessions.CloseAsync("done");
                Assert.That(closed, Does.Not.Contain("APP_ERROR"));
            }

            var teardown = fixture + ".Throws_in_afterEach";
            var teardownOpened = await sessions.OpenAsync(new E2E.Cli.Mcp.OpenSessionOptions { Test = teardown });
            Assert.That(teardownOpened, Does.StartWith("Test \"" + teardown + "\" ended without failing"));
            Assert.That(
                await sessions.CloseAsync("done"),
                Does.Contain(
                    "Cleanup (afterEach): APP_ERROR: the app threw an error nothing caught, and failOnAppError is on: \"TypeError: failed /boom-teardown\"."
                )
            );

            var leftOpen = fixture + ".Leaves_a_client_open";
            var leftOpened = await sessions.OpenAsync(new E2E.Cli.Mcp.OpenSessionOptions { Test = leftOpen });
            Assert.That(leftOpened, Does.StartWith("Test \"" + leftOpen + "\" ended without failing"));
            Assert.That(
                await sessions.CloseAsync("done"),
                Does.Contain(
                    "Cleanup (afterEach): APP_ERROR: the app threw an error nothing caught, and failOnAppError is on: \"TypeError: thrown as it closed\"."
                )
            );
        }
        finally
        {
            await sessions.CloseAllAsync("done");
            sessions.Dispose();
            Directory.Delete(dir, recursive: true);
        }
    }

    [Test]
    public async Task Reports_what_the_app_threw_at_close_session_for_a_passing_test_with_no_teardown_hooks()
    {
        var dir = Directory.CreateTempSubdirectory("e2e-fail-on-app-error-no-hooks-").FullName;
        var sessions = AppErrorsHost(dir);
        var name = typeof(FailOnAppErrorNoTeardownSessionFixture).FullName + ".Leaves_a_client_open";
        try
        {
            var opened = await sessions.OpenAsync(new E2E.Cli.Mcp.OpenSessionOptions { Test = name });
            Assert.That(opened, Does.StartWith("Test \"" + name + "\" ended without failing"));
            Assert.That(
                await sessions.CloseAsync("done"),
                Does.Contain(
                    "Cleanup (afterEach): APP_ERROR: the app threw an error nothing caught, and failOnAppError is on: \"TypeError: thrown as it closed\"."
                )
            );
        }
        finally
        {
            await sessions.CloseAllAsync("done");
            sessions.Dispose();
            Directory.Delete(dir, recursive: true);
        }
    }

    [Test]
    public async Task Refuses_a_test_that_asks_it_of_a_handle_that_reports_no_errors_once_the_handle_opens()
    {
        var dir = Directory.CreateTempSubdirectory("e2e-fail-on-app-error-silent-").FullName;
        var sessions = AppErrorsHost(dir, FailOnAppErrorEngine.Create(errors: false));
        var fixture = typeof(FailOnAppErrorSessionFixture).FullName!;
        try
        {
            var refused = await Assert.ThrowsAsync<ConfigurationException>(async () =>
                await sessions.OpenAsync(new E2E.Cli.Mcp.OpenSessionOptions { Test = fixture + ".Stays_quiet" })
            );
            Assert.That(refused!.Code, Is.EqualTo("UNSUPPORTED_CAPABILITY"));
            Assert.That(
                refused.Message,
                Is.EqualTo(
                    "target \"throwing\" (engine fake) reports no uncaught app errors: the handle it opened declares no errors, and failOnAppError is on for it in the config; set failOnAppError on the targets whose engine reports errors instead, or failOnAppError: false on this one"
                )
            );

            var optsOut = fixture + ".Opts_out";
            var opened = await sessions.OpenAsync(new E2E.Cli.Mcp.OpenSessionOptions { Test = optsOut });
            Assert.That(opened, Does.StartWith("Test \"" + optsOut + "\" ended without failing"));
            await sessions.CloseAsync("done");
        }
        finally
        {
            await sessions.CloseAllAsync("done");
            sessions.Dispose();
            Directory.Delete(dir, recursive: true);
        }
    }

    private static SessionHost AppErrorsHost(string dir, EngineHandle? engine = null)
    {
        var config =
            """{ "testAssembly": """
            + JsonSerializer.Serialize(typeof(SessionsSideBySideTests).Assembly.Location)
            + """, "targets": [{ "name": "throwing", "platform": "web", "app": { "url": """
            + JsonSerializer.Serialize(E2E.Playground.Testbed.Url)
            + """ } }] }""";
        return new SessionHost(
            new SessionHostOptions
            {
                LocateConfig = _ => Path.Combine(dir, "e2e.config.json"),
                LoadConfig = _ =>
                {
                    var loaded = E2EConfig.Parse(config, dir, _ => null);
                    return Task.FromResult(engine is null ? loaded : loaded.WithTarget("throwing", engine));
                },
                Log = (_, _) => { },
            }
        );
    }

    [Test]
    public async Task Partial_Does_not_cover_a_beforeAll_failure_with_test_fail()
    {
        var dir = Directory.CreateTempSubdirectory("e2e-expected-failure-").FullName;
        var sessions = SessionsSideBySideTests.Host(dir);
        try
        {
            var opened = await sessions.OpenAsync(
                new E2E.Cli.Mcp.OpenSessionOptions
                {
                    Test = typeof(MarkedHooksFixture).FullName + ".Needs_the_database",
                }
            );
            Assert.That(
                opened,
                Does.StartWith("Test \"" + typeof(MarkedHooksFixture).FullName + ".Needs_the_database\" failed after ")
            );
            Assert.That(
                opened,
                Does.Contain(" 0 steps ran.\nExpected to fail: the database gap\nHOOK_FAILED in beforeAll: ")
            );
        }
        finally
        {
            await sessions.CloseAllAsync("done");
            sessions.Dispose();
            Directory.Delete(dir, recursive: true);
        }
    }

    [Test]
    [NonParallelizable]
    public async Task Partial_Compares_a_screenshot_against_the_baseline_an_earlier_session_wrote()
    {
        var name =
            typeof(ScreenshotSessionFixture).FullName + "." + nameof(ScreenshotSessionFixture.Matches_its_screenshot);
        var snapshots = ScreenshotSessionFixture.SnapshotsDirectory();
        var ci = Environment.GetEnvironmentVariable("CI");
        var update = Environment.GetEnvironmentVariable("E2E_UPDATE_SNAPSHOTS");

        // The directory belongs to this fixture alone: nothing else stores screenshots beside this file.
        if (Directory.Exists(snapshots))
        {
            Directory.Delete(snapshots, recursive: true);
        }

        // As upstream's server runs with CI empty: a CI run writes no baseline, and an update run writes it and passes.
        Environment.SetEnvironmentVariable("CI", "0");
        Environment.SetEnvironmentVariable("E2E_UPDATE_SNAPSHOTS", null);
        try
        {
            var first = await RunAsync(name);
            Assert.That(first.Failure, Is.Not.Null);
            Assert.That(first.Failure!.Message, Does.Contain("no stored screenshot"));

            // Upstream's store of written screenshots is per store, so the second session starts with none; the port's is per process.
            ScreenshotContext.ForgetWrittenUnder(snapshots);
            var second = await RunAsync(name);
            Assert.That(second.Failure, Is.Null);
        }
        finally
        {
            Environment.SetEnvironmentVariable("CI", ci);
            Environment.SetEnvironmentVariable("E2E_UPDATE_SNAPSHOTS", update);
            if (Directory.Exists(snapshots))
            {
                Directory.Delete(snapshots, recursive: true);
            }
        }
    }

    [Test]
    public async Task Partial_Reports_a_beforeAll_failure_as_the_outcome_once()
    {
        var outcome = await new NUnitSessionTestRunner().RunAsync(
            typeof(SessionFixture).Assembly,
            typeof(HooksSessionFixture).FullName + "." + nameof(HooksSessionFixture.Needs_the_database),
            CancellationToken.None
        );

        // The test never opened the app, and the outcome is the hook's: no session to show, and nothing for the close to repeat.
        Assert.That(outcome, Is.Not.Null);
        Assert.That(outcome!.Session, Is.Null);
        Assert.That(outcome.Phase, Is.EqualTo(RunPhase.BeforeAll));
        Assert.That(outcome.Failure, Is.TypeOf<TestException>());
        Assert.That(((TestException)outcome.Failure!).Code, Is.EqualTo("HOOK_FAILED"));
        Assert.That(outcome.Failure!.Message, Is.EqualTo("beforeAll failed: database is down"));
        Assert.That(outcome.Run, Is.Null);
    }

    [Test]
    [NonParallelizable]
    public async Task Partial_Fails_a_test_on_a_promise_it_left_rejected_and_keeps_serving()
    {
        var runner = new NUnitSessionTestRunner();
        var assembly = typeof(SessionFixture).Assembly;
        var warnings = new System.Collections.Concurrent.ConcurrentQueue<string>();
        var warn = StrayRejections.Warn;
        StrayRejections.Warn = warnings.Enqueue;
        try
        {
            var forgot = await runner.RunAsync(
                assembly,
                typeof(SloppySessionFixture).FullName + "." + nameof(SloppySessionFixture.Forgets_an_await),
                CancellationToken.None
            );
            Assert.That(forgot, Is.Not.Null);
            await using (forgot!.Session)
            {
                Assert.That(forgot.Failure?.Message, Is.EqualTo("seed endpoint returned 500"));
                Assert.That(forgot.Run!.End(), Is.Empty);
            }

            // One that rejects after the body ended is the test's too, reported at close.
            var left = await runner.RunAsync(
                assembly,
                typeof(SloppySessionFixture).FullName + "." + nameof(SloppySessionFixture.Leaves_a_promise_behind),
                CancellationToken.None
            );
            Assert.That(left, Is.Not.Null);
            Assert.That(left!.Failure, Is.Null);
            SloppySessionFixture.LeftRelease.SetResult();
            await using (left.Session)
            {
                await SloppySessionFixture.LeftThrowing.Task.WaitAsync(TimeSpan.FromSeconds(30));
                await Task.Delay(300);
                var closed = left.Run!.End();
                Assert.That(
                    closed.Select(cause => (cause as TestException)?.Code + ": " + cause.Message),
                    Is.EqualTo([
                        "UNHANDLED_REJECTION: a promise rejected after the test's body ended, most likely left by \""
                            + left.TestName
                            + "\": late failure",
                    ])
                );
            }

            // One that rejects once its session closed is a warning for the operator, not a crash.
            var early = await runner.RunAsync(
                assembly,
                typeof(SloppySessionFixture).FullName
                    + "."
                    + nameof(SloppySessionFixture.Leaves_a_promise_for_after_the_close),
                CancellationToken.None
            );
            Assert.That(early, Is.Not.Null);
            Assert.That(early!.Failure, Is.Null);
            await using (early.Session)
            {
                Assert.That(early.Run!.End(), Is.Empty);
            }

            SloppySessionFixture.EarlyRelease.SetResult();

            // .NET reports the faulted task when it is collected: look until it lands, as the host does for a few seconds after a close.
            for (var look = 0; look < 40 && warnings.IsEmpty; look++)
            {
                await Task.Delay(250);
                StrayRejections.Collect();
            }

            Assert.That(
                warnings,
                Does.Contain(
                    "a promise rejected after its session closed, most likely left by test \""
                        + early.TestName
                        + "\": later failure"
                )
            );

            var after = await runner.RunAsync(
                assembly,
                typeof(SessionFixture).FullName + "." + nameof(SessionFixture.Opens_the_browser_page),
                CancellationToken.None
            );
            Assert.That(after, Is.Not.Null);
            await using (after!.Session)
            {
                Assert.That(after.Failure, Is.Null);
            }
        }
        finally
        {
            StrayRejections.Warn = warn;
        }
    }

    /// <summary>Runs the named test as a session and disposes its session; what is left is the outcome's name and failure.</summary>
    private static async Task<(string TestName, Exception? Failure)> RunAsync(string name)
    {
        var outcome = await new NUnitSessionTestRunner().RunAsync(
            typeof(SessionFixture).Assembly,
            name,
            CancellationToken.None
        );
        Assert.That(outcome, Is.Not.Null);
        await using var closing = outcome!;
        var session = outcome!.Session!;
        return (outcome.TestName, outcome.Failure);
    }

    [Test]
    [NonParallelizable]
    public async Task Partial_Runs_the_test_files_as_they_are_now_when_the_session_opens_again()
    {
        await CheckTestLinesAsync();

        // The test assembly is collected again on every open, from the bytes on disk now: a rebuilt test replaces the file even while a session holds the old one.
        var directory = Path.Combine(Path.GetTempPath(), "e2e-reload-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var source = Path.GetDirectoryName(typeof(SessionFixture).Assembly.Location)!;
            foreach (var file in Directory.EnumerateFiles(source, "E2E.NUnit.Tests.*"))
            {
                File.Copy(file, Path.Combine(directory, Path.GetFileName(file)));
            }

            var path = Path.Combine(directory, "E2E.NUnit.Tests.dll");
            using var first = E2E.Cli.Mcp.SessionTests.Load(path);
            File.Delete(path);
            File.Copy(Path.Combine(source, "E2E.NUnit.Tests.dll"), path);
            using var second = E2E.Cli.Mcp.SessionTests.Load(path);

            Assert.That(second.Tests, Is.Not.SameAs(first.Tests));
            Assert.That(second.Tests.GetType(typeof(SessionFixture).FullName!), Is.Not.Null);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>
    /// The second half of "runs the test files as they are now when the session opens again": test lines carry on from the test
    /// by the ids on the screen it stopped on, and a fresh session drafts tests of its own. The port's test is not rewritten between opens.
    /// </summary>
    private static async Task CheckTestLinesAsync()
    {
        var dir = Directory.CreateTempSubdirectory("e2e-test-lines-").FullName;
        var name = typeof(ResumedCounterFixture).FullName + "." + nameof(ResumedCounterFixture.Counts);
        using var sessions = SessionsSideBySideTests.Host(dir);
        try
        {
            var opened = await sessions.OpenAsync(new E2E.Cli.Mcp.OpenSessionOptions { Test = name });
            Assert.That(opened, Does.StartWith("Test \"" + name + "\" ended without failing"));
            var id = SessionId(opened);
            var screen = Text(await sessions.CallAsync(id, "observe", null, CancellationToken.None));
            Assert.That(screen, Does.Contain("Count"));
            var increment = Regex
                .Match(screen, @"#([a-z]\d+) button ""Increment""", RegexOptions.None, TimeSpan.FromSeconds(5))
                .Groups[1]
                .Value;
            Assert.That(increment, Is.Not.Empty, screen);

            // Test lines carry on from the test, by the ids on the screen it stopped on; the test's own steps print none.
            var tapped = Text(
                await sessions.CallAsync(
                    id,
                    "tap",
                    JsonDocument.Parse($$"""{ "target": "{{increment}}" }""").RootElement,
                    CancellationToken.None
                )
            );
            Assert.That(
                tapped.Split('\n')[1],
                Is.EqualTo("Test line: await Screen.GetByRole(\"button\", \"Increment\").TapAsync();"),
                tapped
            );
            var drafted = Text(await sessions.CallAsync(id, "test_lines", null, CancellationToken.None));
            var continuation = sessions.Catalog(id, "test_lines");
            await sessions.CloseAsync("done", id);
            Assert.That(
                drafted,
                Does.Contain(
                    "stopped, in order (1 lines):\n\nawait Screen.GetByRole(\"button\", \"Increment\").TapAsync();\n\nPut them in that test where it stopped"
                )
            );
            Assert.That(drafted, Does.Contain(name));
            Assert.That(continuation, Does.Contain("Use these lines to continue the existing test"));
            Assert.That(continuation, Does.Not.Match("(?i)split the draft into tests"));

            var recording = SessionId(await sessions.OpenAsync(new E2E.Cli.Mcp.OpenSessionOptions()));
            var draftTool = sessions.Catalog(recording, "test_lines");
            var freshDraft = Text(await sessions.CallAsync(recording, "test_lines", null, CancellationToken.None));
            await sessions.CloseAsync("done", recording);
            Assert.That(draftTool, Does.Contain("Split the draft into tests, one behavior each"));
            Assert.That(draftTool, Does.Not.Contain("continue the existing test"));
            Assert.That(freshDraft, Does.Contain("Split these lines into tests, one behavior each"));
            Assert.That(freshDraft, Does.Not.Contain("Agent.ActAsync"));
        }
        finally
        {
            await sessions.CloseAllAsync("done");
            Directory.Delete(dir, recursive: true);
        }
    }

    private static string SessionId(string opened) =>
        Regex.Match(opened, @"Session (\S+) open", RegexOptions.None, TimeSpan.FromSeconds(5)).Groups[1].Value;

    private static string Text(ModelContextProtocol.Protocol.CallToolResult result) =>
        string.Join(
            '\n',
            result.Content.OfType<ModelContextProtocol.Protocol.TextContentBlock>().Select(part => part.Text)
        );

    [Test]
    public void Selects_a_test_by_file_and_line_and_refuses_a_line_inside_its_body()
    {
        using var loaded = E2E.Cli.Mcp.SessionTests.Load(typeof(SessionFixture).Assembly.Location);
        var lines = File.ReadAllLines(SourcePath());
        int LineOf(string fragment) =>
            Array.FindIndex(lines, line => line.Contains(fragment, StringComparison.Ordinal)) + 1;
        var opens = LineOf("public async Task Opens_the_" + "browser_page() =>");
        var fails = LineOf("public async Task Fails_on_" + "the_browser_page()");
        var expected = typeof(SessionFixture).FullName + ".";

        // The attribute line and the signature line both name the test.
        Assert.That(
            E2E.Cli.Mcp.SessionTests.SelectOne(
                loaded.Runner,
                loaded.Tests,
                "McpTestRun/OpenSessionTestOverE2eMcpTests.cs:" + opens,
                "tests.dll"
            ),
            Is.EqualTo(expected + "Opens_the_browser_page")
        );
        Assert.That(
            E2E.Cli.Mcp.SessionTests.SelectOne(
                loaded.Runner,
                loaded.Tests,
                "OpenSessionTestOverE2eMcpTests.cs:" + (opens - 1),
                "tests.dll"
            ),
            Is.EqualTo(expected + "Opens_the_browser_page")
        );
        Assert.That(
            E2E.Cli.Mcp.SessionTests.SelectOne(
                loaded.Runner,
                loaded.Tests,
                "OpenSessionTestOverE2eMcpTests.cs:" + fails,
                "tests.dll"
            ),
            Is.EqualTo(expected + "Fails_on_the_browser_page")
        );

        var inside = Assert.Throws<E2E.ConfigurationException>(() =>
            E2E.Cli.Mcp.SessionTests.SelectOne(
                loaded.Runner,
                loaded.Tests,
                "OpenSessionTestOverE2eMcpTests.cs:" + (fails + 2),
                "tests.dll"
            )
        );
        Assert.That(inside!.Code, Is.EqualTo("NO_TESTS"));
        Assert.That(inside.Message, Does.Contain("names no test (declared at lines "));
    }

    private static string SourcePath([System.Runtime.CompilerServices.CallerFilePath] string path = "") => path;

    [Test]
    public async Task Partial_Keeps_a_body_its_timeout_cut_short_from_driving_the_session()
    {
        var name = typeof(TimedOutSessionFixture).FullName + "." + nameof(TimedOutSessionFixture.Outlives_its_timeout);
        var outcome = await new NUnitSessionTestRunner().RunAsync(
            typeof(SessionFixture).Assembly,
            name,
            CancellationToken.None
        );

        Assert.That(outcome, Is.Not.Null);
        await using var closing = outcome!;
        var session = outcome!.Session!;
        Assert.That(outcome.Failure, Is.TypeOf<TestException>());
        Assert.That(((TestException)outcome.Failure!).Code, Is.EqualTo("TEST_TIMEOUT"));
        Assert.That(outcome.Failure!.Message, Is.EqualTo("test timed out after 5000 ms in phase body"));
        Assert.That(outcome.Phase, Is.EqualTo(RunPhase.Body));

        // Upstream's "1 step ran": the step its timeout cut short (app.open('/about')) is not recorded.
        Assert.That(session.StepRecords, Has.Count.EqualTo(1));

        // Past the time the body's last line would have run: the session still observes the screen the body left, not the page that line opens.
        await Expect.That(session.Screen.GetByRole("heading", "Playground")).ToBeVisibleAsync();
        await Expect.That(session.Screen.GetByRole("heading", "About")).Not.ToBeVisibleAsync();
    }

    [Test]
    public async Task Partial_Applies_test_setTimeout_to_the_test_it_runs_lowered_or_raised()
    {
        var lowered = await new NUnitSessionTestRunner().RunAsync(
            typeof(SessionFixture).Assembly,
            typeof(LoweredTimeoutSessionFixture).FullName
                + "."
                + nameof(LoweredTimeoutSessionFixture.Lowers_its_timeout),
            CancellationToken.None
        );

        Assert.That(lowered, Is.Not.Null);
        await using (lowered!)
        {
            Assert.That(lowered!.Failure, Is.TypeOf<TestException>());
            Assert.That(((TestException)lowered.Failure!).Code, Is.EqualTo("TEST_TIMEOUT"));
            Assert.That(lowered.Failure!.Message, Is.EqualTo("test timed out after 10000 ms in phase body"));

            // Upstream's "1 step ran".
            Assert.That(lowered.Session!.StepRecords, Has.Count.EqualTo(1));
        }

        var raised = await new NUnitSessionTestRunner().RunAsync(
            typeof(SessionFixture).Assembly,
            typeof(RaisedTimeoutSessionFixture).FullName + "." + nameof(RaisedTimeoutSessionFixture.Raises_its_timeout),
            CancellationToken.None
        );

        Assert.That(raised, Is.Not.Null);
        await using (raised!)
        {
            Assert.That(raised!.Failure, Is.Null);
        }
    }

    [Test]
    public async Task Finds_no_session_for_a_name_that_selects_no_test()
    {
        var outcome = await new NUnitSessionTestRunner().RunAsync(
            typeof(SessionFixture).Assembly,
            "No.Such.Test",
            CancellationToken.None
        );

        Assert.That(outcome, Is.Null);
    }
}

/// <summary>The tests <see cref="OpenSessionTestOverE2eMcpTests"/> runs.</summary>
[Explicit("Run by OpenSessionTestOverE2eMcpTests")]
public sealed class SessionFixture : E2ETest
{
    private static readonly E2EConfig FixtureConfig = E2EConfig.Parse(
        """{ "cache": { "mode": "off" } }""",
        SourceDirectory(),
        _ => null
    );

    // The project root is where the test sources are, so a step names the line it was called from.
    private static string SourceDirectory([System.Runtime.CompilerServices.CallerFilePath] string path = "") =>
        Path.GetDirectoryName(path)!;

    protected override E2EConfig Config => FixtureConfig;

    protected override string? BaseUrl => E2E.Playground.Testbed.Url;

    [Test]
    public async Task Opens_the_browser_page() => await Screen.NavigateAsync("/browser");

    [Test]
    [E2ESession("member")]
    public void Starts_from_a_saved_session() { }

    [Test]
    public async Task Fails_on_the_browser_page()
    {
        await Screen.NavigateAsync("/browser");
        // The button is there under another name, so the failure lists it among the nodes nearest what the locator asked for.
        await Expect.That(Screen.GetByLabel("Loads")).ToBeVisibleAsync();
        await Screen
            .GetByRole("button", "Go to abut, soon")
            .TapAsync(new ActionOptions { Timeout = TimeSpan.FromMilliseconds(200) });
    }
}

/// <summary>The test <see cref="OpenSessionTestOverE2eMcpTests"/> runs for a body its timeout cut short.</summary>
[Explicit("Run by OpenSessionTestOverE2eMcpTests")]
public sealed class TimedOutSessionFixture : E2ETest
{
    private static readonly E2EConfig FixtureConfig = E2EConfig.Parse(
        """{ "cache": { "mode": "off" } }""",
        SourceDirectory(),
        _ => null
    );

    private static string SourceDirectory([System.Runtime.CompilerServices.CallerFilePath] string path = "") =>
        Path.GetDirectoryName(path)!;

    protected override E2EConfig Config => FixtureConfig;

    protected override string? BaseUrl => E2E.Playground.Testbed.Url;

    // The port's clock once started before the engine launched (it now starts after it, as upstream's does), so the timeout is longer than upstream's 1 s: the first page still opens inside it.
    protected override TimeSpan TestTimeout => TimeSpan.FromSeconds(5);

    [Test]
    public async Task Outlives_its_timeout()
    {
        await Screen.NavigateAsync("/");
        await Task.Delay(TimeSpan.FromSeconds(6));
        await Screen.NavigateAsync("/about");
    }
}

/// <summary>The "lowers its timeout" and "raises its timeout" tests of <c>sloppy.e2e.ts</c> (the port's clock once started before the engine launched (it now starts after it, as upstream's does), so the timeouts are longer than upstream's).</summary>
[Explicit("Run by OpenSessionTestOverE2eMcpTests")]
public sealed class LoweredTimeoutSessionFixture : E2ETest
{
    private static readonly E2EConfig FixtureConfig = E2EConfig.Parse(
        """{ "cache": { "mode": "off" } }""",
        AppContext.BaseDirectory,
        _ => null
    );

    protected override E2EConfig Config => FixtureConfig;

    protected override string? BaseUrl => E2E.Playground.Testbed.Url;

    protected override TimeSpan TestTimeout => TimeSpan.FromSeconds(60);

    [Test]
    public async Task Lowers_its_timeout()
    {
        await Screen.NavigateAsync("/");
        SetTimeout(TimeSpan.FromSeconds(10));
        await Task.Delay(TimeSpan.FromSeconds(12));
        await Screen.NavigateAsync("/about");
    }
}

/// <summary>See <see cref="LoweredTimeoutSessionFixture"/>.</summary>
[Explicit("Run by OpenSessionTestOverE2eMcpTests")]
public sealed class RaisedTimeoutSessionFixture : E2ETest
{
    private static readonly E2EConfig FixtureConfig = E2EConfig.Parse(
        """{ "cache": { "mode": "off" } }""",
        AppContext.BaseDirectory,
        _ => null
    );

    protected override E2EConfig Config => FixtureConfig;

    protected override string? BaseUrl => E2E.Playground.Testbed.Url;

    protected override TimeSpan TestTimeout => TimeSpan.FromSeconds(10);

    [Test]
    public async Task Raises_its_timeout()
    {
        SetTimeout(TimeSpan.FromSeconds(60));
        await Task.Delay(TimeSpan.FromSeconds(11));
        await Screen.NavigateAsync("/");
    }
}

/// <summary>The test <see cref="OpenSessionTestOverE2eMcpTests"/> runs for the screenshot baseline.</summary>
[Explicit("Run by OpenSessionTestOverE2eMcpTests")]
public sealed class ScreenshotSessionFixture : E2ETest
{
    private static readonly E2EConfig FixtureConfig = E2EConfig.Parse(
        """{ "cache": { "mode": "off" } }""",
        SourceDirectory(),
        _ => null
    );

    private static string SourceDirectory([System.Runtime.CompilerServices.CallerFilePath] string path = "") =>
        Path.GetDirectoryName(path)!;

    protected override E2EConfig Config => FixtureConfig;

    protected override string? BaseUrl => E2E.Playground.Testbed.Url;

    /// <summary>Where the stored screenshots of this file live: <c>&lt;test file&gt;-snapshots</c>.</summary>
    public static string SnapshotsDirectory([System.Runtime.CompilerServices.CallerFilePath] string path = "") =>
        path + "-snapshots";

    [Test]
    public async Task Matches_its_screenshot()
    {
        await Screen.NavigateAsync("/swatches");
        await Expect.That(Screen.GetByTestId("far")).ToHaveScreenshotAsync("far.png");
    }
}

/// <summary>The tests of <c>sloppy.e2e.ts</c> that <see cref="OpenSessionTestOverE2eMcpTests"/> runs, but the one that outlives its timeout (<see cref="TimedOutSessionFixture"/>).</summary>
[Explicit("Run by OpenSessionTestOverE2eMcpTests")]
public sealed class SloppySessionFixture : E2ETest
{
    private static readonly E2EConfig FixtureConfig = E2EConfig.Parse(
        """{ "cache": { "mode": "off" } }""",
        SourceDirectory(),
        _ => null
    );

    private static string SourceDirectory([System.Runtime.CompilerServices.CallerFilePath] string path = "") =>
        Path.GetDirectoryName(path)!;

    protected override E2EConfig Config => FixtureConfig;

    protected override string? BaseUrl => E2E.Playground.Testbed.Url;

    private static async Task SeedAsync()
    {
        await Task.Yield();
        throw new InvalidOperationException("seed endpoint returned 500");
    }

    [Test]
    public async Task Forgets_an_await()
    {
        await Screen.NavigateAsync("/browser");
        _ = SeedAsync();
        await Task.Delay(100);
        await Expect.That(Screen.GetByLabel("Loads")).ToBeVisibleAsync();
    }

    /// <summary>
    /// Released by the test once the run of "leaves a promise behind" has returned, so its rejection lands after the turn and not during it:
    /// a timer of a fixed length races the run's own work on a slow runner.
    /// </summary>
    public static readonly TaskCompletionSource LeftRelease = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Set by the promise "leaves a promise behind" left, just before it throws, so the test waits for it and not for a timer.</summary>
    public static readonly TaskCompletionSource LeftThrowing = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Released by the test once the session of "leaves a promise for after the close" has closed.</summary>
    public static readonly TaskCompletionSource EarlyRelease = new(TaskCreationOptions.RunContinuationsAsynchronously);

    [Test]
    public async Task Leaves_a_promise_behind()
    {
        await Screen.NavigateAsync("/browser");
        _ = Task.Run(async () =>
        {
            await LeftRelease.Task;
            LeftThrowing.SetResult();
            throw new InvalidOperationException("late failure");
        });
    }

    [Test]
    public async Task Leaves_a_promise_for_after_the_close()
    {
        await Screen.NavigateAsync("/browser");
        _ = Task.Run(async () =>
        {
            await EarlyRelease.Task;
            throw new InvalidOperationException("later failure");
        });
    }
}

/// <summary>The test of <c>hooks.e2e.ts</c> that <see cref="OpenSessionTestOverE2eMcpTests"/> runs: its <c>beforeAll</c> fails.</summary>
[Explicit("Run by OpenSessionTestOverE2eMcpTests")]
public sealed class HooksSessionFixture : E2ETest
{
    private static readonly E2EConfig FixtureConfig = E2EConfig.Parse(
        """{ "cache": { "mode": "off" } }""",
        SourceDirectory(),
        _ => null
    );

    private static string SourceDirectory([System.Runtime.CompilerServices.CallerFilePath] string path = "") =>
        Path.GetDirectoryName(path)!;

    protected override E2EConfig Config => FixtureConfig;

    protected override string? BaseUrl => E2E.Playground.Testbed.Url;

    [OneTimeSetUp]
    public void BeforeAll() => throw new InvalidOperationException("database is down");

    [Test]
    public async Task Needs_the_database() => await Screen.NavigateAsync("/browser");
}

/// <summary>The tests <see cref="OpenSessionTestOverE2eMcpTests"/> runs for <c>test.fail</c>: one fails as its mark expects, one passes though marked.</summary>
[Explicit("Run by OpenSessionTestOverE2eMcpTests")]
public sealed class ExpectedFailureFixture : E2ETest
{
    private static readonly E2EConfig FixtureConfig = E2EConfig.Parse(
        """{ "cache": { "mode": "off" } }""",
        SourceDirectory(),
        _ => null
    );

    private static string SourceDirectory([System.Runtime.CompilerServices.CallerFilePath] string path = "") =>
        Path.GetDirectoryName(path)!;

    protected override E2EConfig Config => FixtureConfig;

    protected override string? BaseUrl => E2E.Playground.Testbed.Url;

    [Test]
    [Property("E2E.Fail", "the counter starts at one")]
    public async Task Counter_gap()
    {
        await Screen.NavigateAsync("/browser");
        // The label is waited for on the default budget, so the 200 ms below judges the text and not how fast a loaded runner drew the page.
        await Screen.GetByLabel("Loads").WaitForAsync();
        await Expect
            .That(Screen.GetByLabel("Loads"))
            .ToHaveTextAsync("the counter starts at one", timeout: TimeSpan.FromMilliseconds(200));
    }

    [Test]
    public async Task Fixed_gap()
    {
        // The mark is set in the body, as test.fail is called there; the page opens, so the test passes though it is marked.
        global::NUnit.Framework.Internal.TestExecutionContext.CurrentContext.CurrentTest.Properties.Set(
            "E2E.Fail",
            "the home page is broken"
        );
        await Screen.NavigateAsync("/");
    }
}

/// <summary>The test <see cref="OpenSessionTestOverE2eMcpTests"/> runs for a <c>beforeAll</c> that fails under a mark.</summary>
[Explicit("Run by OpenSessionTestOverE2eMcpTests")]
public sealed class MarkedHooksFixture : E2ETest
{
    private static readonly E2EConfig FixtureConfig = E2EConfig.Parse(
        """{ "cache": { "mode": "off" } }""",
        SourceDirectory(),
        _ => null
    );

    private static string SourceDirectory([System.Runtime.CompilerServices.CallerFilePath] string path = "") =>
        Path.GetDirectoryName(path)!;

    protected override E2EConfig Config => FixtureConfig;

    protected override string? BaseUrl => E2E.Playground.Testbed.Url;

    [OneTimeSetUp]
    public void Breaks_before_all() => throw new InvalidOperationException("database is down");

    [Test]
    [Property("E2E.Fail", "the database gap")]
    public async Task Needs_the_database() => await Screen.NavigateAsync("/");
}

/// <summary>The tests that see an app error fail an MCP session, in its body, in an <c>afterEach</c>, or as a client it left open closes.</summary>
[Explicit("Run by OpenSessionTestOverE2eMcpTests")]
public sealed class FailOnAppErrorSessionFixture : E2ETest
{
    private static readonly E2EConfig FixtureConfig = E2EConfig.Parse(
        """
        {
          "cache": { "mode": "off" },
          "failOnAppError": true,
          "targets": [{ "name": "throwing", "platform": "web", "app": { "url": "https://counter.test" } }]
        }
        """,
        AppContext.BaseDirectory,
        _ => null
    );

    protected override E2EConfig Config => FixtureConfig;

    protected override string? BaseUrl => E2E.Playground.Testbed.Url;

    protected override EngineHandle? CreateEngineHandle() =>
        SessionHandover.HostTarget?.EngineHandle ?? FailOnAppErrorEngine.Create();

    [Test]
    public async Task Throws() => await Screen.NavigateAsync("/boom");

    [Test]
    [FailOnAppError(false)]
    public async Task Opts_out() => await Screen.NavigateAsync("/boom");

    [Test]
    public async Task Stays_quiet() => await Screen.NavigateAsync("/quiet");

    [Test]
    public async Task Throws_in_afterEach() => await Screen.NavigateAsync("/quiet");

    [TearDown]
    public async Task Navigates_to_a_throwing_page()
    {
        if (global::NUnit.Framework.TestContext.CurrentContext.Test.Name == nameof(Throws_in_afterEach))
        {
            await Screen.NavigateAsync("/boom-teardown");
        }
    }

    [Test]
    public async Task Leaves_a_client_open()
    {
        await Screen.NavigateAsync("/quiet");
        var made = await Context.Context!.CreateAsync(new ContextOptions { Name = "left-open" });
        await made.Screen.NavigateAsync("/throws-on-close");
    }
}

/// <summary>The passing test that leaves a client open and has no <c>[TearDown]</c>, so only the close checks its app errors.</summary>
[Explicit("Run by OpenSessionTestOverE2eMcpTests")]
public sealed class FailOnAppErrorNoTeardownSessionFixture : E2ETest
{
    private static readonly E2EConfig FixtureConfig = E2EConfig.Parse(
        """
        {
          "cache": { "mode": "off" },
          "failOnAppError": true,
          "targets": [{ "name": "throwing", "platform": "web", "app": { "url": "https://counter.test" } }]
        }
        """,
        AppContext.BaseDirectory,
        _ => null
    );

    protected override E2EConfig Config => FixtureConfig;

    protected override string? BaseUrl => E2E.Playground.Testbed.Url;

    protected override EngineHandle? CreateEngineHandle() =>
        SessionHandover.HostTarget?.EngineHandle ?? FailOnAppErrorEngine.Create();

    [Test]
    public async Task Leaves_a_client_open()
    {
        await Screen.NavigateAsync("/quiet");
        var made = await Context.Context!.CreateAsync(new ContextOptions { Name = "left-open" });
        await made.Screen.NavigateAsync("/throws-on-close");
    }
}

/// <summary>The tests <see cref="OpenSessionTestOverE2eMcpTests"/> resumes: it stops on a screen with an Increment button.</summary>
[Explicit("Run by OpenSessionTestOverE2eMcpTests")]
public sealed class ResumedCounterFixture : E2ETest
{
    private static readonly E2EConfig FixtureConfig = E2EConfig.Parse(
        """{ "cache": { "mode": "off" } }""",
        Path.GetTempPath(),
        _ => null
    );

    protected override E2EConfig Config => FixtureConfig;

    protected override string? BaseUrl => E2E.Playground.Testbed.Url;

    [Test]
    public async Task Counts() => await Screen.NavigateAsync("/speed");
}
