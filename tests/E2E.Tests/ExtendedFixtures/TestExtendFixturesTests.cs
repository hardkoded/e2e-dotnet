// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Reports;
using E2E.Tests.Core;

namespace E2E.Tests.ExtendedFixtures;

/// <summary>
/// Upstream's <c>describe('test.extend fixtures')</c> (<c>tests/integration/extended-fixtures.test.ts</c>). Each fixture file is in-memory tests
/// over the same chain of definitions, and upstream's <c>process</c> events are task completion sources.
/// </summary>
public sealed class TestExtendFixturesTests
{
    [Fact]
    public async Task Sets_fixtures_up_in_order_hands_them_to_hooks_and_the_body_and_tears_them_down_last_first()
    {
        var entries = new List<string>();
        void Log(string entry)
        {
            lock (entries)
            {
                entries.Add(entry);
            }
        }

        var first = Fixture("first", ["platform"], async (fixtures, use) =>
        {
            Log("setup:first:" + fixtures["platform"]);
            await use("one");
            Log("teardown:first");
        });
        // A later definition reads an earlier one.
        var second = Fixture(
            "second",
            ["first"],
            async (fixtures, use) =>
            {
                Log("setup:second:" + fixtures["first"]);
                await use(fixtures["first"] + "-two");
                Log("teardown:second");
            },
            layer: 1
        );
        FixtureDefinition[] chain = [first, second];
        // Hooks read the fixtures of the test they wrap, so these stay in a group whose tests all carry the chain.
        var group = new InMemoryScope([], [], "chain")
        {
            BeforeEach = [Hook("beforeEach", chain, ["second"], fixtures => Log("beforeEach:" + fixtures["second"]))],
            AfterEach = [Hook("afterEach", chain, ["first"], fixtures => Log("afterEach:" + fixtures["first"]))],
        };
        var leaky = Fixture("leaky", [], async (_, use) =>
        {
            await use("leaky");
            throw new InvalidOperationException("teardown boom");
        });
        var silent = Fixture("silent", [], (_, _) =>
        {
            Log("setup:silent");
            return Task.CompletedTask;
        });

        var outcome = await RunAsync(
            new CoreFakeEngine(),
            [Test("sees the values", chain, ["first", "second", "app"], async (session, fixtures) =>
                {
                    await session.App.OpenAsync();
                    Log($"body:{fixtures["first"]}:{fixtures["second"]}");
                }) with { Scopes = [group] }, Test("fails in the body", chain, ["second"], (_, fixtures) =>
                {
                    Log("body:failing:" + fixtures["second"]);
                    throw new InvalidOperationException("body boom");
                }) with { Scopes = [group] }, Test("teardown fails after a pass", [leaky], ["leaky"], (_, fixtures) =>
                {
                    Log("body:" + fixtures["leaky"]);
                    return Task.CompletedTask;
                }), Test("never calls use", [silent], ["silent"], (_, fixtures) =>
                {
                    Log("unreachable:" + fixtures["silent"]);
                    return Task.CompletedTask;
                })]
        );
        ReportSchema.AssertValidReport(outcome.Document!);

        var passes = RunProject.ResultByTitle(outcome, "sees the values");
        Assert.Equal(E2E.Reports.ResultStatus.Passed, passes.Status);

        var fails = RunProject.ResultByTitle(outcome, "fails in the body");
        Assert.Equal(E2E.Reports.ResultStatus.Failed, fails.Status);
        Assert.Equal(ErrorPhase.Body, fails.Attempts[0].Error?.Phase);
        Assert.Contains("body boom", fails.Attempts[0].Error?.Message);
        Assert.Empty(fails.Attempts[0].SecondaryErrors);

        var leakyResult = RunProject.ResultByTitle(outcome, "teardown fails after a pass");
        Assert.Equal(E2E.Reports.ResultStatus.Failed, leakyResult.Status);
        Assert.Equal(ErrorPhase.AfterEach, leakyResult.Attempts[0].Error?.Phase);
        Assert.Contains("teardown boom", leakyResult.Attempts[0].Error?.Message);

        var silentResult = RunProject.ResultByTitle(outcome, "never calls use");
        Assert.Equal(E2E.Reports.ResultStatus.Failed, silentResult.Status);
        Assert.Equal(ErrorPhase.BeforeEach, silentResult.Attempts[0].Error?.Phase);
        Assert.Equal("TEST_SETUP_FAILED", silentResult.Attempts[0].Error?.Code);
        Assert.Contains("fixture \"silent\" returned without calling use()", silentResult.Attempts[0].Error?.Message);

        Assert.Equal(
            [
                "setup:first:fake",
                "setup:second:one",
                "beforeEach:one-two",
                "body:one:one-two",
                "afterEach:one",
                "teardown:second",
                "teardown:first",
                "setup:first:fake",
                "setup:second:one",
                "beforeEach:one-two",
                "body:failing:one-two",
                "afterEach:one",
                "teardown:second",
                "teardown:first",
                "body:leaky",
                "setup:silent",
            ],
            entries
        );
    }

    [Fact]
    public async Task Releases_a_fixture_that_reaches_use_after_the_attempt_timed_out_under_its_setup()
    {
        var entries = new List<string>();
        void Log(string entry)
        {
            lock (entries)
            {
                entries.Add(entry);
            }
        }

        var setup = Signal();
        var tornDown = Signal();
        var slow = Fixture("slow", [], async (_, use) =>
        {
            Log("setup:slow");
            await setup.Task;
            await use("slow");
            Log("teardown:slow");
            tornDown.TrySetResult();
        });
        var later = Fixture(
            "later",
            [],
            async (_, use) =>
            {
                Log("unreachable:later");
                await use("later");
            },
            layer: 1
        );
        FixtureDefinition[] chain = [slow, later];
        // Keep failure capture in flight until the timed-out fixture reaches use().
        var engine = new CoreFakeEngine
        {
            OnObserve = () =>
            {
                setup.TrySetResult();
                return tornDown.Task;
            },
        };
        var outcome = await RunAsync(engine, [Test("times out in setup", chain, ["slow", "later"], (_, fixtures) =>
                {
                    Log($"unreachable:body:{fixtures["slow"]}{fixtures["later"]}");
                    return Task.CompletedTask;
                }) with { Timeout = TimeSpan.FromMilliseconds(500), Scopes = [new InMemoryScope([], []) { BeforeEach = [Hook("beforeEach", chain, [], _ => Log("unreachable:beforeEach"))] }] }]);
        var result = RunProject.ResultByTitle(outcome, "times out in setup");
        Assert.Equal(E2E.Reports.ResultStatus.TimedOut, result.Status);
        Assert.Equal(ErrorPhase.BeforeEach, result.Attempts[0].Error?.Phase);
        // The abandoned setup is still running in this process; its `use` is released on arrival, so the teardown lands after the run finished.
        await tornDown.Task.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(["setup:slow", "teardown:slow"], entries);
    }

    [Fact]
    public async Task Does_not_run_later_hooks_or_the_body_after_a_beforeEach_times_out()
    {
        var events = new List<string>();
        void Record(string entry)
        {
            lock (events)
            {
                events.Add(entry);
            }
        }

        var release = Signal();
        var hookFinished = Signal();
        var group = new InMemoryScope([], [])
        {
            BeforeEach =
            [
                new TestHook
                {
                    Kind = "beforeEach",
                    Fn = async _ =>
                    {
                        Record("started");
                        await release.Task;
                        Record("finished");
                        hookFinished.TrySetResult();
                    },
                },
                Hook("beforeEach", [], [], _ => Record("later hook")),
            ],
        };
        var engine = new CoreFakeEngine
        {
            OnObserve = async () =>
            {
                release.TrySetResult();
                await hookFinished.Task;
                await Task.Yield();
            },
        };
        var outcome = await RunAsync(engine, [new InMemoryTest("times out in hook", _ =>
                {
                    Record("body");
                    return Task.CompletedTask;
                }) { Timeout = TimeSpan.FromMilliseconds(100), Scopes = [group] }]);
        var result = RunProject.ResultByTitle(outcome, "times out in hook");
        Assert.Equal(E2E.Reports.ResultStatus.TimedOut, result.Status);
        Assert.Equal(ErrorPhase.BeforeEach, result.Attempts[0].Error?.Phase);
        Assert.Equal(["started", "finished"], events);
    }

    [Fact]
    public async Task Aborts_the_engine_calls_of_a_body_that_resumes_after_its_timeout_with_a_fixture_teardown_in_between()
    {
        var release = Signal();
        var finished = Signal();
        var guard = Fixture("guard", [], (_, use) => use(null), auto: true);
        var engine = new CoreFakeEngine();
        var outcome = await RunAsync(
            engine,
            [
                Test("times out", [guard], ["screen"], async (_, fixtures) =>
                {
                    await release.Task;
                    // Upstream's `.catch(() => undefined)`: what matters is what the engine saw.
                    await Record.ExceptionAsync(() => OpenAsync(fixtures["screen"], "/late"));
                    finished.TrySetResult();
                }) with
                {
                    // .NET-only figure: upstream uses 300 ms, which a loaded runner can spend in the auto fixture's thread-pool setup before the body
                    // starts; the body still times out on its own wait, and the late call still runs while the next test waits.
                    Timeout = TimeSpan.FromSeconds(5),
                },
                Test("next test", [guard], ["screen"], async (_, fixtures) =>
                {
                    await OpenAsync(fixtures["screen"], "/next");
                    release.TrySetResult();
                    await finished.Task;
                }),
            ]
        );
        Assert.Equal(E2E.Reports.ResultStatus.TimedOut, RunProject.ResultByTitle(outcome, "times out").Status);
        Assert.Equal(E2E.Reports.ResultStatus.Passed, RunProject.ResultByTitle(outcome, "next test").Status);
        // The abandoned attempt's session is already closed once the next test starts, so the late call is refused before reaching the engine.
        var abandoned = RunProject.ResultByTitle(outcome, "times out").Attempts[0].Id;
        Assert.Empty(AbortedAtCall(engine, "/late", abandoned));
    }

    [Fact]
    public async Task Aborts_the_engine_calls_of_a_body_that_resumes_while_its_own_teardown_runs()
    {
        var release = Signal();
        var finished = Signal();
        var group = new InMemoryScope([], [])
        {
            AfterEach =
            [
                new TestHook
                {
                    Kind = "afterEach",
                    Fn = async _ =>
                    {
                        release.TrySetResult();
                        await finished.Task;
                    },
                },
            ],
        };
        var engine = new CoreFakeEngine();
        var outcome = await RunAsync(engine, [Test("times out", [], ["screen"], async (_, fixtures) =>
                {
                    await release.Task;
                    // Upstream's `.catch(() => undefined)`: what matters is what the engine saw.
                    await Record.ExceptionAsync(() => OpenAsync(fixtures["screen"], "/late"));
                    finished.TrySetResult();
                }) with { Timeout = TimeSpan.FromMilliseconds(300), Scopes = [group] }]);
        Assert.Equal(E2E.Reports.ResultStatus.TimedOut, RunProject.ResultByTitle(outcome, "times out").Status);
        // The hook's budget is live while the body resumes; the body's own phase is over.
        Assert.Equal([true], AbortedAtCall(engine, "/late"));
    }

    [Fact]
    public async Task Aborts_the_engine_calls_an_abandoned_body_makes_through_a_worker_fixture_during_the_next_test()
    {
        var release = Signal();
        var finished = Signal();
        var nav = Fixture(
            "nav",
            ["screen"],
            (fixtures, use) =>
            {
                // A worker fixture is handed a forwarder, which resolves the running test's `app` at each call.
                var app = (ForwardedBuiltIn)fixtures["screen"]!;
                return use((Func<Task>)(() => OpenAsync(app.Current, "/late")));
            },
            scope: FixtureScope.Worker
        );
        var engine = new CoreFakeEngine();
        var outcome = await RunAsync(
            engine,
            [Test("times out", [nav], ["nav"], async (_, fixtures) =>
                {
                    var late = (Func<Task>)fixtures["nav"]!;
                    await release.Task;
                    // Upstream's `.catch(() => undefined)`: what matters is what the engine saw.
                    await Record.ExceptionAsync(late);
                    finished.TrySetResult();
                }) with { Timeout = TimeSpan.FromMilliseconds(300) }, Test("next test", [nav], ["screen", "nav"], async (_, fixtures) =>
                {
                    await OpenAsync(fixtures["screen"], "/next");
                    release.TrySetResult();
                    await finished.Task;
                })],
            // A worker-isolation engine, as a device is: its fixtures reach worker fixtures.
            new InMemoryEngineFixtures(["gadget"], EngineIsolation.Worker, () =>
                new Dictionary<string, object?> { ["gadget"] = engine.Gadget }
            )
        );
        Assert.Equal(E2E.Reports.ResultStatus.TimedOut, RunProject.ResultByTitle(outcome, "times out").Status);
        Assert.Equal(E2E.Reports.ResultStatus.Passed, RunProject.ResultByTitle(outcome, "next test").Status);
        // The worker fixture's `app` is the running test's, whoever calls it.
        Assert.Equal([true], AbortedAtCall(engine, "/late"));
    }

    private static TaskCompletionSource Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static Task OpenAsync(object? app, string url) => ((Screen)app!).NavigateAsync(url);

    private static List<bool> AbortedAtCall(CoreFakeEngine engine, string path, string? attemptId = null) =>
        [
            .. engine
                .Operations.Where(operation =>
                    (attemptId is null || operation.AttemptId == attemptId)
                    && operation.Url?.EndsWith(path, StringComparison.Ordinal) == true
                )
                .Select(operation => operation.AbortedAtCall),
        ];

    private static FixtureDefinition Fixture(
        string name,
        string[] names,
        FixtureFn fn,
        int layer = 0,
        bool auto = false,
        string? scope = null
    ) =>
        new()
        {
            Name = name,
            Names = names,
            Fn = fn,
            Layer = layer,
            Auto = auto,
            Scope = scope,
        };

    private static TestHook Hook(string kind, FixtureDefinition[] chain, string[] names, Action<FixtureValues> run) =>
        new()
        {
            Kind = kind,
            Fixtures = chain,
            Names = names,
            Fn = fixtures =>
            {
                run(fixtures);
                return Task.CompletedTask;
            },
        };

    private static InMemoryTest Test(
        string title,
        FixtureDefinition[] chain,
        string[] names,
        Func<E2ESession, FixtureValues, Task> body
    ) =>
        new(title, _ => Task.CompletedTask)
        {
            Fixtures = chain,
            Names = names,
            FixtureBody = body,
        };

    private static async Task<RunOutcome> RunAsync(
        CoreFakeEngine engine,
        IReadOnlyList<InMemoryTest> tests,
        InMemoryEngineFixtures? engineFixtures = null
    )
    {
        var project = RunProject.CreateProject();
        try
        {
            return await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    EngineHandle = E2E.Engine.EngineHandleAdapter.ToHandle(engine),
                    EngineFixtures = engineFixtures,
                    Tests = tests,
                }
            );
        }
        finally
        {
            project.Cleanup();
        }
    }
}
