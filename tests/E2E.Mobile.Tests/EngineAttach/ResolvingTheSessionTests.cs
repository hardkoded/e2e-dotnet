// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using static E2E.Mobile.Tests.EngineAttach.AttachFixture;

namespace E2E.Mobile.Tests.EngineAttach;

/// <summary>Upstream's <c>describe('resolving the session')</c> of <c>engine-attach.test.ts</c>.</summary>
public sealed class ResolvingTheSessionTests
{
    private static async Task<SlotBinding> Resolved(Harness h) => Bindings(await PrepareAsync(h))[0];

    [Fact]
    public async Task Matches_the_address_first_then_the_name_and_drives_the_session_by_its_address()
    {
        var byAddress = Harness.Create();
        byAddress.Environment["AGENT_DEVICE_SESSION"] = "cwd:abc:default";
        byAddress.Fake.Respond(DeviceMethods.SessionsList, _ => Listed(Open("default", "cwd:abc:default")));
        Assert.Equal("cwd:abc:default", (await Resolved(byAddress)).Session);

        var byName = Harness.Create();
        byName.Environment["AGENT_DEVICE_SESSION"] = "default";
        byName.Fake.Respond(DeviceMethods.SessionsList, _ => Listed(Open("default", "cwd:abc:default")));
        var prepared = await PrepareAsync(byName);
        Assert.False(string.IsNullOrEmpty(prepared.ReceiptDir));
        Assert.Equal(
            new SlotBinding
            {
                DeviceId = Udid,
                Device = "iPhone 17",
                Session = "cwd:abc:default",
                Attached = true,
            },
            Assert.Single(Bindings(prepared))
        );

        // An exact address wins over another session's name.
        var both = Harness.Create();
        both.Environment["AGENT_DEVICE_SESSION"] = "x";
        both.Fake.Respond(DeviceMethods.SessionsList, _ =>
            Listed(Open("x", "cwd:1:x", id: "A"), Open("y", "x", id: "B"))
        );
        Assert.Equal("B", (await Resolved(both)).DeviceId);

        // A daemon older than `address` addresses a session by its name; the list is read under e2e's own session.
        var old = Attached(Listed(Open("mine", omitAddress: true)));
        Assert.Equal("mine", (await Resolved(old)).Session);
        Assert.Equal(["e2e-inventory"], old.ClientSessions);

        // Nor under the `session` option, whichever names the session.
        var prefixed = Attached(Listed(Open("mine")), options => options with { Session = "qa" });
        await PrepareAsync(prefixed);
        Assert.Equal(["e2e-inventory"], prefixed.ClientSessions);
        var option = Named(Listed(Open("mine")));
        await PrepareAsync(option);
        Assert.Equal(["e2e-inventory"], option.ClientSessions);
    }

    [Fact]
    public async Task Refuses_a_name_two_open_sessions_share_listing_each_by_address_through_either_way_of_naming_it()
    {
        var mixed = Listed(
            Open("mine", "cwd:a:mine", deviceName: "iPhone 17"),
            Open("mine", "cwd:b:mine", deviceName: "Pixel 9", platform: "android")
        );
        var viaEnv = Attached(mixed);
        var failure = await Assert.ThrowsAsync<EngineException>(() => PrepareAsync(viaEnv));
        Assert.Equal("ENGINE_FAILURE", failure.Code);
        Assert.False(failure.Retryable);
        Assert.Equal(
            "2 open agent-device sessions are named \"mine\" (\"cwd:a:mine\" (iPhone 17), \"cwd:b:mine\" (Pixel 9)); pass one by its address",
            failure.Message
        );
        Untouched(viaEnv);

        var samePlatform = Listed(
            Open("mine", "cwd:a:mine", deviceName: "iPhone 17"),
            Open("mine", "cwd:b:mine", deviceName: "iPhone 16e")
        );
        var viaOption = Named(samePlatform);
        var optionFailure = await Assert.ThrowsAsync<EngineException>(() => PrepareAsync(viaOption));
        Assert.Equal("ENGINE_FAILURE", optionFailure.Code);
        Assert.Equal(
            "2 open agent-device sessions are named \"mine\" (\"cwd:a:mine\" (iPhone 17), \"cwd:b:mine\" (iPhone 16e)); pass one by its address",
            optionFailure.Message
        );
        Untouched(viaOption);
    }

    [Fact]
    public async Task Refuses_an_AGENT_DEVICE_SESSION_that_is_not_open_listing_the_open_ones_a_user_could_attach_to_without_starting_a_daemon()
    {
        var h = Attached(
            Listed(
                Open("other", deviceName: "iPhone 16e"),
                Open("droid", platform: "android", deviceName: "Pixel 9"),
                Open(Harness.SessionFor("ios", 0, "run_9"))
            )
        );
        var failure = await Assert.ThrowsAsync<EngineException>(() => PrepareAsync(h));
        Assert.Equal("ENGINE_FAILURE", failure.Code);
        Assert.False(failure.Retryable);
        Assert.Equal(
            "agent-device session \"mine\" (AGENT_DEVICE_SESSION) is not open (open ios sessions: \"other\" (iPhone 16e)); open it first (`npx agent-device open <app> --session mine`), or unset AGENT_DEVICE_SESSION",
            failure.Message
        );
        Untouched(h);

        var none = Attached(Listed());
        var empty = await Assert.ThrowsAsync<EngineException>(() => PrepareAsync(none));
        Assert.Contains("is not open (no ios session is open)", empty.Message);
    }

    [Fact]
    public async Task Fails_cleanly_when_the_daemon_holding_AGENT_DEVICE_SESSION_does_not_answer_and_never_starts_one()
    {
        var h = Attached(Listed());
        h.Fake.Respond(DeviceMethods.SessionsList, _ =>
            throw new AgentDeviceError("COMMAND_FAILED", "daemon not running")
        );
        var failure = await Assert.ThrowsAsync<EngineException>(() => PrepareAsync(h));
        Assert.Contains("daemon not running", failure.Message);
        var started = await Assert.ThrowsAnyAsync<Exception>(() => StartUnpreparedAsync(h));
        Assert.Contains("daemon not running", started.Message);
        Untouched(h);
    }

    [Fact]
    public async Task Refuses_a_session_an_e2e_run_opened_for_itself()
    {
        var owner = SessionNames.Owner;
        var host = owner[..owner.IndexOf('-', StringComparison.Ordinal)];
        foreach (
            var session in new[]
            {
                Harness.SessionFor("ios", 0, "run_9"),
                $"e2e-{host}-p2000000000-ctx-0123abcd",
                $"e2e-{owner}-boot-0123abcd",
                Harness.SessionFor("ios", 0, "run_9", "qa"),
            }
        )
        {
            var h = Harness.Create();
            h.Environment["AGENT_DEVICE_SESSION"] = session;
            h.Fake.Respond(DeviceMethods.SessionsList, _ => Listed(Open(session)));
            var failure = await Assert.ThrowsAsync<ConfigurationException>(() => PrepareAsync(h));
            Assert.Equal("INVALID_CONFIG", failure.Code);
            Assert.Equal(
                $"cannot attach to \"{session}\" because it is a session an e2e run opened for itself; name a session you opened",
                failure.Message
            );
        }

        var owned = Harness.SessionFor("ios", 0, "run_9");
        var viaOption = Harness.Create(options => options with { Session = owned });
        viaOption.Fake.Respond(DeviceMethods.SessionsList, _ => Listed(Open(owned)));
        var refused = await Assert.ThrowsAsync<ConfigurationException>(() => PrepareAsync(viaOption));
        Assert.Equal("INVALID_CONFIG", refused.Code);
    }

    [Fact]
    public async Task Refuses_AGENT_DEVICE_SESSION_on_another_platform_naming_its_device_and_the_target()
    {
        var droid = Open("mine", platform: "android", deviceName: "Pixel 9", id: "emulator-5554");
        var h = Attached(Listed(droid));
        var failure = await Assert.ThrowsAsync<ConfigurationException>(() => PrepareAsync(h));
        Assert.Equal("INVALID_CONFIG", failure.Code);
        Assert.Equal(
            "agent-device session \"mine\" runs on Pixel 9, an android device, but target \"ios\" (ios) drives ios; pick an android target with --target, or attach an ios session",
            failure.Message
        );
        Assert.Equal(0, Count(h, "devices.boot"));
    }

    [Fact]
    public async Task Refuses_E2E_DEVICE_naming_another_device_and_takes_it_when_it_names_the_sessions_device_by_id_or_name()
    {
        var pinned = Attached(Listed(Open("mine")));
        pinned.Environment["E2E_DEVICE"] = "iPhone 16e";
        var failure = await Assert.ThrowsAsync<ConfigurationException>(() => PrepareAsync(pinned));
        Assert.Equal("INVALID_CONFIG", failure.Code);
        Assert.Equal(
            $"agent-device session \"mine\" runs on iPhone 17 ({Udid}), but E2E_DEVICE (e2e run --device) names device \"iPhone 16e\"; drop one of the two",
            failure.Message
        );

        var viaOption = Named(Listed(Open("mine")));
        viaOption.Environment["E2E_DEVICE"] = "iPhone 16e";
        var optionFailure = await Assert.ThrowsAsync<ConfigurationException>(() => PrepareAsync(viaOption));
        Assert.Equal("INVALID_CONFIG", optionFailure.Code);
        Assert.Contains("E2E_DEVICE", optionFailure.Message);

        foreach (var device in new[] { Udid.ToLowerInvariant(), "iphone 17" })
        {
            var h = Attached(Listed(Open("mine")));
            h.Environment["E2E_DEVICE"] = device;
            Assert.Equal([Udid], Bindings(await PrepareAsync(h)).Select(binding => binding.DeviceId));
        }

        // Physical iPhone hardware UDIDs and Android serials also compare case-insensitively.
        var iphone = Attached(Listed(Open("mine", id: "00008030-001A12345678901E", deviceName: "Oskar iPhone")));
        iphone.Environment["E2E_DEVICE"] = "00008030-001a12345678901e";
        Assert.Equal(
            ["00008030-001A12345678901E"],
            Bindings(await PrepareAsync(iphone)).Select(binding => binding.DeviceId)
        );

        var pixel = Attached(
            Listed(Open("mine", platform: "android", id: "R58M123ABC", deviceName: "Pixel 9")),
            options => options with { Platform = MobilePlatform.Android }
        );
        pixel.Environment["E2E_DEVICE"] = "r58m123abc";
        Assert.Equal(["R58M123ABC"], Bindings(await PrepareAsync(pixel)).Select(binding => binding.DeviceId));

        var launch = Attached(Listed(Open("mine")));
        var launchFailure = await Assert.ThrowsAsync<ConfigurationException>(() =>
            PrepareAsync(launch, overrides: new MobileLaunchOptions { Device = "iPhone 16e" })
        );
        Assert.Equal("INVALID_CONFIG", launchFailure.Code);
        Assert.Contains("but the launch names device \"iPhone 16e\"", launchFailure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Drives_the_sessions_device_over_a_configured_device_which_stays_the_pool_for_further_contexts()
    {
        var h = Attached(Listed(Open("mine")), options => options with { Devices = ["iPhone 16e", "iPad Pro"] });
        var bindings = Bindings(await PrepareAsync(h));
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
            bindings
        );
        Assert.Equal(0, Count(h, "devices.boot"));
    }

    [Fact]
    public async Task Refuses_a_device_another_target_of_the_run_already_drives()
    {
        var h = Attached(Listed(Open("mine")));
        var failure = await Assert.ThrowsAsync<ConfigurationException>(() =>
            PrepareAsync(h, reservedResources: [Udid])
        );
        Assert.Equal("UNSUPPORTED_CAPABILITY", failure.Code);
        Assert.Equal(
            "agent-device session \"mine\" runs on iPhone 17, which already runs another target in this run; run one target with --target",
            failure.Message
        );
    }
}
