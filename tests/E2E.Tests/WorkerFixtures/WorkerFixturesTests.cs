// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Reports;
using E2E.Tests.Core;
using static E2E.Tests.FixturePool.FixturePoolSupport;

namespace E2E.Tests.WorkerFixtures;

/// <summary>Upstream: packages/e2e/tests/integration/worker-fixtures.test.ts, describe('worker fixtures'): worker-scoped fixtures and the suite hooks that receive them. Partial: the in-memory run's report is not a report document, so upstream's <c>assertValidReport</c> is not checked.</summary>
public sealed class WorkerFixturesTests
{
    [Fact]
    public async Task Sets_a_worker_fixture_up_once_per_worker_shares_it_with_the_suite_hooks_and_tears_it_down_after_the_last_test_without_the_report_schema_check()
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
                    Engine = new CoreFakeEngine(),
                    Tests =
                    [
                        Case("first", ["page", "database"], f => $"body:first:{f["page"]}:{IdOf(f)}"),
                        Case("fails", [], _ => "body:fails", fails: true),
                        Case("after the failure", ["database"], f => $"body:after:{IdOf(f)}"),
                    ],
                }
            );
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
}
