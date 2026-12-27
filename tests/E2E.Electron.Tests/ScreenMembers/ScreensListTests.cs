// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Electron.Tests.Support;
using static E2E.Electron.Tests.ScreenMembers.ScreenMembersSupport;
using WindowRegistry = E2E.Electron.Windows;

namespace E2E.Electron.Tests.ScreenMembers;

/// <summary>Ported from <c>describe('screens.list')</c> in upstream's <c>packages/electron/tests/unit/screen-members.test.ts</c>.</summary>
public sealed class ScreensListTests
{
    [Fact]
    public async Task Keeps_the_open_titles_on_the_last_millisecond_of_a_screen_wait()
    {
        var windows = new WindowRegistry();
        var surface = Surface(windows);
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
        var surface = Surface(windows);
        windows.Add(new FakePage("https://app.example/", () => "Checkout").Page);
        // No app directory is known here, so every local file is outside it.
        windows.Add(new FakePage("file:///Users/someone/notes.html", () => "Private notes").Page);
        Assert.Equal(
            [("Checkout", "https://app.example/"), ("", "file:///Users/someone/notes.html")],
            (await surface.ScreensAsync(Operation())).Select(screen => (screen.Title, screen.Location))
        );
    }

    private static ElectronSurface Surface(WindowRegistry windows) =>
        new(
            ElectronOptionsResolver.Resolve(null),
            new AppProcess(ElectronOptionsResolver.Resolve(null), windows, new DialogRouter()),
            windows,
            new DialogRouter()
        );
}
