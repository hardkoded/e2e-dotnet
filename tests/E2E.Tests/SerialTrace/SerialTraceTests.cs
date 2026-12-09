// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Tests.Core;

namespace E2E.Tests.SerialTrace;

/// <summary>
/// .NET-only: upstream has no <c>it</c> for the trace page of a serial group of a run that holds its tests in memory (its worker builds the group
/// through <c>run/serial.ts</c>, whose <c>recordings.trace</c> is the group attempt's, and <c>report/traces.ts</c> writes a page for each member).
/// </summary>
public sealed class SerialTraceTests
{
    private static async Task<(string Dir, RunOutcome Outcome)> RunAsync(FixtureProject project, string config)
    {
        var scope = new InMemoryScope([], [], "wizard") { Serial = true };
        InMemoryTest Member(string title) => new(title, _ => Task.CompletedTask) { Scopes = [scope] };
        var outcome = await RunProject.RunExistingAsync(
            project,
            new RunProjectOptions
            {
                EngineHandle = E2E.Engine.EngineHandleAdapter.ToHandle(new CoreFakeEngine()),
                Config = config,
                Tests = [Member("first step"), Member("second step")],
            }
        );
        return (project.Dir, outcome);
    }

    [Fact]
    public async Task Keeps_a_trace_page_for_each_member_of_a_serial_group_whose_attempt_keeps_its_trace()
    {
        var project = RunProject.CreateProject();
        try
        {
            var (dir, outcome) = await RunAsync(project, """{ "trace": "on" }""");
            Assert.Empty(outcome.Report.Run.Errors);
            var pages = Directory.GetFiles(dir, "trace.md", SearchOption.AllDirectories);
            Assert.Equal(2, pages.Length);
            foreach (var title in new[] { "first step", "second step" })
            {
                Assert.Contains(pages, page => File.ReadAllText(page).Contains(title, StringComparison.Ordinal));
            }

            // A reporter reads the pages beside the report.json of the run: each member's result has its page.
            var finished = (await ReportFile.FinishedRunsAsync()).Single(run =>
                run.Report.Run.Results.Any(result => result.TitlePath.Contains("first step"))
            );
            foreach (var title in new[] { "first step", "second step" })
            {
                var result = finished.Report.Run.Results.Single(result => result.TitlePath.Contains(title));
                Assert.True(finished.Traces.ContainsKey(result.Id), $"no trace page for {title}");
            }
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Fact]
    public async Task Keeps_no_trace_page_for_a_serial_group_whose_trace_is_off()
    {
        var project = RunProject.CreateProject();
        try
        {
            var (dir, outcome) = await RunAsync(project, """{ "trace": "off" }""");
            Assert.Empty(outcome.Report.Run.Errors);
            Assert.Empty(Directory.GetFiles(dir, "trace.md", SearchOption.AllDirectories));
        }
        finally
        {
            project.Cleanup();
        }
    }
}
