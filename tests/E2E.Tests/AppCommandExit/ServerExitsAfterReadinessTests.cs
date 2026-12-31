// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Reports;
using E2E.Tests.ManagedProcess;
using static E2E.Tests.AppCommandExit.ServerExits;
using static E2E.Tests.FixturePool.FixturePoolSupport;

namespace E2E.Tests.AppCommandExit;

/// <summary>
/// Upstream's <c>describe('server exits after readiness')</c> in <c>app-command-exit.test.ts</c> (e2e-inc/e2e#3168). A run here runs its
/// targets one after another and its tests in one process, so the tests that need two targets at once, or a worker that is killed, are partial
/// and named so.
/// </summary>
[Collection(E2E.Tests.SessionSecrecy.SharedSecretsCollection.Name)]
public sealed class ServerExitsAfterReadinessTests
{
    private const string Secret = "app-exit-test-secret-42";

    [Fact]
    public async Task Partial_Delivers_an_app_exit_buffered_while_another_app_is_still_starting()
    {
        var project = RunProject.CreateProject();
        try
        {
            var portA = AppProgram.FreePort();
            var portB = AppProgram.FreePort();
            // The exit comes while the target's next service is still starting.
            var appA = AppServer(portA, "1", "a-");
            var slow = Define.DefineService(
                _ => AfterExit(project, "a-"),
                autoStart: false,
                needs: new Dictionary<string, Service> { ["app-a"] = appA }
            );
            var ran = new List<string>();
            InMemoryTest Recording(string title) => new(title, session =>
                {
                    ran.Add(session.Target + " " + title);
                    return Task.CompletedTask;
                });

            var outcome = await RunAsync(
                project,
                """
                { "cache": "off", "targets": [
                  { "name": "a", "platform": "web", "app": { "service": "app-a" }, "needs": { "slow": {} } },
                  { "name": "b", "platform": "web", "app": { "service": "app-b" } }
                ] }
                """,
                new Dictionary<string, Service>
                {
                    ["app-a"] = appA,
                    ["slow"] = slow,
                    ["app-b"] = AppServer(portB, "1", "b-"),
                },
                Recording("first test"),
                Recording("queued test")
            );

            Assert.Equal(3, outcome.ExitCode);
            var error = Assert.Single(outcome.Report.Run.Errors);
            Assert.Equal("APP_UNREACHABLE", error.Code);
            Assert.Contains("service \"app-a\": the server exited with code 1 after becoming ready", error.Message);
            Assert.Equal([ResultStatus.Skipped, ResultStatus.Skipped], StatusesOf(outcome, "a"));
            Assert.All(SkipReasonsOf(outcome, "a"), reason =>
                Assert.Equal("service \"app-a\": the server exited with code 1 after becoming ready", reason)
            );
            Assert.Equal([ResultStatus.Passed, ResultStatus.Passed], StatusesOf(outcome, "b"));
            Assert.Equal(["b first test", "b queued test"], ran);
        }
        finally
        {
            project.Cleanup();
        }
    }

    private static async IAsyncEnumerable<object> AfterExit(FixtureProject project, string control)
    {
        Write(project, control + "exit-now");
        await WaitForExit(project, control);
        // The report follows the exit once the process output has drained.
        await Task.Delay(TimeSpan.FromSeconds(1));
        yield return new object();
    }

    // Upstream words SIGTERM "was terminated by SIGTERM"; .NET gives a signal's exit as the code 128 + the signal.
    [Theory]
    [InlineData("1", "exited with code 1")]
    [InlineData("0", "exited with code 0")]
    [InlineData("SIGTERM", "exited with code 143")]
    public async Task Fails_the_run_and_stops_queued_tests_after(string mode, string detail)
    {
        if (mode == "SIGTERM" && OperatingSystem.IsWindows())
        {
            return;
        }

        var project = RunProject.CreateProject();
        try
        {
            var queuedRan = false;
            var outcome = await RunAsync(
                project,
                ConfigOf(("managed-app", "managed-app"))
                    .Replace(
                        "\"cache\": \"off\",",
                        "\"cache\": \"off\", \"secrets\": { \"appSecret\": \"" + Secret + "\" },",
                        StringComparison.Ordinal
                    ),
                new Dictionary<string, Service>
                {
                    ["managed-app"] = AppServer(AppProgram.FreePort(), mode, "", Secret),
                },
                new InMemoryTest("waits while the app exits", async _ =>
                {
                    Write(project, "exit-now");
                    await Forever();
                }),
                new InMemoryTest("queued test", _ =>
                {
                    queuedRan = true;
                    return Task.CompletedTask;
                })
            );

            Assert.True(Exists(project, "exit-now"));
            Assert.Contains(
                "app exiting intentionally: " + Secret,
                await File.ReadAllTextAsync(Path.Combine(project.Dir, ".e2e/logs/app.log"))
            );
            Assert.Equal(3, outcome.ExitCode);
            var error = Assert.Single(outcome.Report.Run.Errors);
            Assert.Equal("APP_UNREACHABLE", error.Code);
            Assert.Equal(E2E.Reports.ErrorCategory.Infrastructure, error.Category);
            Assert.Contains("service \"managed-app\": the server " + detail, error.Message);
            Assert.Contains("app output 29", error.Message);
            Assert.Contains("app exiting intentionally: <secret:appSecret>", error.Message);
            Assert.DoesNotContain("app output 0\n", error.Message);
            Assert.DoesNotContain(Secret, outcome.Document!.ToJsonString());
            Assert.False(queuedRan);
            Assert.Equal(
                [("managed-app", ResultStatus.Interrupted), ("managed-app", ResultStatus.Skipped)],
                Statuses(outcome)
            );
        }
        finally
        {
            project.Cleanup();
        }
    }

    // No worker is killed here, so upstream's `cleanup: 'forced'` is left out, and the test blocks without holding its thread.
    [Fact]
    public async Task Partial_Records_a_blocked_active_test_as_interrupted_when_the_app_exit_forces_its_worker_to_be_killed()
    {
        var project = RunProject.CreateProject();
        try
        {
            var queuedRan = false;
            var outcome = await RunAsync(
                project,
                ConfigOf(("a", "a")),
                new Dictionary<string, Service> { ["a"] = AppServer(AppProgram.FreePort(), "1", "a-") },
                new InMemoryTest("blocked active test", async _ =>
                {
                    Write(project, "a-exit-now");
                    await Forever();
                }),
                new InMemoryTest("queued test", _ =>
                {
                    queuedRan = true;
                    return Task.CompletedTask;
                })
            );

            Assert.Equal(3, outcome.ExitCode);
            Assert.Equal(["APP_UNREACHABLE"], outcome.Report.Run.Errors.Select(error => error.Code));
            var active = outcome.Model!.Run.Results.Single(result => result.TitlePath[^1] == "blocked active test");
            Assert.Equal(ResultStatus.Interrupted, active.Status);
            Assert.Equal([E2E.Internal.AttemptStatus.Interrupted], active.Attempts.Select(attempt => attempt.Status));
            Assert.Equal([ResultStatus.Interrupted, ResultStatus.Skipped], StatusesOf(outcome, "a"));
            Assert.False(queuedRan);
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Fact]
    public async Task Returns_the_infrastructure_exit_code_when_app_death_interrupts_a_serial_group()
    {
        var project = RunProject.CreateProject();
        try
        {
            var queuedRan = false;
            var group = new InMemoryScope([], [], "dependent group") { Serial = true };
            var outcome = await RunAsync(
                project,
                ConfigOf(("a", "a")),
                new Dictionary<string, Service> { ["a"] = AppServer(AppProgram.FreePort(), "1", "a-") },
                new InMemoryTest("active member", async _ =>
                {
                    Write(project, "a-exit-now");
                    await Forever();
                }) { Scopes = [group] },
                new InMemoryTest("queued member", _ =>
                {
                    queuedRan = true;
                    return Task.CompletedTask;
                }) { Scopes = [group] }
            );

            Assert.True(Exists(project, "a-exit-now"));
            Assert.Equal(3, outcome.ExitCode);
            Assert.Equal([ResultStatus.Interrupted], outcome.Model!.Run.SerialGroups.Select(serial => serial.Status));
            Assert.Equal(["APP_UNREACHABLE"], outcome.Report.Run.Errors.Select(error => error.Code));
            Assert.False(queuedRan);
        }
        finally
        {
            project.Cleanup();
        }
    }

    // The run stops its services before it finishes its engines, so a worker fixture's teardown stands where upstream's engine disposal does: after
    // the last test, while the server still runs.
    [Fact]
    public async Task Partial_Keeps_a_passing_run_successful_when_the_app_exits_during_engine_disposal()
    {
        var project = RunProject.CreateProject();
        try
        {
            var disposed = Fixture(
                "disposed",
                async (_, use) =>
                {
                    await use("disposed");
                    Write(project, "exit-now");
                    await WaitForExit(project, "");
                },
                new FixtureOptions(Scope: FixtureScope.Worker)
            );

            var outcome = await RunAsync(
                project,
                ConfigOf(("finished", "app")),
                new Dictionary<string, Service> { ["app"] = AppServer(AppProgram.FreePort(), "1", "") },
                new InMemoryTest("passes before disposal", _ => Task.CompletedTask) { WorkerFixtures = [disposed] }
            );

            Assert.True(Exists(project, "exit-now"));
            Assert.Equal([("finished", ResultStatus.Passed)], Statuses(outcome));
            Assert.Empty(outcome.Report.Run.Errors);
            Assert.Equal(0, outcome.ExitCode);
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Fact]
    public async Task Partial_Interrupts_only_the_exited_app_target_and_lets_another_target_finish_running_and_queued_tests()
    {
        var project = RunProject.CreateProject();
        try
        {
            var portB = AppProgram.FreePort();
            var ran = new List<string>();
            var outcome = await RunAsync(
                project,
                ConfigOf(("a", "a"), ("b", "b")),
                new Dictionary<string, Service>
                {
                    ["a"] = AppServer(AppProgram.FreePort(), "1", "a-"),
                    ["b"] = AppServer(portB, "1", "b-"),
                },
                new InMemoryTest("running test", async session =>
                {
                    if (session.Target == "a")
                    {
                        Write(project, "a-exit-now");
                        await Forever();
                    }

                    using var client = new HttpClient();
                    using var response = await client.GetAsync(
                        new Uri($"http://127.0.0.1:{portB.ToString(System.Globalization.CultureInfo.InvariantCulture)}")
                    );
                    response.EnsureSuccessStatusCode();
                    ran.Add("b finished");
                }),
                new InMemoryTest("queued test", session =>
                {
                    ran.Add(session.Target + " queued");
                    return Task.CompletedTask;
                })
            );

            Assert.Equal(3, outcome.ExitCode);
            var error = Assert.Single(outcome.Report.Run.Errors);
            Assert.Equal("APP_UNREACHABLE", error.Code);
            Assert.Contains("service \"a\": the server exited with code 1", error.Message);
            Assert.Equal([ResultStatus.Interrupted, ResultStatus.Skipped], StatusesOf(outcome, "a"));
            Assert.Contains("service \"a\": the server exited with code 1", SkipReasonsOf(outcome, "a")[1]);
            Assert.Equal([ResultStatus.Passed, ResultStatus.Passed], StatusesOf(outcome, "b"));
            Assert.Equal(["b finished", "b queued"], ran);
        }
        finally
        {
            project.Cleanup();
        }
    }

    // The targets run one after another here: the second starts after the exit, so none of its tests run at all.
    [Fact]
    public async Task Partial_Stops_every_target_sharing_the_exited_server_and_starts_that_server_only_once()
    {
        var project = RunProject.CreateProject();
        try
        {
            var queuedRan = false;
            var outcome = await RunAsync(
                project,
                ConfigOf(("a", "shared"), ("b", "shared")),
                new Dictionary<string, Service> { ["shared"] = AppServer(AppProgram.FreePort(), "1", "shared-") },
                new InMemoryTest("running test", async _ =>
                {
                    Write(project, "shared-exit-now");
                    await Forever();
                }),
                new InMemoryTest("queued test", _ =>
                {
                    queuedRan = true;
                    return Task.CompletedTask;
                })
            );

            Assert.Equal("shared-\n", await File.ReadAllTextAsync(Path.Combine(project.Dir, "starts")));
            Assert.Equal(3, outcome.ExitCode);
            var error = Assert.Single(outcome.Report.Run.Errors);
            Assert.Equal("APP_UNREACHABLE", error.Code);
            Assert.Contains("service \"shared\": the server exited with code 1", error.Message);
            Assert.Equal([ResultStatus.Interrupted, ResultStatus.Skipped], StatusesOf(outcome, "a"));
            Assert.Equal([ResultStatus.Skipped, ResultStatus.Skipped], StatusesOf(outcome, "b"));
            Assert.Contains("service \"shared\": the server exited with code 1", SkipReasonsOf(outcome, "a")[1]);
            Assert.All(SkipReasonsOf(outcome, "b"), reason =>
                Assert.Contains("service \"shared\": the server exited with code 1", reason)
            );
            Assert.False(queuedRan);
        }
        finally
        {
            project.Cleanup();
        }
    }
}
