// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.WinApp;
using E2E.WinApp.Tests.Helpers;

namespace E2E.WinApp.Tests.Screens;

/// <summary>.NET-only: upstream has no Windows engine. The windows of the app are its screens, scripted on the driver seam.</summary>
public sealed class WindowScreensTests
{
    private const long Second = 0x2000;

    private static async Task<(Harness Harness, WindowSession Session)> OpenWithTwoWindowsAsync()
    {
        var harness = new Harness();
        var session = await harness.OpenAsync();
        var pid = session.App!.ProcessId;
        harness.Driver.Script(pid, Second, "Controls", RawElements.Settings(), new Rect(300, 200, 400, 300));
        return (harness, session);
    }

    [Fact]
    public async Task Lists_the_first_window_first_and_marks_the_active_one()
    {
        var (harness, session) = await OpenWithTwoWindowsAsync();
        await using var _ = harness;
        var screens = await session.ScreensAsync(OperationContext.Test, CancellationToken.None);
        Assert.Equal(2, screens.Count);
        Assert.Equal(FakeWindowDriver.MainHandle.ToString(), screens[0].Id);
        Assert.True(screens[0].First);
        Assert.True(screens[0].Active);
        Assert.Equal("Controls", screens[1].Title);
        Assert.False(screens[1].Active);
    }

    [Fact]
    public async Task Activates_a_window_and_reads_it_first_from_then_on()
    {
        var (harness, session) = await OpenWithTwoWindowsAsync();
        await using var _ = harness;
        await session.ActivateScreenAsync(Second.ToString(), OperationContext.Test, CancellationToken.None);
        var screens = await session.ScreensAsync(OperationContext.Test, CancellationToken.None);
        Assert.True(screens.Single(screen => screen.Id == Second.ToString()).Active);
        Assert.Equal(FakeWindowDriver.MainHandle.ToString(), screens[0].Id);
        Assert.Contains($"foreground {Second}", harness.Driver.Calls);
    }

    [Fact]
    public async Task Reads_only_the_window_a_screen_names()
    {
        var (harness, session) = await OpenWithTwoWindowsAsync();
        await using var _ = harness;
        harness.Driver.Calls.Clear();
        await session.ObserveAsync(null, Second.ToString(), CancellationToken.None);
        Assert.Contains($"inspect {Second}", harness.Driver.Calls);
        Assert.DoesNotContain($"inspect {FakeWindowDriver.MainHandle}", harness.Driver.Calls);
        harness.Driver.Calls.Clear();
        await session.ObserveAsync(null, null, CancellationToken.None);
        Assert.Contains($"inspect {FakeWindowDriver.MainHandle}", harness.Driver.Calls);
        Assert.Contains($"inspect {Second}", harness.Driver.Calls);
    }

    [Fact]
    public async Task Closes_a_window_and_fails_a_call_that_names_it_afterwards()
    {
        var (harness, session) = await OpenWithTwoWindowsAsync();
        await using var _ = harness;
        await session.CloseScreenAsync(Second.ToString(), OperationContext.Test, CancellationToken.None);
        Assert.Contains($"closeWindow {Second}", harness.Driver.Calls);
        var closed = await Assert.ThrowsAsync<EngineException>(() =>
            session.ObserveAsync(null, Second.ToString(), CancellationToken.None)
        );
        Assert.Equal(EngineErrorCodes.NotActionable, closed.Code);
        Assert.Contains("has closed", closed.Message);
        Assert.Single(await session.ScreensAsync(OperationContext.Test, CancellationToken.None));
    }

    [Fact]
    public async Task Names_the_first_window_with_the_first_screen_id()
    {
        var (harness, session) = await OpenWithTwoWindowsAsync();
        await using var _ = harness;
        await session.ObserveAsync(null, OperationContext.FirstScreen, CancellationToken.None);
        await session.CloseScreenAsync(OperationContext.FirstScreen, OperationContext.Test, CancellationToken.None);
        var closed = await Assert.ThrowsAsync<EngineException>(() =>
            session.ObserveAsync(null, OperationContext.FirstScreen, CancellationToken.None)
        );
        Assert.Contains("the first screen", closed.Message);
    }

    [Fact]
    public async Task Types_into_the_window_a_screen_names()
    {
        var (harness, session) = await OpenWithTwoWindowsAsync();
        await using var _ = harness;
        harness.Driver.Calls.Clear();
        await session.TypeTextAsync("ada", false, Second.ToString(), CancellationToken.None);
        Assert.Contains($"postKeys {Second} verbatim:ada", harness.Driver.Calls);
        Assert.DoesNotContain(harness.Driver.Calls, call => call.StartsWith("foreground", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Declares_the_screens_hooks_without_open()
    {
        await using var harness = new Harness();
        var handle = await harness.OpenHandleAsync();
        Assert.NotNull(handle.Screens?.List);
        Assert.NotNull(handle.Screens?.Focus);
        Assert.NotNull(handle.Screens?.Close);
        Assert.Null(handle.Screens?.Open);
        await handle.Dispose!(new EngineDisposeOptions());
    }
}
