// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.Realm;

/// <summary>
/// Upstream: packages/e2e/tests/unit/realm.test.ts, describe('realm hook lifecycle'). The module is declared through <see cref="CollectedModule"/> in place of <c>collectModule</c>
/// (an assembly has no module to evaluate), and a failure is the hook's own exception with its run error in <c>RunErrors</c>, where upstream's is the serialized error.
/// </summary>
public sealed class RealmManagerTests
{
    private static readonly string File = "tests/realm.e2e.ts";

    private static Func<Task> Log(List<string> log, string entry) =>
        () =>
        {
            log.Add(entry);
            return Task.CompletedTask;
        };

    private static Func<Task> Noop => () => Task.CompletedTask;

    private static RealmManager Manager(
        List<ReportError>? runErrors = null,
        TimeSpan? timeout = null,
        TimeSpan? cleanupTimeout = null
    )
    {
        var target = new BuiltInTarget("web", "web", new Dictionary<string, string>());
        return new RealmManager(
            new WorkerFixturePool(target),
            target,
            timeout ?? TimeSpan.FromSeconds(1),
            cleanupTimeout ?? TimeSpan.FromSeconds(1),
            runErrors: runErrors
        );
    }

    private static RegisteredTest Registered(E2E.Realm realm, params string[] titlePath) =>
        RealmManager.FindRegistered(realm, titlePath)
        ?? throw new InvalidOperationException($"unknown test {string.Join(" > ", titlePath)}");

    /// <summary>The pairs still to run, as <c>LeaveFinishedAsync</c> sees them: only the title path matters here.</summary>
    private static IReadOnlyList<string>[] Remaining(E2E.Realm realm, params string[][] titlePaths)
    {
        foreach (var titlePath in titlePaths)
        {
            Registered(realm, titlePath);
        }

        return titlePaths;
    }

    [Fact]
    public async Task Orders_per_test_hooks_by_scope_nesting_not_by_position_in_the_file()
    {
        var log = new List<string>();
        var realms = Manager();
        var realm = realms.Adopt(
            CollectedModule.Collect(module =>
            {
                module.Describe("group", () =>
                {
                    module.BeforeEach(Log(log, "beforeEach:group"));
                    module.AfterEach(Log(log, "afterEach:group"));
                    module.Describe("inner", () =>
                    {
                        module.BeforeEach(Log(log, "beforeEach:inner"));
                        module.AfterEach(Log(log, "afterEach:inner"));
                        module.Test("t", Noop);
                    });
                    // Declared after the nested group: still this scope's hook, after the earlier one.
                    module.BeforeEach(Log(log, "beforeEach:group-late"));
                    module.AfterEach(Log(log, "afterEach:group-late"));
                });
                // File-scope hooks declared below every group still run outermost.
                module.BeforeEach(Log(log, "beforeEach:file"));
                module.AfterEach(Log(log, "afterEach:file"));
            }),
            File
        );
        var target = Registered(realm, "group", "inner", "t");
        var fixtures = new FixtureValues();
        foreach (var hook in realms.HooksFor(realm, target, "beforeEach"))
        {
            await hook.Fn(fixtures);
        }

        foreach (var hook in realms.HooksFor(realm, target, "afterEach"))
        {
            await hook.Fn(fixtures);
        }

        Assert.Equal(
            [
                "beforeEach:file",
                "beforeEach:group",
                "beforeEach:group-late",
                "beforeEach:inner",
                "afterEach:inner",
                "afterEach:group-late",
                "afterEach:group",
                "afterEach:file",
            ],
            log
        );
    }

    [Fact]
    public async Task Closes_a_scope_when_no_remaining_test_needs_it_innermost_first_and_keeps_same_titled_siblings_apart()
    {
        var log = new List<string>();
        var realms = Manager();
        var realm = realms.Adopt(
            CollectedModule.Collect(module =>
            {
                module.BeforeAll(Log(log, "beforeAll:file"));
                module.AfterAll(Log(log, "afterAll:file"));
                module.Describe("A", () =>
                {
                    module.BeforeAll(Log(log, "beforeAll:A"));
                    module.AfterAll(Log(log, "afterAll:A"));
                    module.AfterAll(Log(log, "afterAll:A-late"));
                    module.Describe("inner", () =>
                    {
                        module.BeforeAll(Log(log, "beforeAll:inner"));
                        module.AfterAll(Log(log, "afterAll:inner"));
                        module.Test("a1", Noop);
                    });
                    module.Test("a2", Noop);
                });
                // A second group titled "A" is a scope of its own.
                module.Describe("A", () =>
                {
                    module.BeforeAll(Log(log, "beforeAll:A2"));
                    module.AfterAll(Log(log, "afterAll:A2"));
                    module.Test("a3", Noop);
                });
            }),
            File
        );

        Assert.Null(
            await realms.EnterScopesAsync(realm, Registered(realm, "A", "inner", "a1"), CancellationToken.None)
        );
        log.Add("body:a1");
        await realms.LeaveFinishedAsync(realm, Remaining(realm, ["A", "a2"], ["A", "a3"]));

        Assert.Null(await realms.EnterScopesAsync(realm, Registered(realm, "A", "a2"), CancellationToken.None));
        log.Add("body:a2");
        await realms.LeaveFinishedAsync(realm, Remaining(realm, ["A", "a3"]));

        Assert.Null(await realms.EnterScopesAsync(realm, Registered(realm, "A", "a3"), CancellationToken.None));
        log.Add("body:a3");
        await realms.LeaveFinishedAsync(realm, Array.Empty<IReadOnlyList<string>>());

        Assert.Equal(
            [
                "beforeAll:file",
                "beforeAll:A",
                "beforeAll:inner",
                "body:a1",
                "afterAll:inner",
                "body:a2",
                // Teardown hooks of one scope run in reverse declaration order.
                "afterAll:A-late",
                "afterAll:A",
                "beforeAll:A2",
                "body:a3",
                "afterAll:A2",
                "afterAll:file",
            ],
            log
        );
        Assert.Empty(realm.Entered);
    }

    [Fact]
    public async Task Reports_a_failed_beforeAll_for_the_scope_skips_its_later_tests_and_still_runs_afterAll()
    {
        var log = new List<string>();
        var runErrors = new List<ReportError>();
        var realms = Manager(runErrors);
        var realm = realms.Adopt(
            CollectedModule.Collect(module =>
            {
                module.Describe("broken", () =>
                {
                    module.BeforeAll(() => throw new InvalidOperationException("suite setup exploded"));
                    module.BeforeAll(Log(log, "beforeAll:never"));
                    module.AfterAll(Log(log, "afterAll:broken"));
                    module.Test("one", Noop);
                    module.Test("two", Noop);
                });
                module.Test("independent", Noop);
            }),
            File
        );

        var failure = await realms.EnterScopesAsync(realm, Registered(realm, "broken", "one"), CancellationToken.None);
        var error = Assert.Single(runErrors);
        Assert.Equal("HOOK_FAILED", error.Code);
        Assert.Equal("beforeAll", error.Phase);
        Assert.Equal("broken", error.ScopeId);
        Assert.Equal("tests/realm.e2e.ts", error.Scope?.File);
        Assert.Equal("web", error.Scope?.TargetId);
        Assert.Equal(["broken"], error.Scope?.TitlePath);
        Assert.Contains("suite setup exploded", failure?.Message);
        // The scope stays entered as failed: the next test in it is skipped by the same failure.
        Assert.Same(
            failure,
            await realms.EnterScopesAsync(realm, Registered(realm, "broken", "two"), CancellationToken.None)
        );
        // An unrelated scope is unaffected.
        Assert.Null(await realms.EnterScopesAsync(realm, Registered(realm, "independent"), CancellationToken.None));
        await realms.LeaveAsync(realm);
        Assert.Equal(["afterAll:broken"], log);
        Assert.Equal(["broken"], runErrors.Select(entry => entry.ScopeId));
    }

    [Fact]
    public async Task Reports_the_first_afterAll_failure_after_still_running_every_remaining_teardown_hook()
    {
        var log = new List<string>();
        var runErrors = new List<ReportError>();
        var realms = Manager(runErrors);
        var realm = realms.Adopt(
            CollectedModule.Collect(module =>
            {
                module.AfterAll(Log(log, "afterAll:file"));
                module.Describe("group", () =>
                {
                    module.AfterAll(Log(log, "afterAll:group-first"));
                    module.AfterAll(() => throw new InvalidOperationException("teardown exploded"));
                    module.Test("t", Noop);
                });
            }),
            File
        );
        await realms.EnterScopesAsync(realm, Registered(realm, "group", "t"), CancellationToken.None);
        var failure = await realms.LeaveFinishedAsync(realm, Array.Empty<IReadOnlyList<string>>());

        var error = Assert.Single(runErrors);
        Assert.Equal("HOOK_FAILED", error.Code);
        Assert.Equal("afterAll", error.Phase);
        Assert.Equal("group", error.ScopeId);
        Assert.Equal("tests/realm.e2e.ts", error.Scope?.File);
        Assert.Equal("web", error.Scope?.TargetId);
        Assert.Equal(["group"], error.Scope?.TitlePath);
        Assert.Contains("teardown exploded", failure?.Message);
        Assert.Contains("teardown exploded", error.Message);
        Assert.Equal(["afterAll:group-first", "afterAll:file"], log);
    }

    [Fact]
    public async Task Times_out_suite_hooks_against_their_budgets_and_names_the_file_scope()
    {
        var runErrors = new List<ReportError>();
        var realms = Manager(runErrors, TimeSpan.FromMilliseconds(20), TimeSpan.FromMilliseconds(20));
        var realm = realms.Adopt(
            CollectedModule.Collect(module =>
            {
                module.BeforeAll(() => Task.Delay(500));
                module.AfterAll(() => Task.Delay(500));
                module.Test("t", Noop);
            }),
            File
        );
        var failure = await realms.EnterScopesAsync(realm, Registered(realm, "t"), CancellationToken.None);
        Assert.Contains("beforeAll hook timed out", failure?.Message);
        await realms.LeaveAsync(realm);
        Assert.Equal(
            [("beforeAll", "file"), ("afterAll", "file")],
            runErrors.Select(entry => (entry.Phase, entry.ScopeId))
        );
        Assert.Contains("afterAll hook timed out", runErrors[1].Message);
    }
}
