// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;
using static E2E.Mobile.Tests.EngineAttach.AttachFixture;

namespace E2E.Mobile.Tests.EngineAttach;

/// <summary>Upstream's <c>describe('the `session` option')</c> of <c>engine-attach.test.ts</c>.</summary>
public sealed class TheSessionOptionTests
{
    private static AgentDeviceError DaemonIncompatible() =>
        new(
            "COMMAND_FAILED",
            "daemon version mismatch",
            new Dictionary<string, object?> { ["reason"] = "daemon-incompatible" }
        );

    [Fact]
    public async Task Attaches_when_a_session_of_that_name_is_open_without_starting_a_daemon()
    {
        var h = Named(Listed(Open("mine")));
        var prepared = await PrepareAsync(h);
        Assert.Equal(
            [
                new SlotBinding
                {
                    DeviceId = Udid,
                    Device = "iPhone 17",
                    Session = "mine",
                    Attached = true,
                },
            ],
            Bindings(prepared)
        );
        Assert.Equal(["sessions.list"], h.Fake.Methods());
        var session = await OpenAsync(h, prepared);
        await session.DisposeAsync();
        await DisposeWorkersAsync(h);
        await h.Engine.FinishAsync(Harness.FinishInfo(), CancellationToken.None);
        Untouched(h);
    }

    [Fact]
    public async Task Stays_the_prefix_of_the_runs_own_sessions_with_a_daemon_started_when_no_session_of_that_name_is_open()
    {
        var h = Named(Listed(Open("other")), options => options with { Device = "iPhone 17" });
        var bindings = Bindings(await PrepareAsync(h));
        Assert.True(DaemonStarts(h) > 0);
        Assert.Contains(Harness.SessionFor("ios", 0, prefix: "mine"), h.Sessions);
        Assert.False(bindings[0].Attached);
        Assert.Null(bindings[0].Session);
    }

    [Fact]
    public async Task Stays_the_prefix_when_no_daemon_is_running_or_the_daemon_is_incompatible_and_rethrows_other_listing_errors()
    {
        var h = Named(Listed(), options => options with { Device = "iPhone 17" });
        h.Fake.Respond(DeviceMethods.SessionsList, _ => throw DaemonNotRunning());
        var bindings = Bindings(await PrepareAsync(h));
        Assert.True(DaemonStarts(h) > 0);
        Assert.Contains(Harness.SessionFor("ios", 0, prefix: "mine"), h.Sessions);
        Assert.False(bindings[0].Attached);

        var worker = Named(Listed(), options => options with { Device = "iPhone 17" });
        worker.Fake.Respond(DeviceMethods.SessionsList, _ => throw DaemonNotRunning());
        await StartUnpreparedAsync(worker);
        Assert.True(DaemonStarts(worker) > 0);
        Assert.StartsWith(
            $"mine-{SessionNames.Owner}-",
            Assert.Single(worker.Engine.ActiveSurfaces).BoundDevice.Session
        );

        // An incompatible idle daemon also falls back under `session` so the daemon can be replaced;
        // explicit AGENT_DEVICE_SESSION still fails closed without touching the daemon.
        var incompatible = Named(Listed(), options => options with { Device = "iPhone 17" });
        incompatible.Fake.Respond(DeviceMethods.SessionsList, _ => throw DaemonIncompatible());
        await PrepareAsync(incompatible);
        Assert.Contains(Harness.SessionFor("ios", 0, prefix: "mine"), incompatible.Sessions);
        Assert.True(DaemonStarts(incompatible) > 0);

        var explicitIncompatible = Attached(Listed());
        explicitIncompatible.Fake.Respond(DeviceMethods.SessionsList, _ => throw DaemonIncompatible());
        var explicitFailure = await Assert.ThrowsAsync<EngineException>(() => PrepareAsync(explicitIncompatible));
        Assert.Contains("daemon version mismatch", explicitFailure.Message);
        Assert.Equal(0, DaemonStarts(explicitIncompatible));

        // Non-daemon listing errors still rethrow instead of being swallowed.
        var denied = Named(Listed(), options => options with { Device = "iPhone 17" });
        denied.Fake.Respond(DeviceMethods.SessionsList, _ =>
            throw new AgentDeviceError("UNAUTHORIZED", "bad daemon token")
        );
        var deniedFailure = await Assert.ThrowsAsync<EngineException>(() => PrepareAsync(denied));
        Assert.Contains("bad daemon token", deniedFailure.Message);
        Assert.Equal(0, DaemonStarts(denied));
    }

    [Fact]
    public async Task Stays_the_prefix_when_matching_open_sessions_are_only_on_the_other_platform_even_if_several_share_that_name()
    {
        var android = Named(Listed(Open("mine", platform: "ios", deviceName: "iPhone 17")), options =>
            options with
            {
                Platform = MobilePlatform.Android,
                Device = "emulator-5554",
            }
        );
        var bindings = Bindings(await PrepareAsync(android));
        Assert.True(DaemonStarts(android) > 0);
        Assert.False(bindings[0].Attached);

        // Two Android sessions named "mine" do not make an iOS target with session: "mine" fail with ambiguity.
        var ios = Named(
            Listed(
                Open("mine", "cwd:a:mine", platform: "android", id: "emulator-5554", deviceName: "Pixel 8"),
                Open("mine", "cwd:b:mine", platform: "android", id: "emulator-5556", deviceName: "Pixel 9")
            ),
            options => options with { Platform = MobilePlatform.Ios, Device = "iPhone 17" }
        );
        Assert.False(Bindings(await PrepareAsync(ios))[0].Attached);
        Assert.True(DaemonStarts(ios) > 0);
    }

    [Fact]
    public async Task Stops_on_a_cancelled_listing_instead_of_falling_back()
    {
        var h = Named(Listed());
        using var controller = new CancellationTokenSource();
        h.Fake.RespondAsync(DeviceMethods.SessionsList, (_, _) =>
        {
            controller.Cancel();
            return new TaskCompletionSource<JsonNode?>().Task;
        });
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            PrepareAsync(h, cancellationToken: controller.Token)
        );
        Assert.Equal("CANCELLED", failure.Code);
        Assert.Equal(0, DaemonStarts(h));
    }

    [Fact]
    public async Task Attaches_a_worker_started_without_provision()
    {
        var h = Named(Listed(Open("mine")));
        var handle = await StartUnpreparedAsync(h);
        Assert.Equal(new BoundDevice("mine", Udid, "iPhone 17"), Assert.Single(h.Engine.ActiveSurfaces).BoundDevice);
        await handle.EndAttempt!(Cleanup());
        await handle.Dispose!(
            new EngineDisposeContext { CleanupTimeout = TimeSpan.FromSeconds(5), Signal = CancellationToken.None }
        );
        Untouched(h);
    }
}
