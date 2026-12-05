// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Electron.Cdp;
using E2E.Engine;
using ElectronActions = E2E.Electron.Actions;

namespace E2E.Electron.Tests.IntegrationLaunch;

/// <summary>Ported from <c>describe('held input across windows')</c> in upstream's <c>packages/electron/tests/integration/launch.test.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
[Collection("Electron apps")]
public sealed class HeldInputAcrossWindowsTests : IAsyncLifetime
{
    private const string Focus =
        "() => { const el = document.getElementById(\"field\"); el.focus(); el.setSelectionRange(3, 3); }";

    private readonly LaunchApp _apps = new();

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await _apps.DisposeAsync();

    private static async Task<string> InPage(PageTarget page, string function) =>
        JsonSerializer.Serialize(await page.EvaluateInPageAsync(function, null));

    [Fact]
    public async Task Applies_a_held_modifier_and_mouse_button_in_another_window_releases_them_on_up_or_close_and_isolates_a_hung_chord()
    {
        var html =
            "<input id=\"field\" value=\"abc\" /><script>globalThis.moves = []; globalThis.wheels = []; addEventListener('mousemove', (event) => globalThis.moves.push([event.buttons, event.shiftKey])); addEventListener('wheel', (event) => globalThis.wheels.push([event.buttons, event.shiftKey]));</script>";
        var launched = _apps.AppWith(
            $$"""
            app.whenReady().then(async () => {
                  await new BrowserWindow({ show: false }).loadURL('data:text/html,' + {{System.Text.Json.JsonSerializer.Serialize(
                Uri.EscapeDataString("<title>First</title>" + html)
            )}});
                  await new BrowserWindow({ show: false }).loadURL('data:text/html,' + {{System.Text.Json.JsonSerializer.Serialize(
                Uri.EscapeDataString("<title>Second</title>" + html)
            )}});
                  await new BrowserWindow({ show: false }).loadURL('data:text/html,' + {{System.Text.Json.JsonSerializer.Serialize(
                Uri.EscapeDataString("<title>Third</title>" + html)
            )}});
                });
            """
        );
        await launched.LaunchAsync();
        await Reading.PollAsync(() => Task.FromResult(launched.Windows.Open().Count), 3, TimeSpan.FromSeconds(10));
        var open = launched.Windows.Open();
        PageTarget first = open[0].Page,
            second = open[1].Page,
            third = open[2].Page;

        await first.EvaluateInPageAsync(Focus, null);
        await second.EvaluateInPageAsync(Focus, null);

        await first.Keyboard.DownAsync("Shift");
        await first.Mouse.MoveAsync(220, 120);
        await first.Mouse.DownAsync(MouseButton.Left);
        await first.EvaluateInPageAsync(Focus, null);

        // The wheel goes before the edit: on Linux, Chromium can drop a wheel event sent right after a text edit in a hidden window, held input or not.
        await second.Mouse.MoveAsync(30, 30);
        await second.Mouse.WheelAsync(0, 40);
        await second.Keyboard.PressAsync("ArrowLeft");
        await second.Keyboard.PressAsync("Backspace");
        await Reading.PollAsync(
            () =>
                InPage(
                    second,
                    "() => [document.getElementById(\"field\").value, globalThis.moves.at(-1), globalThis.wheels.at(-1)]"
                ),
            "[\"ab\",[1,true],[1,true]]"
        );

        await second.Keyboard.UpAsync("Shift");
        await second.Mouse.UpAsync(MouseButton.Left);

        await first.Keyboard.PressAsync("ArrowLeft");
        await first.Keyboard.PressAsync("Backspace");
        await first.Mouse.MoveAsync(40, 40);
        Assert.Equal(
            "[\"ac\",[0,false]]",
            await InPage(first, "() => [document.getElementById(\"field\").value, globalThis.moves.at(-1)]")
        );

        // Input held only on `third` is released on close, while keys and buttons also held on `first` stay held.
        await first.Keyboard.DownAsync("Shift");
        await first.Mouse.DownAsync(MouseButton.Left);
        await third.Keyboard.DownAsync("Shift");
        await third.Keyboard.DownAsync("Meta");
        await third.Mouse.MoveAsync(20, 20);
        await third.Mouse.DownAsync(MouseButton.Left);
        await third.Mouse.DownAsync(MouseButton.Right);
        await launched.App.CloseWindowAsync(third);
        await first.Mouse.MoveAsync(50, 50);
        Assert.Equal("[1,true]", await InPage(first, "() => globalThis.moves.at(-1)"));
        await first.Keyboard.UpAsync("Shift");
        await first.Mouse.UpAsync(MouseButton.Left);
        await first.Mouse.MoveAsync(60, 50);
        Assert.Equal("[0,false]", await InPage(first, "() => globalThis.moves.at(-1)"));

        // A chord timed out on a blocked window fails with ACTION_MAY_HAVE_COMMITTED and never leaks its modifier into another window.
        // The page announces the loop from inside the same script, so the chord starts only once the renderer is busy.
        var busy = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var off = (IDisposable?)null;
        off = second.Session.On("Runtime.consoleAPICalled", parameters =>
        {
            if (
                parameters.GetProperty("args").EnumerateArray().FirstOrDefault()
                    is { ValueKind: JsonValueKind.Object } arg
                && arg.TryGetProperty("value", out var value)
                && value.ValueKind == JsonValueKind.String
                && value.GetString() == "e2e-busy-loop"
            )
            {
                off?.Dispose();
                busy.TrySetResult();
            }
        });
        _ = second
            .Session.SendAsync(
                "Runtime.evaluate",
                new
                {
                    expression = "console.log(\"e2e-busy-loop\"); const end = Date.now() + 5000; while (Date.now() < end) {}",
                }
            )
            .ContinueWith(_ => { }, TaskScheduler.Default);
        await busy.Task;
        var shortOperation = Reading.Operation(TimeSpan.FromMilliseconds(120));
        var hung = await Assert.ThrowsAnyAsync<E2EException>(() =>
            Budgets.WithBudgetAsync(shortOperation, "press", budget =>
                ElectronActions.PressKeyAsync(open[1], "Control+A", budget)
            )
        );
        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", hung.Code);
        Assert.Matches("press timed out", hung.Message);
        await first.EvaluateInPageAsync(
            "() => { const el = document.getElementById(\"field\"); el.focus(); el.setSelectionRange(2, 2); }",
            null
        );
        await first.Keyboard.TypeAsync("x");
        Assert.Equal("\"acx\"", await InPage(first, "() => document.getElementById(\"field\").value"));
    }
}
