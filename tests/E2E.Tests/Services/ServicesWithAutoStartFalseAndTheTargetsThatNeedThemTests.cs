// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Tests.ManagedProcess;

namespace E2E.Tests.Services;

/// <summary>
/// Upstream's <c>describe('services with autoStart: false and the targets that need them')</c> in <c>services.test.ts</c>
/// (e2e-inc/e2e#3223), except tests that need a worker process or a run of several targets at once: the port runs one target per process
/// and a test in the process that started the services, so those tests are partial and named so.
/// </summary>
[Collection(E2E.Tests.SessionSecrecy.SharedSecretsCollection.Name)]
public sealed class ServicesWithAutoStartFalseAndTheTargetsThatNeedThemTests
{
    private static readonly DiscoveredTest Passes = new(
        "E2E.Tests.Services.a",
        "E2E.Tests.Services",
        "a",
        "passes",
        []
    );

    private sealed record Logged(string Url, Func<string, Task> Record);

    private sealed record PongClient(Func<string> Ping);

    private sealed record ClientHolder(PongClient Client);

    private sealed class Project
    {
        public string Dir { get; } = Directory.CreateTempSubdirectory("e2e-services-").FullName;

        public string Events => Path.Combine(Dir, "events.log");

        public void Log(string line)
        {
            lock (this)
            {
                File.AppendAllText(Events, line + "\n");
            }
        }

        public string[] Lines()
        {
            try
            {
                return File.ReadAllText(Events).Trim().Split('\n');
            }
            catch (FileNotFoundException)
            {
                return [];
            }
        }
    }

    private static Service LoggedService(Project project, string name, bool? autoStart = null, bool failing = false) =>
        Define.DefineService(_ => Run(project, name, failing), autoStart: autoStart);

    private static async IAsyncEnumerable<object> Run(Project project, string name, bool failing)
    {
        project.Log("start " + name);
        await Task.Yield();
        if (failing)
        {
            throw new InvalidOperationException(name + " is down");
        }

        yield return new Logged("http://" + name + ".test", what =>
        {
            project.Log(name + " record " + what);
            return Task.CompletedTask;
        });
        project.Log("stop " + name);
    }

    private static IReadOnlyList<(string Name, Service Service)> LoggedServices(Project project) =>
        [
            ("alpha", LoggedService(project, "alpha")),
            ("beta", LoggedService(project, "beta", false)),
            ("gamma", LoggedService(project, "gamma", false)),
        ];

    // A config with the given targets (name, needs, optional app declaration) and services in key order.
    private static E2EConfig ConfigOf(
        Project project,
        (string Name, string[] Needs, string? App)[] targets,
        IReadOnlyList<(string Name, Service Service)> services,
        string? selected = null
    )
    {
        var entries = string.Join(
            ", ",
            targets.Select(target =>
                "{ \"name\": \""
                + target.Name
                + "\", \"needs\": { "
                + string.Join(", ", target.Needs.Select(need => "\"" + need + "\": true"))
                + " }"
                + (target.App is null ? "" : ", " + target.App)
                + " }"
            )
        );
        var config = E2EConfig.Parse("{ \"targets\": [" + entries + "] }", project.Dir, name =>
            name == "E2E_TARGET" ? selected ?? targets[0].Name : null
        );
        foreach (var (name, service) in services)
        {
            config = config.WithService(name, service);
        }

        return config;
    }

    private static string AppJson(Project project, int port, string url, string mode = "serve-events") =>
        "\"app\": { \"url\": "
        + JsonSerializer.Serialize(url)
        + ", \"command\": { \"executable\": "
        + JsonSerializer.Serialize(AppProgram.Executable)
        + ", \"args\": "
        + JsonSerializer.Serialize(
            new[] { mode, port.ToString(System.Globalization.CultureInfo.InvariantCulture), project.Events }
        )
        + ", \"shutdownTimeout\": 2000, \"inheritEnv\": [\"DOTNET_ROOT\"] } }";

    private static string[] Sees(E2EConfig config, string targetName)
    {
        var target = config.Targets.First(target => target.Name == targetName);
        var seen = TargetServiceValues.Of(E2E.RunApps.ServicesOf(config), config.ServiceEntries, target);
        return [.. seen.Keys];
    }

    private static Task<RunOutcome> RunSeeing(E2EConfig config, Project project, string[] targets) =>
        Runner.RunDiscoveredAsync(config, [Passes], _ =>
        {
            foreach (var target in targets)
            {
                project.Log(target + " sees " + string.Join(",", Sees(config, target)));
            }

            return Task.CompletedTask;
        });

    private static IReadOnlyList<(string Code, string Message)> RunErrors(RunOutcome outcome) =>
        [.. outcome.Report.Run.Errors.Select(error => (error.Code, error.Message))];

    [Fact]
    public async Task Partial_Starts_a_service_with_autoStart_false_only_for_a_target_that_needs_it_and_hides_it_from_the_other_targets()
    {
        var project = new Project();
        var config = ConfigOf(
            project,
            [("web", ["beta"], null), ("ios", [], null)],
            LoggedServices(project),
            selected: "web"
        );

        var outcome = await RunSeeing(config, project, ["web", "ios"]);

        Assert.Empty(RunErrors(outcome));
        var lines = project.Lines();
        Assert.Equal(["start alpha", "start beta"], lines.Take(2));
        Assert.Equal(["ios sees alpha", "web sees alpha,beta"], lines.Skip(2).Take(2).Order(StringComparer.Ordinal));
        Assert.Equal(["stop beta", "stop alpha"], lines.Skip(4));
    }

    [Fact]
    public async Task Partial_Reads_a_hidden_service_named_like_an_Object_member_as_undefined()
    {
        var project = new Project();
        var config = ConfigOf(
            project,
            [("web", [], null)],
            [
                ("alpha", LoggedService(project, "alpha")),
                ("toString", LoggedService(project, "toString", false)),
                ("constructor", LoggedService(project, "constructor", false)),
            ]
        );

        var outcome = await Runner.RunDiscoveredAsync(config, [Passes], _ =>
        {
            var seen = TargetServiceValues.Of(E2E.RunApps.ServicesOf(config), config.ServiceEntries, config.Targets[0]);
            project.Log(
                "toString "
                    + (seen.ContainsKey("toString") ? "defined" : "undefined")
                    + ", constructor "
                    + (seen.ContainsKey("constructor") ? "defined" : "undefined")
                    + ", own alpha "
                    + seen.ContainsKey("alpha").ToString().ToLowerInvariant()
                    + ", keys "
                    + string.Join(",", seen.Keys)
            );
            return Task.CompletedTask;
        });

        Assert.Empty(RunErrors(outcome));
        Assert.Equal(
            ["start alpha", "toString undefined, constructor undefined, own alpha true, keys alpha", "stop alpha"],
            project.Lines()
        );
    }

    [Fact]
    public async Task Partial_Hides_a_service_from_a_target_that_does_not_need_it_and_calls_the_functions_of_the_one_it_sees()
    {
        var project = new Project();
        var config = ConfigOf(
            project,
            [("web", ["beta"], null), ("ios", ["alpha"], null)],
            [
                ("alpha", LoggedService(project, "alpha", false)),
                ("beta", LoggedService(project, "beta", false)),
                ("toString", LoggedService(project, "toString", false)),
            ],
            selected: "web"
        );

        var outcome = await Runner.RunDiscoveredAsync(config, [Passes], async _ =>
        {
            var seen = TargetServiceValues.Of(E2E.RunApps.ServicesOf(config), config.ServiceEntries, config.Targets[0]);
            project.Log(
                "web sees "
                    + string.Join(",", seen.Keys)
                    + ", toString "
                    + (seen.ContainsKey("toString") ? "defined" : "undefined")
                    + ", own beta "
                    + seen.ContainsKey("beta").ToString().ToLowerInvariant()
            );
            await seen.Get<Logged>("beta").Record("from web");
        });

        Assert.Empty(RunErrors(outcome));
        Assert.Equal(
            ["start beta", "web sees beta, toString undefined, own beta true", "beta record from web", "stop beta"],
            project.Lines()
        );
    }

    [Fact]
    public async Task Partial_Keeps_the_functions_of_an_object_two_services_yield_for_a_target_that_sees_only_the_second()
    {
        var project = new Project();
        var client = new PongClient(() => "pong");
        var sharing = (bool autoStart) =>
            Define.DefineService(
                _ =>
                {
                    static async IAsyncEnumerable<object> Yield(PongClient client)
                    {
                        await Task.Yield();
                        yield return new ClientHolder(client);
                    }

                    return Yield(client);
                },
                autoStart: autoStart
            );
        var config = ConfigOf(
            project,
            [("web", ["beta"], null), ("ios", ["alpha"], null)],
            [("alpha", sharing(false)), ("beta", sharing(false))],
            selected: "web"
        );

        var outcome = await Runner.RunDiscoveredAsync(config, [Passes], _ =>
        {
            var seen = TargetServiceValues.Of(E2E.RunApps.ServicesOf(config), config.ServiceEntries, config.Targets[0]);
            var beta = seen.Get<ClientHolder>("beta");
            project.Log("web got " + beta.Client.Ping());
            return Task.CompletedTask;
        });

        Assert.Empty(RunErrors(outcome));
        Assert.Equal(["web got pong"], project.Lines());
    }

    [Fact]
    public async Task Partial_Starts_no_service_with_autoStart_false_for_a_target_that_target_leaves_out()
    {
        var project = new Project();
        var config = ConfigOf(
            project,
            [("web", ["beta"], null), ("ios", ["gamma"], null)],
            LoggedServices(project),
            selected: "ios"
        );

        var outcome = await RunSeeing(config, project, ["ios"]);

        Assert.Empty(RunErrors(outcome));
        Assert.Equal(
            ["start alpha", "start gamma", "ios sees alpha,gamma", "stop gamma", "stop alpha"],
            project.Lines()
        );
    }

    [Fact]
    public async Task Partial_Starts_no_service_with_autoStart_false_for_a_target_with_no_test_to_run_and_still_starts_its_app_command_without_it()
    {
        var project = new Project();
        var port = AppProgram.FreePort();
        var config = ConfigOf(
            project,
            [("web", ["beta"], AppJson(project, port, $"http://127.0.0.1:{port}")), ("ios", [], null)],
            LoggedServices(project),
            selected: "ios"
        );
        config = config.WithCommandEnv("web", (services, _) =>
            Task.FromResult<IReadOnlyDictionary<string, string?>>(
                new Dictionary<string, string?>
                {
                    ["PORT"] = port.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    ["ALPHA_URL"] = string.Join(",", services.Keys),
                }
            )
        );

        var outcome = await RunSeeing(config, project, ["ios"]);

        Assert.Empty(RunErrors(outcome));
        Assert.Equal(
            ["start alpha", $"app start {port} alpha", "ios sees alpha", "app stop", "stop alpha"],
            project.Lines()
        );
    }

    [Fact]
    public async Task Partial_Starts_each_service_once_in_key_order_when_several_targets_need_it_and_stops_them_in_reverse()
    {
        var project = new Project();
        var config = ConfigOf(
            project,
            [("web", ["gamma", "beta"], null), ("ios", ["beta", "alpha"], null)],
            LoggedServices(project),
            selected: "web"
        );

        var outcome = await RunSeeing(config, project, ["web", "ios"]);

        Assert.Empty(RunErrors(outcome));
        var lines = project.Lines();
        Assert.Equal(["start alpha", "start beta", "start gamma"], lines.Take(3));
        Assert.Equal(
            ["ios sees alpha,beta", "web sees alpha,beta,gamma"],
            lines.Skip(3).Take(2).Order(StringComparer.Ordinal)
        );
        Assert.Equal(["stop gamma", "stop beta", "stop alpha"], lines.Skip(5));
    }

    [Fact]
    public async Task Partial_Starts_a_server_once_across_targets_and_gives_its_env_function_only_the_services_it_needs()
    {
        var project = new Project();
        var port = AppProgram.FreePort();
        var seen = new List<string[]>();
        var services = LoggedServices(project);
        var app = Define.Server(
            new ServerOptions
            {
                Executable = AppProgram.Executable,
                Args =
                [
                    "serve-events",
                    port.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    project.Events,
                ],
                Port = port,
                InheritEnv = ["DOTNET_ROOT"],
                ShutdownTimeout = TimeSpan.FromSeconds(2),
                AutoStart = false,
                Needs = new Dictionary<string, Service> { ["beta"] = services[1].Service },
                EnvFunction = (context, _) =>
                {
                    seen.Add([.. context.Services.Keys]);
                    return Task.FromResult<IReadOnlyDictionary<string, string?>>(
                        new Dictionary<string, string?>
                        {
                            ["PORT"] = context.Port.ToString(System.Globalization.CultureInfo.InvariantCulture),
                            ["ALPHA_URL"] = "shared",
                        }
                    );
                },
            }
        );
        const string url = "\"app\": { \"url\": \"http://127.0.0.1:4173\" }";
        var config = ConfigOf(
            project,
            [("web", ["app"], url), ("ios", ["app"], url)],
            [.. services, ("app", app)],
            selected: "web"
        );

        var outcome = await RunSeeing(config, project, ["web", "ios"]);

        Assert.Empty(RunErrors(outcome));
        Assert.Equal(["beta"], Assert.Single(seen));
        Assert.Equal(
            [$"app start {port} shared", "app stop"],
            project.Lines().Where(line => line.StartsWith("app", StringComparison.Ordinal))
        );
    }

    [Fact]
    public async Task Calls_an_env_function_that_two_targets_share_once_for_each_targets_services()
    {
        var project = new Project();
        var port = AppProgram.FreePort();
        var seen = new List<string[]>();
        var app = AppJson(project, port, $"http://127.0.0.1:{port}");
        var config = ConfigOf(
            project,
            [("web", ["beta"], app), ("ios", [], app)],
            LoggedServices(project),
            selected: "web"
        );
        CommandEnv env = (services, _) =>
        {
            seen.Add([.. services.Keys]);
            return Task.FromResult<IReadOnlyDictionary<string, string?>>(
                new Dictionary<string, string?>
                {
                    ["PORT"] = port.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    ["ALPHA_URL"] = "shared",
                }
            );
        };
        config = config.WithCommandEnv("web", env).WithCommandEnv("ios", env);

        var outcome = await Runner.RunDiscoveredAsync(config, [Passes], _ => Task.CompletedTask);

        Assert.Empty(RunErrors(outcome));
        Assert.Equal(["alpha,beta", "alpha"], seen.Select(names => string.Join(",", names)));
        Assert.Equal(
            [$"app start {port} shared", "app stop"],
            project.Lines().Where(line => line.StartsWith("app", StringComparison.Ordinal))
        );
    }

    [Fact]
    public async Task Partial_Checks_an_agents_tool_factories_with_the_services_of_each_target_that_runs_tests()
    {
        var project = new Project();
        var seen = new List<string[]>();
        var config = ConfigOf(
            project,
            [("web", ["beta"], null), ("ios", [], null), ("android", [], null)],
            LoggedServices(project),
            selected: "web"
        );
        config = config.WithToolFactories(
            new Dictionary<string, AgentToolFactory>
            {
                ["lookup"] = services =>
                {
                    seen.Add([.. services.Keys]);
                    return new AgentTool(
                        "looks up",
                        new System.Text.Json.Nodes.JsonObject
                        {
                            ["type"] = "object",
                            ["properties"] = new System.Text.Json.Nodes.JsonObject(),
                        },
                        false,
                        (_, _) => Task.FromResult("done")
                    );
                },
            }
        );

        var outcome = await Runner.RunDiscoveredAsync(config, [Passes], _ => Task.CompletedTask);

        Assert.Empty(RunErrors(outcome));
        // The port runs one target per process, so only the selected target's services are checked here.
        Assert.Equal(["alpha,beta"], seen.Select(names => string.Join(",", names)));
    }
}
