// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Tests.Core;

namespace E2E.Tests.SerialTrace;

/// <summary>
/// .NET-only: upstream has no <c>it</c> for the trace page of a serial group of a run that holds its tests in memory (its worker builds the group
/// through <c>run/serial.ts</c>, whose <c>recordings.trace</c> is the group attempt's). The group launches one session for its members, and the
/// attempt keeps one page for them.
/// </summary>
public sealed class SerialTraceTests
{
    [Fact]
    public async Task Keeps_one_trace_page_for_the_attempt_of_a_serial_group()
    {
        var scope = new InMemoryScope([], [], "wizard") { Serial = true };
        InMemoryTest Member(string title) => new(title, _ => Task.CompletedTask) { Scopes = [scope] };
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Engine = new CoreFakeEngine(),
                    Config = """{ "trace": "on" }""",
                    Tests = [Member("first step"), Member("second step")],
                }
            );
            Assert.Empty(outcome.Report.Run.Errors);
            var pages = Directory.GetFiles(project.Dir, "trace.md", SearchOption.AllDirectories);
            var page = Assert.Single(pages);
            var text = await File.ReadAllTextAsync(page);
            Assert.Contains("serial group", text);
        }
        finally
        {
            project.Cleanup();
        }
    }
}
