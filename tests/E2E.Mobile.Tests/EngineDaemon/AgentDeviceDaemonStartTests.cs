// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Mobile.Tests.EngineAttach;

namespace E2E.Mobile.Tests.EngineDaemon;

/// <summary>Upstream's <c>describe('agent-device daemon start')</c> of <c>engine-daemon.test.ts</c>.</summary>
public sealed class AgentDeviceDaemonStartTests
{
    private static TestEngine Engine(Func<CancellationToken, Task> startDaemon) =>
        new(
            new MobileOptions
            {
                App = new() { BundleId = "Settings" },
                Platform = MobilePlatform.Ios,
            },
            (_, _) => new FakeDeviceClient(),
            startDaemon
        )
        {
            Runtime = { ReadEnvironment = _ => null },
        };

    private static EngineDoctorInfo Info() =>
        new()
        {
            TargetName = "ios",
            ProjectRoot = Harness.ProjectRoot,
            App = new EngineAppInfo { BundleId = "Settings" },
            Env = new Dictionary<string, string?>(),
            Headed = false,
            OnEvent = _ => { },
        };

    [Fact]
    public async Task Starts_no_local_daemon_when_starting_a_provider_backed_worker_without_prepared_data()
    {
        var starts = 0;
        var h = Harness.Create(
            options => options with { Provider = new ToyCloud() },
            startDaemon: _ =>
            {
                starts++;
                return Task.CompletedTask;
            }
        );
        var failure = await Assert.ThrowsAnyAsync<Exception>(() => AttachFixture.StartUnpreparedAsync(h));
        Assert.Matches("(?i)provider|prepare", failure.Message);
        Assert.Equal(0, starts);
    }

    private sealed class ToyCloud : IDeviceProvider
    {
        public string Name => "toy-cloud";

        public Task<DeviceLease> AcquireAsync(DeviceRequest request, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("not reached");

        public Task ReleaseAsync(
            DeviceLease lease,
            DeviceReleaseContext context,
            CancellationToken cancellationToken
        ) => Task.CompletedTask;
    }

    [Fact]
    public async Task Doctor_identifies_incompatible_agent_device_versions_without_printing_the_shared_state_path()
    {
        var cause = new AgentDeviceError(
            "COMMAND_FAILED",
            "The running daemon cannot serve this client.",
            new Dictionary<string, object?>
            {
                ["reason"] = "daemon-incompatible",
                ["mismatch"] = "newer",
                ["daemon"] = new Dictionary<string, object?> { ["pid"] = 123, ["version"] = "0.22.6" },
                ["client"] = new Dictionary<string, object?> { ["version"] = "0.22.5" },
                ["stateDir"] = "/shared/agent-device",
                ["hint"] = "Stop it with agent-device daemon stop --state-dir /shared/agent-device, then retry.",
            }
        );
        var engine = Engine(_ => Task.FromException(cause));
        var check = Assert.Single(await engine.DoctorAsync(Info(), CancellationToken.None));
        Assert.Equal(("daemon-version", EngineDoctorStatus.Fail), (check.Id, check.Status));
        Assert.Contains("AGENT_DEVICE_STATE_DIR", check.Message, StringComparison.Ordinal);
        Assert.Matches(@"daemon .*0\.22\.6.*client .*0\.22\.5", check.Message);
        Assert.DoesNotContain("/shared/agent-device", check.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("0.22.5", "checkout")]
    [InlineData(null, null)]
    public async Task Doctor_preserves_a_daemon_error_without_a_confirmed_version_conflict(
        string? version,
        string? codeOrigin
    )
    {
        var daemon = version is null
            ? new Dictionary<string, object?> { ["pid"] = 123 }
            : new Dictionary<string, object?> { ["version"] = version, ["codeOrigin"] = codeOrigin };
        var cause = new AgentDeviceError(
            "COMMAND_FAILED",
            "The running daemon cannot serve this client.",
            new Dictionary<string, object?>
            {
                ["reason"] = "daemon-incompatible",
                ["mismatch"] = "no-quiesce",
                ["daemon"] = daemon,
                ["client"] = new Dictionary<string, object?> { ["version"] = "0.22.5", ["codeOrigin"] = "installed" },
            }
        );
        var engine = Engine(_ => Task.FromException(cause));
        var failure = await Assert.ThrowsAsync<AgentDeviceError>(() =>
            engine.DoctorAsync(Info(), CancellationToken.None)
        );
        Assert.Same(cause, failure);
    }

    private static MobilePrepareInfo PrepareInfo() =>
        new()
        {
            RunId = "run-1",
            TargetName = "ios",
            ProjectRoot = Harness.ProjectRoot,
            Slots = 1,
            Env = new Dictionary<string, string?>(),
            App = new MobileAppDeclaration { BundleId = "Settings" },
            Log = _ => { },
        };

    [Theory]
    [InlineData("provision")]
    [InlineData("doctor")]
    [InlineData("prepare")]
    public async Task Settles_as_cancelled_when_interrupted_during_the_daemon_start(string step)
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var never = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var engine = Engine(_ =>
        {
            started.TrySetResult();
            return never.Task;
        });
        using var controller = new CancellationTokenSource();
        var pending = step switch
        {
            "provision" => (Task)engine.PrepareAsync(PrepareInfo(), controller.Token),
            "doctor" => engine.DoctorAsync(Info(), controller.Token),
            "prepare" => engine.Definition.Start!(
                new EngineStartOptions<MobileResource>
                {
                    ProjectRoot = Harness.ProjectRoot,
                    Signal = controller.Token,
                    OnEvent = _ => { },
                }
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(step)),
        };
        await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await controller.CancelAsync();
        var failure = await Assert.ThrowsAsync<EngineException>(() => pending);
        Assert.Equal(EngineErrorCodes.Cancelled, failure.Code);
    }
}
