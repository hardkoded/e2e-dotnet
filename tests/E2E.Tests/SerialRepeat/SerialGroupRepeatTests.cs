// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Reports;
using E2E.Tests.Core;

namespace E2E.Tests.SerialRepeat;

/// <summary>
/// .NET-only: upstream covers a serial group under <c>--repeat-each</c> only through <c>--since-last-run</c>
/// (<c>tests/integration/since-last-run.test.ts</c>, "settles no test a repeat failed, and runs a serial group whole for the member that failed"),
/// which the port does not run through a runner. This checks the same in-memory run: every repeat runs the whole group once, in order, on a session
/// of its own <c>--repeat-each</c>.</summary>
public sealed class SerialGroupRepeatTests
{
    [Fact]
    public async Task Runs_the_whole_serial_group_once_for_every_repeat_and_records_its_repeat()
    {
        var project = RunProject.CreateProject();
        try
        {
            var scope = new InMemoryScope([], [], "wizard") { Serial = true };
            List<string> ran = [];
            InMemoryTest Member(string title, bool fails) => new(title, _ =>
                {
                    lock (ran)
                    {
                        ran.Add(title);
                    }

                    if (fails)
                    {
                        throw new TestException("ASSERTION_FAILED", "second broke");
                    }

                    return Task.CompletedTask;
                }) { Scopes = [scope] };
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    EngineHandle = E2E.Engine.EngineHandleAdapter.ToHandle(new CoreFakeEngine()),
                    Config = """{ "cache": { "mode": "off" } }""",
                    Tests = [Member("first", fails: false), Member("second", fails: true)],
                    RepeatEach = 2,
                }
            );

            Assert.Equal(1, outcome.ExitCode);
            Assert.Equal(ReportRunStatus.Failed, outcome.Report.Run.Status);
            Assert.Empty(outcome.Report.Run.Errors);
            // The group runs whole for each repeat and the second member's turn skips the pair its first member already ran.
            Assert.Equal(["first", "second", "first", "second"], ran);

            var groups = outcome.Report.Run.SerialGroups;
            Assert.Equal([0, 1], groups.Select(group => group.Repeat));
            Assert.Equal(2, groups.Select(group => group.Id).Distinct().Count());
            Assert.All(groups, group =>
            {
                var attempt = Assert.Single(group.Attempts);
                Assert.Equal(["first", "second"], attempt.Members.Select(member => member.TestId.Split("::")[^1]));
            });

            var results = outcome.Report.Run.Results;
            foreach (var title in new[] { "first", "second" })
            {
                var rows = results.Where(result => result.TitlePath[^1] == title).ToList();
                Assert.Equal([0, 1], rows.Select(result => result.Repeat));
                Assert.Equal(
                    title == "second" ? E2E.Reports.ResultStatus.Failed : E2E.Reports.ResultStatus.Passed,
                    rows[0].Status
                );
                Assert.All(rows, result => Assert.True(result.Selected));
                Assert.Equal(groups.Select(group => group.Id), rows.Select(result => result.SerialGroupId));
            }
        }
        finally
        {
            project.Cleanup();
        }
    }
}
