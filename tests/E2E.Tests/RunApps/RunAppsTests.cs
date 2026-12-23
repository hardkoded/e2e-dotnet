// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Tests.ManagedProcess;

namespace E2E.Tests.RunApps;

/// <summary>
/// .NET-only: <c>RunApps</c> holds the services for the run of the test process, where upstream's runner starts them per run. No upstream
/// <c>it</c> covers it (<c>target-processes.test.ts</c> drives the runner, which the port lacks).
/// </summary>
public sealed class RunAppsTests
{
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
    public async Task Leaves_a_target_without_a_service_as_it_is()
    {
        var config = E2EConfig.Parse(
            """{ "targets": [{ "app": { "url": "http://127.0.0.1:3000" } }] }""",
            Path.GetTempPath(),
            _ => null
        );
        Assert.Same(config.Target, await E2E.RunApps.StartAsync(config, config.Target, null, CancellationToken.None));
    }

    [Fact]
    public async Task Stops_the_services_held_for_the_run_when_the_run_ends()
    {
        var config = ServeConfig();
        var started = await E2E.RunApps.StartAsync(config, config.Target, null, CancellationToken.None);
        Assert.True(await AppProgram.IsReachable(started.App.Url!));
        await E2E.RunApps.StopAllAsync();
        Assert.False(await AppProgram.IsReachable(started.App.Url!));
    }

    [Fact]
    public async Task Keeps_a_server_running_until_the_last_hold_on_it_is_released()
    {
        var config = ServeConfig();
        var (target, lease, _) = await E2E.RunApps.AcquireAsync(config, config.Target, null, CancellationToken.None);
        var held = await E2E.RunApps.StartAsync(config, config.Target, null, CancellationToken.None);
        Assert.Equal(target.App.Url, held.App.Url);

        // The run ends first: the lease still holds the server.
        await E2E.RunApps.StopAllAsync();
        Assert.True(await AppProgram.IsReachable(target.App.Url!));
        await lease.StopAsync(_ => { });
        await E2E.RunApps.DrainedAsync();
        Assert.False(await AppProgram.IsReachable(target.App.Url!));
    }

    private static E2EConfig ServeConfig()
    {
        var port = AppProgram.FreePort();
        return E2EConfig
            .Parse(
                """{ "targets": [{ "app": { "service": "app" } }] }""",
                Directory.CreateTempSubdirectory("e2e-runapps-").FullName,
                _ => null
            )
            .WithService(
                "app",
                Define.Server(
                    new ServerOptions
                    {
                        Executable = AppProgram.Executable,
                        Args = ["serve", port.ToString(System.Globalization.CultureInfo.InvariantCulture)],
                        Port = port,
                        InheritEnv = ["DOTNET_ROOT"],
                    }
                )
            );
    }
}
