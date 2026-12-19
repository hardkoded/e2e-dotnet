// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Electron.Tests.Settle;

/// <summary>Ported from <c>describe('app.open({ restart: true }) and context.storage.clear() in their time')</c> in upstream's <c>packages/electron/tests/unit/settle.test.ts</c>.</summary>
public sealed class AppOpenRestartAndContextStorageClearInTheirTimeTests : IDisposable
{
    private AppProcess? _app;
    private readonly string _data = Directory.CreateTempSubdirectory("e2e-electron-budget-").FullName;

    public void Dispose() => Directory.Delete(_data, true);

    [Fact]
    public async Task Quits_nothing_and_deletes_no_app_data_for_a_call_already_cancelled()
    {
        var (surface, quits, _, file) = SurfaceWith(0);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        var reset = await Assert.ThrowsAsync<EngineException>(() =>
            surface.ResetAsync(SettleSupport.Operation(1000, cancelled.Token))
        );
        Assert.Equal(EngineErrorCodes.Cancelled, reset.Code);
        Assert.StartsWith("context.storage.clear", reset.Message);
        var restart = await Assert.ThrowsAsync<EngineException>(() =>
            surface.RestartAsync(SettleSupport.Operation(1000, cancelled.Token))
        );
        Assert.Equal(EngineErrorCodes.Cancelled, restart.Code);
        Assert.Equal(0, quits());
        Assert.True(File.Exists(file));
    }

    [Fact]
    public async Task Deletes_no_app_data_when_the_quit_took_the_rest_of_storage_clears_time()
    {
        var (surface, _, _, file) = SurfaceWith(400);
        var error = await Assert.ThrowsAsync<EngineException>(() => surface.ResetAsync(SettleSupport.Operation(300)));
        Assert.Equal(EngineErrorCodes.OperationTimeout, error.Code);
        Assert.StartsWith("context.storage.clear", error.Message);
        Assert.True(File.Exists(file));
    }

    [Fact]
    public async Task Gives_the_launch_after_a_restarts_quit_what_the_quit_left_of_the_time_not_all_of_it()
    {
        var (surface, _, budgets, _) = SurfaceWith(200);
        await surface.RestartAsync(SettleSupport.Operation(1000));
        var budget = Assert.Single(budgets);
        Assert.True(budget.Deadline.Remaining(budget.Clock.GetUtcNow()) < TimeSpan.FromMilliseconds(850));
    }

    [Fact]
    public async Task Leaves_the_app_data_of_a_disposed_handle_deleted()
    {
        var (surface, _, _, file) = SurfaceWith(0);
        var directory = surface.DataDirectory();
        await surface.DisposeAsync(new EngineDisposeContext { CleanupTimeout = TimeSpan.FromSeconds(5) });
        var error = await Assert.ThrowsAsync<EngineException>(() => surface.ResetAsync(SettleSupport.Operation(1000)));
        Assert.Equal(EngineErrorCodes.InvalidState, error.Code);
        Assert.False(Directory.Exists(directory));
        Assert.False(File.Exists(file));
    }

    [Fact]
    public async Task Leaves_the_app_data_deleted_when_storage_clear_waited_behind_the_disposes_quit()
    {
        var (surface, _, _, _) = SurfaceWith(0);
        var directory = surface.DataDirectory();
        var app = _app!;
        var quitHeld = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var quitStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = true;
        app.QuitOverride = async (_, _) =>
        {
            if (first)
            {
                first = false;
                quitStarted.SetResult();
                await quitHeld.Task;
            }
        };
        var disposing = surface.DisposeAsync(new EngineDisposeContext { CleanupTimeout = TimeSpan.FromSeconds(5) });
        await quitStarted.Task;
        // .NET-only figure: upstream's test holds the 1000 ms budget too, and lets go on the next tick; a loaded runner can spend a longer
        // pause before releasing the quit, so the larger budget keeps the reset from timing out in the queue. The assertions are upstream's.
        var resetting = surface.ResetAsync(SettleSupport.Operation(30_000));
        await Task.Yield();
        Assert.False(resetting.IsCompleted);
        quitHeld.SetResult();
        var error = await Assert.ThrowsAsync<EngineException>(() => resetting);
        Assert.Equal(EngineErrorCodes.InvalidState, error.Code);
        await disposing;
        Assert.False(Directory.Exists(directory));
    }

    /// <summary>A surface mid-attempt whose app quits in <paramref name="quitMs"/> and launches at once, recording the budget each launch got.</summary>
    private (ElectronSurface Surface, Func<int> Quits, List<E2E.Electron.Budget> Budgets, string File) SurfaceWith(
        int quitMs
    )
    {
        var (surface, _) = SettleSupport.NewSurface(out var app);
        _app = app;
        var userDataDir = Directory
            .CreateDirectory(Path.Combine(_data, "attempt-" + Guid.NewGuid().ToString("N")))
            .FullName;
        var file = Path.Combine(userDataDir, "kept");
        File.WriteAllText(file, "app data");
        surface.MidAttemptForTest(
            userDataDir,
            new EngineAttemptContext
            {
                AttemptId = "attempt",
                ArtifactsDir = userDataDir,
                ResolveSecret = (_, _) => Task.FromResult(""),
                AppLog = _ => { },
                Navigation = _ => { },
                Environment = _ => { },
            },
            "/bin/electron"
        );
        var quits = 0;
        var budgets = new List<E2E.Electron.Budget>();
        app.QuitOverride = async (_, _) =>
        {
            Interlocked.Increment(ref quits);
            await Task.Delay(quitMs);
        };
        app.LaunchOverride = (_, _, budget) =>
        {
            budgets.Add(budget);
            return Task.CompletedTask;
        };
        return (surface, () => Volatile.Read(ref quits), budgets, file);
    }
}
