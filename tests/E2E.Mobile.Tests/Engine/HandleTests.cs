// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Mobile.Tests.Engine;

/// <summary>.NET-only: upstream's <c>mobile()</c> is the handle itself, and its tests read it off the manifest. <see cref="MobileEngine.Create(MobileOptions)"/> is the handle over <see cref="MobileEngineAdapter"/>.</summary>
public sealed class HandleTests
{
    [Fact]
    public void Declares_the_device_fixture_the_session_hooks_and_the_lifecycle_of_one_worker_per_device()
    {
        var handle = MobileEngine.Create(Harness.Create(options => options with { Devices = ["a", "b", "c"] }).Engine);
        Assert.Equal("mobile", handle.Name);
        Assert.Equal("ios", handle.Platform);
        Assert.Equal(EngineManifest.SpiVersion, handle.SpiVersion);
        Assert.Equal(3, handle.Workers);
        Assert.True(handle.SelectsDevice);
        Assert.True(handle.GrantsAllPermissions);
        Assert.True(handle.LaunchArgumentValues);
        Assert.Equal(EngineIsolation.Worker, handle.Isolation);
        Assert.Contains(MobileEngine.FixtureName, handle.Fixtures!.Keys);
        Assert.Contains("tap", handle.Actions!);
        Assert.NotNull(handle.PointerActions);
        Assert.NotNull(handle.Session?.Back);
        Assert.NotNull(handle.Session?.Restart);
        Assert.NotNull(handle.Session?.OpenLink);
        Assert.Null(handle.Session?.Open);
        Assert.NotNull(handle.Artifacts?.Screenshot);
        Assert.NotNull(handle.Artifacts?.StartVideo);
        Assert.NotNull(handle.Keyboard?.Dismiss);
        Assert.NotNull(handle.ViewportIntersection);
        Assert.NotNull(handle.Prepare);
        Assert.NotNull(handle.Finish);
        Assert.NotNull(handle.Doctor);
        Assert.NotNull(handle.Init);
        Assert.NotNull(handle.StartAttempt);
        Assert.NotNull(handle.EndAttempt);
        Assert.NotNull(handle.Dispose);
    }

    [Fact]
    public void Leaves_the_worker_count_open_when_the_devices_are_discovered_and_selects_none_from_a_provider()
    {
        Assert.Null(MobileEngine.Create(Harness.Create().Engine).Workers);
    }

    [Fact]
    public async Task Starts_the_worker_slot_init_names_and_ends_its_attempt()
    {
        var harness = Harness.Create();
        var handle = MobileEngine.Create(harness.Engine);
        await handle.Init!(
            new EngineInitInfo
            {
                RunId = "run",
                TargetName = "ios",
                WorkerSlot = 2,
                Env = new Dictionary<string, string?>(),
                ProjectRoot = harness.Root,
                Log = _ => { },
            }
        );
        await handle.StartAttempt!(
            new EngineAttemptContext
            {
                AttemptId = "a1",
                ArtifactsDir = Path.Combine(harness.Root, "artifacts"),
                ResolveSecret = (_, _) => throw new InvalidOperationException("no secrets"),
                AppLog = _ => { },
                Navigation = _ => { },
                Environment = _ => { },
            }
        );
        var session = Assert.Single(harness.Engine.ActiveSessions);
        Assert.Equal(("ios", 2), session.Surface.Slot);
        await handle.EndAttempt!(new EngineCleanupContext(CancellationToken.None, TimeSpan.FromSeconds(5)));
        Assert.Empty(harness.Engine.ActiveSessions);
        await handle.Dispose!(
            new EngineDisposeContext { CleanupTimeout = TimeSpan.FromSeconds(5), Signal = CancellationToken.None }
        );
    }
}
