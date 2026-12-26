// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Reports;
using E2E.Tests.ManagedProcess;

namespace E2E.Tests.Services;

/// <summary>What the <c>server()</c> tests of <c>services.test.ts</c> share.</summary>
internal static class ServerHelpers
{
    internal static readonly DiscoveredTest Passes = new(
        "E2E.Tests.Services.a",
        "E2E.Tests.Services",
        "a",
        "passes",
        []
    );

    internal static Task<RunOutcome> RunInProcess(E2EConfig config, IReadOnlyDictionary<string, string?>? env = null) =>
        Runner.RunDiscoveredAsync(config, [Passes], _ => Task.CompletedTask, env: env);

    internal static IReadOnlyList<(string Code, string Message)> RunErrors(RunOutcome outcome) =>
        [.. outcome.Report.Run.Errors.Select(error => (error.Code, error.Message))];

    internal static string Port(int value) => value.ToString(System.Globalization.CultureInfo.InvariantCulture);

    internal static string EventsFile() =>
        Path.Combine(Directory.CreateTempSubdirectory("e2e-server-").FullName, "events.log");

    internal static string[] Lines(string file) => File.ReadAllLines(file);

    internal static Task<IReadOnlyList<string>> Arguments(params string[] args) =>
        Task.FromResult<IReadOnlyList<string>>(args);

    internal static Task<IReadOnlyDictionary<string, string?>> Variables(
        params (string Name, string? Value)[] values
    ) =>
        Task.FromResult<IReadOnlyDictionary<string, string?>>(
            values.ToDictionary(entry => entry.Name, entry => entry.Value, StringComparer.Ordinal)
        );

    internal static Service AppServer(
        string events,
        ServerEnvFunction env,
        int port = 1,
        TimeSpan? startupTimeout = null,
        bool? reuseExisting = null,
        string[]? inheritEnv = null
    ) =>
        Define.Server(
            new ServerOptions
            {
                Executable = AppProgram.Executable,
                Args = ["serve-events", Port(port), events],
                Port = port,
                EnvFunction = env,
                InheritEnv = [.. inheritEnv ?? [], "DOTNET_ROOT"],
                StartupTimeout = startupTimeout,
                ShutdownTimeout = TimeSpan.FromSeconds(2),
                ReuseExisting = reuseExisting,
            }
        );

    internal static E2EConfig ServerConfig(params (string Name, Service Service)[] services)
    {
        var config = E2EConfig.Parse(
            """{ "targets": [{ "name": "fake", "platform": "web", "app": { "url": "http://127.0.0.1:4173" } }] }""",
            Directory.CreateTempSubdirectory("e2e-services-").FullName,
            _ => null
        );
        foreach (var (name, service) in services)
        {
            config = config.WithService(name, service);
        }

        return config;
    }

    internal static IDisposable Notices(List<string> notices) =>
        E2E.RunEvents.Subscribe(new RunEventSubscriber("notices", runEvent =>
            {
                if (runEvent.Fact is NoticeEvent notice)
                {
                    lock (notices)
                    {
                        var source = notice.Source is ServiceNoticeSource service ? $"service({service.Name})" : "";
                        notices.Add($"{notice.Target}:{source}:{notice.Level}: {notice.Message}");
                    }
                }
            }));

    internal static System.Net.HttpListener Listening(out int port)
    {
        port = AppProgram.FreePort();
        var listener = new System.Net.HttpListener();
        listener.Prefixes.Add($"http://127.0.0.1:{Port(port)}/");
        listener.Start();
        // Answers until the test closes the listener, which faults the loop.
        _ = Task.Run(() =>
            Record.ExceptionAsync(async () =>
            {
                while (listener.IsListening)
                {
                    (await listener.GetContextAsync()).Response.Close();
                }
            })
        );
        return listener;
    }
}
