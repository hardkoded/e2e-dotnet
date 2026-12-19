// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.Versioning;
using System.Text.Json;
using E2E.Engine;
using static E2E.Electron.Tests.IntegrationLaunch.LaunchTestHelpers;

namespace E2E.Electron.Tests.IntegrationLaunch;

/// <summary>
/// Ported from <c>describe.skipIf(process.platform !== 'linux')('frame-aligned input')</c> in upstream's
/// <c>packages/electron/tests/integration/input.test.ts</c>. Each test is skipped off Linux.
/// </summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class FrameAlignedInputTests : IAsyncDisposable
{
    private readonly LaunchApp _apps = new();

    public ValueTask DisposeAsync() => _apps.DisposeAsync();

    [FactOnLinux]
    [SupportedOSPlatform("linux")]
    public async Task Keeps_pointer_gestures_drawing_without_a_main_process_inspector()
    {
        var launched = _apps.AppWith($$"""app.whenReady().then(() => { {{LaunchApp.Loaded}}; });""");
        await LaunchWithoutInspectorAsync(launched);
        var surface = new ElectronSurface(
            ElectronOptionsResolver.Resolve(null),
            launched.App,
            launched.Windows,
            launched.Dialogs
        );
        var page = launched.Windows.Require().Page;
        var operation = Operation(TimeSpan.FromSeconds(5));
        // Upstream spies on page.keepDrawing. Each call at the first capture starts one screencast, which Chromium reports.
        var starts = 0;
        using var off = page.Session.On("Page.screencastVisibilityChanged", _ => Interlocked.Increment(ref starts));
        var from = new Point(20, 40);
        var target = new Point(80, 60);
        await surface.InputAsync(
            "mouse.move",
            (window, budget) => budget.SendAsync(() => window.Page.Mouse.MoveAsync(from.X, from.Y)),
            operation
        );
        await PollStartsAsync(() => Volatile.Read(ref starts), 1);
        PointerAction[] actions =
        [
            new PointerAction.Hover(),
            new PointerAction.LongPress(TimeSpan.FromMilliseconds(10)),
            new PointerAction.DragTo(target),
            new PointerAction.Swipe(ScrollDirection.Down, 0.5, TimeSpan.FromMilliseconds(400)),
            new PointerAction.SwipeTo(target, TimeSpan.FromMilliseconds(20)),
        ];
        var expected = 1;
        foreach (var action in actions)
        {
            await surface.PerformAtAsync(from, action, operation);
            expected++;
            await PollStartsAsync(() => Volatile.Read(ref starts), expected);
        }
    }

    [FactOnLinux]
    [SupportedOSPlatform("linux")]
    public async Task Keeps_a_hidden_window_drawing_during_a_wheel_turn_and_leaves_it_alone_once_shown()
    {
        const string html =
            "<title>Scroll</title><body style=\"height: 5000px\"><script>addEventListener('wheel', () => document.title = 'Scrolled')</script>";
        var launched = _apps.AppWith(
            $"app.whenReady().then(() => new BrowserWindow({{ show: false }}).loadURL({Reading.DataUrl(html)}));"
        );
        await launched.LaunchAsync();
        var surface = new ElectronSurface(
            ElectronOptionsResolver.Resolve(null),
            launched.App,
            launched.Windows,
            launched.Dialogs
        );
        var page = launched.Windows.Require().Page;
        var operation = Operation(TimeSpan.FromSeconds(5));
        var limited = await launched.App.EvaluateAsync(
            "({ app: electronApp }) => electronApp.commandLine.hasSwitch('disable-frame-rate-limit')",
            null
        );
        Assert.False(((JsonElement)limited!).GetBoolean());
        var starts = 0;
        using var off = page.Session.On("Page.screencastVisibilityChanged", _ => Interlocked.Increment(ref starts));
        Task Wheel() =>
            surface.InputAsync(
                "mouse.wheel",
                (window, budget) => E2E.Electron.Actions.SendWheelAsync(budget, window, 0, 100),
                operation
            );
        await Wheel();
        Assert.Equal("Scrolled", await page.TitleAsync());
        await PollStartsAsync(() => Volatile.Read(ref starts), 1);

        await launched.App.EvaluateAsync("({ BrowserWindow }) => BrowserWindow.getAllWindows()[0].show()", null);
        await Wheel();
        await Task.Delay(200);
        Assert.Equal(1, Volatile.Read(ref starts));

        // A busy inspector cannot confirm the window is still visible.
        launched.App.EvaluateHook = (_, _) =>
        {
            launched.App.EvaluateHook = null;
            return new TaskCompletionSource<object?>().Task;
        };
        await Wheel();
        await PollStartsAsync(() => Volatile.Read(ref starts), 2);
    }

    private static Task PollStartsAsync(Func<int> read, int expected) => PollValueAsync(read, expected);
}
