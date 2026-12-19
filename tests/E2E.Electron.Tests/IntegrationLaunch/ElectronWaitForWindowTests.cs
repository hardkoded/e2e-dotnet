// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;
using static E2E.Electron.Tests.IntegrationLaunch.LaunchTestHelpers;

namespace E2E.Electron.Tests.IntegrationLaunch;

/// <summary>Ported from <c>describe('electron.waitForWindow')</c> in upstream's <c>packages/electron/tests/integration/app-lifecycle.test.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class ElectronWaitForWindowTests : IAsyncDisposable
{
    private const string Loaded = LaunchApp.Loaded;
    private readonly LaunchApp _launch = new();

    public ValueTask DisposeAsync() => _launch.DisposeAsync();

    private async Task<(LaunchApp.Launched App, ElectronSurface Surface)> LaunchedSurfaceAsync()
    {
        var app = _launch.AppWith($$"""app.whenReady().then(() => { {{Loaded}}; });""");
        await app.LaunchAsync();
        var surface = new ElectronSurface(ElectronOptionsResolver.Resolve(null), app.App, app.Windows, app.Dialogs);
        return (app, surface);
    }

    [Fact]
    public async Task Shows_no_window_for_a_wait_cancelled_while_its_trigger_ran()
    {
        var (app, surface) = await LaunchedSurfaceAsync();
        var first = app.Windows.Require();
        using var cancel = new CancellationTokenSource();
        var operation = Operation(TimeSpan.FromSeconds(5), cancel.Token);
        var failure = await FailureOfAsync(() =>
            surface.WaitForWindowAsync(
                async () =>
                {
                    await app.App.EvaluateAsync(OpenNewWindow, null);
                    await PollValueAsync(() => app.Windows.Open().Count, 2);
                    await cancel.CancelAsync();
                },
                operation
            )
        );
        Assert.Equal("CANCELLED", Assert.IsAssignableFrom<E2EException>(failure).Code);
        Assert.Same(first, app.Windows.Current());
    }

    [Fact]
    public async Task Shows_no_window_for_a_wait_cancelled_while_the_window_is_brought_to_the_front()
    {
        var (app, surface) = await LaunchedSurfaceAsync();
        var first = app.Windows.Require();
        using var cancel = new CancellationTokenSource();
        var operation = Operation(TimeSpan.FromSeconds(5), cancel.Token);
        var failure = await FailureOfAsync(() =>
            surface.WaitForWindowAsync(
                async () =>
                {
                    await app.App.EvaluateAsync(OpenNewWindow, null);
                    await PollValueAsync(() => app.Windows.Open().Count, 2);
                    var second = app.Windows.Open()[1];
                    // The step is cancelled while the engine raises the new window.
                    second.Page.BringToFrontHook = () =>
                    {
                        cancel.Cancel();
                        return Task.CompletedTask;
                    };
                },
                operation
            )
        );
        Assert.Equal("CANCELLED", Assert.IsAssignableFrom<E2EException>(failure).Code);
        Assert.Same(first, app.Windows.Current());
    }

    [Fact]
    public async Task Ends_as_cancelled_then_when_its_step_is_cancelled_while_its_trigger_still_runs()
    {
        var (_, surface) = await LaunchedSurfaceAsync();
        using var cancel = new CancellationTokenSource();
        cancel.CancelAfter(50);
        var operation = Operation(TimeSpan.FromSeconds(2), cancel.Token);
        var started = DateTime.UtcNow;
        var failure = await FailureOfAsync(() =>
            surface.WaitForWindowAsync(() => new TaskCompletionSource().Task, operation)
        );
        Assert.Equal("CANCELLED", Assert.IsAssignableFrom<E2EException>(failure).Code);
        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task Runs_no_trigger_for_a_step_cancelled_before_it_starts()
    {
        var (_, surface) = await LaunchedSurfaceAsync();
        using var cancel = new CancellationTokenSource();
        await cancel.CancelAsync();
        var operation = Operation(TimeSpan.FromSeconds(2), cancel.Token);
        var triggered = false;
        var failure = await FailureOfAsync(() =>
            surface.WaitForWindowAsync(
                () =>
                {
                    triggered = true;
                    return Task.CompletedTask;
                },
                operation
            )
        );
        Assert.Equal("CANCELLED", Assert.IsAssignableFrom<E2EException>(failure).Code);
        Assert.False(triggered);
    }
}
