// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Electron.Tests.Dialogs;

/// <summary>Ported from <c>describe('DialogRouter')</c> in upstream's <c>packages/electron/tests/unit/dialogs.test.ts</c>.</summary>
public sealed class DialogRouterTests
{
    [Fact]
    public async Task Keeps_a_handler_that_outlives_its_attempt_from_failing_the_next_one()
    {
        var router = new DialogRouter();
        var blocked = new TaskCompletionSource();
        router.Add(
            (Func<Dialog, Task>)(
                async _ =>
                {
                    await blocked.Task;
                    throw new InvalidOperationException("failed in the earlier attempt");
                }
            )
        );
        router.Dispatch(
            new OpenDialog
            {
                Type = DialogType.Confirm,
                Message = "Delete?",
                Answer = _ => Task.CompletedTask,
            }
        );
        var earlier = router.SettledAsync();

        // The attempt ended while its handler still ran.
        router.Reset();
        await router.SettledAsync();
        blocked.SetResult();
        await earlier;
        Assert.Null(router.Take());
    }
}
