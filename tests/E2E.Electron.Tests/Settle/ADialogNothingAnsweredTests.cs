// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Electron.Tests.Settle;

/// <summary>Ported from <c>describe('a dialog nothing answered')</c> in upstream's <c>packages/electron/tests/unit/settle.test.ts</c>.</summary>
public sealed class ADialogNothingAnsweredTests
{
    private static readonly EngineCleanupContext s_cleanup = new(
        CancellationToken.None,
        TimeSpan.FromMilliseconds(1000)
    );

    /// <summary>
    /// Partial: the router's failures land in a list the test injects, not in an attempt's <c>OnEvent</c>; the surface's own callback that emits
    /// <c>EngineEvent.Failure</c> is not exercised.
    /// </summary>
    [Fact]
    public async Task Partial_Goes_to_onEvent_as_an_error_event_at_once_and_fails_no_later_call_core_throws_it_from_the_next_step()
    {
        var (surface, dialogs) = SettleSupport.NewSurface(out _, out var errors);
        SettleSupport.OpenDialog(dialogs, "Sure?");
        await dialogs.SettledAsync();
        var error = Assert.IsType<EngineException>(Assert.Single(errors));
        Assert.Equal(EngineErrorCodes.InvalidState, error.Code);
        Assert.StartsWith("unhandled confirm dialog: Sure?", error.Message);

        // Registering a handler answers the next dialog.
        Assert.Null(Record.Exception(() => surface.OnDialog(DialogHandler.Accept)));

        // The app is not running: a later call fails for that, not for the dialog.
        var later = await Assert.ThrowsAnyAsync<Exception>(() =>
            surface.PressKeyAsync("Enter", SettleSupport.Operation(1000))
        );
        Assert.Contains("the app is not running", later.Message, StringComparison.Ordinal);
        await surface.SettleAttemptAsync(s_cleanup);
        Assert.Single(errors);
    }

    [Fact]
    public async Task Is_waited_for_by_flush_which_never_throws_even_when_its_handler_outlasts_the_call()
    {
        var (surface, dialogs) = SettleSupport.NewSurface(out _, out var errors);
        surface.OnDialog((Func<Dialog, Task>)(_ => new TaskCompletionSource().Task));
        SettleSupport.OpenDialog(dialogs, "Stuck?");
        await surface.SettleAttemptAsync(
            new EngineCleanupContext(CancellationToken.None, TimeSpan.FromMilliseconds(50))
        );
        Assert.Empty(errors);
    }

    /// <summary>
    /// Partial: it settles through the surface, not <c>electronHandle(surface).flush</c>, so the engine's <c>SettleAttempt</c> mapping and the
    /// handle's event delivery are not exercised.
    /// </summary>
    [Fact]
    public async Task Partial_Goes_to_the_handles_own_onEvent_which_core_holds_for_the_handles_next_step()
    {
        var (surface, dialogs) = SettleSupport.NewSurface(out _, out var errors);
        var (_, _) = SettleSupport.NewSurface(out _, out var other);
        SettleSupport.OpenDialog(dialogs, "Sure?");
        await surface.SettleAttemptAsync(s_cleanup);
        var error = Assert.IsType<EngineException>(Assert.Single(errors));
        Assert.Equal(EngineErrorCodes.InvalidState, error.Code);
        Assert.StartsWith("unhandled confirm dialog: Sure?", error.Message);
        Assert.Empty(other);
    }

    /// <summary>.NET-only: the engine declares the settle that waits for the dialog handlers, which core awaits before the verdict.</summary>
    [Fact]
    public async Task Is_waited_for_through_the_handles_flush_which_core_awaits_before_the_verdict()
    {
        var root = Directory.CreateTempSubdirectory("e2e-electron-worker-");
        try
        {
            var worker = await ElectronEngine
                .Create(new ElectronOptions { ExecutablePath = Environment.ProcessPath })
                .Start!(new EngineStartOptions<object> { ProjectRoot = root.FullName, OnNotice = _ => { } });
            try
            {
                var handle = await worker.Open(new EngineOpenOptions());
                Assert.NotNull(handle.Flush);
            }
            finally
            {
                await worker.Dispose(new EngineDisposeOptions());
            }
        }
        finally
        {
            root.Delete(true);
        }
    }
}
