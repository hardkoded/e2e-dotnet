// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Reports;
using E2E.Tests.Core;
using static E2E.Tests.FixturePool.FixturePoolSupport;

namespace E2E.Tests.WorkerFixtures;

/// <summary>Upstream: packages/e2e/tests/integration/worker-fixtures.test.ts, describe('worker fixtures'): worker-scoped fixtures and the suite hooks that receive them.</summary>
public sealed class WorkerFixturesTests
{
    [Fact]
    public async Task Sets_a_worker_fixture_up_once_per_worker_shares_it_with_the_suite_hooks_and_tears_it_down_after_the_last_test()
    {
        var log = new Log();
        var starts = 0;
        // Declared once for the file, so the instance outlives the suite instance a failure discards.
        var database = Fixture(
            "database",
            async (fixtures, use) =>
            {
                starts += 1;
                var id = starts;
                log.Add($"setup:database:{fixtures["platform"]}:{id}");
                await use(Obj(("id", id)));
                log.Add("teardown:database");
            },
            new FixtureOptions(Scope: FixtureScope.Worker, Uses: ["platform"])
        );
        var page = Fixture(
            "page",
            async (fixtures, use) =>
            {
                var id = ((Dictionary<string, object?>)fixtures["database"]!)["id"];
                log.Add($"setup:page:{id}");
                await use($"page-{id}");
                log.Add("teardown:page");
            },
            new FixtureOptions(Layer: 1, Uses: ["database"])
        );
        IReadOnlyList<FixtureDefinition> chain = [database, page];
        static object? IdOf(FixtureValues fixtures) => ((Dictionary<string, object?>)fixtures["database"]!)["id"];

        SuiteHook Hook(string kind, string[] names, Func<FixtureValues, string> line) =>
            new()
            {
                Kind = kind,
                Fixtures = chain,
                Names = names,
                Fn = fixtures =>
                {
                    log.Add(line(fixtures));
                    return Task.CompletedTask;
                },
            };

        var suite = new InMemoryScope(
            [Hook("beforeAll", ["database", "platform"], f => $"beforeAll:{f["platform"]}:{IdOf(f)}")],
            [Hook("afterAll", ["database"], f => $"afterAll:{IdOf(f)}")]
        );
        InMemoryTest Case(string title, string[] names, Func<FixtureValues, string> line, bool fails = false) =>
            new(title, _ => Task.CompletedTask)
            {
                Fixtures = chain,
                Names = names,
                Scopes = [suite],
                FixtureBody = (_, fixtures) =>
                {
                    log.Add(line(fixtures));
                    return fails ? throw new InvalidOperationException("boom") : Task.CompletedTask;
                },
            };

        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    EngineHandle = E2E.Engine.EngineHandleAdapter.ToHandle(new CoreFakeEngine()),
                    Tests =
                    [
                        Case("first", ["page", "database"], f => $"body:first:{f["page"]}:{IdOf(f)}"),
                        Case("fails", [], _ => "body:fails", fails: true),
                        Case("after the failure", ["database"], f => $"body:after:{IdOf(f)}"),
                    ],
                }
            );
            ReportSchema.AssertValidReport(outcome.Document!);
            Assert.Equal(E2E.Reports.ResultStatus.Passed, RunProject.ResultByTitle(outcome, "first").Status);
            Assert.Equal(E2E.Reports.ResultStatus.Failed, RunProject.ResultByTitle(outcome, "fails").Status);
            Assert.Equal(
                E2E.Reports.ResultStatus.Passed,
                RunProject.ResultByTitle(outcome, "after the failure").Status
            );
            Assert.Empty(outcome.Report.Run.Errors);
            Assert.Equal(
                [
                    "setup:database:fake:1",
                    "beforeAll:fake:1",
                    "setup:page:1",
                    "body:first:page-1:1",
                    "teardown:page",
                    // `page` is set up for the test that names it, and for no other.
                    "body:fails",
                    // The failure discards the suite instance; the next test enters a fresh one, on the same database.
                    "afterAll:1",
                    "beforeAll:fake:1",
                    "body:after:1",
                    "afterAll:1",
                    "teardown:database",
                ],
                log.Lines
            );
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Fact]
    public async Task Partial_Sets_a_worker_fixture_up_again_for_a_file_whose_extend_overrides_a_worker_fixture_it_names_in_either_file_order()
    {
        // Declared once, as upstream's support module is: both files import the same definitions.
        var shared = new Log();
        var account = Fixture(
            "account",
            async (_, use) => await use("customer"),
            new FixtureOptions(Scope: FixtureScope.Worker)
        );
        var client = Fixture(
            "client",
            async (fixtures, use) =>
            {
                shared.Add("setup:client:" + fixtures["account"]);
                await use(Obj(("account", fixtures["account"])));
            },
            new FixtureOptions(Scope: FixtureScope.Worker, Uses: ["account"])
        );
        var admin = Fixture(
            "account",
            async (_, use) => await use("admin"),
            new FixtureOptions(Scope: FixtureScope.Worker, Layer: 1)
        );
        IReadOnlyList<FixtureDefinition> customerChain = [account, client];
        IReadOnlyList<FixtureDefinition> adminChain = [account, client, admin];

        InMemoryTest Case(string title, IReadOnlyList<FixtureDefinition> chain) =>
            new(title, _ => Task.CompletedTask)
            {
                Fixtures = chain,
                Names = ["account", "client"],
                FixtureBody = (_, fixtures) =>
                {
                    var clientAccount = ((Dictionary<string, object?>)fixtures["client"]!)["account"];
                    return !Equals(clientAccount, fixtures["account"])
                        ? throw new InvalidOperationException(
                            $"account {fixtures["account"]} but client is {clientAccount}"
                        )
                        : Task.CompletedTask;
                },
            };

        foreach (var customerFirst in new[] { true, false })
        {
            shared = new Log();
            InMemoryTest[] tests = customerFirst
                ? [Case("customer client", customerChain), Case("admin client", adminChain)]
                : [Case("admin client", adminChain), Case("customer client", customerChain)];
            var project = RunProject.CreateProject();
            try
            {
                var outcome = await RunProject.RunExistingAsync(
                    project,
                    new RunProjectOptions
                    {
                        EngineHandle = E2E.Engine.EngineHandleAdapter.ToHandle(new CoreFakeEngine()),
                        Tests = tests,
                        Config = """{ "retries": 0 }""",
                    }
                );
                Assert.Equal(
                    E2E.Reports.ResultStatus.Passed,
                    RunProject.ResultByTitle(outcome, "customer client").Status
                );
                Assert.Equal(E2E.Reports.ResultStatus.Passed, RunProject.ResultByTitle(outcome, "admin client").Status);
                Assert.Equal(["setup:client:admin", "setup:client:customer"], shared.Lines.Order().ToList());
            }
            finally
            {
                project.Cleanup();
            }
        }
    }

    /// <summary>A fake engine whose state outlives an attempt and which contributes <c>gadget</c> (upstream's <c>createFakeEngine({ fixtures: true, isolation: 'worker' })</c>).</summary>
    private static (CoreFakeEngine Engine, InMemoryEngineFixtures Fixtures) WorkerEngine()
    {
        var engine = new CoreFakeEngine();
        return (
            engine,
            new InMemoryEngineFixtures(["gadget"], EngineIsolation.Worker, () =>
                new Dictionary<string, object?> { ["gadget"] = engine.Gadget }
            )
        );
    }

    private static readonly TimeSpan HangFor = TimeSpan.FromMilliseconds(150);

    /// <summary>Starts the step the code then does not await: it fails 150 ms later, long after the code returned.</summary>
    private static Task LeaveRunning(object? gadget)
    {
        // A worker fixture or suite hook reads a device-like built-in through the forwarder to whichever attempt is running.
        _ = gadget is ForwardedBuiltIn forwarded
            ? (Task)forwarded.Call(nameof(CoreGadget.HangAsync), HangFor)!
            : ((CoreGadget)gadget!).HangAsync(HangFor);
        return Task.CompletedTask;
    }

    private static SuiteHook GadgetHook(string kind) =>
        new()
        {
            Kind = kind,
            Names = ["gadget"],
            Fixtures = [],
            Fn = fixtures => LeaveRunning(fixtures["gadget"]),
        };

    [Fact]
    public async Task Fails_a_suite_hook_that_left_an_engine_step_running_as_that_hook_and_charges_no_test_with_it()
    {
        var log = new Log();
        var (engine, fixtures) = WorkerEngine();
        var scope = new InMemoryScope([GadgetHook("beforeAll")], [], "left running");
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    EngineHandle = E2E.Engine.EngineHandleAdapter.ToHandle(engine),
                    EngineFixtures = fixtures,
                    Config = """{ "retries": 0 }""",
                    Tests = [new("skipped by its hook", _ =>
                        {
                            log.Add("unreachable");
                            return Task.CompletedTask;
                        }) { Scopes = [scope] }, new("after the hook", async _ =>
                        {
                            await Task.Delay(400);
                            log.Add("body:after");
                        })],
                }
            );
            ReportSchema.AssertValidReport(outcome.Document!);
            var errors = outcome.Report.Run.Errors.Select(error => (error.Code, error.Phase, error.Message)).ToList();
            Assert.Equal(
                [
                    (
                        "HOOK_FAILED",
                        (ErrorPhase?)ErrorPhase.BeforeAll,
                        "beforeAll failed: the beforeAll hook returned before gadget.hang finished; put `await` in front of every step call"
                    ),
                ],
                errors
            );
            Assert.Equal(SkipCause.HookFailed, RunProject.ResultByTitle(outcome, "skipped by its hook").Skip?.Cause);
            // The step's own failure, arriving once the hook's attempt has closed, is no later test's.
            Assert.Equal(E2E.Reports.ResultStatus.Passed, RunProject.ResultByTitle(outcome, "after the hook").Status);
            Assert.Equal(["body:after"], log.Lines);
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Fact]
    public async Task Names_the_hook_or_the_fixture_that_left_an_engine_step_running_not_the_test_body()
    {
        var (engine, fixtures) = WorkerEngine();
        var armed = Fixture(
            "armed",
            async (fixtureValues, use) =>
            {
                await LeaveRunning(fixtureValues["gadget"]);
                await use("armed");
            },
            new FixtureOptions(Uses: ["gadget"])
        );
        var warmed = Fixture(
            "warmed",
            async (fixtureValues, use) =>
            {
                await LeaveRunning(fixtureValues["gadget"]);
                await use("warmed");
            },
            new FixtureOptions(Scope: FixtureScope.Worker, Uses: ["gadget"])
        );
        static string NotAwaited(string owner) =>
            $"{owner} returned before gadget.hang finished; put `await` in front of every step call";
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    EngineHandle = E2E.Engine.EngineHandleAdapter.ToHandle(engine),
                    EngineFixtures = fixtures,
                    Config = """{ "retries": 0 }""",
                    Tests =
                    [
                        new("hook", _ => Task.CompletedTask)
                        {
                            Scopes =
                            [
                                new InMemoryScope([], [])
                                {
                                    BeforeEach =
                                    [
                                        new TestHook { Kind = "beforeEach", Fn = _ => LeaveRunning(engine.Gadget) },
                                    ],
                                },
                            ],
                        },
                        new("test fixture", _ => Task.CompletedTask) { Fixtures = [armed], Names = ["armed"] },
                        new("worker fixture", _ => Task.CompletedTask) { WorkerFixtures = [warmed] },
                        new("passes", _ => Task.CompletedTask)
                        {
                            Scopes = [new InMemoryScope([], [GadgetHook("afterAll")], "in afterAll")],
                        },
                    ],
                }
            );
            ReportSchema.AssertValidReport(outcome.Document!);
            (string? Code, string? Message) Failure(string title) =>
                RunProject.ResultByTitle(outcome, title).Attempts[0].Error is { } error
                    ? (error.Code, error.Message)
                    : (null, null);
            Assert.Equal(("STEP_NOT_AWAITED", NotAwaited("the beforeEach hook")), Failure("hook"));
            Assert.Equal(("STEP_NOT_AWAITED", NotAwaited("the fixture \"armed\" setup")), Failure("test fixture"));
            Assert.Equal(("STEP_NOT_AWAITED", NotAwaited("the fixture \"warmed\" setup")), Failure("worker fixture"));
            Assert.Equal(E2E.Reports.ResultStatus.Passed, RunProject.ResultByTitle(outcome, "passes").Status);
            Assert.Equal(
                [
                    (
                        "HOOK_FAILED",
                        (ErrorPhase?)ErrorPhase.AfterAll,
                        $"afterAll failed: {NotAwaited("the afterAll hook")}"
                    ),
                ],
                outcome.Report.Run.Errors.Select(error => (error.Code, error.Phase, error.Message)).ToList()
            );
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Fact]
    public async Task Still_runs_afterAll_and_the_worker_teardown_when_the_attempt_they_run_in_cannot_open()
    {
        var log = new Log();
        // The test's attempt opens; every attempt after it fails, the way a device that went away does.
        var engine = new CoreFakeEngine
        {
            OnStartAttemptAt = index =>
                index > 0
                    ? Task.FromException(new EngineException("ENGINE_FAILURE", "device went away"))
                    : Task.CompletedTask,
        };
        var fixtures = new InMemoryEngineFixtures(["gadget"], EngineIsolation.Worker, () =>
            new Dictionary<string, object?> { ["gadget"] = engine.Gadget }
        );
        // A worker fixture whose teardown tries the engine's fixture and logs what happened.
        var keeper = Fixture(
            "keeper",
            async (fixtureValues, use) =>
            {
                var gadget = fixtureValues["gadget"];
                await use("kept");
                log.Add("teardown:keeper");
                try
                {
                    log.Add(await Poke(gadget, "teardown"));
                }
                catch (E2EException error)
                {
                    log.Add($"teardown:gadget:{error.Code}:{error.Message}");
                }
            },
            new FixtureOptions(Scope: FixtureScope.Worker, Uses: ["gadget"])
        );
        SuiteHook AfterAll(string[] names, Func<FixtureValues, Task<string>> line) =>
            new()
            {
                Kind = "afterAll",
                Names = names,
                Fixtures = [keeper],
                Fn = async fixtureValues => log.Add(await line(fixtureValues)),
            };
        var scope = new InMemoryScope(
            [],
            [
                AfterAll(["keeper"], f => Task.FromResult($"afterAll:{f["keeper"]}")),
                AfterAll(["gadget"], async f => $"afterAll:gadget:{await Poke(f["gadget"], "afterAll")}"),
            ],
            "device suite"
        );
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    EngineHandle = E2E.Engine.EngineHandleAdapter.ToHandle(engine),
                    EngineFixtures = fixtures,
                    Tests = [new("one", _ =>
                        {
                            log.Add("body:kept");
                            return Task.CompletedTask;
                        }) { Scopes = [scope], WorkerFixtures = [keeper] }],
                }
            );
            ReportSchema.AssertValidReport(outcome.Document!);
            Assert.Equal(E2E.Reports.ResultStatus.Passed, RunProject.ResultByTitle(outcome, "one").Status);
            Assert.Equal(
                [
                    "body:kept",
                    "afterAll:kept",
                    "teardown:keeper",
                    "teardown:gadget:ENGINE_FAILURE:\"gadget\" is not available to the fixture \"keeper\" teardown: the attempt suite hooks run in could not open: device went away",
                ],
                log.Lines
            );
            // One launch failure for the afterAll pass and one for the teardowns, never one per hook.
            var errors = outcome.Report.Run.Errors.Select(error => (error.Code, error.Phase, error.Message)).ToList();
            Assert.Equal(3, errors.Count);
            Assert.Equal(("ENGINE_FAILURE", (ErrorPhase?)ErrorPhase.Launch), (errors[0].Code, errors[0].Phase));
            Assert.Contains("device went away", errors[0].Message);
            Assert.Equal(("HOOK_FAILED", (ErrorPhase?)ErrorPhase.AfterAll), (errors[1].Code, errors[1].Phase));
            Assert.Contains(
                "\"gadget\" is not available to the afterAll hook: the attempt suite hooks run in could not open: device went away",
                errors[1].Message
            );
            Assert.Equal(("ENGINE_FAILURE", (ErrorPhase?)ErrorPhase.Launch), (errors[2].Code, errors[2].Phase));
            Assert.Contains("device went away", errors[2].Message);
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Fact]
    public async Task Hands_suite_hooks_and_worker_fixtures_the_engines_fixtures_when_its_state_outlives_an_attempt()
    {
        var log = new Log();
        var (engine, fixtures) = WorkerEngine();
        var keeper = Fixture(
            "keeper",
            async (values, use) =>
            {
                log.Add($"setup:keeper:{await Poke(values["gadget"], "keeper-setup")}");
                await use("kept");
                log.Add($"teardown:keeper:{await Poke(values["gadget"], "keeper-teardown")}");
            },
            new FixtureOptions(Scope: FixtureScope.Worker, Uses: ["gadget"])
        );
        var scope = new InMemoryScope(
            [
                new SuiteHook
                {
                    Kind = "beforeAll",
                    Names = ["gadget", "app", "screen", "keeper"],
                    Fixtures = [keeper],
                    Fn = async values =>
                        log.Add(
                            $"beforeAll:{await Poke(values["gadget"], "beforeAll")}:{values["keeper"]}:{(values["app"] is App ? "function" : "undefined")}:{(values["screen"] is Screen ? "function" : "undefined")}"
                        ),
                },
            ],
            [
                new SuiteHook
                {
                    Kind = "afterAll",
                    Names = ["gadget"],
                    Fixtures = [keeper],
                    Fn = async values => log.Add($"afterAll:{await Poke(values["gadget"], "afterAll")}"),
                },
            ],
            "device suite"
        );
        InMemoryTest Case(string title, string[] names, Func<FixtureValues, Task<string>> line) =>
            new(title, _ => Task.CompletedTask)
            {
                Fixtures = [keeper],
                Names = names,
                Scopes = [scope],
                FixtureBody = async (_, values) => log.Add(await line(values)),
            };
        var serial = new InMemoryScope(
            [
                new SuiteHook
                {
                    Kind = "beforeAll",
                    Names = ["gadget"],
                    Fixtures = [keeper],
                    Fn = async values => log.Add($"serial:beforeAll:{await Poke(values["gadget"], "serial")}"),
                },
            ],
            [],
            "serial"
        )
        {
            Serial = true,
        };
        InMemoryTest Member(string title) =>
            new(title, _ => Task.CompletedTask)
            {
                Fixtures = [keeper],
                Names = ["gadget"],
                Scopes = [serial],
                FixtureBody = async (_, values) => log.Add($"body:{await Poke(values["gadget"], title)}"),
            };
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    EngineHandle = E2E.Engine.EngineHandleAdapter.ToHandle(engine),
                    EngineFixtures = fixtures,
                    Tests =
                    [
                        Case("one", ["gadget"], async f => $"body:{await Poke(f["gadget"], "one")}"),
                        Case("two", ["gadget", "keeper"], async f =>
                            $"body:{await Poke(f["gadget"], "two")}:{f["keeper"]}"
                        ),
                        Member("s1"),
                        Member("s2"),
                    ],
                }
            );
            ReportSchema.AssertValidReport(outcome.Document!);
            Assert.Empty(outcome.Report.Run.Errors);
            foreach (var title in new[] { "one", "two", "s1", "s2" })
            {
                Assert.Equal(E2E.Reports.ResultStatus.Passed, RunProject.ResultByTitle(outcome, title).Status);
            }

            Assert.Equal(
                [
                    "setup:keeper:poked keeper-setup",
                    "beforeAll:poked beforeAll:kept:function:function",
                    "body:poked one",
                    "body:poked two:kept",
                    "afterAll:poked afterAll",
                    "serial:beforeAll:poked serial",
                    "body:poked s1",
                    "body:poked s2",
                    "teardown:keeper:poked keeper-teardown",
                ],
                log.Lines
            );
            // Each pass of suite hooks outside a serial group runs in a short attempt of its own; the serial group's hook runs on the group's attempt, and the worker fixture's teardown in one more before the engine is disposed.
            Assert.Equal(
                [
                    "init",
                    "startAttempt:0",
                    "endAttempt:0",
                    "startAttempt:1",
                    "endAttempt:1",
                    "startAttempt:2",
                    "endAttempt:2",
                    "startAttempt:3",
                    "endAttempt:3",
                    "startAttempt:4",
                    "endAttempt:4",
                    "startAttempt:5",
                    "endAttempt:5",
                    "dispose",
                ],
                engine.Events
            );
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Fact]
    public async Task Opens_no_attempt_for_afterAll_or_the_worker_teardown_after_an_interrupt()
    {
        var log = new Log();
        var (engine, fixtures) = WorkerEngine();
        var keeper = Fixture(
            "keeper",
            async (fixtureValues, use) =>
            {
                var gadget = fixtureValues["gadget"];
                await use("kept");
                log.Add("teardown:keeper");
                try
                {
                    log.Add(await Poke(gadget, "teardown"));
                }
                catch (E2EException error)
                {
                    log.Add($"teardown:gadget:{error.Code}:{error.Message}");
                }
            },
            new FixtureOptions(Scope: FixtureScope.Worker, Uses: ["gadget"])
        );
        var scope = new InMemoryScope(
            [],
            [
                new SuiteHook
                {
                    Kind = "afterAll",
                    Names = ["keeper"],
                    Fixtures = [keeper],
                    Fn = fixtureValues =>
                    {
                        log.Add($"afterAll:{fixtureValues["keeper"]}");
                        return Task.CompletedTask;
                    },
                },
            ],
            "device suite"
        );
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    EngineHandle = E2E.Engine.EngineHandleAdapter.ToHandle(engine),
                    EngineFixtures = fixtures,
                    Config = """{ "retries": 0 }""",
                    MaxFailures = 1,
                    Tests = [new("fails", _ =>
                        {
                            log.Add("body:kept");
                            throw new InvalidOperationException("boom");
                        }) { Scopes = [scope], WorkerFixtures = [keeper] }, new("never runs", _ =>
                        {
                            log.Add("unreachable");
                            return Task.CompletedTask;
                        }) { Scopes = [scope], WorkerFixtures = [keeper] }],
                }
            );
            ReportSchema.AssertValidReport(outcome.Document!);
            Assert.Equal(E2E.Reports.ResultStatus.Failed, RunProject.ResultByTitle(outcome, "fails").Status);
            Assert.Equal(
                [
                    "body:kept",
                    "afterAll:kept",
                    "teardown:keeper",
                    "teardown:gadget:INTERRUPTED:\"gadget\" is not available to the fixture \"keeper\" teardown: the run was interrupted, so no attempt opens for it",
                ],
                log.Lines
            );
            // The failed test leaves its suite instance, so afterAll runs in a short attempt before the limit stops the run; the teardown, after the stop, opens none.
            Assert.Equal(
                ["init", "startAttempt:0", "endAttempt:0", "startAttempt:1", "endAttempt:1", "dispose"],
                engine.Events
            );
        }
        finally
        {
            project.Cleanup();
        }
    }

    private static async Task<string> Poke(object? gadget, string what) =>
        gadget is ForwardedBuiltIn forwarded
            ? await (Task<string>)forwarded.Call(nameof(CoreGadget.PokeAsync), what)!
            : await ((CoreGadget)gadget!).PokeAsync(what);
}
