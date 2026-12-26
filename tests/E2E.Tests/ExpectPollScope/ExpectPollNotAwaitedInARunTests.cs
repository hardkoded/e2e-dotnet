// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using E2E.Internal;
using E2E.Tests.Core;

namespace E2E.Tests.ExpectPollScope;

/// <summary>
/// The run every test of <see cref="ExpectPollNotAwaitedInARunTests"/> reads, made once. Upstream's fixture files are in-memory tests here, in the
/// same order, each naming the file it stands for.
/// </summary>
public sealed class NotAwaitedRun : IAsyncLifetime
{
    private static readonly TaskCompletionSource<bool> Never = new();

    private readonly ConcurrentQueue<string> _navigations = new();

    private FixtureProject? _project;

    private string? _output;

    private int _abandonedReads;

    internal RunOutcome Outcome { get; private set; } = null!;

    internal IReadOnlyList<string> Navigations => [.. _navigations];

    public async Task InitializeAsync()
    {
        // A report names a source only inside the project root, so the root is this test project, and the run writes under its obj directory.
        var output = "obj/not-awaited-run/" + Guid.NewGuid().ToString("n");
        _project = new FixtureProject(ProjectRoot());
        _output = Path.Combine(_project.Dir, output);
        Outcome = await RunProject.RunExistingAsync(
            _project,
            new RunProjectOptions
            {
                Config = $$"""{"output":"{{output}}"}""",
                CacheDir = Path.Combine(_output, "cache"),
                EngineHandle = E2E.Engine.EngineHandleAdapter.ToHandle(
                    new CoreFakeEngine(state: true)
                    {
                        OnCaptureTask = () => Task.Delay(150),
                        OnNavigate = url =>
                        {
                            _navigations.Enqueue(url);
                            return null;
                        },
                        // Upstream's fake answers on a later turn of the event loop, so a call not awaited is still running when its body returns.
                        OnNavigateTask = _ => Task.Delay(20),
                    }
                ),
                Tests =
                [
                    .. BodySuite(),
                    .. HooksSuite(),
                    .. LeakyFixtureSuite(),
                    .. TidyFixtureSuite(),
                    .. BeforeAllSuite(),
                    .. TimedOutSuite(),
                    .. StepsSuite(),
                    .. PassSuite(),
                    .. CutSaveSuite(),
                ],
            }
        );
    }

    public Task DisposeAsync()
    {
        if (_output is { } output && Directory.Exists(output))
        {
            Directory.Delete(output, recursive: true);
        }

        return Task.CompletedTask;
    }

    private static string ProjectRoot([CallerFilePath] string testFile = "") =>
        Path.GetDirectoryName(Path.GetDirectoryName(testFile))!;

    private static InMemoryTest Test(string file, string title, Func<E2ESession, Task> body) =>
        new(title, body) { File = file };

    private static Task Pause(int milliseconds) => Task.Delay(milliseconds);

    private static Locator Submit(E2ESession session) => session.Screen.GetByRole("button", "Submit");

    // A poll nobody awaits: what the fixtures of this run leave running.
    private static void UnawaitedPoll(int timeoutMs) =>
        _ = Expect
            .Poll(() => false, new PollOptions { Timeout = TimeSpan.FromMilliseconds(timeoutMs) })
            .ToBeAsync(true);

    private static PassOptions Within(int timeoutMs) => new() { Timeout = TimeSpan.FromMilliseconds(timeoutMs) };

    // Upstream's Promise.all: it fails with the first rejection without waiting for the rest.
    private static async Task AllOrFirstFailure(params Task[] tasks)
    {
        var pending = tasks.ToList();
        while (pending.Count > 0)
        {
            var done = await Task.WhenAny(pending);
            pending.Remove(done);
            await done;
        }
    }

    private static async Task<Exception?> Caught(Task task)
    {
        try
        {
            await task;
            return null;
        }
        catch (Exception error)
        {
            return error;
        }
    }

    private IEnumerable<InMemoryTest> BodySuite()
    {
        const string File = "tests/a-body.e2e";
        yield return Test(File, "an unawaited poll fails the body that started it", session =>
        {
            _ = Expect
                .Poll(
                    () =>
                    {
                        Interlocked.Increment(ref _abandonedReads);
                        return false;
                    },
                    new PollOptions { Timeout = TimeSpan.FromSeconds(30) }
                )
                .ToBeAsync(true);
            return Task.CompletedTask;
        });
        yield return Test(File, "a body error stays primary with the unawaited poll beside it", _ =>
        {
            UnawaitedPoll(200);
            throw new InvalidOperationException("the body gave up");
        });
        yield return Test(File, "an awaited failing poll fails with its own error", _ =>
            Expect.Poll(() => false, new PollOptions { Timeout = TimeSpan.FromMilliseconds(100) }).ToBeAsync(true)
        );
        yield return Test(File, "an awaited passing poll passes", _ =>
        {
            var reads = 0;
            return Expect
                .Poll(() => ++reads, new PollOptions { Intervals = [TimeSpan.FromMilliseconds(10)] })
                .ToBeGreaterThanAsync(3);
        });
        yield return Test(File, "the poll deadline cuts a running step", session => Expect
                .Poll(
                    async () =>
                    {
                        await Expect.That(Submit(session)).ToHaveCountAsync(2, TimeSpan.Zero);
                        return true;
                    },
                    new PollOptions { Timeout = TimeSpan.FromMilliseconds(200) }
                )
                .ToBeAsync(true));
        yield return Test(File, "the test after them is never charged, and the abandoned poll read no more", async _ =>
        {
            var before = Volatile.Read(ref _abandonedReads);
            await Pause(500);
            Expect.That(Volatile.Read(ref _abandonedReads)).ToBe(before);
        });
    }

    private static IEnumerable<InMemoryTest> HooksSuite()
    {
        const string File = "tests/b-hooks.e2e";
        var leaks = new TestHook
        {
            Kind = "afterEach",
            Names = [],
            Fixtures = [],
            Fn = _ =>
            {
                UnawaitedPoll(200);
                return Task.CompletedTask;
            },
        };
        yield return Test(File, "owns the afterEach poll", _ => Task.CompletedTask) with
        {
            Scopes = [new InMemoryScope([], [], "afterEach") { AfterEach = [leaks] }],
        };
        yield return Test(File, "owns the beforeEach poll", _ => Task.CompletedTask) with
        {
            Scopes =
            [
                new InMemoryScope([], [], "beforeEach")
                {
                    BeforeEach =
                    [
                        new TestHook
                        {
                            Kind = "beforeEach",
                            Names = [],
                            Fixtures = [],
                            Fn = leaks.Fn,
                        },
                    ],
                },
            ],
        };
        yield return Test(File, "runs before the afterAll poll", _ => Task.CompletedTask) with
        {
            Scopes = [new InMemoryScope([], [LeakingSuiteHook("afterAll")], "afterAll")],
        };
        yield return Test(File, "the test after the hooks is never charged", _ => Pause(500));
    }

    private static SuiteHook LeakingSuiteHook(string kind) =>
        new()
        {
            Kind = kind,
            Names = [],
            Fixtures = [],
            Fn = _ =>
            {
                UnawaitedPoll(200);
                return Task.CompletedTask;
            },
        };

    private static InMemoryTest FixtureTest(string file, string title, string name, Func<Task> teardown)
    {
        var fixture = new FixtureDefinition
        {
            Name = name,
            Scope = FixtureScope.Test,
            Fn = async (_, use) =>
            {
                await use(1);
                await teardown();
            },
            Names = [],
            Source = new SourceLocation("/repo/tests/support.cs", 1, 1),
        };
        return Test(file, title, _ => Task.CompletedTask) with
        {
            Fixtures = [fixture],
            Names = [name],
            FixtureBody = (_, fixtures) =>
            {
                Expect.That((int)fixtures[name]!).ToBe(1);
                return Task.CompletedTask;
            },
        };
    }

    private static IEnumerable<InMemoryTest> LeakyFixtureSuite()
    {
        yield return FixtureTest("tests/b-leaky-fixture.e2e", "owns the fixture teardown poll", "leaky", () =>
        {
            UnawaitedPoll(200);
            return Task.CompletedTask;
        });
    }

    private static IEnumerable<InMemoryTest> TidyFixtureSuite()
    {
        yield return FixtureTest(
            "tests/b-tidy-fixture.e2e",
            "an awaited poll in a fixture teardown passes",
            "tidy",
            () => Expect.Poll(() => true, new PollOptions { Timeout = TimeSpan.FromMilliseconds(200) }).ToBeAsync(true)
        );
    }

    private static IEnumerable<InMemoryTest> BeforeAllSuite()
    {
        const string File = "tests/c-before-all.e2e";
        yield return Test(File, "sits under the beforeAll poll", _ => Task.CompletedTask) with
        {
            Scopes = [new InMemoryScope([LeakingSuiteHook("beforeAll")], [], "beforeAll")],
        };
        yield return Test(File, "the test after the beforeAll is never charged", _ => Pause(500));
    }

    private static IEnumerable<InMemoryTest> TimedOutSuite()
    {
        const string File = "tests/d-timed-out.e2e";
        yield return Test(File, "times out, then polls from its leftover body", async session =>
        {
            await Pause(500);
            _ = Task.Run(() => Expect.Soft<int>(session.Screen, 1).ToBe(2));
            _ = Task.Run(() =>
                TestTimeout.SetRunningTestTimeout(Attempts.CurrentAttempt(), TimeSpan.FromMilliseconds(100))
            );
            _ = Task.Run(() => TestTimeout.SlowRunningTest(Attempts.CurrentAttempt(), true));
            _ = Task.Run(() => ExpectedFailureMarks.MarkRunningTestExpectedToFail(session, true, null, false, false));
            Expect.Soft<int>(session.Screen, 1).ToBe(2);
            await Expect
                .Poll(() => false, new PollOptions { Timeout = TimeSpan.FromMilliseconds(500) })
                .ToBeAsync(true);
        }) with
        {
            Timeout = TimeSpan.FromMilliseconds(300),
        };
        yield return Test(File, "runs while the leftover body polls, and is never charged", _ => Pause(1000));
    }

    private static IEnumerable<InMemoryTest> StepsSuite()
    {
        const string File = "tests/e-steps.e2e";
        yield return Test(File, "a step call without await", session =>
        {
            _ = session.App.OpenAsync();
            return Task.CompletedTask;
        });
        yield return Test(File, "a step call without await before the body throws", session =>
        {
            _ = session.App.OpenAsync();
            throw new InvalidOperationException("the body gave up");
        });
    }

    private static IEnumerable<InMemoryTest> PassSuite()
    {
        const string File = "tests/f-to-pass.e2e";
        yield return Test(File, "an unawaited toPass fails the body that started it", session =>
        {
            _ = Expect.That(() => (Task)Never.Task).ToPassAsync();
            return Task.CompletedTask;
        });
        yield return Test(File, "the toPass deadline cuts a running step", session =>
            Expect.That(() => Expect.That(Submit(session)).ToHaveCountAsync(2, TimeSpan.Zero)).ToPassAsync(Within(200))
        );
        yield return Test(File, "soft toPass failures allow the body to finish", async session =>
        {
            await Expect
                .Soft(session.Screen, new Action(() => Expect.That(false).ToBe(true)), "positive check")
                .ToPassAsync(Within(50));
            await Expect.Soft(session.Screen, new Action(() => { }), "negated check").Not.ToPassAsync(Within(50));
            await session.App.OpenAsync();
        });
        yield return Test(File, "skips from toPass", session => Expect
                .That(
                    (Func<Task>)(
                        () =>
                        {
                            _ = Expect.That(Submit(session)).ToHaveCountAsync(2, TimeSpan.Zero);
                            throw new SkipException("skipped from toPass");
                        }
                    )
                )
                .ToPassAsync(Within(200)));
        yield return Test(File, "skips from a late toPass try", _ => Expect
                .That(
                    (Func<Task>)(
                        () =>
                        {
                            var watch = Stopwatch.StartNew();
                            while (watch.ElapsedMilliseconds < 80) { }

                            throw new SkipException("late skip");
                        }
                    )
                )
                .ToPassAsync(Within(20)));
        yield return Test(File, "skips from negated toPass", _ =>
            Expect
                .That(new Action(() => throw new SkipException("skipped from negated toPass")))
                .Not.ToPassAsync(Within(200))
        );
        yield return Test(File, "skips from soft toPass", session =>
            Expect
                .Soft(session.Screen, new Action(() => throw new SkipException("skipped from soft toPass")))
                .ToPassAsync(Within(200))
        );
        yield return Test(File, "skips from a poll read", _ =>
            Expect
                .Poll<object?>(
                    () => throw new SkipException("skipped from a poll read"),
                    new PollOptions { Timeout = TimeSpan.FromMilliseconds(200) }
                )
                .ToBeAsync(null)
        );
        yield return Test(File, "marks a toPass test fixme", session => Expect
                .That(
                    new Action(() =>
                    {
                        var skip = Skip.FixmeRunningTest(session, true, "not ready")!;
                        throw new SkipException(skip.Reason);
                    })
                )
                .ToPassAsync(Within(200)));
        yield return Test(File, "toPass continues past the original test deadline", _ =>
        {
            var watch = Stopwatch.StartNew();
            var tries = 0;
            return Expect
                .That(
                    new Action(() =>
                    {
                        if (++tries == 1)
                        {
                            TestTimeout.SetRunningTestTimeout(Attempts.CurrentAttempt(), TimeSpan.FromSeconds(2));
                        }

                        Expect.That(watch.ElapsedMilliseconds).ToBeGreaterThanOrEqual(280);
                    })
                )
                .ToPassAsync();
        }) with
        {
            Timeout = TimeSpan.FromMilliseconds(200),
        };
        yield return Test(File, "toPass stops at an earlier test deadline", _ => Expect
                .That(
                    new Action(() =>
                    {
                        TestTimeout.SetRunningTestTimeout(Attempts.CurrentAttempt(), TimeSpan.FromMilliseconds(150));
                        throw new InvalidOperationException("not ready at the shorter deadline");
                    })
                )
                .ToPassAsync(
                    new PassOptions { Timeout = TimeSpan.FromSeconds(1), Intervals = [TimeSpan.FromMilliseconds(500)] }
                )) with
        {
            Timeout = TimeSpan.FromSeconds(2),
        };
        yield return Test(File, "toPass without a timeout ends at the test deadline", _ =>
            Expect.That(() => (Task)Never.Task).ToPassAsync()
        ) with
        {
            Timeout = TimeSpan.FromMilliseconds(300),
        };
        yield return Test(File, "the test deadline keeps the last failed toPass try", _ =>
            Expect.That(new Action(() => throw new InvalidOperationException("job still running"))).ToPassAsync()
        ) with
        {
            Timeout = TimeSpan.FromMilliseconds(300),
        };
        yield return Test(File, "the test deadline keeps the last failed poll read", _ =>
            Expect.Poll(() => "running", new PollOptions { Timeout = TimeSpan.FromMilliseconds(500) }).ToBeAsync("done")
        ) with
        {
            Timeout = TimeSpan.FromMilliseconds(300),
        };
        yield return Test(File, "a later try passes after a failed try cancels its pending assertion", session =>
        {
            var tries = 0;
            var submit = Submit(session);
            return Expect
                .That(
                    (Func<Task>)(
                        async () =>
                        {
                            var count = ++tries == 1 ? 2 : 1;
                            await AllOrFirstFailure(
                                Expect.That(submit).ToHaveCountAsync(count, TimeSpan.FromMilliseconds(40)),
                                Expect.That(submit).ToHaveCountAsync(count, TimeSpan.Zero)
                            );
                        }
                    )
                )
                .ToPassAsync(
                    new PassOptions { Timeout = TimeSpan.FromSeconds(2), Intervals = [TimeSpan.FromMilliseconds(10)] }
                );
        });
        yield return Test(File, "a cut try can leave unawaited steps without failing the body", async session =>
        {
            var result = await Caught(
                Expect
                    .That(
                        (Func<Task>)(
                            async () =>
                            {
                                _ = Expect.That(Submit(session)).ToHaveCountAsync(2, TimeSpan.Zero);
                                await Pause(125);
                                _ = session.Screen.NavigateAsync("/late-unawaited");
                            }
                        )
                    )
                    .ToPassAsync(Within(50))
            );
            Expect.That((result as TestException)?.Code).ToBe("ASSERTION_FAILED");
        });
        yield return Test(File, "runs while the cut try makes its unawaited call", _ => Pause(200));
        yield return Test(File, "a passing try still needs to await its steps", session => Expect
                .That(
                    new Action(() =>
                    {
                        _ = Expect.That(Submit(session)).ToHaveCountAsync(2, TimeSpan.Zero);
                    })
                )
                .ToPassAsync(Within(50)));
        foreach (var kind in new[] { "poll", "toPass" })
        {
            yield return Test(File, $"{kind} refuses navigation started after its cutoff", async session =>
            {
                var resume = new TaskCompletionSource();
                var late = new TaskCompletionSource<Exception?>();
                async Task<bool> Block()
                {
                    await resume.Task;
                    late.SetResult(await Caught(session.Screen.NavigateAsync($"/late-{kind}")));
                    return true;
                }

                var assertion =
                    kind == "poll"
                        ? Expect
                            .Poll(Block, new PollOptions { Timeout = TimeSpan.FromMilliseconds(50) })
                            .ToBeAsync(true)
                        : Expect.That((Func<Task>)(() => Block())).ToPassAsync(Within(50));
                Expect.That((await Caught(assertion) as TestException)?.Code).ToBe("ASSERTION_FAILED");
                resume.SetResult();
                Expect.That((await late.Task as E2EException)?.Code).ToBe("CANCELLED");
                await session.Screen.NavigateAsync($"/live-{kind}");
            });
        }
    }

    private static IEnumerable<InMemoryTest> CutSaveSuite()
    {
        yield return Test(
            "tests/g-cut-save.setup.e2e",
            "a cut save leaves the declared session missing",
            async session =>
            {
                var result = await Caught(Expect.That(() => session.SaveSessionAsync("cut")).ToPassAsync(Within(50)));
                Expect.That((result as TestException)?.Code).ToBe("ASSERTION_FAILED");
                await Pause(250);
            }
        ) with
        {
            Saves = ["cut"],
        };
        yield return Test("tests/g-uses-cut.e2e", "needs the cut session", _ => Task.CompletedTask) with
        {
            Session = "cut",
        };
    }
}

/// <summary>
/// Upstream: packages/e2e/tests/integration/expect-poll-scope.test.ts, describe('expect.poll not awaited, in a run'). The run is the in-memory
/// one, so the report is not a report document and its schema is not checked.
/// </summary>
public sealed partial class ExpectPollNotAwaitedInARunTests(NotAwaitedRun run) : IClassFixture<NotAwaitedRun>
{
    private const string SourceFile = "ExpectPollScope/ExpectPollNotAwaitedInARunTests.cs";

    private const string NotAwaited =
        @"returned before expect\.poll\(\.\.\.\)\.toBe\(\.\.\.\) finished; put `await` in front of every expect\.poll, resolves, rejects, and toPass matcher\z";

    [GeneratedRegex(NotAwaited, RegexOptions.None, matchTimeoutMilliseconds: 5000)]
    private static partial Regex NotAwaitedPattern();

    private E2E.Reports.ReportResult Result(string title) => RunProject.ResultByTitle(run.Outcome, title);

    private E2E.Reports.ReportAttempt Attempt(string title) => Result(title).Attempts[0];

    private static IEnumerable<(string Code, E2E.Reports.ErrorPhase? Phase)> Codes(
        IReadOnlyList<E2E.Reports.ReportError> errors
    ) => errors.Select(error => (error.Code, error.Phase));

    /// <summary>Partial: the in-memory run builds no report document to check against the schema.</summary>
    [Fact]
    public void Partial_produces_a_schema_valid_report_and_fails_the_run() => Assert.Equal(1, run.Outcome.ExitCode);

    [Fact]
    public void Fails_the_body_that_returned_before_its_poll_finished_at_the_line_of_the_call()
    {
        var attempt = Attempt("an unawaited poll fails the body that started it");
        Assert.Equal("STEP_NOT_AWAITED", attempt.Error?.Code);
        Assert.Equal(E2E.Reports.ErrorPhase.Body, attempt.Error?.Phase);
        Assert.StartsWith("the test body ", attempt.Error?.Message, StringComparison.Ordinal);
        Assert.Matches(NotAwaitedPattern(), attempt.Error!.Message);
        Assert.Equal(SourceFile, attempt.Error.Source?.File);
        Assert.Empty(attempt.Steps);
        Assert.Empty(attempt.SecondaryErrors);
    }

    [Fact]
    public void Keeps_the_body_error_primary_and_notes_the_unawaited_poll_beside_it()
    {
        var attempt = Attempt("a body error stays primary with the unawaited poll beside it");
        Assert.Equal("ERROR", attempt.Error?.Code);
        Assert.Equal("the body gave up", attempt.Error?.Message);
        Assert.Equal([("STEP_NOT_AWAITED", E2E.Reports.ErrorPhase.Body)], Codes(attempt.SecondaryErrors));
    }

    [Fact]
    public void Fails_a_body_that_returns_before_a_step_it_started_finished_with_STEP_NOT_AWAITED()
    {
        var attempt = Attempt("a step call without await");
        Assert.Equal("STEP_NOT_AWAITED", attempt.Error?.Code);
        Assert.Equal(E2E.Reports.ErrorPhase.Body, attempt.Error?.Phase);
        Assert.Contains("app.open", attempt.Error?.Message, StringComparison.Ordinal);
        Assert.Equal(SourceFile, attempt.Error?.Source?.File);
        var step = Assert.Single(attempt.Steps);
        Assert.Equal("app.open", step.Api);
        Assert.Equal(E2E.Reports.StepStatus.Failed, step.Status);
        Assert.Equal("STEP_NOT_AWAITED", step.Error?.Code);
    }

    [Fact]
    public void Keeps_the_body_error_primary_and_notes_the_un_awaited_step_beside_it()
    {
        var attempt = Attempt("a step call without await before the body throws");
        Assert.Equal("ERROR", attempt.Error?.Code);
        Assert.Equal("the body gave up", attempt.Error?.Message);
        Assert.Equal(["STEP_NOT_AWAITED"], attempt.SecondaryErrors.Select(error => error.Code));
        var step = attempt.Steps[0];
        Assert.Equal("app.open", step.Api);
        Assert.Equal(E2E.Reports.StepStatus.Failed, step.Status);
        Assert.Equal("STEP_NOT_AWAITED", step.Error?.Code);
    }

    [Fact]
    public void Leaves_awaited_polls_alone()
    {
        var failing = Attempt("an awaited failing poll fails with its own error");
        Assert.Equal("ASSERTION_FAILED", failing.Error?.Code);
        Assert.StartsWith(
            "expect.poll(...).toBe(...) timed out after 100 ms",
            failing.Error?.Message,
            StringComparison.Ordinal
        );
        Assert.Equal(E2E.Reports.ResultStatus.Passed, Result("an awaited passing poll passes").Status);
        Assert.Equal(E2E.Reports.ResultStatus.Passed, Result("an awaited poll in a fixture teardown passes").Status);
    }

    [Fact]
    public void Cancels_the_abandoned_polls_no_later_test_is_charged_with_their_timeouts()
    {
        foreach (
            var title in new[]
            {
                "the test after them is never charged, and the abandoned poll read no more",
                "the test after the hooks is never charged",
                "the test after the beforeAll is never charged",
                "runs while the leftover body polls, and is never charged",
            }
        )
        {
            Assert.Equal((title, E2E.Reports.ResultStatus.Passed), (title, Result(title).Status));
        }
    }

    [Fact]
    public void Keeps_a_timed_out_body_to_its_own_timeout()
    {
        var attempt = Attempt("times out, then polls from its leftover body");
        Assert.Equal("TEST_TIMEOUT", attempt.Error?.Code);
        Assert.Empty(attempt.SecondaryErrors);
    }

    [Fact]
    public void Keeps_what_a_timed_out_body_asserts_or_marks_after_its_timeout_off_the_test_that_runs_now()
    {
        var attempt = Attempt("runs while the leftover body polls, and is never charged");
        Assert.Null(attempt.Error);
        Assert.Null(attempt.ExpectedFailure);
    }

    [Fact]
    public void Fails_the_test_whose_afterEach_beforeEach_or_fixture_teardown_left_a_poll_running()
    {
        var afterEach = Attempt("owns the afterEach poll");
        Assert.Equal("STEP_NOT_AWAITED", afterEach.Error?.Code);
        Assert.Equal(E2E.Reports.ErrorPhase.AfterEach, afterEach.Error?.Phase);
        Assert.StartsWith("the afterEach hook ", afterEach.Error?.Message, StringComparison.Ordinal);
        Assert.Matches(NotAwaitedPattern(), afterEach.Error!.Message);
        Assert.Equal(SourceFile, afterEach.Error.Source?.File);

        var beforeEach = Attempt("owns the beforeEach poll");
        Assert.Equal("STEP_NOT_AWAITED", beforeEach.Error?.Code);
        Assert.Equal(E2E.Reports.ErrorPhase.Body, beforeEach.Error?.Phase);

        var teardown = Attempt("owns the fixture teardown poll");
        Assert.Equal("STEP_NOT_AWAITED", teardown.Error?.Code);
        Assert.Equal(E2E.Reports.ErrorPhase.AfterEach, teardown.Error?.Phase);
        Assert.StartsWith("the fixture \"leaky\" teardown ", teardown.Error?.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Fails_a_suite_hook_that_left_a_poll_running_as_that_hook_never_as_an_unhandled_rejection()
    {
        Assert.Equal(E2E.Reports.ResultStatus.Passed, Result("runs before the afterAll poll").Status);
        var errors = run.Outcome.Report.Run.Errors;
        Assert.Equal(
            [("HOOK_FAILED", E2E.Reports.ErrorPhase.AfterAll), ("HOOK_FAILED", E2E.Reports.ErrorPhase.BeforeAll)],
            Codes(errors)
        );
        Assert.StartsWith("afterAll failed: the afterAll hook ", errors[0].Message, StringComparison.Ordinal);
        Assert.StartsWith("beforeAll failed: the beforeAll hook ", errors[1].Message, StringComparison.Ordinal);
        foreach (var error in errors)
        {
            Assert.Matches(NotAwaitedPattern(), error.Message);
        }

        Assert.NotEqual(E2E.Reports.ResultStatus.Passed, Result("sits under the beforeAll poll").Status);
    }

    [Fact]
    public void Fails_the_attempt_at_an_unawaited_toPass_call()
    {
        var attempt = Attempt("an unawaited toPass fails the body that started it");
        Assert.Equal("STEP_NOT_AWAITED", attempt.Error?.Code);
        Assert.Contains(
            "the test body returned before expect(...).toPass() finished",
            attempt.Error?.Message,
            StringComparison.Ordinal
        );
        Assert.Equal(SourceFile, attempt.Error?.Source?.File);
        Assert.Empty(attempt.SecondaryErrors);
    }

    [Theory]
    [InlineData("toPass", "expect(...).toPass() timed out after 200 ms\nlast: no try completed")]
    [InlineData("poll", "expect.poll(...).toBe(...) timed out after 200 ms\nlast: no read completed")]
    public void Reports_one_assertion_failure_when_the_deadline_cuts_a_pending_step(string kind, string message)
    {
        var attempt = Attempt($"the {kind} deadline cuts a running step");
        Assert.Equal("ASSERTION_FAILED", attempt.Error?.Code);
        Assert.Equal(message, attempt.Error?.Message);
        Assert.Equal([E2E.Reports.StepStatus.Cancelled], attempt.Steps.Select(step => step.Status));
        Assert.Empty(attempt.SecondaryErrors);
    }

    [Theory]
    [InlineData("poll")]
    [InlineData("toPass")]
    public void Refuses_a_step_started_after_its_cutoff_before_it_can_navigate(string kind)
    {
        var result = Result($"{kind} refuses navigation started after its cutoff");
        Assert.Equal(E2E.Reports.ResultStatus.Passed, result.Status);
        var step = Assert.Single(result.Attempts[0].Steps);
        Assert.Equal("screen.navigate", step.Api);
        Assert.Equal(E2E.Reports.StepStatus.Passed, step.Status);
        Assert.Contains(run.Navigations, url => url.EndsWith($"/live-{kind}", StringComparison.Ordinal));
        Assert.DoesNotContain(run.Navigations, url => url.Contains($"/late-{kind}", StringComparison.Ordinal));
    }

    [Fact]
    public void Keeps_both_soft_toPass_failures_and_reports_them_after_later_steps_finish()
    {
        var attempt = Attempt("soft toPass failures allow the body to finish");
        Assert.Equal("ASSERTION_FAILED", attempt.Error?.Code);
        Assert.Contains("2 soft assertions failed", attempt.Error?.Message, StringComparison.Ordinal);
        Assert.Contains(
            "expect(...).toPass() timed out after 50 ms\n   positive check",
            attempt.Error?.Message,
            StringComparison.Ordinal
        );
        Assert.Contains(
            "expect(...).not.toPass() timed out after 50 ms\n   negated check",
            attempt.Error?.Message,
            StringComparison.Ordinal
        );
        var step = Assert.Single(attempt.Steps);
        Assert.Equal("app.open", step.Api);
        Assert.Equal(E2E.Reports.StepStatus.Passed, step.Status);
    }

    [Fact]
    public void Ends_a_toPass_without_its_own_timeout_at_the_test_deadline()
    {
        var attempt = Attempt("toPass without a timeout ends at the test deadline");
        Assert.Equal("TEST_TIMEOUT", attempt.Error?.Code);
        Assert.Contains("test timed out after 300 ms", attempt.Error?.Message, StringComparison.Ordinal);
        Assert.Empty(attempt.SecondaryErrors);
    }

    [Theory]
    [InlineData("skips from toPass", E2E.Reports.SkipCause.Explicit, "skipped from toPass")]
    [InlineData("skips from a late toPass try", E2E.Reports.SkipCause.Explicit, "late skip")]
    [InlineData("skips from negated toPass", E2E.Reports.SkipCause.Explicit, "skipped from negated toPass")]
    [InlineData("skips from soft toPass", E2E.Reports.SkipCause.Explicit, "skipped from soft toPass")]
    [InlineData("skips from a poll read", E2E.Reports.SkipCause.Explicit, "skipped from a poll read")]
    [InlineData("marks a toPass test fixme", E2E.Reports.SkipCause.Fixme, "fixme: not ready")]
    public void Preserves_the_skip_verdict_when_a_test(string title, object cause, string reason)
    {
        var result = Result(title);
        Assert.Equal(E2E.Reports.ResultStatus.Skipped, result.Status);
        Assert.Equal(cause, result.Skip?.Cause);
        Assert.Equal(reason, result.Skip?.Reason);
        var statuses = result.Attempts[0].Steps.Select(step => step.Status);
        Assert.Equal(title == "skips from toPass" ? [E2E.Reports.StepStatus.Cancelled] : [], statuses);
    }

    [Fact]
    public void Passes_when_toPass_continues_past_the_original_test_deadline() =>
        Assert.Equal(
            E2E.Reports.AttemptStatus.Passed,
            Attempt("toPass continues past the original test deadline").Status
        );

    [Fact]
    public void Reports_the_earlier_test_deadline_and_keeps_the_last_failed_try()
    {
        var attempt = Attempt("toPass stops at an earlier test deadline");
        Assert.Equal("TEST_TIMEOUT", attempt.Error?.Code);
        Assert.Contains("test timed out after 150 ms", attempt.Error?.Message, StringComparison.Ordinal);
        var secondary = Assert.Single(attempt.SecondaryErrors);
        Assert.Equal("ASSERTION_FAILED", secondary.Code);
        Assert.Matches(
            new Regex(
                @"stopped at the attempt deadline after \d+ ms\nlast: not ready at the shorter deadline\z",
                RegexOptions.None,
                TimeSpan.FromSeconds(5)
            ),
            secondary.Message
        );
    }

    [Theory]
    [InlineData("the test deadline keeps the last failed toPass try", "last: job still running")]
    [InlineData("the test deadline keeps the last failed poll read", "last: expected \"running\" to be \"done\"")]
    public void Reports_TEST_TIMEOUT_and_the_last_assertion_failure(string title, string last)
    {
        var attempt = Attempt(title);
        Assert.Equal("TEST_TIMEOUT", attempt.Error?.Code);
        var secondary = Assert.Single(attempt.SecondaryErrors);
        Assert.Equal("ASSERTION_FAILED", secondary.Code);
        Assert.Equal(E2E.Reports.ErrorPhase.Body, secondary.Phase);
        Assert.Contains(last, secondary.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Passes_after_a_failed_try_cancels_its_pending_assertion()
    {
        var result = Result("a later try passes after a failed try cancels its pending assertion");
        Assert.Equal(E2E.Reports.ResultStatus.Passed, result.Status);
        Assert.Equal(
            [
                E2E.Reports.StepStatus.Failed,
                E2E.Reports.StepStatus.Cancelled,
                E2E.Reports.StepStatus.Passed,
                E2E.Reports.StepStatus.Passed,
            ],
            result.Attempts[0].Steps.Select(step => step.Status)
        );
        Assert.Empty(result.Attempts[0].SecondaryErrors);
    }

    [Fact]
    public void Does_not_charge_unawaited_steps_from_a_cut_try_to_either_test()
    {
        foreach (
            var title in new[]
            {
                "a cut try can leave unawaited steps without failing the body",
                "runs while the cut try makes its unawaited call",
            }
        )
        {
            var result = Result(title);
            Assert.Equal((title, E2E.Reports.ResultStatus.Passed), (title, result.Status));
            Assert.Empty(result.Attempts[0].SecondaryErrors);
        }

        Assert.DoesNotContain("UNHANDLED_REJECTION", run.Outcome.Report.Run.Errors.Select(error => error.Code));
    }

    [Fact]
    public void Reports_an_unawaited_step_from_a_passing_try() =>
        Assert.Equal("STEP_NOT_AWAITED", Attempt("a passing try still needs to await its steps").Error?.Code);

    [Fact]
    public void Leaves_a_session_unsaved_when_its_save_step_is_cut()
    {
        var attempt = Attempt("a cut save leaves the declared session missing");
        var step = Assert.Single(attempt.Steps);
        Assert.Equal("session.save", step.Api);
        Assert.Equal(E2E.Reports.StepStatus.Cancelled, step.Status);
        Assert.Equal("SESSION_CONTRACT", attempt.Error?.Code);
        Assert.Contains("missing: [cut]", attempt.Error?.Message, StringComparison.Ordinal);
    }
}
