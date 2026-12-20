// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;
using static E2E.Mobile.Tests.EngineAttach.AttachFixture;

namespace E2E.Mobile.Tests.EngineAttach;

/// <summary>Upstream's <c>describe('one driver per attached session in a process')</c> of <c>engine-attach.test.ts</c>.</summary>
public sealed class OneDriverPerAttachedSessionInAProcessTests
{
    private const string Busy =
        "agent-device session \"mine\" is already driven by another active mobile target or session in this process";

    private static bool Claimed(Harness h, string address = "mine") =>
        MobileAttach.ClaimKeys.Contains(MobileAttach.ClaimKey(h.Engine.Runtime, address));

    /// <summary>Points a harness at the daemon another one reaches, as two runs in one process on one machine do.</summary>
    private static Harness SameDaemon(Harness h, Harness other)
    {
        h.Environment["AGENT_DEVICE_STATE_DIR"] = other.Environment["AGENT_DEVICE_STATE_DIR"];
        return h;
    }

    private static async Task<ConfigurationException> Refused(Task pending)
    {
        var failure = await Assert.ThrowsAnyAsync<Exception>(() => pending);
        var refused = Assert.IsType<ConfigurationException>(failure);
        Assert.Equal("UNSUPPORTED_CAPABILITY", refused.Code);
        Assert.Equal(Busy, refused.Message);
        return refused;
    }

    [Fact]
    public async Task Refuses_a_second_provision_of_the_same_session_until_the_first_run_ends_and_the_end_closes_nothing()
    {
        var first = Attached(Listed(Open("mine")));
        var prepared = await PrepareAsync(first);
        Assert.True(Claimed(first));
        var second = SameDaemon(Attached(Listed(Open("mine"))), first);
        await Refused(PrepareAsync(second));

        // A launch beside the run is refused the same way.
        await Refused(StartUnpreparedAsync(second));

        // The run's own worker, on provision's resource, does not claim again.
        await OpenAsync(first, prepared);
        await DisposeWorkersAsync(first);
        Assert.True(Claimed(first));
        await first.Engine.FinishAsync(Harness.FinishInfo(), CancellationToken.None);
        Assert.False(Claimed(first));
        Assert.Equal(0, Count(first, "sessions.close"));
        var third = SameDaemon(Attached(Listed(Open("mine"))), first);
        Assert.Single(Bindings(await PrepareAsync(third)));
        await third.Engine.FinishAsync(Harness.FinishInfo(), CancellationToken.None);
    }

    [Fact]
    public async Task Refuses_a_second_worker_started_without_provision_until_the_first_is_disposed()
    {
        var first = Named(Listed(Open("mine")));
        await StartUnpreparedAsync(first);
        var second = SameDaemon(Named(Listed(Open("mine"))), first);
        await Refused(StartUnpreparedAsync(second));
        await DisposeWorkersAsync(first);
        Assert.Equal(0, Count(first, "sessions.close"));
        await StartUnpreparedAsync(second);
        Assert.Equal("mine", Assert.Single(second.Engine.ActiveSurfaces).BoundDevice.Session);
        await DisposeWorkersAsync(second);
    }

    [Fact]
    public async Task Claims_an_attached_resource_in_a_forked_worker_process_where_provision_did_not_run_and_releases_on_dispose()
    {
        var forked = Attached(Listed(Open("mine")));
        var env = new Dictionary<string, string?>
        {
            [DeviceBindings.Variable("ios")] = DeviceBindings.Encode([
                new SlotBinding
                {
                    DeviceId = Udid,
                    Device = "iPhone 17",
                    Session = "mine",
                    Attached = true,
                },
            ]),
        };
        await forked.Boot("ios", env: env);
        Assert.True(Claimed(forked));
        var nested = SameDaemon(Attached(Listed(Open("mine"))), forked);
        await Refused(StartUnpreparedAsync(nested));
        await DisposeWorkersAsync(forked);
        Assert.False(Claimed(forked));
        Assert.Equal(0, Count(forked, "sessions.close"));
    }

    [Fact]
    public async Task Holds_the_claim_across_dispose_until_a_timed_out_in_flight_device_command_settles()
    {
        var finishOpen = new TaskCompletionSource<JsonNode?>();
        var first = Named(Listed(Open("mine")));
        first.Fake.RespondAsync(DeviceMethods.AppsOpen, (_, _) => finishOpen.Task);
        await StartUnpreparedAsync(first);
        var surface = Assert.Single(first.Engine.ActiveSurfaces);
        using var cancel = new CancellationTokenSource();
        var opening = surface.RestartAsync(cancel.Token);
        await Eventually(() => Count(first, "apps.open") > 0);
        await cancel.CancelAsync();
        Assert.Equal("CANCELLED", (await Assert.ThrowsAsync<EngineException>(() => opening)).Code);

        using var expired = new CancellationTokenSource();
        await expired.CancelAsync();
        await DisposeWorkersAsync(first, expired.Token);
        Assert.True(Claimed(first));
        await Refused(StartUnpreparedAsync(SameDaemon(Named(Listed(Open("mine"))), first)));

        finishOpen.SetResult(Opened());
        await Eventually(() => !Claimed(first));

        // Same-process provision + worker: provision's end releases its hold, but the claim stays held until the worker's
        // timed-out command settles, blocking both another run and a replacement worker.
        var finishProvisionedOpen = new TaskCompletionSource<JsonNode?>();
        var hosted = Attached(Listed(Open("mine")));
        hosted.Fake.RespondAsync(DeviceMethods.AppsOpen, (_, _) => finishProvisionedOpen.Task);
        var prepared = await PrepareAsync(hosted);
        var session = await OpenAsync(hosted, prepared);
        using var hostedCancel = new CancellationTokenSource();
        var hostedOpen = session.RestartAsync(hostedCancel.Token);
        await Eventually(() => Count(hosted, "apps.open") > 0);
        await hostedCancel.CancelAsync();
        Assert.Equal("CANCELLED", (await Assert.ThrowsAsync<EngineException>(() => hostedOpen)).Code);

        await DisposeWorkersAsync(hosted, expired.Token);

        // Even if a replacement worker tries to start on the same resource before the stuck command settles, it is refused.
        await Refused(OpenAsync(hosted, prepared));

        // And even after provision's end, the claim stays held until the stuck command finishes.
        await hosted.Engine.FinishAsync(Harness.FinishInfo(), CancellationToken.None);
        Assert.True(Claimed(hosted));
        await Refused(PrepareAsync(SameDaemon(Attached(Listed(Open("mine"))), hosted)));
        finishProvisionedOpen.SetResult(Opened());
        await Eventually(() => !Claimed(hosted));
    }

    private static JsonObject Opened() =>
        new()
        {
            ["session"] = "mine",
            ["appName"] = "Settings",
            ["appBundleId"] = "com.apple.Preferences",
        };

    [Fact]
    public async Task Maps_unset_AGENT_DEVICE_STATE_DIR_and_explicit_home_agent_device_to_the_same_claim_key_and_separates_other_daemons()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var first = Attached(Listed(Open("mine")));
        first.Environment.Remove("AGENT_DEVICE_STATE_DIR");
        first.Environment["AGENT_DEVICE_SESSION"] = $"mine-{Guid.NewGuid():n}";
        var session = first.Environment["AGENT_DEVICE_SESSION"]!;
        first.Fake.Respond(DeviceMethods.SessionsList, _ => Listed(Open(session)));
        await PrepareAsync(first);
        var second = Attached(Listed(Open(session)));
        second.Environment["AGENT_DEVICE_SESSION"] = session;
        second.Environment["AGENT_DEVICE_STATE_DIR"] = Path.Combine(home, ".agent-device");
        var failure = await Assert.ThrowsAsync<ConfigurationException>(() => PrepareAsync(second));
        Assert.Equal("UNSUPPORTED_CAPABILITY", failure.Code);
        await first.Engine.FinishAsync(Harness.FinishInfo(), CancellationToken.None);

        var suffix = Guid.NewGuid().ToString("n");
        var a = Attached(Listed(Open("mine")));
        a.Environment.Remove("AGENT_DEVICE_STATE_DIR");
        a.Environment["AGENT_DEVICE_DAEMON_BASE_URL"] = $"http://a-{suffix}.example";
        await PrepareAsync(a);
        var b = Attached(Listed(Open("mine")));
        b.Environment.Remove("AGENT_DEVICE_STATE_DIR");
        b.Environment["AGENT_DEVICE_DAEMON_BASE_URL"] = $"http://b-{suffix}.example";
        Assert.Single(Bindings(await PrepareAsync(b)));
        Assert.Contains($"http://a-{suffix}.example\0mine", MobileAttach.ClaimKeys);
        Assert.Contains($"http://b-{suffix}.example\0mine", MobileAttach.ClaimKeys);
        await a.Engine.FinishAsync(Harness.FinishInfo(), CancellationToken.None);
        await b.Engine.FinishAsync(Harness.FinishInfo(), CancellationToken.None);
    }
}
