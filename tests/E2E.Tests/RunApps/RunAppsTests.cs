// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Tests.ManagedProcess;

namespace E2E.Tests.RunApps;

/// <summary>
/// .NET-only: <c>RunApps</c> holds the app command for the run of the test process, where upstream's runner starts it per run. No upstream
/// <c>it</c> covers it (<c>target-processes.test.ts</c> drives the runner, which the port lacks).
/// </summary>
public sealed class RunAppsTests
{
    [Fact]
    public async Task Starts_the_command_on_the_free_port_the_url_asked_for_and_keeps_it_for_the_next_caller()
    {
        var config = E2EConfig.Parse(
            $$"""
            { "targets": [{ "app": { "url": "http://127.0.0.1:0",
              "command": { "executable": {{JsonSerializer.Serialize(
                AppProgram.Executable
            )}}, "args": ["serve", "{port}"], "startupTimeout": 20000, "inheritEnv": ["DOTNET_ROOT"] } } }] }
            """,
            Directory.CreateTempSubdirectory("e2e-runapps-").FullName,
            _ => null
        );
        var notices = new List<string>();
        var first = await E2E.RunApps.StartAsync(config, config.Target, notices.Add, CancellationToken.None);
        Assert.NotEqual("http://127.0.0.1:0/", first.App.Url);
        Assert.True(await AppProgram.IsReachable(first.App.Url!));

        // A later test, explore, or MCP session finds it running on the same port.
        var second = await E2E.RunApps.StartAsync(config, config.Target, notices.Add, CancellationToken.None);
        Assert.Equal(first.App.Url, second.App.Url);
        Assert.Empty(notices);
    }

    [Fact]
    public async Task Fails_the_target_once_its_app_has_exited_instead_of_starting_it_again()
    {
        var config = E2EConfig.Parse(
            $$"""
            { "targets": [{ "app": { "url": "http://127.0.0.1:0",
              "command": { "executable": {{JsonSerializer.Serialize(
                AppProgram.Executable
            )}}, "args": ["serve-for", "{port}", "6000"], "startupTimeout": 20000, "inheritEnv": ["DOTNET_ROOT"] } } }] }
            """,
            Directory.CreateTempSubdirectory("e2e-runapps-").FullName,
            _ => null
        );
        var first = await E2E.RunApps.StartAsync(config, config.Target, null, CancellationToken.None);
        Assert.True(await AppProgram.IsReachable(first.App.Url!));

        var failures = E2E.RunApps.FailuresOf(config);
        var failed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var registration = failures.SignalFor(config.Target.Name).Register(() => failed.TrySetResult());
        await failed.Task.WaitAsync(TimeSpan.FromSeconds(30));

        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            E2E.RunApps.StartAsync(config, config.Target, null, CancellationToken.None)
        );
        Assert.Equal("APP_UNREACHABLE", failure.Code);
        Assert.Contains("exited with code 0 after becoming ready", failure.Message);

        // The next run starts it afresh.
        await E2E.RunApps.StopAsync(config, _ => { });
        E2E.RunApps.ForgetFailures(config);
        var second = await E2E.RunApps.StartAsync(config, config.Target, null, CancellationToken.None);
        Assert.True(await AppProgram.IsReachable(second.App.Url!));
        await E2E.RunApps.StopAsync(config, _ => { });
    }

    [Fact]
    public async Task Skips_the_queued_tests_of_a_discovered_run_once_a_service_reports_a_failure()
    {
        Action? crash = null;
        var queue = Define.DefineService(context => Crashable(context, value => crash = value));
        var config = E2EConfig
            .Parse(
                """{ "targets": [{ "app": { "url": "http://127.0.0.1:3000" } }] }""",
                Directory.CreateTempSubdirectory("e2e-runapps-").FullName,
                _ => null
            )
            .WithService("queue", queue);
        DiscoveredTest Test(string title) => new("tests." + title, "tests", "a", title, []);
        var ran = new List<string>();

        var outcome = await Runner.RunDiscoveredAsync(config, [Test("running"), Test("queued")], async test =>
        {
            ran.Add(test.Title);
            crash!();
            await new TaskCompletionSource().Task;
        });

        Assert.Equal(["running"], ran);
        Assert.Equal(
            [("running", E2E.Reports.ResultStatus.Interrupted), ("queued", E2E.Reports.ResultStatus.Skipped)],
            outcome
                .Report.Run.Results.OrderByDescending(result => result.TitlePath[^1])
                .Select(result => (result.TitlePath[^1], result.Status))
        );
        Assert.Equal(["APP_UNREACHABLE"], outcome.Report.Run.Errors.Select(error => error.Code));
        Assert.Equal(3, outcome.ExitCode);
    }

    private static async IAsyncEnumerable<object> Crashable(ServiceStartContext context, Action<Action> expose)
    {
        await Task.Yield();
        expose(() => context.Fail(new InvalidOperationException("the queue disconnected")));
        yield return new object();
    }

    [Fact]
    public async Task Leaves_a_target_without_a_command_as_it_is()
    {
        var config = E2EConfig.Parse(
            """{ "targets": [{ "app": { "url": "http://127.0.0.1:3000" } }] }""",
            Path.GetTempPath(),
            _ => null
        );
        Assert.Same(config.Target, await E2E.RunApps.StartAsync(config, config.Target, null, CancellationToken.None));
    }

    [Fact]
    public async Task Names_APP_UNREACHABLE_when_the_command_exits_before_the_app_answers()
    {
        var config = E2EConfig.Parse(
            $$"""
            { "targets": [{ "app": { "url": "http://127.0.0.1:0",
              "command": { "executable": {{JsonSerializer.Serialize(
                AppProgram.Executable
            )}}, "args": ["exit", "3"], "startupTimeout": 20000, "inheritEnv": ["DOTNET_ROOT"] } } }] }
            """,
            Directory.CreateTempSubdirectory("e2e-runapps-").FullName,
            _ => null
        );
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            E2E.RunApps.StartAsync(config, config.Target, null, CancellationToken.None)
        );
        Assert.Equal("APP_UNREACHABLE", failure.Code);

        // The failed start is not remembered: the next caller starts afresh and fails the same way.
        await Assert.ThrowsAsync<EngineException>(() =>
            E2E.RunApps.StartAsync(config, config.Target, null, CancellationToken.None)
        );
    }

    [Fact]
    public async Task Stops_the_commands_held_for_the_run_when_the_run_ends()
    {
        var config = ServeConfig();
        var started = await E2E.RunApps.StartAsync(config, config.Target, null, CancellationToken.None);
        Assert.True(await AppProgram.IsReachable(started.App.Url!));
        await E2E.RunApps.StopAllAsync();
        Assert.False(await AppProgram.IsReachable(started.App.Url!));
    }

    [Fact]
    public async Task Keeps_a_command_running_until_the_last_hold_on_it_is_released()
    {
        var config = ServeConfig();
        var (target, lease) = await E2E.RunApps.AcquireAsync(config, config.Target, null, CancellationToken.None);
        var held = await E2E.RunApps.StartAsync(config, config.Target, null, CancellationToken.None);
        Assert.Equal(target.App.Url, held.App.Url);

        // The run ends first: the lease still holds the command.
        await E2E.RunApps.StopAllAsync();
        Assert.True(await AppProgram.IsReachable(target.App.Url!));
        await lease.StopAsync(_ => { });
        Assert.False(await AppProgram.IsReachable(target.App.Url!));
    }

    private static E2EConfig ServeConfig() =>
        E2EConfig.Parse(
            $$"""
            { "targets": [{ "app": { "url": "http://127.0.0.1:0",
              "command": { "executable": {{JsonSerializer.Serialize(
                AppProgram.Executable
            )}}, "args": ["serve", "{port}"], "startupTimeout": 20000, "inheritEnv": ["DOTNET_ROOT"] } } }] }
            """,
            Directory.CreateTempSubdirectory("e2e-runapps-").FullName,
            _ => null
        );
}
