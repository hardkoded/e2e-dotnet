// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Mobile.Tests.Engine;

/// <summary>.NET-only: upstream's <c>mobile()</c> tests read the engine and the handle a worker opens. These read the port's.</summary>
public sealed class HandleTests
{
    [Fact]
    public async Task Declares_the_hooks_of_the_engine_and_what_an_opened_handle_drives()
    {
        var harness = Harness.Create();
        var engine = harness.Engine.Definition;
        Assert.Equal("mobile", engine.Name);
        Assert.Equal("ios", engine.Platform);
        Assert.NotNull(engine.Prepare);
        Assert.NotNull(engine.Start);
        Assert.NotNull(engine.Doctor);

        var (worker, handle) = await Started(harness);
        try
        {
            Assert.NotNull(handle.Extend);
            Assert.Contains("tap", handle.Actions!.Kinds);
            Assert.NotNull(handle.PointerActions);
            Assert.NotNull(handle.Back);
            Assert.NotNull(handle.Restart);
            Assert.NotNull(handle.OpenApp);
            Assert.True(handle.LaunchesPinnedApp);
            Assert.True(handle.OpensLinks);
            Assert.NotNull(handle.Artifacts?.Screenshot);
            Assert.NotNull(handle.Artifacts?.StartVideo);
            Assert.NotNull(handle.Keyboard?.Dismiss);
            Assert.NotNull(handle.MeasureViewportIntersection);
            Assert.NotNull(handle.Dispose);
        }
        finally
        {
            await Ended(worker, handle);
        }
    }

    [Fact]
    public async Task Starts_the_worker_slot_its_data_names_and_ends_its_attempt()
    {
        var harness = Harness.Create();
        var worker = await TestWorker.StartAsync(harness, workerSlot: 2);
        var handle = await worker.OpenAsync();
        var session = Assert.Single(harness.Engine.ActiveSurfaces);
        Assert.Equal(("ios", (string?)null, 2), session.Slot);
        await handle.Dispose!(new EngineDisposeOptions { Timeout = TimeSpan.FromSeconds(5) });
        Assert.Empty(harness.Engine.ActiveSurfaces);
        await worker.DisposeAsync();
    }

    private static async Task<(TestWorker Worker, EngineSessionHandle Handle)> Started(Harness harness)
    {
        var worker = await TestWorker.StartAsync(harness);
        return (worker, await worker.OpenAsync());
    }

    private static async Task Ended(TestWorker worker, EngineSessionHandle handle)
    {
        await handle.Dispose!(new EngineDisposeOptions { Timeout = TimeSpan.FromSeconds(5) });
        await worker.DisposeAsync();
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
        var (worker, handle) = await Started(harness);
        try
        {
            await handle.Restart!(TestWorker.Call);
            var snapshot = await handle.Observe!(null, TestWorker.Call);
            var about = Walk(snapshot.Root).First(node => node.Name == "About" && node.Ref.Id != "root");
            await handle.Perform!(about.Ref, new LocatorAction.Tap(), TestWorker.Call);
            Assert.NotNull(harness.Fake.LastArgs("interactions.press"));
            Assert.Contains("\"@e4\"", harness.Fake.LastArgs("interactions.press")!.ToJsonString());
        }
        finally
        {
            await Ended(worker, handle);
        }
    }

    [Fact]
    public async Task Swipes_the_whole_screen_from_the_root_ref()
    {
        var harness = Harness.Create();
        var (worker, handle) = await Started(harness);
        try
        {
            await handle.Restart!(TestWorker.Call);
            var snapshot = await handle.Observe!(null, TestWorker.Call);
            await handle.Perform!(
                snapshot.Root.Ref,
                new LocatorAction.Swipe(ScrollDirection.Down, 0.5, TimeSpan.FromMilliseconds(400)),
                TestWorker.Call
            );
            Assert.NotNull(harness.Fake.LastArgs("interactions.pan"));
        }
        finally
        {
            await Ended(worker, handle);
        }
    }

    [Fact]
    public async Task Reports_a_ref_the_surface_never_minted_as_stale()
    {
        var harness = Harness.Create();
        var (worker, handle) = await Started(harness);
        try
        {
            var stale = await Assert.ThrowsAsync<EngineException>(() =>
                handle.Perform!(new NodeRef("n999", ""), new LocatorAction.Tap(), TestWorker.Call)
            );
            Assert.Equal("NODE_STALE", stale.Code);
        }
        finally
        {
            await Ended(worker, handle);
        }
    }

    [Fact]
    public async Task Serves_the_device_members_and_their_deprecated_alias_of_the_attempt_it_started()
    {
        var harness = Harness.Create();
        var (worker, handle) = await Started(harness);
        try
        {
            var session = Assert.Single(harness.Engine.ActiveSurfaces);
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
            var extension = handle.Extend!(new TestEngineSteps(), screen);
            var device = Assert.IsType<Device>(extension.Context);
            Assert.Same(device, extension.Aliases![MobileEngine.FixtureName]);
            // The extension built the device members on the attempt's screen, so they mint locators.
            Assert.NotNull(device.Locator("id=ABOUT"));
        }
        finally
        {
            await Ended(worker, handle);
        }
    }
}
