// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.Versioning;
using System.Text.Json;
using E2E.Electron.Tests.Support;
using E2E.Engine;
using Core = E2E;

namespace E2E.Electron.Tests.FullPage;

/// <summary>
/// Ported from upstream's <c>apps/electron-testbed/tests/full-page.e2e.ts</c>. The testbed's pages are the <c>data:</c> URLs of the upstream
/// file, loaded into the one window of an app the test writes, and the stored screenshots are kept in a folder of the test's own.
/// </summary>
[Trait("TestCategory", "Electron")]
[Collection("Electron apps")]
public sealed class FullPageTests : IDisposable
{
    private const string TestFile = "tests/full-page.e2e.ts";

    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "e2e-electron-full-page-" + Guid.NewGuid().ToString("N")
    );

    public FullPageTests()
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(
            Path.Combine(_directory, "main.js"),
            $$"""
            const { app, BrowserWindow } = require('electron');
            app.whenReady().then(() => new BrowserWindow({ show: {{(
                OperatingSystem.IsLinux() ? "true" : "false"
            )}}, width: 800, height: 600 }).loadURL('data:text/html,<title>Blank</title>'));
            """
        );
        File.WriteAllText(
            Path.Combine(_directory, "package.json"),
            """{ "name": "electron-full-page", "main": "main.js" }"""
        );
    }

    public void Dispose() => LaunchApp.RemoveDirectory(_directory);

    [Fact]
    public async Task Paints_masks_at_their_elements_positions_on_a_scrolled_page_during_a_whole_page_comparison()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        await using var session = await StartAsync("1");
        var screen = session.Screen;
        var name = "scrolled-masks";

        await LoadAsync(session, Page("Reference", "#ff00ff", "#ff00ff", scrolled: false));
        await Expect.That(screen).ToHaveTitleAsync("Reference");
        await StoreAsync(screen, name);

        await LoadAsync(session, Page("Scrolled", "rgb(0, 0, 255)", "rgb(0, 128, 0)", scrolled: true));
        await Expect.That(screen).ToHaveTitleAsync("Scrolled");
        await Expect.That(screen.GetByTestId("near")).Not.ToBeInViewportAsync();

        await Expect
            .That(screen)
            .ToHaveScreenshotAsync(
                name,
                new ScreenScreenshotOptions
                {
                    FullPage = true,
                    Mask = [screen.GetByTestId("near"), screen.GetByTestId("far")],
                }
            );
        await Expect.That(screen.GetByTestId("near")).Not.ToBeInViewportAsync();
    }

    [Fact]
    public async Task Paints_masks_at_their_elements_positions_on_a_right_to_left_page_that_overflows_to_the_left_scrolled_by_a_fraction_of_a_CSS_pixel_on_a_150_percent_display_with_a_scrollbar_a_fraction_of_a_CSS_pixel_wide_during_a_whole_page_comparison()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        await using var session = await StartAsync("1.5");
        var screen = session.Screen;
        var name = "left-overflow-masks";

        await LoadAsync(session, RightToLeftPage("Reference", "#ff00ff"));
        await Expect.That(screen).ToHaveTitleAsync("Reference");
        await StoreAsync(screen, name);

        await LoadAsync(session, RightToLeftPage("Masked", "rgb(0, 0, 255)"));
        await Expect.That(screen).ToHaveTitleAsync("Masked");
        var fraction = await screen
            .Members<ElectronScreenMembers>()
            .EvaluateAsync("() => { window.scrollTo(0, 101); return window.scrollY % 1; }");
        Assert.NotEqual("0", JsonSerializer.Serialize(fraction));
        await Expect.That(screen.GetByTestId("left")).Not.ToBeInViewportAsync();

        await Expect
            .That(screen)
            .ToHaveScreenshotAsync(
                name,
                new ScreenScreenshotOptions
                {
                    FullPage = true,
                    Scale = ScreenshotScale.Device,
                    Mask = [screen.GetByTestId("left")],
                }
            );
    }

    private static string Page(string title, string near, string far, bool scrolled) =>
        PublicApp.DataUrl(
            $"""
            <title>{title}</title><body style="margin: 0; background: white"{(
                scrolled ? " onload=\"scrollTo(0, 600)\"" : ""
            )}>
              <div style="height: 100px"></div>
              <div data-testid="near" style="margin-left: 20px; width: 120px; height: 40px; background: {near}"></div>
              <div style="height: 1200px"></div>
              <div data-testid="far" style="margin-left: 60px; width: 120px; height: 40px; background: {far}"></div>
              <div style="height: 600px"></div>
            </body>
            """
        );

    private static string RightToLeftPage(string title, string left) =>
        PublicApp.DataUrl(
            $$"""
            <html dir="rtl"><title>{{title}}</title><style>::-webkit-scrollbar { width: 15.5px; background: white }</style><body style="margin: 0; background: white; position: relative; width: 1600px; height: 1600px">
              <div data-testid="left" style="position: absolute; left: 20px; top: 100px; width: 120px; height: 40px; background: {{left}}"></div>
            </body></html>
            """
        );

    private static Task LoadAsync(E2ESession session, string url) =>
        session
            .App.Members<ElectronApp>()
            .EvaluateAsync("({ BrowserWindow }, address) => BrowserWindow.getAllWindows()[0]?.loadURL(address)", url);

    // Upstream's `copyFileSync(await screen.screenshot({ fullPage: true }), STORED)`.
    private async Task StoreAsync(Screen screen, string name)
    {
        var shot = await screen.ScreenshotAsync(new AppScreenshotOptions { FullPage = true });
        var stored = Path.Combine(
            _directory,
            TestFile + "-snapshots",
            name + "-electron-" + ScreenshotContext.OperatingSystemName() + ".png"
        );
        Directory.CreateDirectory(Path.GetDirectoryName(stored)!);
        File.Copy(Path.IsPathRooted(shot) ? shot : Path.Combine(_directory, ".e2e", "results", shot), stored);
    }

    // Upstream passes `--force-device-scale-factor` to `app.open`; a session opened from options alone takes no launch arguments, so a
    // script that appends the switch starts Electron in the binary's place.
    [UnsupportedOSPlatform("windows")]
    private async Task<E2ESession> StartAsync(string deviceScaleFactor)
    {
        var executable = Path.Combine(_directory, "electron-at-scale");
        File.WriteAllText(
            executable,
            $"#!/bin/sh\nexec \"{ElectronBinary.Binary()}\" \"$@\" --force-device-scale-factor={deviceScaleFactor}\n"
        );
        File.SetUnixFileMode(executable, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var session = await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                Definition = ElectronEngine.Create(
                    new ElectronOptions { ExecutablePath = executable, Env = ElectronBinary.LaunchEnvironment() }
                ),
                TestTitle = "full page",
                TargetName = "electron",
                ProjectRoot = _directory,
                AppPath = ".",
                SnapshotTestFileOf = _ => TestFile,
            }
        );
        try
        {
            await session.App.OpenAsync();
            return session;
        }
        catch
        {
            await session.DisposeAsync();
            throw;
        }
    }
}
