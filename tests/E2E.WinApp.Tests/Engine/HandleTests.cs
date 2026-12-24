// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.WinApp;
using E2E.WinApp.Tests.Helpers;

namespace E2E.WinApp.Tests.Engine;

/// <summary>.NET-only: upstream has no Windows engine. <see cref="WinAppEngine.Create(WinAppOptions)"/> is an engine handle: its hooks drive one attempt, scripted on the driver seam.</summary>
public sealed class HandleTests
{
    private static EngineStartOptions<WinAppWorkerData> Start() =>
        new() { ProjectRoot = Harness.Root, OnNotice = _ => { } };

    private static EngineOpenOptions Open(CancellationToken signal = default) =>
        new() { AttemptId = "a1", Signal = signal };

    private static readonly EngineDisposeOptions Dispose = new() { Timeout = TimeSpan.FromSeconds(5) };

    [Fact]
    public void Declares_a_pinned_app_engine_with_the_window_fixture()
    {
        var engine = WinAppEngine.Create(Harness.Options());
        Assert.Equal("windows", engine.Platform);
        Assert.NotNull(engine.Start);
        Assert.NotNull(engine.Prepare);
    }

    [Fact]
    public async Task Prepares_one_worker()
    {
        var engine = WinAppEngine.Create(Harness.Options());
        var prepared = await engine.Prepare!(
            new EnginePrepareOptions
            {
                RunId = "run",
                TargetName = "desk",
                MaxWorkers = 4,
                OnNotice = _ => { },
            }
        );
        Assert.Single(prepared.Workers!);
    }

    [Fact]
    public async Task Opens_a_handle_that_launches_the_pinned_app_and_declares_the_window_fixture()
    {
        await using var harness = new Harness();
        var engine = WinAppEngine.Create(harness.Engine);
        var worker = harness.Track(await engine.Start!(Start()));
        var handle = harness.Track(await worker.Open(Open()));
        Assert.Contains("tap", handle.Actions!.Kinds);
        Assert.Null(handle.PointerActions);
        Assert.Null(handle.Navigate);
        Assert.NotNull(handle.OpenApp);
        Assert.NotNull(handle.Restart);
        Assert.Null(handle.Back);
        var extension = handle.Extend!(null!, null!);
        Assert.IsType<Window>(extension.Context);
        Assert.Contains(WinAppEngine.FixtureName, extension.Aliases!.Keys);
        await handle.Dispose!(Dispose);
        await worker.Dispose(Dispose);
    }

    [Fact]
    public void Refuses_a_url_app()
    {
        var handle = WinAppEngine.Create(Harness.Options());
        var error = Assert.Throws<ConfigurationException>(() =>
            handle.Validate!(
                new EngineAppDeclaration { Url = "http://localhost", AppPath = "bin/Desk.exe" },
                new EngineValidateOptions()
            )
        );
        Assert.Equal("INVALID_CONFIG", error.Code);
    }

    [Fact]
    public async Task Runs_an_attempt_through_its_handle()
    {
        await using var harness = new Harness();
        harness.Driver.Trees[FakeWindowDriver.MainHandle] = RawElements.Settings();
        var worker = harness.Track(await WinAppEngine.Create(harness.Engine).Start!(Start()));
        var handle = harness.Track(await worker.Open(Open()));
        var call = new EngineCall(CancellationToken.None, TimeSpan.FromSeconds(5), OperationOrigin.Agent);
        await handle.Restart!(call);
        var snapshot = await handle.Observe!(null, call);
        Assert.NotNull(snapshot.Root);
        Assert.Single(harness.Engine.ActiveSessions);
        await handle.Dispose!(Dispose);
        Assert.Empty(harness.Engine.ActiveSessions);
        await worker.Dispose(Dispose);
    }

    [Fact]
    public async Task Refuses_an_overlapping_context_without_closing_the_open_one_and_serves_the_next()
    {
        await using var harness = new Harness();
        harness.Driver.Trees[FakeWindowDriver.MainHandle] = RawElements.Settings();
        var worker = harness.Track(await WinAppEngine.Create(harness.Engine).Start!(Start()));
        var first = harness.Track(await worker.Open(Open()));
        var refused = await Assert.ThrowsAsync<EngineException>(() => worker.Open(Open()));
        Assert.Equal(EngineErrorCodes.UnsupportedCapability, refused.Code);
        Assert.Single(harness.Engine.ActiveSessions);
        await first.Dispose!(Dispose);
        Assert.Empty(harness.Engine.ActiveSessions);
        var next = harness.Track(await worker.Open(Open()));
        Assert.Single(harness.Engine.ActiveSessions);
        await next.Dispose!(Dispose);
        await worker.Dispose(Dispose);
    }

    [Fact]
    public async Task Frees_the_worker_when_an_open_failed()
    {
        await using var harness = new Harness();
        harness.Driver.Trees[FakeWindowDriver.MainHandle] = RawElements.Settings();
        var worker = harness.Track(await WinAppEngine.Create(harness.Engine).Start!(Start()));
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => worker.Open(Open(canceled.Token)));
        var next = harness.Track(await worker.Open(Open()));
        Assert.Single(harness.Engine.ActiveSessions);
        await next.Dispose!(Dispose);
        await worker.Dispose(Dispose);
    }

    [Fact]
    public async Task Refuses_an_open_once_the_worker_is_disposed()
    {
        await using var harness = new Harness();
        var worker = harness.Track(await WinAppEngine.Create(harness.Engine).Start!(Start()));
        await worker.Dispose(Dispose);
        var refused = await Assert.ThrowsAsync<EngineException>(() => worker.Open(Open()));
        Assert.Equal(EngineErrorCodes.InvalidState, refused.Code);
    }

    [Fact]
    public async Task Frees_no_slot_when_an_earlier_handle_is_disposed_again()
    {
        await using var harness = new Harness();
        harness.Driver.Trees[FakeWindowDriver.MainHandle] = RawElements.Settings();
        var worker = harness.Track(await WinAppEngine.Create(harness.Engine).Start!(Start()));
        var first = harness.Track(await worker.Open(Open()));
        await first.Dispose!(Dispose);
        var second = harness.Track(await worker.Open(Open()));
        await first.Dispose!(Dispose);
        var refused = await Assert.ThrowsAsync<EngineException>(() => worker.Open(Open()));
        Assert.Equal(EngineErrorCodes.UnsupportedCapability, refused.Code);
        Assert.Single(harness.Engine.ActiveSessions);
        await second.Dispose!(Dispose);
    }

    [Fact]
    public async Task Keeps_the_app_the_engine_was_created_over_when_the_target_declares_another()
    {
        await using var harness = new Harness();
        var worker = harness.Track(
            await WinAppEngine
                .Create(harness.Engine)
                .Start!(
                    Start() with
                    {
                        App = new EngineAppInfo { AppPath = "bin/Other.exe", LaunchArguments = ["--declared"] },
                    }
                )
        );
        var handle = harness.Track(await worker.Open(Open()));
        var session = ((Window)handle.Extend!(null!, null!).Context!).Session;
        Assert.Equal(Path.GetFullPath("bin/Desk.exe", Harness.Root), session.AppPath);
    }

    [Fact]
    public async Task Starts_with_the_runners_app_when_the_engine_was_created_over_none()
    {
        await using var harness = new Harness(Harness.Options(appPath: null, bundleId: null));
        var worker = harness.Track(
            await WinAppEngine
                .Create(harness.Engine)
                .Start!(Start() with { App = new EngineAppInfo { AppPath = "bin/Other.exe" } })
        );
        var handle = harness.Track(await worker.Open(Open()));
        var session = ((Window)handle.Extend!(null!, null!).Context!).Session;
        Assert.Equal(Path.GetFullPath("bin/Other.exe", Harness.Root), session.AppPath);
    }

    [Fact]
    public async Task Launches_with_the_declared_arguments_when_the_target_names_no_app()
    {
        await using var harness = new Harness(Harness.Options(launchArguments: ["--factory"]));
        harness.Driver.Trees[FakeWindowDriver.MainHandle] = RawElements.Settings();
        var worker = harness.Track(
            await WinAppEngine
                .Create(harness.Engine)
                .Start!(Start() with { App = new EngineAppInfo { LaunchArguments = ["--declared"] } })
        );
        var handle = harness.Track(await worker.Open(Open()));
        await handle.Restart!(new EngineCall(CancellationToken.None, TimeSpan.FromSeconds(5), OperationOrigin.Test));
        Assert.Equal("launch Desk.exe --declared", harness.Driver.Calls[0]);
    }
}
