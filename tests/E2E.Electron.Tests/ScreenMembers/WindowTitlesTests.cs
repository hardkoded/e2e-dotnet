// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Electron.Tests.Support;
using E2E.Engine;
using static E2E.Electron.Tests.ScreenMembers.ScreenMembersSupport;
using WindowRegistry = E2E.Electron.Windows;

namespace E2E.Electron.Tests.ScreenMembers;

/// <summary>Ported from <c>describe('window titles')</c> in upstream's <c>packages/electron/tests/unit/screen-members.test.ts</c>.</summary>
public sealed class WindowTitlesTests
{
    [Fact]
    public async Task Times_out_a_direct_read_when_the_renderer_never_answers()
    {
        var windows = new WindowRegistry();
        var surface = Surface(windows, out var app);
        var busy = new FakePage("https://app.example/") { Title = null };
        windows.Add(busy.Page);
        app.RunningOverride = true;
        var error = await Assert.ThrowsAnyAsync<E2EException>(() =>
            HandleScreens(surface).Title!(Call(OperationContext.FirstScreen, timeoutMs: 50))
        );
        Assert.Equal("OPERATION_TIMEOUT", error.Code);
    }

    [Fact]
    public async Task Keeps_the_open_titles_on_the_last_millisecond_of_a_screen_wait()
    {
        var windows = new WindowRegistry();
        var surface = Surface(windows, out _);
        foreach (var title in new[] { "Sign In", "Settings" })
        {
            windows.Add(new FakePage("https://app.example/", () =>
                {
                    Thread.Sleep(10);
                    return title;
                }).Page);
        }

        var listed = await surface.ScreensAsync(Operation() with { Timeout = TimeSpan.FromMilliseconds(1) });
        Assert.Equal(["Sign In", "Settings"], listed.Select(screen => screen.Title));
    }

    [Fact]
    public async Task Lists_a_window_that_left_the_apps_directory_with_no_title()
    {
        var windows = new WindowRegistry();
        var surface = Surface(windows, out var app);
        windows.Add(new FakePage("https://app.example/", () => "Checkout").Page);
        // No app directory is known here, so every local file is outside it.
        windows.Add(new FakePage("file:///Users/someone/notes.html", () => "Private notes").Page);
        var listed = await surface.ScreensAsync(Operation());
        Assert.Equal(
            [("Checkout", "https://app.example/", true), ("", "file:///Users/someone/notes.html", false)],
            listed.Select(screen => (screen.Title, screen.Location, screen.Active))
        );
        app.RunningOverride = true;
        var error = await Assert.ThrowsAnyAsync<E2EException>(() => HandleScreens(surface).Title!(Call(listed[1].Id)));
        Assert.Equal("POLICY_DENIED", error.Code);
    }

    private static ElectronSurface Surface(WindowRegistry windows, out AppProcess app)
    {
        var options = ElectronOptionsResolver.Resolve(null);
        var dialogs = new DialogRouter();
        app = new AppProcess(options, windows, dialogs);
        return new ElectronSurface(options, app, windows, dialogs);
    }
}
