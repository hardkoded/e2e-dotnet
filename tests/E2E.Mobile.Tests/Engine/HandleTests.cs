// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Mobile.Tests.Engine;

/// <summary>.NET-only: upstream's <c>mobile()</c> is the handle itself, and its tests read it off the manifest. <see cref="MobileEngine.BuildEngine"/> assembles it over a runtime, as upstream's <c>buildEngine</c> does, and the handle owns its surface per worker.</summary>
public sealed class HandleTests
{
    [Fact]
    public void Declares_the_device_fixture_the_session_hooks_and_the_lifecycle_of_one_worker_per_device()
    {
        var handle = MobileEngine.BuildEngine(
            Harness.Create(options => options with { Devices = ["a", "b", "c"] }).Engine.Runtime
        );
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
        Assert.Null(MobileEngine.BuildEngine(Harness.Create().Engine.Runtime).Workers);
    }

    [Fact]
    public async Task Starts_the_worker_slot_init_names_and_ends_its_attempt()
    {
        var harness = Harness.Create();
        var handle = MobileEngine.BuildEngine(harness.Engine.Runtime);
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

    private static async Task<EngineHandle> Started(Harness harness)
    {
        var handle = MobileEngine.BuildEngine(harness.Engine.Runtime);
        await handle.Init!(
            new EngineInitInfo
            {
                RunId = "run",
                TargetName = "ios",
                WorkerSlot = 0,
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
        return handle;
    }

    private static async Task Ended(EngineHandle handle)
    {
        await handle.EndAttempt!(new EngineCleanupContext(CancellationToken.None, TimeSpan.FromSeconds(5)));
        await handle.Dispose!(
            new EngineDisposeContext { CleanupTimeout = TimeSpan.FromSeconds(5), Signal = CancellationToken.None }
        );
    }

    private static IEnumerable<SemanticNode> Walk(SemanticNode root)
    {
        yield return root;
        foreach (var child in root.Children ?? [])
        {
            foreach (var inner in Walk(child))
            {
                yield return inner;
            }
        }
    }

    [Fact]
    public async Task Observes_and_taps_a_node_of_its_own_observation_on_the_surface_it_started()
    {
        var harness = Harness.Create();
        var handle = await Started(harness);
        try
        {
            await handle.Session!.Restart!(OperationContext.Test);
            var snapshot = await handle.Observe!(OperationContext.Test, null);
            var about = Walk(snapshot.Root).First(node => node.Name == "About" && node.Ref.Id != "root");
            await handle.Perform!(about.Ref, new LocatorAction.Tap(), OperationContext.Test);
            Assert.NotNull(harness.Fake.LastArgs("interactions.press"));
            Assert.Contains("\"@e4\"", harness.Fake.LastArgs("interactions.press")!.ToJsonString());
        }
        finally
        {
            await Ended(handle);
        }
    }

    [Fact]
    public async Task Swipes_the_whole_screen_from_the_root_ref()
    {
        var harness = Harness.Create();
        var handle = await Started(harness);
        try
        {
            await handle.Session!.Restart!(OperationContext.Test);
            var snapshot = await handle.Observe!(OperationContext.Test, null);
            await handle.Perform!(
                snapshot.Root.Ref,
                new LocatorAction.Swipe(ScrollDirection.Down),
                OperationContext.Test
            );
            Assert.NotNull(harness.Fake.LastArgs("interactions.scroll"));
        }
        finally
        {
            await Ended(handle);
        }
    }

    [Fact]
    public async Task Refuses_a_second_start_while_its_attempt_is_running()
    {
        var harness = Harness.Create();
        var handle = await Started(harness);
        try
        {
            var refused = await Assert.ThrowsAsync<EngineException>(() =>
                handle.StartAttempt!(
                    new EngineAttemptContext
                    {
                        AttemptId = "a2",
                        ArtifactsDir = Path.Combine(harness.Root, "artifacts"),
                        ResolveSecret = (_, _) => throw new InvalidOperationException("no secrets"),
                        AppLog = _ => { },
                        Navigation = _ => { },
                        Environment = _ => { },
                    }
                )
            );
            Assert.Equal("ENGINE_FAILURE", refused.Code);
            Assert.Equal(
                "the previous attempt of this engine has not ended; it cannot start another.",
                refused.Message
            );
        }
        finally
        {
            await Ended(handle);
        }
    }

    [Fact]
    public async Task Fails_to_observe_before_an_attempt_starts()
    {
        var handle = MobileEngine.BuildEngine(Harness.Create().Engine.Runtime);
        var refused = await Assert.ThrowsAsync<EngineException>(() => handle.Observe!(OperationContext.Test, null));
        Assert.Equal("ENGINE_FAILURE", refused.Code);
        Assert.Equal("the engine has no attempt started.", refused.Message);
    }

    [Fact]
    public async Task Reports_a_ref_the_surface_never_minted_as_stale()
    {
        var harness = Harness.Create();
        var handle = await Started(harness);
        try
        {
            var stale = await Assert.ThrowsAsync<EngineException>(() =>
                handle.Perform!(new NodeRef("n999", ""), new LocatorAction.Tap(), OperationContext.Test)
            );
            Assert.Equal("NODE_STALE", stale.Code);
        }
        finally
        {
            await Ended(handle);
        }
    }

    [Fact]
    public async Task Serves_the_device_fixture_of_the_attempt_it_started()
    {
        var harness = Harness.Create();
        var handle = await Started(harness);
        try
        {
            var session = Assert.Single(harness.Engine.ActiveSessions);
            var screen = new Screen(
                session.ObserveAsync,
                session.PerformAsync,
                () => CancellationToken.None,
                () => { },
                TimeSpan.FromSeconds(5),
                TimeSpan.FromSeconds(5),
                locate: async (expression, timeout, token) =>
                    (await session.LocateAsync(expression, timeout, token)).ToArray()
            );
            var factory = Assert.IsType<Func<EngineFixtureContext, Device>>(handle.Fixtures![MobileEngine.FixtureName]);
            var device = factory(new EngineFixtureContext(screen));
            Assert.Same(session.Device, device);
            // The factory told the attempt's context to the surface, so the fixture mints locators.
            Assert.NotNull(device.Locator("id=ABOUT"));
        }
        finally
        {
            await Ended(handle);
        }
    }
}
