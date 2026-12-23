// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Globalization;
using E2E.Engine;
using E2E.Reports;
using E2E.Tests.EngineContract;
using E2E.Tests.ManagedProcess;

namespace E2E.Tests.AppCommandExit;

/// <summary>What the tests of <c>app-command-exit.test.ts</c> share.</summary>
internal static class ServerExits
{
    public static Service AppServer(int port, string mode, string control, string? secret = null) =>
        Define.Server(
            new ServerOptions
            {
                Executable = AppProgram.Executable,
                Args = ["serve-exit", port.ToString(CultureInfo.InvariantCulture), mode, control],
                Port = port,
                Env = secret is null ? null : new Dictionary<string, string?> { ["APP_SECRET"] = secret },
                InheritEnv = ["DOTNET_ROOT"],
                Log = ".e2e/logs/" + control + "app.log",
                ShutdownTimeout = TimeSpan.FromSeconds(1),
                AutoStart = false,
            }
        );

    /// <summary>Upstream's <c>managedConfig</c>: each target needs the service of its name, or <c>Service</c>.</summary>
    public static string ConfigOf(params (string Name, string Service)[] targets) =>
        "{ \"cache\": \"off\", \"timeout\": 10000, \"targets\": ["
        + string.Join(
            ",",
            targets.Select(target =>
                $"{{ \"name\": \"{target.Name}\", \"app\": {{ \"url\": \"https://counter.test\" }}, \"needs\": {{ \"{target.Service}\": {{}} }} }}"
            )
        )
        + "] }";

    public static Task<RunOutcome> RunAsync(
        FixtureProject project,
        string config,
        IReadOnlyDictionary<string, Service> services,
        params InMemoryTest[] tests
    ) =>
        RunProject.RunExistingAsync(
            project,
            new RunProjectOptions
            {
                Tests = tests,
                Config = config,
                Services = services,
                Engine = new DocumentEngineAdapter(BillingWorld.Create()),
            }
        );

    public static void Write(FixtureProject project, string file) =>
        File.WriteAllText(Path.Combine(project.Dir, file), "requested");

    public static bool Exists(FixtureProject project, string file) => File.Exists(Path.Combine(project.Dir, file));

    /// <summary>A body that never returns by itself, as upstream's <c>await new Promise(() => {})</c>.</summary>
    public static Task Forever() => new TaskCompletionSource().Task;

    public static async Task WaitForExit(FixtureProject project, string control)
    {
        var pid = int.Parse(
            await File.ReadAllTextAsync(Path.Combine(project.Dir, control + "pid")),
            CultureInfo.InvariantCulture
        );
        try
        {
            using var process = Process.GetProcessById(pid);
            await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch (ArgumentException)
        {
            // Exited and reaped already.
        }
    }

    public static IReadOnlyList<(string Target, ResultStatus Status)> Statuses(RunOutcome outcome) =>
        [.. outcome.Model!.Run.Results.Select(result => (result.TargetId, result.Status))];

    public static IReadOnlyList<ResultStatus> StatusesOf(RunOutcome outcome, string target) =>
        [.. outcome.Model!.Run.Results.Where(result => result.TargetId == target).Select(result => result.Status)];

    public static IReadOnlyList<string?> SkipReasonsOf(RunOutcome outcome, string target) =>
        [
            .. outcome
                .Model!.Run.Results.Where(result => result.TargetId == target)
                .Select(result => result.Skip?.Reason),
        ];
}
