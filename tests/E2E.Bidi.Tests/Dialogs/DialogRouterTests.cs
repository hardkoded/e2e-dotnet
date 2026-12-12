// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using DialogType = E2E.Engine.DialogType;

namespace E2E.Bidi.Tests.Dialogs;

/// <summary>
/// Ported from <c>describe('DialogRouter')</c> in upstream's <c>packages/bidi/tests/unit/dialogs.test.ts</c>. A handler that returns
/// <c>void</c> there returns a completed task here; <c>void dialog.accept()</c> is <c>_ = dialog.AcceptAsync()</c>.
/// </summary>
public sealed class DialogRouterTests
{
    private static OpenedDialog Opened(string message) =>
        new(DialogType.Alert, message, "", (_, _) => Task.CompletedTask);

    [Fact]
    public void Holds_an_unhandled_dialog_the_first_of_several_for_the_next_step_once()
    {
        List<Exception> reported = [];
        var router = new DialogRouter(reported.Add);
        router.Dispatch(Opened("hello"));
        router.Dispatch(Opened("again"));
        Assert.Matches("unhandled alert dialog: hello", router.Take()?.Message);
        Assert.Null(router.Take());
        Assert.Empty(reported);
    }

    [Fact]
    public void Reports_through_onError_once_the_failure_no_step_took()
    {
        List<Exception> reported = [];
        var router = new DialogRouter(reported.Add);
        router.Dispatch(Opened("hello"));
        router.Report();
        router.Report();
        var message = Assert.Single(reported).Message;
        Assert.Matches("unhandled alert dialog: hello", message);
        Assert.Null(router.Take());
    }

    [Fact]
    public async Task Sends_one_answer_when_a_handler_calls_accept_and_dismiss_at_once()
    {
        List<Exception> reported = [];
        var router = new DialogRouter(reported.Add);
        List<bool> answers = [];
        router.Add(
            (Func<Dialog, Task>)(async dialog => await Task.WhenAll(dialog.AcceptAsync(), dialog.DismissAsync()))
        );
        router.Dispatch(
            Opened("both") with
            {
                Answer = async (accept, _) =>
                {
                    answers.Add(accept);
                    await Task.Delay(1);
                },
            }
        );
        await router.SettledAsync();
        Assert.Equal([true], answers);
        Assert.Matches("already answered", router.Take()?.Message);
    }

    [Fact]
    public async Task Reports_an_answer_a_handler_started_without_awaiting_it_once_that_answer_failed()
    {
        List<Exception> reported = [];
        var router = new DialogRouter(reported.Add);
        List<bool> answers = [];
        router.Add(
            (Func<Dialog, Task>)(
                dialog =>
                {
                    _ = dialog.AcceptAsync();
                    return Task.CompletedTask;
                }
            )
        );
        router.Dispatch(
            Opened("unawaited") with
            {
                Answer = async (accept, _) =>
                {
                    answers.Add(accept);
                    await Task.Delay(1);
                    if (accept)
                    {
                        throw new InvalidOperationException("the browser refused the answer");
                    }
                },
            }
        );
        await router.SettledAsync();
        Assert.Equal([true, false], answers);
        Assert.Matches("refused", router.Take()?.Message);
    }

    [Fact]
    public async Task Reports_a_second_answer_a_handler_started_without_awaiting_either()
    {
        List<Exception> reported = [];
        var router = new DialogRouter(reported.Add);
        List<bool> answers = [];
        router.Add(
            (Func<Dialog, Task>)(
                dialog =>
                {
                    _ = dialog.AcceptAsync();
                    _ = dialog.DismissAsync();
                    return Task.CompletedTask;
                }
            )
        );
        router.Dispatch(
            Opened("both unawaited") with
            {
                Answer = async (accept, _) =>
                {
                    answers.Add(accept);
                    await Task.Delay(1);
                },
            }
        );
        await router.SettledAsync();
        Assert.Equal([true], answers);
        Assert.Matches("already answered", router.Take()?.Message);
    }

    [Fact]
    public async Task Refuses_a_kept_callback_once_the_router_dismissed_the_dialog_itself()
    {
        List<Exception> reported = [];
        var router = new DialogRouter(reported.Add);
        List<bool> answers = [];
        Dialog? kept = null;
        router.Add(
            (Func<Dialog, Task>)(
                dialog =>
                {
                    kept = dialog;
                    return Task.CompletedTask;
                }
            )
        );
        router.Dispatch(
            Opened("kept") with
            {
                Answer = (accept, _) =>
                {
                    answers.Add(accept);
                    return Task.CompletedTask;
                },
            }
        );
        await router.SettledAsync();
        Assert.Matches("returned without calling accept or dismiss", router.Take()?.Message);
        var late = await Assert.ThrowsAsync<EngineException>(() => kept!.AcceptAsync("late"));
        Assert.Matches("already answered", late.Message);
        Assert.Equal([false], answers);
    }

    [Fact]
    public async Task Refuses_a_kept_callback_once_the_router_dismissed_the_dialog_of_a_failed_handler()
    {
        List<Exception> reported = [];
        var router = new DialogRouter(reported.Add);
        List<bool> answers = [];
        Dialog? kept = null;
        router.Add(
            (Func<Dialog, Task>)(
                dialog =>
                {
                    kept = dialog;
                    throw new InvalidOperationException("the handler broke");
                }
            )
        );
        router.Dispatch(
            Opened("broken") with
            {
                Answer = (accept, _) =>
                {
                    answers.Add(accept);
                    return Task.CompletedTask;
                },
            }
        );
        await router.SettledAsync();
        Assert.Matches("the handler broke", router.Take()?.Message);
        var late = await Assert.ThrowsAsync<EngineException>(() => kept!.DismissAsync());
        Assert.Matches("already answered", late.Message);
        Assert.Equal([false], answers);
    }

    [Fact]
    public async Task Reports_nothing_once_the_handle_closed_from_a_handler_still_running()
    {
        List<Exception> reported = [];
        var router = new DialogRouter(reported.Add);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        router.Add(
            (Func<Dialog, Task>)(
                async _ =>
                {
                    await release.Task;
                    throw new InvalidOperationException("late handler failure");
                }
            )
        );
        router.Dispatch(Opened("late"));
        router.Close();
        release.SetResult();
        await router.SettledAsync();
        router.Dispatch(Opened("after"));
        await router.SettledAsync();
        router.Report();
        Assert.Null(router.Take());
        Assert.Empty(reported);
    }
}
