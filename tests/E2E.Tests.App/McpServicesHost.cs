// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E;
using E2E.Cli;

/// <summary>
/// The host of the stdin-close tests of <c>describe('e2e mcp')</c> in upstream's <c>services.test.ts</c>. Upstream's <c>e2e.config.ts</c> declares
/// the services and <c>e2e mcp</c> imports it; the port's config file cannot hold a service, so this runs the CLI's own <c>e2e mcp</c> server
/// (<c>McpCommand</c>, stdio, stdin, SIGTERM and all) over a code config that declares the same ones: <c>logged</c> is upstream's <c>CONFIG</c>
/// (<c>alpha</c> and <c>beta</c> from <c>SERVICES</c>), <c>slow</c> is the config of the test where <c>beta</c> never finishes starting and
/// <c>alpha</c> takes 3 seconds to stop, <c>held</c> and <c>held-unready</c> are upstream's <c>heldAppProject</c> (the app holds its stop until
/// <c>release-stop</c> appears, a second target <c>independent</c> shares no app; <c>held-unready</c> polls a path that never answers). Every event goes to <c>events.log</c> in <paramref name="dir"/>.
/// </summary>
internal static class McpServicesHost
{
    public static async Task<int> RunAsync(string dir, int port, string mode)
    {
        Environment.CurrentDirectory = dir;
        var events = Path.Combine(dir, "events.log");
        void Log(string line) => File.AppendAllText(events, line + "\n");

        var slow = mode == "slow";
        var held = mode is "held" or "held-unready";
        var ready = mode != "held-unready";
        var executable = Path.Combine(
            AppContext.BaseDirectory,
            "E2E.Tests.App" + (OperatingSystem.IsWindows() ? ".exe" : "")
        );
        return await McpCommand
            .RunAsync(
                new McpCommandOptions
                {
                    LoadConfig = _ => Task.FromResult(Build(dir, port, slow, held, ready, executable, Log)),
                    MaxSessions = 2, // upstream spawns `e2e mcp --max-sessions 2`
                },
                CancellationToken.None
            )
            .ConfigureAwait(false);
    }

    private sealed record Alpha(string Url);

    /// <summary>A fresh config for each load, as a config file loads.</summary>
    private static E2EConfig Build(
        string dir,
        int port,
        bool slow,
        bool held,
        bool ready,
        string executable,
        Action<string> log
    )
    {
        var name = held ? "fake" : "kiosk";
        var config = E2EConfig.Parse(
            $$"""{ "targets": [{ "name": "{{name}}", "platform": "web", "app": { "service": "app" } }] }""",
            dir,
            _ => null
        );
        config = config.WithTarget(name, new E2E.Cli.Tests.Helpers.FakeEngine().Handle);
        if (held)
        {
            config = config.WithTarget("independent", new E2E.Cli.Tests.Helpers.FakeEngine().Handle);
        }

        var alpha = slow ? Slow(log) : Logged("alpha", log);
        var beta = slow ? Never(log) : Logged("beta", log);
        return config
            .WithService("alpha", alpha)
            .WithService("beta", beta)
            .WithService(
                "app",
                Define.Server(
                    new ServerOptions
                    {
                        Executable = executable,
                        Args =
                        [
                            held ? "serve-events-hold" : "serve-events",
                            port.ToString(System.Globalization.CultureInfo.InvariantCulture),
                            Path.Combine(dir, "events.log"),
                        ],
                        Port = port,
                        ReadyPath = ready ? "/" : "/never-ready",
                        Needs = new Dictionary<string, Service> { ["alpha"] = alpha, ["beta"] = beta },
                        StartupTimeout = held ? TimeSpan.FromSeconds(60) : null,
                        ShutdownTimeout = TimeSpan.FromSeconds(held ? 15 : 2),
                        // As upstream's heldAppProject: only the target that opens the app holds it.
                        AutoStart = !held,
                        InheritEnv = ["DOTNET_ROOT"],
                        EnvFunction = (context, _) =>
                        {
                            log("env");
                            return Task.FromResult<IReadOnlyDictionary<string, string?>>(
                                new Dictionary<string, string?>
                                {
                                    ["PORT"] = context.Port.ToString(System.Globalization.CultureInfo.InvariantCulture),
                                    ["ALPHA_URL"] = context.Services.Get<Alpha>("alpha").Url,
                                }
                            );
                        },
                    }
                )
            );
    }

    /// <summary>Upstream's <c>logged(name)</c>: logs its start and its stop.</summary>
    private static Service Logged(string name, Action<string> log) => Define.DefineService(_ => RunLogged(name, log));

    private static async IAsyncEnumerable<Alpha> RunLogged(string name, Action<string> log)
    {
        log($"start {name}");
        await Task.Yield();
        yield return new Alpha($"http://{name}.test");
        log($"stop {name}");
    }

    /// <summary>Upstream's <c>alpha</c> of the slow test: yields at once, then takes 3 seconds (longer than the CLI waits for leftover work) to stop.</summary>
    private static Service Slow(Action<string> log) => Define.DefineService(_ => RunSlow(log));

    private static async IAsyncEnumerable<Alpha> RunSlow(Action<string> log)
    {
        log("start alpha");
        await Task.Yield();
        yield return new Alpha("http://alpha.test");
        await Task.Delay(3000);
        log("stop alpha");
    }

    /// <summary>Upstream's <c>beta</c> of the slow test: waits 60 seconds, or until its signal aborts, before it yields.</summary>
    private static Service Never(Action<string> log) => Define.DefineService(context => RunNever(context, log));

    private static async IAsyncEnumerable<Alpha> RunNever(ServiceStartContext context, Action<string> log)
    {
        log("start beta");
        await Task.Delay(TimeSpan.FromSeconds(60), context.Signal);
        yield return new Alpha("http://beta.test");
    }
}
