// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;
using static E2E.Electron.Tests.SurfaceWindows.SurfaceWindowsSupport;
using WindowRegistry = E2E.Electron.Windows;

namespace E2E.Electron.Tests.SurfaceWindows;

/// <summary>Ported from <c>describe('reading a window that closes')</c> in upstream's <c>packages/electron/tests/unit/surface-windows.test.ts</c>.</summary>
public sealed class ReadingAWindowThatClosesTests
{
    private static readonly LocatorExpression s_button = LocatorExpression.ForRole("button", null, new RoleOptions());

    private static ElectronSurface Windowless(out WindowRegistry windows)
    {
        var surface = TestSurface(out windows);
        var main = OpenWindow(windows, "1");
        windows.StartOn(main);
        windows.Discard(main.Page);
        return surface;
    }

    private static AppWindow ReadableWindow(WindowRegistry windows, List<string> reads) =>
        OpenWindow(windows, "2", method =>
        {
            reads.Add(method);
            if (method == "Runtime.evaluate")
            {
                return JsonNode.Parse("""{"result":{"objectId":"reader"}}""");
            }

            return method == "Runtime.callFunctionOn"
                ? ReadAnswer(
                    "Sign in",
                    """[{"parent":-1},{"role":"button","name":"Sign in","parent":0}]""",
                    """["n1","n2"]"""
                )
                : new JsonObject();
        });

    [Fact]
    public async Task Fails_with_no_open_window_instead_of_matching_nothing_so_a_negated_assertion_cannot_pass()
    {
        var surface = Windowless(out _);
        foreach (var screen in new[] { OperationContext.FirstScreen, null })
        {
            var failed = await Assert.ThrowsAnyAsync<E2EException>(() =>
                surface.LocateAsync(s_button, Call(30_000) with { Screen = screen })
            );
            Assert.Equal("INVALID_STATE", failed.Code);
            Assert.Equal("the app has no open window", failed.Message);
        }
    }

    [Fact]
    public async Task Waits_for_the_window_the_app_opens_next_as_a_window_swap_does()
    {
        var surface = Windowless(out var windows);
        var located = surface.LocateAsync(s_button, Call(10_000) with { Screen = OperationContext.FirstScreen });
        await Task.Delay(300);
        ReadableWindow(windows, []);

        Assert.Equal(["Sign in"], (await located).Select(node => node.Name));
    }

    [Fact]
    public async Task Stops_waiting_for_a_window_when_the_call_is_cancelled()
    {
        var surface = Windowless(out var windows);
        using var cancel = new CancellationTokenSource();
        var located = surface.LocateAsync(
            s_button,
            Call(10_000, cancel.Token) with
            {
                Screen = OperationContext.FirstScreen,
            }
        );
        await cancel.CancelAsync();
        var failed = await Assert.ThrowsAnyAsync<E2EException>(() => located);
        Assert.Equal("CANCELLED", failed.Code);
        var reads = new List<string>();
        ReadableWindow(windows, reads);
        await Task.Delay(200);

        Assert.Empty(reads);
    }

    [Fact]
    public async Task Reads_the_window_the_app_opens_in_place_of_its_only_one_as_when_a_logout_swaps_the_main_window_for_a_sign_in_window()
    {
        var surface = TestSurface(out var windows);
        var main = OpenWindow(windows, "1");
        windows.StartOn(main);
        var opened = new TaskCompletionSource<AppWindow>(TaskCreationOptions.RunContinuationsAsynchronously);

        var serial = await surface.InTargetAsync<string>(
            OperationContext.FirstScreen,
            Timing.WaitDeadline(TimeSpan.FromSeconds(1)),
            async window =>
            {
                await Task.Yield();
                if (window == main)
                {
                    _ = Task.Run(async () =>
                    {
                        await Task.Delay(100);
                        opened.SetResult(OpenWindow(windows, "2"));
                    });
                    throw new InvalidOperationException("Target closed");
                }

                return window.Serial.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
        );

        Assert.True(opened.Task.IsCompletedSuccessfully);
        var swapped = await opened.Task;
        Assert.Equal(swapped.Serial.ToString(System.Globalization.CultureInfo.InvariantCulture), serial);
    }

    // A read can fail on a closed window before the window's close event arrives, as these reads do.
    [Fact]
    public async Task Fails_when_a_named_window_closes_during_a_read_and_reads_no_other_window_in_its_place()
    {
        var surface = TestSurface(out var windows);
        OpenWindow(windows, "1");
        var second = OpenWindow(windows, "2");
        var read = new List<int>();

        var reading = surface.InTargetAsync<string>(
            WindowRegistry.ScreenId(second),
            Timing.WaitDeadline(TimeSpan.FromSeconds(1)),
            async window =>
            {
                read.Add(window.Serial);
                await Task.Yield();
                throw new InvalidOperationException("Target closed");
            }
        );

        var failed = await Assert.ThrowsAsync<TestException>(() => reading);
        Assert.Equal("ACTION_FAILED", failed.Code);
        Assert.Equal("the screen has closed; context.screens() lists the open ones", failed.Message);
        Assert.Equal([second.Serial], read);
    }

    [Fact]
    public async Task Reads_the_window_shown_in_its_place_when_the_shown_window_closes_during_a_read_that_names_no_window()
    {
        var surface = TestSurface(out var windows);
        var first = OpenWindow(windows, "1");
        OpenWindow(windows, "2");
        var third = OpenWindow(windows, "3");
        windows.Activate(third);
        var read = new List<int>();

        var serial = await surface.InTargetAsync<string>(
            null,
            Timing.WaitDeadline(TimeSpan.FromSeconds(1)),
            async window =>
            {
                read.Add(window.Serial);
                await Task.Yield();
                if (window == third)
                {
                    throw new InvalidOperationException("Target closed");
                }

                return window.Serial.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
        );

        Assert.Equal([third.Serial, first.Serial], read);
        Assert.Equal(first.Serial.ToString(System.Globalization.CultureInfo.InvariantCulture), serial);
        var screens = await surface.ScreensAsync(Call());
        Assert.Equal(WindowRegistry.ScreenId(first), screens.Single(screen => screen.Active).Id);
    }
}
