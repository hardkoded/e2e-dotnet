// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.Core;
using E2E.Tests.ManagedProcess;
using E2E.Tests.ScreenshotAssertions;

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

    // .NET-only: upstream's runs do not pool services and its MCP pool runs in one process with one environment, so two holders of a config
    // with different run environments never meet there.
    [Fact]
    public async Task Shares_a_service_between_holders_with_the_same_environment_and_not_across_environments()
    {
        var config = SeedConfig();
        static Dictionary<string, string?> Env(string user) => new() { ["SEED_USER"] = user };
        var first = await E2E.RunApps.AcquireAsync(
            config,
            config.Target,
            null,
            CancellationToken.None,
            env: Env("ada")
        );
        var same = await E2E.RunApps.AcquireAsync(config, config.Target, null, CancellationToken.None, env: Env("ada"));
        var other = await E2E.RunApps.AcquireAsync(
            config,
            config.Target,
            null,
            CancellationToken.None,
            env: Env("grace")
        );
        try
        {
            Assert.Same(first.Services.Get<SeedValue>("seed"), same.Services.Get<SeedValue>("seed"));
            Assert.NotSame(first.Services.Get<SeedValue>("seed"), other.Services.Get<SeedValue>("seed"));
            Assert.Equal("ada", first.Services.Get<SeedValue>("seed").User);
            Assert.Equal("grace", other.Services.Get<SeedValue>("seed").User);
        }
        finally
        {
            await first.Processes.StopAsync(_ => { });
            await same.Processes.StopAsync(_ => { });
            await other.Processes.StopAsync(_ => { });
        }
    }

    // .NET-only: a multi-target run adds E2E_TARGET to each target's worker environment; the shared service gets the run's own environment.
    [Fact]
    public async Task Shares_one_service_across_the_targets_of_a_run_under_the_runs_own_environment()
    {
        var seen = new List<(string? User, bool HasTarget)>();
        var config = E2EConfig.Parse("{}", Directory.CreateTempSubdirectory("e2e-runapps-").FullName, _ => null);
        var seed = Define.DefineService(context =>
        {
            seen.Add((context.Env["SEED_USER"], context.Env.ContainsKey("E2E_TARGET")));
            return Once(new SeedValue(context.Env["SEED_USER"]!));
        });
        var outcome = await Runner.RunAsync(
            new RunOptions
            {
                Cwd = config.ProjectRoot,
                RawConfig = """
                { "cache": "off", "targets": [
                  { "name": "chromium", "platform": "web", "app": { "url": "http://127.0.0.1:3000" } },
                  { "name": "firefox", "platform": "web", "app": { "url": "http://127.0.0.1:3000" } }
                ] }
                """,
                Tests = new InMemoryTests(RunProject.SuiteFile, [new("passes", _ => Task.CompletedTask)]),
                Env = new Dictionary<string, string?> { ["CI"] = "", ["SEED_USER"] = "ada" },
                EngineDefinition = new CoreFakeEngine().Engine,
                Services = new Dictionary<string, Service> { ["seed"] = seed },
            }
        );

        Assert.Equal(0, outcome.ExitCode);
        Assert.Equal([("ada", false)], seen);
    }

    // .NET-only: upstream's runner has no test base class whose run environment is overridden in code.
    [Fact]
    public async Task Gives_a_service_the_run_environment_a_fixture_resolves_against()
    {
        var seen = new TaskCompletionSource<string>();
        var config = FixtureSeedConfig(user => seen.TrySetResult(user));
        var fixture = new EnvironmentFixture(config);
        try
        {
            await fixture.StartAsync();
            Assert.Equal("ada", await seen.Task);
        }
        finally
        {
            await fixture.FinishAsync();
            await E2E.RunApps.StopAsync(config, _ => { });
        }
    }

    private static E2EConfig SeedConfig() =>
        E2EConfig
            .Parse(
                """{ "targets": [{ "name": "fake", "platform": "web", "app": { "url": "http://127.0.0.1:3000" } }] }""",
                Directory.CreateTempSubdirectory("e2e-runapps-").FullName,
                _ => null
            )
            .WithService("seed", Define.DefineService(context => Once(new SeedValue(context.Env["SEED_USER"]!))));

    private static E2EConfig FixtureSeedConfig(Action<string> record) =>
        E2EConfig
            .Parse(
                """{ "targets": [{ "name": "fake", "platform": "web", "app": { "url": "http://127.0.0.1:3000" } }] }""",
                Directory.CreateTempSubdirectory("e2e-runapps-").FullName,
                _ => null
            )
            .WithService("seed", Define.DefineService(context => Seeding(context, record)));

    private static async IAsyncEnumerable<SeedValue> Once(SeedValue value)
    {
        await Task.Yield();
        yield return value;
    }

    private static async IAsyncEnumerable<SeedValue> Seeding(ServiceStartContext context, Action<string> record)
    {
        await Task.Yield();
        record(context.Env["SEED_USER"]!);
        yield return new SeedValue(context.Env["SEED_USER"]!);
    }

    private sealed record SeedValue(string User);

    private sealed class EnvironmentFixture(E2EConfig config) : E2EFixture
    {
        protected override E2EConfig Config => config;

        protected override IEngineDefinition? CreateEngineDefinition() => new ScreenEngine().Engine;

        protected override string? BaseUrl => "https://screen.test";

        protected override IReadOnlyDictionary<string, string?> RunEnvironment { get; } =
            new Dictionary<string, string?> { ["SEED_USER"] = "ada" };

        protected override CacheMode CacheMode => CacheMode.Off;

        protected override ResolvedRecording Trace => new(RecordingMode.Off, RecordingSource.Target);

        public Task StartAsync() =>
            StartSessionAsync("fixture environment", 1, null, () => false, CancellationToken.None);

        public async Task FinishAsync()
        {
            if (TakeSession() is { } session)
            {
                session.Complete();
                await session.DisposeAsync();
            }
        }
    }
}
