// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Electron.Tests.Settle;

/// <summary>Ported from <c>describe('a dialog nothing answered after the last step')</c> in upstream's <c>packages/electron/tests/unit/settle.test.ts</c>.</summary>
public sealed class ADialogNothingAnsweredAfterTheLastStepTests
{
    private static readonly EngineCleanupContext s_cleanup = new(
        CancellationToken.None,
        TimeSpan.FromMilliseconds(1000)
    );

    [Fact]
    public async Task Fails_the_attempt_from_settleAttempt_once_as_a_step_would()
    {
        var (surface, dialogs) = SettleSupport.NewSurface();
        SettleSupport.OpenDialog(dialogs, "Sure?");
        var error = await Assert.ThrowsAsync<EngineException>(() => surface.SettleAttemptAsync(s_cleanup));
        Assert.Equal(EngineErrorCodes.InvalidState, error.Code);
        Assert.StartsWith("unhandled confirm dialog: Sure?", error.Message);
        await surface.SettleAttemptAsync(s_cleanup);
    }

    [Fact]
    public async Task Fails_app_restart_and_app_clearState_when_the_app_being_quit_left_it_not_the_next_apps_first_step()
    {
        var (surface, dialogs) = SettleSupport.NewSurface();
        var operation = SettleSupport.Operation(1000);
        foreach (
            var call in new Func<Task>[] { () => surface.RestartAsync(operation), () => surface.ResetAsync(operation) }
        )
        {
            SettleSupport.OpenDialog(dialogs, "old app");
            // The router records the failure once the dialog is answered.
            await dialogs.SettledAsync();
            var error = await Assert.ThrowsAnyAsync<Exception>(call);
            Assert.StartsWith("unhandled confirm dialog: old app", error.Message);
            await surface.SettleAttemptAsync(s_cleanup);
        }
    }

    [Fact]
    public void Is_reported_through_the_engines_settleAttempt_which_core_awaits_before_the_verdict()
    {
        Assert.NotNull(ElectronEngine.Create().SettleAttempt);
    }
}
