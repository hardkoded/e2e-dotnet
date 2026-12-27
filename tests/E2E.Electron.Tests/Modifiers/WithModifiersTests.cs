// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Electron.Tests.Support;
using E2E.Engine;
using E2E.Internal;
using ElectronActions = E2E.Electron.Actions;
using ElectronBudget = E2E.Electron.Budget;

namespace E2E.Electron.Tests.Modifiers;

/// <summary>Ported from <c>describe('withModifiers')</c> in upstream's <c>packages/electron/tests/unit/modifiers.test.ts</c>.</summary>
public sealed class WithModifiersTests
{
    /// <summary>A window whose page answers each key event when the test lets it: upstream's <c>slowWindow</c>.</summary>
    private static (AppWindow Window, ControlledPage Page, Func<List<string>> Events) SlowWindow()
    {
        var page = new ControlledPage("slow", decide: _ => Reply.Hold);
        return (new AppWindow(page.Page, 1), page, () => [.. page.Events.Select(e => $"{Type(e)} {Key(e)}")]);
    }

    private static string Type(System.Text.Json.Nodes.JsonObject e) => e["type"]!.GetValue<string>();

    private static string Key(System.Text.Json.Nodes.JsonObject e) => e["key"]?.GetValue<string>() ?? "";

    private static async Task<Exception?> Failure(Task work)
    {
        try
        {
            await work;
            return null;
        }
        catch (Exception error)
        {
            return error;
        }
    }

    [Fact]
    public async Task Holds_the_modifiers_around_the_input_and_releases_them_in_reverse()
    {
        var (window, page, events) = SlowWindow();
        using (page.Transport.Answering())
        {
            await ElectronActions.WithModifiersAsync(
                Operations.Budget(CancellationToken.None, "press"),
                window,
                ["Control", "Shift"],
                () => window.Page.Keyboard.PressAsync("Enter")
            );
        }

        Assert.Equal(
            [
                "rawKeyDown Control",
                "rawKeyDown Shift",
                "rawKeyDown Enter",
                "keyUp Enter",
                "keyUp Shift",
                "keyUp Control",
            ],
            events()
        );
    }

    [Fact]
    public async Task Leaves_a_modifier_the_test_already_holds_held_and_releases_only_its_own()
    {
        var (window, page, events) = SlowWindow();
        using (page.Transport.Answering())
        {
            await window.Page.Keyboard.DownAsync("Shift");
            await ElectronActions.WithModifiersAsync(
                Operations.Budget(CancellationToken.None, "press"),
                window,
                ["Shift", "Control"],
                () => window.Page.Keyboard.PressAsync("Enter")
            );
            Assert.True(window.Page.Keyboard.Holds("Shift"));
            await window.Page.Keyboard.UpAsync("Shift");
        }

        Assert.Equal(
            [
                "rawKeyDown Shift",
                "rawKeyDown Control",
                "rawKeyDown Enter",
                "keyUp Enter",
                "keyUp Control",
                "keyUp Shift",
            ],
            events()
        );
    }

    [Fact]
    public async Task Sends_no_key_after_a_modifier_the_app_took_too_long_to_answer_and_releases_the_modifier()
    {
        var (window, page, events) = SlowWindow();
        using var cancel = new CancellationTokenSource();
        var pressed = Failure(
            ElectronActions.WithModifiersAsync(Operations.Budget(cancel.Token, "press"), window, ["Meta"], () =>
                window.Page.Keyboard.PressAsync("Enter")
            )
        );
        // The caller stops waiting while the modifier is unanswered; its answer arrives afterwards.
        await cancel.CancelAsync();
        using var answering = page.Transport.Answering();
        var error = Assert.IsType<EngineException>(await pressed);
        Assert.Equal(EngineErrorCodes.Cancelled, error.Code);
        Assert.Equal(["rawKeyDown Meta", "keyUp Meta"], events());
    }

    [Fact]
    public async Task Starts_the_next_gesture_only_once_a_cancelled_one_has_released_its_modifier()
    {
        var page = new ControlledPage("target", decide: _ => Reply.Hold);
        var window = new AppWindow(page.Page, 1);
        using var cancel = new CancellationTokenSource();
        List<string> Events() =>
            [
                .. page.Events.Select(e =>
                    $"{e["type"]!.GetValue<string>()} {e["key"]?.GetValue<string>() ?? ""} {e["modifiers"]!.GetValue<int>()}"
                ),
            ];
        var chord = Failure(
            page.Page.ExclusiveAsync(
                () =>
                    ElectronActions.WithModifiersAsync(Operations.Budget(cancel.Token, "press"), window, ["Meta"], () =>
                        page.Page.Keyboard.PressAsync("Enter")
                    ),
                new Deadline(TimeSpan.FromMilliseconds(50), TimeProvider.System)
            )
        );
        // The modifier is out, unanswered, when the caller stops waiting.
        await Task.Delay(1);
        await cancel.CancelAsync();
        var tap = page.Page.ExclusiveAsync(
            () => page.Page.Mouse.MoveAsync(1, 1),
            new Deadline(TimeSpan.FromMilliseconds(50), TimeProvider.System)
        );
        await Task.Delay(5);
        Assert.Equal(["rawKeyDown Meta 4"], Events());
        using (page.Transport.Answering())
        {
            await Task.WhenAll(chord, tap);
        }

        Assert.Equal(["rawKeyDown Meta 4", "keyUp Meta 0", "mouseMoved  0"], Events());
    }

    [Fact]
    public async Task Lets_the_next_gesture_through_with_nothing_held_once_the_renderer_that_owed_an_answer_crashed()
    {
        var page = new ControlledPage("target", decide: _ => Reply.Hold);
        // Never answered: the renderer is gone.
        _ = page.Page.ExclusiveAsync(
            () => page.Keyboard.DownAsync("Meta"),
            new Deadline(TimeSpan.FromMilliseconds(50), TimeProvider.System)
        );
        await Task.Delay(1);
        page.Page.Crashed();
        var moved = page.Page.ExclusiveAsync(
            () => page.Mouse.MoveAsync(1, 1),
            new Deadline(TimeSpan.FromMilliseconds(50), TimeProvider.System)
        );
        await Task.Delay(1);
        page.Transport.AnswerLast();
        await moved;
        Assert.Equal(
            ["rawKeyDown 4", "mouseMoved 0"],
            page.Events.Select(e => $"{e["type"]!.GetValue<string>()} {e["modifiers"]!.GetValue<int>()}")
        );
        Assert.Equal(1, page.Page.Generation);
    }

    [Fact]
    public async Task Gives_up_its_turn_a_moment_after_its_operation_ended_when_the_page_never_answers_it()
    {
        var page = new ControlledPage("target", decide: _ => Reply.Never);
        _ = page.Page.ExclusiveAsync(
            () => page.Keyboard.DownAsync("Shift"),
            new Deadline(TimeSpan.FromMilliseconds(1), TimeProvider.System)
        );
        var ran = false;
        var next = page.Page.ExclusiveAsync(
            () =>
            {
                ran = true;
                return Task.CompletedTask;
            },
            new Deadline(TimeSpan.FromMilliseconds(5000), TimeProvider.System)
        );
        await Task.Delay(200);
        Assert.False(ran);
        await next.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(ran);
    }

    [Fact]
    public async Task Keeps_the_turn_of_a_gesture_whose_operation_has_the_longest_budget_a_timer_takes()
    {
        var page = new ControlledPage("target", decide: _ => Reply.Never);
        _ = page.Page.ExclusiveAsync(
            () => page.Keyboard.DownAsync("Shift"),
            new Deadline(TimeSpan.FromMilliseconds(int.MaxValue), TimeProvider.System)
        );
        var ran = false;
        _ = page.Page.ExclusiveAsync(
            () =>
            {
                ran = true;
                return Task.CompletedTask;
            },
            new Deadline(TimeSpan.FromMilliseconds(5000), TimeProvider.System)
        );
        await Task.Delay(50);
        Assert.False(ran);
    }

    [Fact]
    public async Task Lets_no_gesture_past_one_still_holding_input_however_soon_a_gesture_queued_behind_it_gives_up()
    {
        var page = new ControlledPage("target", decide: _ => Reply.Never);
        var release = new TaskCompletionSource();
        List<string> order = [];
        var holding = page.Page.ExclusiveAsync(
            async () =>
            {
                await release.Task;
                order.Add("first");
            },
            new Deadline(TimeSpan.FromMilliseconds(5000), TimeProvider.System)
        );
        var impatient = page.Page.ExclusiveAsync(
            () =>
            {
                order.Add("second");
                return Task.CompletedTask;
            },
            new Deadline(TimeSpan.FromMilliseconds(1), TimeProvider.System)
        );
        var third = page.Page.ExclusiveAsync(
            () =>
            {
                order.Add("third");
                return Task.CompletedTask;
            },
            new Deadline(TimeSpan.FromMilliseconds(5000), TimeProvider.System)
        );
        // Long past the second gesture's own deadline and grace: the first still holds its turn.
        await Task.Delay(1200);
        Assert.Empty(order);
        release.SetResult();
        await Task.WhenAll(holding, impatient, third).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(["first", "second", "third"], order);
    }
}
