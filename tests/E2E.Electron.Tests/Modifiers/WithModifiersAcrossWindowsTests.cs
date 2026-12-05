// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Electron.Tests.Support;
using E2E.Engine;
using ElectronActions = E2E.Electron.Actions;

namespace E2E.Electron.Tests.Modifiers;

/// <summary>Ported from <c>describe('withModifiers across windows')</c> in upstream's <c>packages/electron/tests/unit/modifiers.test.ts</c>.</summary>
public sealed class WithModifiersAcrossWindowsTests
{
    private readonly List<string> _events = [];
    private readonly List<ControlledTransport> _twos = [];
    private volatile bool _hangTwo;
    private volatile bool _gateTwo;

    private string[] Events
    {
        get
        {
            lock (_events)
            {
                return [.. _events];
            }
        }
    }

    private void ClearEvents()
    {
        lock (_events)
        {
            _events.Clear();
        }
    }

    /// <summary>Upstream's <c>session(label, gated)</c>: records every event as one string, and hangs, gates or answers it.</summary>
    private ControlledPage Page(string id, string label, ControlledPage? opener, bool gated = false)
    {
        var page = new ControlledPage(id, opener, sent =>
        {
            lock (_events)
            {
                _events.Add(
                    $"{label}:{sent["type"]}:{sent["key"]?.GetValue<string>() ?? ""}:{sent["text"]?.GetValue<string>() ?? ""}:{sent["modifiers"]}:{(sent["buttons"] is { } buttons ? buttons.ToString() : "-")}"
                );
            }

            if (label == "two" && _hangTwo)
            {
                return Reply.Never;
            }

            return (label == "two" && _gateTwo) || gated ? Reply.Hold : Reply.Answer;
        });
        if (label == "two")
        {
            _twos.Add(page.Transport);
        }

        return page;
    }

    private void AnswerTwos()
    {
        foreach (var transport in _twos.ToArray())
        {
            transport.AnswerAll();
        }
    }

    /// <summary>Upstream's <c>.catch(() =&gt; undefined)</c>: the gesture's failure is not the test's.</summary>
    private static Task Swallow(Task work) =>
        work.ContinueWith(_ => { }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);

    private static async Task Until(Task done, ControlledPage gated)
    {
        while (!done.IsCompleted)
        {
            gated.Transport.AnswerNext();
            await Task.Delay(1);
        }

        await done;
    }

    [Fact]
    public async Task Preserves_a_modifier_across_windows_and_through_mid_chord_closes_while_isolating_overlapping_and_hung_gestures()
    {
        var one = Page("one", "one", null, gated: true);
        var two = Page("two", "two", one);
        var winOne = new AppWindow(one.Page, 1);
        var winTwo = new AppWindow(two.Page, 2);

        // A Shift held on `one` is already held for a chord on `two`, which keeps it held afterwards.
        using (one.Transport.Answering())
        {
            await one.Keyboard.DownAsync("Shift");
            await ElectronActions.WithModifiersAsync(
                Operations.Budget(CancellationToken.None, "press"),
                winTwo,
                ["Shift", "Control"],
                () => two.Keyboard.PressAsync("Enter")
            );
            Assert.True(two.Keyboard.Holds("Shift"));
            await two.Keyboard.UpAsync("Shift");
        }

        // If `third` holds Shift and closes while `two` is mid-chord on Shift+Control+ArrowLeft, `two` still sends Shift+Control.
        var third = Page("three", "two", one);
        await third.Keyboard.DownAsync("Shift");
        ClearEvents();
        _gateTwo = true;
        var midCloseChord = ElectronActions.WithModifiersAsync(
            Operations.Budget(CancellationToken.None, "press"),
            winTwo,
            ["Shift", "Control"],
            () => two.Keyboard.PressAsync("ArrowLeft")
        );
        await Task.Delay(2);
        // `two` pinned Shift and is awaiting Control keyDown when `third` closes.
        third.Page.Emit(PageEvent.Close);
        _gateTwo = false;
        while (!midCloseChord.IsCompleted)
        {
            AnswerTwos();
            await Task.Delay(1);
        }

        await midCloseChord;
        Assert.Contains("two:rawKeyDown:ArrowLeft::10:-", Events);
        await two.Mouse.MoveAsync(1, 1);
        Assert.Equal("two:mouseMoved:::0:0", Events[^1]);

        // Overlapping Shift chords on `one` and `two` do not release each other's Shift.
        ClearEvents();
        var chordOne = ElectronActions.WithModifiersAsync(
            Operations.Budget(CancellationToken.None, "press"),
            winOne,
            ["Shift"],
            () => one.Keyboard.PressAsync("ArrowLeft")
        );
        await Task.Delay(2);
        var releaseTwoBody = new TaskCompletionSource();
        var chordTwo = ElectronActions.WithModifiersAsync(
            Operations.Budget(CancellationToken.None, "press"),
            winTwo,
            ["Shift"],
            async () =>
            {
                await releaseTwoBody.Task;
                await two.Keyboard.PressAsync("ArrowLeft");
            }
        );
        await Until(chordOne, one);
        releaseTwoBody.SetResult();
        await chordTwo;
        Assert.Contains("two:rawKeyDown:ArrowLeft::8:-", Events);

        // Overlapping Shift chords on `one` and `two` while `holder` holds Shift pin it and leave the hold in place.
        var holder = Page("holder", "two", one);
        await holder.Keyboard.DownAsync("Shift");
        ClearEvents();
        var pinnedOne = ElectronActions.WithModifiersAsync(
            Operations.Budget(CancellationToken.None, "press"),
            winOne,
            ["Shift"],
            () => one.Keyboard.PressAsync("ArrowRight")
        );
        await Task.Delay(2);
        var releasePinnedTwo = new TaskCompletionSource();
        var pinnedTwo = ElectronActions.WithModifiersAsync(
            Operations.Budget(CancellationToken.None, "press"),
            winTwo,
            ["Shift"],
            async () =>
            {
                await releasePinnedTwo.Task;
                await two.Keyboard.PressAsync("ArrowRight");
            }
        );
        await Until(pinnedOne, one);
        releasePinnedTwo.SetResult();
        await pinnedTwo;
        Assert.Contains("one:rawKeyDown:ArrowRight::8:-", Events);
        Assert.Contains("two:rawKeyDown:ArrowRight::8:-", Events);
        Assert.DoesNotContain(Events, e => e.Contains(":keyUp:Shift:", StringComparison.Ordinal));
        Assert.True(holder.Keyboard.Holds("Shift"));
        await holder.Keyboard.UpAsync("Shift");

        // Hung chords, key presses, long presses, and drags on `two` never leak modifiers or buttons into `one`.
        ClearEvents();
        var actionCtx = new ActionContext(new DevTools(), null!, "/");
        var pressTarget = Page("press", "two", one);
        // Let move() answer on drag and longPress, then hang on mousePressed.
        var hangOnPress = false;
        Func<JsonObject, Reply> hangOnMouseDown = sent =>
            hangOnPress && sent["type"]?.GetValue<string>() == "mousePressed" ? Reply.Never : Reply.Answer;
        var dragPage = new ControlledPage("drag2", one, hangOnMouseDown);
        var longPage = new ControlledPage("long2", one, hangOnMouseDown);
        _hangTwo = true;
        hangOnPress = true;
        using var cancel = new CancellationTokenSource();
        _ = Swallow(
            ElectronActions.WithModifiersAsync(Operations.Budget(cancel.Token, "press"), winTwo, ["Control"], () =>
                two.Keyboard.PressAsync("A")
            )
        );
        _ = Swallow(pressTarget.Keyboard.PressAsync("Shift"));
        _ = Swallow(
            ElectronActions.PerformAtPointAsync(
                actionCtx,
                new AppWindow(longPage.Page, 3),
                new Point(5, 5),
                new PointerAction.LongPress(TimeSpan.FromMilliseconds(200)),
                Operations.Budget(cancel.Token, "longPress")
            )
        );
        _ = Swallow(
            ElectronActions.PerformAtPointAsync(
                actionCtx,
                new AppWindow(dragPage.Page, 4),
                new Point(5, 5),
                new PointerAction.DragTo(new Point(15, 15)),
                Operations.Budget(cancel.Token, "dragTo")
            )
        );
        await Task.Delay(5);
        await cancel.CancelAsync();

        using (one.Transport.Answering())
        {
            await one.Keyboard.PressAsync("x");
            await one.Mouse.MoveAsync(5, 5);
        }

        Assert.Contains("one:keyDown:x:x:0:-", Events);
        Assert.Contains("one:mouseMoved:::0:0", Events);
    }
}
