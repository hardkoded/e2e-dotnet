// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using static E2E.Mobile.Tests.EngineAttach.AttachFixture;

namespace E2E.Mobile.Tests.EngineAttach;

/// <summary>Upstream's <c>describe('provision on an attached session')</c> of <c>engine-attach.test.ts</c>.</summary>
public sealed class ProvisionOnAnAttachedSessionTests
{
    [Fact]
    public async Task Runs_one_worker_reserves_the_device_and_boots_prepares_and_closes_nothing()
    {
        var h = Attached(Listed(Open("mine")));
        var lines = new List<string>();
        var prepared = await PrepareAsync(h, slots: 3, log: lines.Add);
        Assert.Equal(1, prepared.Workers);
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
        Assert.Equal([Udid], prepared.ReservedResources);
        Assert.Equal(1, prepared.Limit);
        Assert.False(string.IsNullOrEmpty(prepared.ReceiptDir));
        Assert.Equal(
            [
                "running inside agent-device session \"mine\" on iPhone 17: one worker (3 asked), and the session stays open when the run ends",
            ],
            lines
        );
        Assert.Equal(["sessions.list"], h.Fake.Methods());
        Assert.Equal(["e2e-inventory"], h.ClientSessions);

        // The run's end only drops the in-process claim.
        await h.Engine.FinishAsync(Harness.FinishInfo(), CancellationToken.None);
        Assert.Equal(["sessions.list"], h.Fake.Methods());
        Untouched(h);

        var one = Attached(Listed(Open("mine")));
        var single = new List<string>();
        await PrepareAsync(one, log: single.Add);
        Assert.Equal(
            [
                "running inside agent-device session \"mine\" on iPhone 17: one worker, and the session stays open when the run ends",
            ],
            single
        );
    }

    [Fact]
    public async Task Binds_nothing_and_lists_nothing_for_no_demand_and_binds_an_Android_session_the_same_way()
    {
        var idle = Attached(Listed(Open("mine")));
        var none = await PrepareAsync(idle, slots: 0);
        Assert.Null(none.Workers);
        Assert.Empty(none.Env);
        Assert.Empty(idle.Fake.Methods());

        var android = Attached(
            Listed(Open("mine", platform: "android", id: "emulator-5554", deviceName: "Pixel 9")),
            options => options with { Platform = MobilePlatform.Android }
        );
        var started = await PrepareAsync(android);
        Assert.Equal(
            new SlotBinding
            {
                DeviceId = "emulator-5554",
                Device = "Pixel 9",
                Session = "mine",
                Attached = true,
            },
            Assert.Single(Bindings(started))
        );
        Assert.Equal(["sessions.list"], android.Fake.Methods());
        var handle = MobileEngine.BuildHandle(android.Engine.Runtime);
        await handle.Init!(
            new EngineInitInfo
            {
                RunId = "run-1",
                TargetName = "ios",
                WorkerSlot = 0,
                Env = Harness.WorkerEnv(started),
                ProjectRoot = android.Root,
                Log = _ => { },
            }
        );
        await handle.StartAttempt!(Attempt(android, "a1"));
        Assert.Null(EngineHandleBridge.ToSessionHandle(handle, "run-1", "a1").Storage);
        await handle.EndAttempt!(Cleanup());
        await handle.Dispose!(
            new EngineDisposeContext { CleanupTimeout = TimeSpan.FromSeconds(5), Signal = CancellationToken.None }
        );
    }
}
