// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using E2E.Cli;
using E2E.Engine;
using E2E.Internal;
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
/// The hangup and uncaught-error <c>it</c>s of upstream's <c>describe('interrupt signals against the CLI')</c> (<c>interrupt-signals.test.ts</c>). The port
/// has no <c>e2e run</c>, so they run <c>e2e explore</c>, in this process, with the service defined in code.
/// </summary>
[Collection(nameof(UncaughtCollection))]
public sealed class InterruptSignalsAgainstTheCliTests
{
    private static async Task<(int ExitCode, string Output, JsonObject Report)> Explore(
        string root,
        E2EConfig config,
        ExploreModel model,
        SignalLadder? signals = null,
        IEngineDefinition? definition = null
    )
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        // A task an earlier test left faulted is reported when it is collected: collect it now, before this run listens.
        GC.Collect();
        GC.WaitForPendingFinalizers();
        var exitCode = await ExploreCommand.RunAsync(
            [],
            stdout,
            stderr,
            interactive: false,
            (cli, cancellationToken) =>
                Explorer.ExploreAsync(
                    Options(
                        root,
                        model.Model,
                        [],
                        config: config,
                        catchUncaught: cli.CatchUncaught,
                        forceSignal: cli.ForceSignal,
                        engine: definition
                    ),
                    cancellationToken
                ),
            CancellationToken.None,
            root,
            signals: signals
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
    public async Task Partial_the_two_hangups_a_closing_terminal_sends_tear_down_like_one_Ctrl_C_and_leave_no_server_process_behind()
    {
        var root = TempRoot();
        var port = AppProgram.FreePort();
        List<(PosixSignal Signal, Action Handler)> listeners = [];
        using var signals = new SignalLadder(
            (signal, handler) =>
            {
                listeners.Add((signal, handler));
                return new MemoryStream();
            }
        );
        void HangUp() => listeners.Single(listener => listener.Signal == PosixSignal.SIGHUP).Handler();

        // The second hangup arrives while the run tears down: here, in a service's code after `yield`.
        List<string> events = [];
        var config = ExploreHarness
            .Config(root)
            .WithService("queue", Define.DefineService(_ => HungUpAgain(HangUp, events)))
            .WithService(
                "app",
                ServerHelpers.AppServer(ServerHelpers.EventsFile(), (_, _) => ServerHelpers.Variables(), port)
            );
        var model = new ExploreModel(
            _ =>
            {
                HangUp();
                return ExploreModel.Finish("Looked.");
            },
            _ => ExploreModel.Done("passed", "unused")
        );

        var (exitCode, output, report) = await Explore(root, config, model, signals);

        Assert.True(exitCode == 130, output);
        Assert.False(signals.ForceSignal.IsCancellationRequested);
        Assert.Equal(["teardown.start", "teardown.end"], events);
        Assert.Empty(RunErrors(report));
        Assert.Equal(["interrupted"], Statuses(report));
        await ExpectServerStopped(port);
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

    [Theory]
    [InlineData("an uncaught error", 3, "UNCAUGHT_ERROR")]
    [InlineData("Ctrl-C", 130, "interrupted")]
    public async Task Partial_While_an_engine_is_preparing_stops_the_services_and_waits_for_the_release_of_what_it_prepares_late(
        string cause,
        int expectedExitCode,
        string expectedOutput
    )
    {
        AbandonedWork.Reset();
        var root = TempRoot();
        List<(PosixSignal Signal, Action Handler)> listeners = [];
        using var signals = new SignalLadder(
            (signal, handler) =>
            {
                listeners.Add((signal, handler));
                return new MemoryStream();
            }
        );
        List<string> events = [];
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var config = ExploreHarness
            .Config(root, "\"cleanupTimeout\": 1000")
            .WithService("queue", Define.DefineService(_ => Ready(events, ready, stopped)));
        var engine = new Engine<object>
        {
            AppIdentity = (_, _) => "test-app",
            Name = "site",
            Version = "1.0.0",
            Platform = "web",
            Prepare = async _ =>
            {
                await ready.Task;
                if (cause == "Ctrl-C")
                {
                    listeners.Single(listener => listener.Signal == PosixSignal.SIGINT).Handler();
                }
                else
                {
                    ThreadPool.QueueUserWorkItem(_ =>
                        throw new InvalidOperationException("the device callback failed")
                    );
                }

                // The signal is ignored.
                await stopped.Task;
                return new EnginePrepareResult<object>
                {
                    Dispose = async _ =>
                    {
                        await Task.Delay(TimeSpan.FromMilliseconds(500));
                        events.Add("finish");
                    },
                };
            },
        };
        var model = new ExploreModel(_ => ExploreModel.Finish("unused"), _ => ExploreModel.Done("passed", "unused"));

        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        var exitCode = await ExploreCommand.RunAsync(
            [],
            stdout,
            stderr,
            interactive: false,
            (cli, cancellationToken) =>
                Explorer.ExploreAsync(
                    Options(
                        root,
                        model.Model,
                        [],
                        config: config,
                        catchUncaught: cli.CatchUncaught,
                        forceSignal: cli.ForceSignal,
                        engine: engine
                    ),
                    cancellationToken
                ),
            CancellationToken.None,
            root,
            signals: signals
        );
        // The command's exit, which waits for the stops in flight.
        var exited = false;
        await RunOutput.ExitIfStopped(exitCode, stdout, stderr, () => exited = true, () => { });
        var output = stdout.ToString() + stderr;

        Assert.True(exitCode == expectedExitCode, output);
        Assert.Contains(expectedOutput, output, StringComparison.Ordinal);
        if (cause != "Ctrl-C")
        {
            Assert.Contains("the device callback failed", output, StringComparison.Ordinal);
        }

        Assert.Contains("CLEANUP_TIMEOUT", output, StringComparison.Ordinal);
        Assert.True(exited);
        Assert.Equal(["service.ready", "service.stop", "finish"], events);
    }

    private static async IAsyncEnumerable<object> Ready(
        List<string> events,
        TaskCompletionSource ready,
        TaskCompletionSource stopped
    )
    {
        await Task.Yield();
        events.Add("service.ready");
        ready.SetResult();
        yield return new object();
        events.Add("service.stop");
        stopped.SetResult();
    }

    private static async IAsyncEnumerable<object> Once(object value)
    {
        await Task.Yield();
        yield return value;
    }

    private static async IAsyncEnumerable<object> HungUpAgain(Action hangUp, List<string> events)
    {
        await Task.Yield();
        yield return new object();
        events.Add("teardown.start");
        hangUp();
        events.Add("teardown.end");
    }

    private static async IAsyncEnumerable<object> Queue()
    {
        await Task.Yield();
        yield return new object();
        _ = Task.Run(() => throw new InvalidOperationException("the queue lost its connection"));
    }
}
