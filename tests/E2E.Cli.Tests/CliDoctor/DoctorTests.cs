// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Engine.Protocol;
using E2E.Reports;

namespace E2E.Cli.Tests.CliDoctor;

/// <summary>
/// <c>describe('doctor')</c> of upstream <c>tests/unit/cli-doctor.test.ts</c>: <see cref="Doctor.RunAsync"/> in process, for what the CLI
/// cannot show without waiting out the engine budget. The target's engine is a handle served over a loopback transport that closes 200 ms
/// after the abort, as upstream's <c>slowProject</c> does; the config is handed in code (<see cref="DoctorOptions.RawConfig"/>).
/// </summary>
public sealed class DoctorTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("e2e-doctor-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    /// <summary>A project whose one target's engine checks until aborted, then closes its connection 200 ms later, marking <c>closed</c>.</summary>
    private DoctorOptions Slow(TimeSpan? timeout = null, TaskCompletionSource? entered = null)
    {
        var hanging = E2E.Engine.EngineManifest.DefineEngine(
            new EngineSpec
            {
                Name = "slow",
                Version = "1.0.0",
                SpiVersion = 1,
                Platform = "web",
                Observe = (_, _) =>
                    Task.FromResult(
                        new EngineSnapshot(
                            new SemanticNode(new NodeRef("root", ""), "root"),
                            new ViewportSize { Width = 1, Height = 1 }
                        )
                    ),
                Doctor = async info =>
                {
                    entered?.TrySetResult();
                    // Upstream resolves with no findings when the signal aborts.
                    try
                    {
                        await Task.Delay(Timeout.Infinite, info.Signal);
                    }
                    catch (OperationCanceledException)
                    {
                        return [];
                    }

                    return [];
                },
            }
        );
        var slow = ProtocolClient.ConnectEngine(
            new ConnectEngineOptions
            {
                Manifest = ProtocolManifest.DescribeEngine(hanging),
                Transport = new SlowToClose(new LoopbackTransport(hanging), Path.Combine(_dir, "closed")),
            }
        );
        return new DoctorOptions
        {
            Version = "0.0.0",
            Cwd = _dir,
            Env = new Dictionary<string, string?>(),
            Notice = (_, _) => { },
            EngineTimeout = timeout,
            RawConfig = E2EConfig.Default(_dir).WithTarget("slow", slow),
        };
    }

    [Fact]
    public async Task Waits_for_a_cancelled_engine_to_close_its_connection_before_it_reports()
    {
        using var interrupt = new CancellationTokenSource();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ = entered.Task.ContinueWith(
            _ => interrupt.CancelAfter(TimeSpan.FromMilliseconds(200)),
            TaskScheduler.Default
        );
        var report = await Doctor.RunAsync(Slow(entered: entered), interrupt.Token);
        Assert.True(File.Exists(Path.Combine(_dir, "closed")));
        var check = report.Checks.First(check => check.Target == "slow");
        Assert.Equal(("engine", DoctorStatus.Fail, "CANCELLED"), (check.Id, check.Status, check.Code));
    }

    [Fact]
    public async Task Fails_an_engine_that_outlives_its_budget_as_ENGINE_FAILURE_after_its_connection_closed()
    {
        var report = await Doctor.RunAsync(Slow(TimeSpan.FromMilliseconds(100)), CancellationToken.None);
        Assert.True(File.Exists(Path.Combine(_dir, "closed")));
        var check = report.Checks.First(check => check.Target == "slow");
        Assert.Equal(
            ("engine", DoctorStatus.Fail, "ENGINE_FAILURE", "engine \"slow\" did not finish its checks within 100ms"),
            (check.Id, check.Status, check.Code, check.Message)
        );
    }

    /// <summary>Upstream's <c>transport</c> of <c>slowProject</c>: waits 200 ms on close, marks <c>closed</c>, then closes the streams.</summary>
    private sealed class SlowToClose(IEngineTransport inner, string marker) : IEngineTransport
    {
        public string Label => "slow to close";

        public async Task<ITransportConnection> OpenAsync(TransportContext context) =>
            new Connection(await inner.OpenAsync(context).ConfigureAwait(false), marker);

        private sealed class Connection(ITransportConnection streams, string marker) : ITransportConnection
        {
            public Stream Input => streams.Input;

            public Stream Output => streams.Output;

            public async Task CloseAsync(TimeSpan timeout)
            {
                await Task.Delay(200).ConfigureAwait(false);
                await File.WriteAllTextAsync(marker, "").ConfigureAwait(false);
                await streams.CloseAsync(timeout).ConfigureAwait(false);
            }
        }
    }
}
