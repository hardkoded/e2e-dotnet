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
    private static EngineInitInfo Init() =>
        new()
        {
            RunId = "run",
            TargetName = "desk",
            WorkerSlot = 0,
            Env = new Dictionary<string, string?>(),
            ProjectRoot = Harness.Root,
            Log = _ => { },
        };

    [Fact]
    public void Declares_a_pinned_app_handle_with_the_window_fixture()
    {
        var handle = WinAppEngine.Create(Harness.Options());
        Assert.Equal("windows", handle.Platform);
        Assert.Equal(1, handle.Workers);
        Assert.Contains("tap", handle.Actions!);
        Assert.Null(handle.PointerActions);
        Assert.NotNull(handle.Session?.Restart);
        Assert.Null(handle.Session?.Back);
        Assert.Contains(WinAppEngine.FixtureName, handle.Fixtures!.Keys);
    }

    [Fact]
    public void Refuses_a_url_app()
    {
        var handle = WinAppEngine.Create(Harness.Options());
        var error = Assert.Throws<ConfigurationException>(() =>
            handle.ValidateApp!(
                new EngineAppDeclaration { Url = "http://localhost", AppPath = "bin/Desk.exe" },
                new EngineAppCheckInfo { TargetName = "desk" }
            )
        );
        Assert.Equal("INVALID_CONFIG", error.Code);
    }

    [Fact]
    public void Names_a_windows_build_by_its_path_and_refuses_an_empty_bundle_id()
    {
        var handle = WinAppEngine.Create(Harness.Options());
        Assert.Equal(
            "bin/Desk.exe",
            handle
                .ValidateApp!(
                    new EngineAppDeclaration { AppPath = @"bin\Desk.exe" },
                    new EngineAppCheckInfo { TargetName = "desk" }
                )
                ?.AppIdentity
        );
        var error = Assert.Throws<ConfigurationException>(() =>
            handle.ValidateApp!(
                new EngineAppDeclaration { BundleId = "" },
                new EngineAppCheckInfo { TargetName = "desk" }
            )
        );
        Assert.Contains("app.bundleId must be a non-empty string", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Runs_an_attempt_through_its_hooks()
    {
        await using var harness = new Harness();
        harness.Driver.Trees[FakeWindowDriver.MainHandle] = RawElements.Settings();
        var handle = WinAppEngine.Create(harness.Engine);
        await handle.Init!(Init());
        await handle.StartAttempt!(
            new EngineAttemptContext
            {
                AttemptId = "a1",
                ArtifactsDir = Path.Combine(Harness.Root, "artifacts"),
                ResolveSecret = (_, _) => throw new InvalidOperationException("no secrets"),
                AppLog = _ => { },
                Navigation = _ => { },
                Environment = _ => { },
            }
        );
        var operation = OperationContext.Agent;
        await handle.Session!.Restart!(operation);
        var snapshot = await handle.Observe!(operation, null);
        Assert.NotNull(snapshot.Root);
        Assert.Single(harness.Engine.ActiveSessions);
        await handle.EndAttempt!(new EngineCleanupContext(CancellationToken.None, TimeSpan.FromSeconds(5)));
        Assert.Empty(harness.Engine.ActiveSessions);
    }

    [Fact]
    public async Task Refuses_an_overlapping_attempt_without_closing_the_active_one_and_serves_the_next()
    {
        await using var harness = new Harness();
        harness.Driver.Trees[FakeWindowDriver.MainHandle] = RawElements.Settings();
        var handle = WinAppEngine.Create(harness.Engine);
        var context = new EngineAttemptContext
        {
            AttemptId = "a1",
            ArtifactsDir = Path.Combine(Harness.Root, "artifacts"),
            ResolveSecret = (_, _) => throw new InvalidOperationException("no secrets"),
            AppLog = _ => { },
            Navigation = _ => { },
            Environment = _ => { },
        };
        var cleanup = new EngineCleanupContext(CancellationToken.None, TimeSpan.FromSeconds(5));
        await handle.Init!(Init());
        await handle.StartAttempt!(context);
        var refused = await Assert.ThrowsAsync<EngineException>(() => handle.StartAttempt!(context));
        Assert.Equal(EngineErrorCodes.InvalidState, refused.Code);
        // The runner ends the start it was refused: the active attempt stays open.
        await handle.EndAttempt!(cleanup);
        Assert.Single(harness.Engine.ActiveSessions);
        await handle.EndAttempt!(cleanup);
        Assert.Empty(harness.Engine.ActiveSessions);
        await handle.StartAttempt!(context);
        Assert.Single(harness.Engine.ActiveSessions);
        await handle.EndAttempt!(cleanup);
    }

    [Fact]
    public async Task Holds_the_handle_until_the_end_of_an_attempt_whose_start_failed()
    {
        await using var harness = new Harness();
        harness.Driver.Trees[FakeWindowDriver.MainHandle] = RawElements.Settings();
        var handle = WinAppEngine.Create(harness.Engine);
        EngineAttemptContext Context(CancellationToken signal) =>
            new()
            {
                AttemptId = "a",
                ArtifactsDir = Path.Combine(Harness.Root, "artifacts"),
                ResolveSecret = (_, _) => throw new InvalidOperationException("no secrets"),
                AppLog = _ => { },
                Navigation = _ => { },
                Environment = _ => { },
                Signal = signal,
            };
        var cleanup = new EngineCleanupContext(CancellationToken.None, TimeSpan.FromSeconds(5));
        await handle.Init!(Init());
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => handle.StartAttempt!(Context(canceled.Token)));
        // A start before the failed one's end is refused, whichever end runs first.
        await Assert.ThrowsAsync<EngineException>(() => handle.StartAttempt!(Context(CancellationToken.None)));
        await handle.EndAttempt!(cleanup);
        await handle.EndAttempt!(cleanup);
        await handle.StartAttempt!(Context(CancellationToken.None));
        Assert.Single(harness.Engine.ActiveSessions);
        await handle.EndAttempt!(cleanup);
        Assert.Empty(harness.Engine.ActiveSessions);
    }
}
