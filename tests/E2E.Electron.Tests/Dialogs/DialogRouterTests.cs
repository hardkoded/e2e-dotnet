// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Electron.Tests.Dialogs;

/// <summary>Ported from <c>describe('DialogRouter')</c> in upstream's <c>packages/electron/tests/unit/dialogs.test.ts</c>.</summary>
public sealed class DialogRouterTests
{
    [Fact]
    public async Task Reports_a_handler_that_failed_answering_the_dialog_all_the_same_and_survives_a_listener_that_throws()
    {
        List<bool> answers = [];
        var router = new DialogRouter(_ => throw new InvalidOperationException("listener broke"));
        router.Add((Func<Dialog, Task>)(_ => throw new InvalidOperationException("handler broke")));
        var dispatch = () =>
            router.Dispatch(
                new OpenDialog
                {
                    Type = DialogType.Confirm,
                    Message = "Delete?",
                    Answer = accept =>
                    {
                        answers.Add(accept);
                        return Task.CompletedTask;
                    },
                }
            );
        Assert.Null(Record.Exception(dispatch));
        await router.SettledAsync();
        Assert.Equal([false], answers);
    }

    /// <summary>.NET-only: the router also forgets an earlier attempt's handlers on <c>Reset</c>, which upstream's does not.</summary>
    [Fact]
    public async Task Keeps_a_handler_that_outlives_its_attempt_from_failing_the_next_one()
    {
        List<Exception> reported = [];
        var router = new DialogRouter(reported.Add);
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
        Assert.Empty(reported);
    }
}
