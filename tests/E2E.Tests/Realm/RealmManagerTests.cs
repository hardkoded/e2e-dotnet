// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.Realm;

/// <summary>
/// Upstream: packages/e2e/tests/unit/realm.test.ts, describe('realm hook lifecycle'). Partial: the port has no <c>collectModule</c>, <c>RealmManager.adopt</c>, <c>findRegistered</c>
/// or <c>hooksFor</c>, so the scopes are built by hand (<see cref="InMemoryScope"/>), and <c>leaveFinished</c> answers every failure, not the first. Not ported: <c>orders per-test hooks by
/// scope nesting, not by position in the file</c> (needs <c>hooksFor</c>).
/// </summary>
public sealed class RealmManagerTests
{
    [Fact]
    public async Task Partial_Times_out_suite_hooks_against_their_budgets()
    {
        var target = new BuiltInTarget("web", "web", new Dictionary<string, string>());
        var realms = new RealmManager(
            new WorkerFixturePool(target),
            target,
            TimeSpan.FromMilliseconds(20),
            TimeSpan.FromMilliseconds(20)
        );
        SuiteHook Sleeper(string kind) =>
            new()
            {
                Kind = kind,
                Fixtures = [],
                Names = [],
                Fn = _ => Task.Delay(500),
            };
        var scope = new InMemoryScope([Sleeper("beforeAll")], [Sleeper("afterAll")]);

        var failure = await realms.EnterScopesAsync([scope], CancellationToken.None);
        Assert.Contains("beforeAll hook timed out", failure?.Message);

        var failures = await realms.LeaveAsync();
        Assert.Contains("afterAll hook timed out", Assert.Single(failures).Message);
    }

    private static SuiteHook Hook(string kind, Func<Task> run) =>
        new()
        {
            Kind = kind,
            Fixtures = [],
            Names = [],
            Fn = _ => run(),
        };

    private static RealmManager Realms(List<E2E.Reports.ReportError>? runErrors = null)
    {
        var target = new BuiltInTarget("web", "web", new Dictionary<string, string>());
        return new RealmManager(
            new WorkerFixturePool(target),
            target,
            TimeSpan.FromSeconds(1),
            TimeSpan.FromSeconds(1),
            file: "tests/realm.e2e.ts",
            runErrors: runErrors
        );
    }

    private static InMemoryTest TestIn(params InMemoryScope[] scopes) =>
        new("t", _ => Task.CompletedTask) { Scopes = scopes };

    [Fact]
    public async Task Partial_Closes_a_scope_when_no_remaining_test_needs_it_innermost_first_and_keeps_same_titled_siblings_apart()
    {
        var log = new List<string>();
        Func<Task> Log(string entry) =>
            () =>
            {
                log.Add(entry);
                return Task.CompletedTask;
            };
        var file = new InMemoryScope(
            [Hook("beforeAll", Log("beforeAll:file"))],
            [Hook("afterAll", Log("afterAll:file"))]
        );
        var a = new InMemoryScope(
            [Hook("beforeAll", Log("beforeAll:A"))],
            [Hook("afterAll", Log("afterAll:A")), Hook("afterAll", Log("afterAll:A-late"))],
            "A"
        );
        var inner = new InMemoryScope(
            [Hook("beforeAll", Log("beforeAll:inner"))],
            [Hook("afterAll", Log("afterAll:inner"))],
            "inner"
        );
        // A second group titled "A" is a scope of its own.
        var a2 = new InMemoryScope(
            [Hook("beforeAll", Log("beforeAll:A2"))],
            [Hook("afterAll", Log("afterAll:A2"))],
            "A"
        );
        var a1 = TestIn(file, a, inner);
        var second = TestIn(file, a);
        var third = TestIn(file, a2);
        var realms = Realms();

        Assert.Null(await realms.EnterScopesAsync(a1.Scopes, CancellationToken.None));
        log.Add("body:a1");
        await realms.LeaveFinishedAsync([second, third]);

        Assert.Null(await realms.EnterScopesAsync(second.Scopes, CancellationToken.None));
        log.Add("body:a2");
        await realms.LeaveFinishedAsync([third]);

        Assert.Null(await realms.EnterScopesAsync(third.Scopes, CancellationToken.None));
        log.Add("body:a3");
        await realms.LeaveFinishedAsync([]);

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
    }

    [Fact]
    public async Task Partial_Reports_a_failed_beforeAll_for_the_scope_skips_its_later_tests_and_still_runs_afterAll()
    {
        var log = new List<string>();
        var runErrors = new List<E2E.Reports.ReportError>();
        var broken = new InMemoryScope(
            [
                Hook("beforeAll", () => throw new InvalidOperationException("suite setup exploded")),
                Hook("beforeAll", () =>
                {
                    log.Add("beforeAll:never");
                    return Task.CompletedTask;
                }),
            ],
            [Hook("afterAll", () =>
                {
                    log.Add("afterAll:broken");
                    return Task.CompletedTask;
                })],
            "broken"
        );
        var independent = new InMemoryScope([], [], "independent");
        var realms = Realms(runErrors);

        var failure = await realms.EnterScopesAsync([broken], CancellationToken.None);
        Assert.Contains("suite setup exploded", failure?.Message);
        // The scope stays entered as failed: the next test in it is skipped by the same failure.
        Assert.Same(failure, await realms.EnterScopesAsync([broken], CancellationToken.None));
        // An unrelated scope is unaffected.
        Assert.Null(await realms.EnterScopesAsync([independent], CancellationToken.None));
        await realms.LeaveAsync();

        Assert.Equal(["afterAll:broken"], log);
        var error = Assert.Single(runErrors);
        Assert.Equal("HOOK_FAILED", error.Code);
        Assert.Equal(E2E.Reports.ErrorPhase.BeforeAll, error.Phase);
        Assert.Equal("broken", error.ScopeId);
        Assert.Equal("tests/realm.e2e.ts", error.Scope?.File);
        Assert.Equal("web", error.Scope?.TargetId);
        Assert.Equal(["broken"], error.Scope?.TitlePath);
        Assert.Contains("suite setup exploded", error.Message);
    }

    [Fact]
    public async Task Partial_Reports_the_first_afterAll_failure_after_still_running_every_remaining_teardown_hook()
    {
        var log = new List<string>();
        var runErrors = new List<E2E.Reports.ReportError>();
        var file = new InMemoryScope([], [Hook("afterAll", () =>
                {
                    log.Add("afterAll:file");
                    return Task.CompletedTask;
                })]);
        var group = new InMemoryScope([], [Hook("afterAll", () =>
                {
                    log.Add("afterAll:group-first");
                    return Task.CompletedTask;
                }), Hook("afterAll", () => throw new InvalidOperationException("teardown exploded"))], "group");
        var realms = Realms(runErrors);

        await realms.EnterScopesAsync([file, group], CancellationToken.None);
        var failures = await realms.LeaveFinishedAsync([]);

        Assert.Contains("teardown exploded", Assert.Single(failures).Message);
        var error = Assert.Single(runErrors);
        Assert.Equal("HOOK_FAILED", error.Code);
        Assert.Equal(E2E.Reports.ErrorPhase.AfterAll, error.Phase);
        Assert.Equal("group", error.ScopeId);
        Assert.Equal("tests/realm.e2e.ts", error.Scope?.File);
        Assert.Equal("web", error.Scope?.TargetId);
        Assert.Equal(["group"], error.Scope?.TitlePath);
        Assert.Contains("teardown exploded", error.Message);
        Assert.Equal(["afterAll:group-first", "afterAll:file"], log);
    }
}
