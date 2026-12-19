// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;
using E2E.Reports;
using E2E.Tests.Core;
using static E2E.Tests.AppLogFiles.AppLogFilesKit;

namespace E2E.Tests.AppLogFiles;

/// <summary>Upstream: packages/e2e/tests/integration/app-log-files.test.ts, describe('app log files that cannot be written').</summary>
public sealed class AppLogFilesThatCannotBeWrittenTests : IClassFixture<AppLogFilesThatCannotBeWrittenTests.Runs>
{
    private readonly Runs _runs;

    public AppLogFilesThatCannotBeWrittenTests(Runs runs) => _runs = runs;

    [Fact]
    public void Fails_the_attempts_cleanup_and_the_run_though_the_test_passed()
    {
        var attempt = RunProject.ResultByTitle(_runs.Outcome, "blocked").Attempts[0];
        Assert.Equal(E2E.Reports.AttemptStatus.Passed, attempt.Status);
        Assert.Equal(E2E.Reports.AttemptCleanup.Failed, attempt.Cleanup);
        Assert.Equal([ErrorPhase.Cleanup], attempt.SecondaryErrors.Select(error => error.Phase));
        Assert.DoesNotContain(attempt.Artifacts, artifact => artifact.Kind == ArtifactKind.Log);
        Assert.NotEqual(0, _runs.Outcome.ExitCode);
        ReportSchema.AssertValidReport(_runs.Outcome.Document!);
    }

    [Fact]
    public void Fails_a_serial_groups_cleanup_when_a_members_file_cannot_be_written_keeping_each_error_on_its_own_member()
    {
        var attempt = _runs.MembersOutcome.Report.Run.SerialGroups[0].Attempts[0];
        Assert.Equal(E2E.Reports.AttemptStatus.Passed, attempt.Status);
        Assert.Equal(E2E.Reports.AttemptCleanup.Failed, attempt.Cleanup);
        Assert.Empty(attempt.SecondaryErrors);
        Assert.Equal(
            [
                [ErrorPhase.Cleanup],
                [ErrorPhase.Cleanup],
            ],
            attempt.Members.Select(member => member.SecondaryErrors.Select(error => error.Phase).ToArray())
        );
        Assert.NotEqual(0, _runs.MembersOutcome.ExitCode);
        ReportSchema.AssertValidReport(_runs.MembersOutcome.Document!);
    }

    /// <summary>The two runs of the describe's <c>beforeAll</c>.</summary>
    public sealed class Runs : IAsyncLifetime
    {
        internal RunOutcome Outcome = null!;
        internal RunOutcome MembersOutcome = null!;

        // Puts a file where the running attempt's `logs` directory goes, so no app log file can be written there.
        private static async Task Block(E2ESession session, string path)
        {
            var dir = session.Scope.ArtifactsDir!;
            _ = Directory.CreateDirectory(dir);
            await File.WriteAllTextAsync(Path.Combine(dir, "logs"), "a file where the directory goes");
            await session.Screen.NavigateAsync(path);
        }

        public async Task InitializeAsync()
        {
            var config = JsonSerializer.Serialize(new Dictionary<string, object> { ["trace"] = "on" });

            var project = RunProject.CreateProject();
            try
            {
                Outcome = await RunProject.RunExistingAsync(
                    project,
                    new RunProjectOptions
                    {
                        Tests = [new InMemoryTest("blocked", session => Block(session, "/block"))],
                        EngineHandle = EngineHandleAdapter.ToHandle(LoggingEngine()),
                        NoCache = true,
                        Config = config,
                    }
                );
            }
            finally
            {
                project.Cleanup();
            }

            var members = new InMemoryScope([], [], "members") { Serial = true };
            var membersProject = RunProject.CreateProject();
            try
            {
                MembersOutcome = await RunProject.RunExistingAsync(
                    membersProject,
                    new RunProjectOptions
                    {
                        Tests =
                        [
                            new InMemoryTest("first member", session => Block(session, "/block"))
                            {
                                Scopes = [members],
                            },
                            new InMemoryTest("second member", session => session.Screen.NavigateAsync("/two"))
                            {
                                Scopes = [members],
                            },
                        ],
                        EngineHandle = EngineHandleAdapter.ToHandle(LoggingEngine()),
                        NoCache = true,
                        Config = config,
                    }
                );
            }
            finally
            {
                membersProject.Cleanup();
            }
        }

        public Task DisposeAsync() => Task.CompletedTask;
    }
}
