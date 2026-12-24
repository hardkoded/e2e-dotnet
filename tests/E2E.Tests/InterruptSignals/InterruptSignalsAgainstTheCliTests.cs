// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Net.Sockets;
using System.Text.Json.Nodes;
using E2E.Cli;
using E2E.Tests.Explore;
using E2E.Tests.ManagedProcess;
using E2E.Tests.Services;
using static E2E.Tests.Explore.ExploreHarness;
using Explorer = E2E.Explore;

namespace E2E.Tests.InterruptSignals;

/// <summary>Runs alone: an uncaught error is the process's, so another test's would be taken for this run's.</summary>
[CollectionDefinition(nameof(UncaughtCollection), DisableParallelization = true)]
public sealed class UncaughtCollection;

/// <summary>
/// The uncaught-error <c>it</c>s of upstream's <c>describe('interrupt signals against the CLI')</c> (<c>interrupt-signals.test.ts</c>). The port
/// has no <c>e2e run</c>, so they run <c>e2e explore</c>, in this process, with the service defined in code.
/// </summary>
[Collection(nameof(UncaughtCollection))]
public sealed class InterruptSignalsAgainstTheCliTests
{
    private static async Task<(int ExitCode, string Output, JsonObject Report)> Explore(
        string root,
        E2EConfig config,
        ExploreModel model
    )
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        var exitCode = await ExploreCommand.RunAsync(
            [],
            stdout,
            stderr,
            interactive: false,
            (cli, cancellationToken) =>
                Explorer.ExploreAsync(
                    Options(root, model.Model, [], config: config, catchUncaught: cli.CatchUncaught),
                    cancellationToken
                ),
            CancellationToken.None,
            root
        );
        var report = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(root, ".e2e", "report.json")));
        return (exitCode, stdout.ToString() + stderr, report!.AsObject());
    }

    private static (string Code, string Message)[] RunErrors(JsonObject report) =>
        [.. report["run"]!["errors"]!.AsArray().Select(error => ((string)error!["code"]!, (string)error["message"]!))];

    private static string[] Statuses(JsonObject report) =>
        [.. report["run"]!["results"]!.AsArray().Select(result => (string)result!["status"]!)];

    // The command ran in this process, so its server() process must be gone once the port refuses connections.
    private static async Task ExpectServerStopped(int port)
    {
        using var client = new TcpClient();
        await Assert.ThrowsAnyAsync<SocketException>(() => client.ConnectAsync("127.0.0.1", port));
    }

    [Fact]
    public async Task Partial_an_error_a_service_leaves_uncaught_ends_the_run_with_a_report_and_leaves_no_server_process_behind()
    {
        var root = TempRoot();
        var port = AppProgram.FreePort();
        Action? post = null;
        var config = ExploreHarness
            .Config(root)
            .WithService(
                "email",
                Define.DefineService(_ =>
                {
                    post = () => ThreadPool.QueueUserWorkItem(_ => JsonNode.Parse("not json"));
                    return Once(new object());
                })
            )
            .WithService(
                "app",
                ServerHelpers.AppServer(ServerHelpers.EventsFile(), (_, _) => ServerHelpers.Variables(), port)
            );
        var model = new ExploreModel(
            _ =>
            {
                post!();
                Thread.Sleep(TimeSpan.FromMilliseconds(500));
                return ExploreModel.Finish("Looked.");
            },
            _ => ExploreModel.Done("passed", "unused")
        );

        var (exitCode, output, report) = await Explore(root, config, model);

        Assert.Equal(3, exitCode);
        Assert.Contains("UNCAUGHT_ERROR", output, StringComparison.Ordinal);
        var error = Assert.Single(RunErrors(report));
        Assert.Equal("UNCAUGHT_ERROR", error.Code);
        Assert.StartsWith("uncaught exception in the runner process: ", error.Message, StringComparison.Ordinal);
        Assert.Equal(["interrupted"], Statuses(report));
        await ExpectServerStopped(port);
    }

    [Fact]
    public async Task A_rejection_the_last_service_leaves_behind_as_it_stops_still_ends_the_run_with_a_report()
    {
        var root = TempRoot();
        var config = ExploreHarness.Config(root).WithService("queue", Define.DefineService(_ => Queue()));
        var model = new ExploreModel(_ => ExploreModel.Finish("Looked."), _ => ExploreModel.Done("passed", "unused"));

        var (exitCode, output, report) = await Explore(root, config, model);

        Assert.True(exitCode == 3, output);
        var error = Assert.Single(RunErrors(report));
        Assert.Equal("UNCAUGHT_ERROR", error.Code);
        Assert.Contains("the queue lost its connection", error.Message, StringComparison.Ordinal);
        Assert.Equal(["passed"], Statuses(report));
    }

    private static async IAsyncEnumerable<object> Once(object value)
    {
        await Task.Yield();
        yield return value;
    }

    private static async IAsyncEnumerable<object> Queue()
    {
        await Task.Yield();
        yield return new object();
        _ = Task.Run(() => throw new InvalidOperationException("the queue lost its connection"));
    }
}
