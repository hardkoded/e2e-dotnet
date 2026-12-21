// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.CompilerServices;
using ElectronTestbed.E2ETests.Fixtures;

namespace ElectronTestbed.E2ETests.FullPage;

/// <summary>Upstream's <c>apps/electron-testbed/tests/full-page.e2e.ts</c>: a whole-page comparison on a scrolled page.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class FullPageTests : TestbedTest
{
    /// <summary>The stored screenshot's name, of this run alone: a run beside this one stores its own reference.</summary>
    private readonly string _name = "scrolled-masks-" + Guid.NewGuid();

    private string? _stored;

    /// <summary>Where <c>ToHaveScreenshotAsync(name)</c> reads its stored screenshot on the <c>electron</c> target.</summary>
    private static string StoredOf(string name, [CallerFilePath] string file = "") =>
        file
        + "-snapshots"
        + Path.DirectorySeparatorChar
        + $"{name}-electron-{(OperatingSystem.IsMacOS() ? "darwin" : OperatingSystem.IsWindows() ? "win32" : "linux")}.png";

    /// <summary>
    /// A page taller than the window, with an element near its top and one far below the window, in <paramref name="near"/> and
    /// <paramref name="far"/> colours. With <paramref name="scrolled"/>, the page scrolls 600 pixels down once it loads.
    /// </summary>
    private static string Page(string title, string near, string far, bool scrolled) =>
        "data:text/html,"
        + Uri.EscapeDataString(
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

    // The test.afterEach: the folder stays, a run beside this one may still have its own screenshot in it.
    public override async ValueTask DisposeAsync()
    {
        try
        {
            if (_stored is not null)
            {
                File.Delete(_stored);
            }
        }
        finally
        {
            await base.DisposeAsync();
        }
    }

    [Fact]
    public async Task Paints_masks_at_their_elements_positions_on_a_scrolled_page_during_a_whole_page_comparison()
    {
        // One image pixel per CSS pixel, so the screenshot stored here has the size of the one the comparison takes. Upstream's
        // `app.open({ launchArguments })`, which the port spells ElectronContext.LaunchAsync.
        await ElectronContext.LaunchAsync(
            new ElectronLaunchOptions { LaunchArguments = ["--force-device-scale-factor=1"] }
        );

        async Task Load(string url) =>
            await ElectronContext.EvaluateAsync(
                "({ BrowserWindow }, address) => BrowserWindow.getAllWindows()[0]?.loadURL(address)",
                url
            );

        // The reference is the same page with each element in the mask's colour, at its top.
        await Load(Page("Reference", "#ff00ff", "#ff00ff", scrolled: false));
        await ElectronContext.Expect.ToHaveTitleAsync("Reference");

        _stored = StoredOf(_name);
        Directory.CreateDirectory(Path.GetDirectoryName(_stored)!);
        File.Copy(await Screen.ScreenshotAsync(new AppScreenshotOptions { FullPage = true }), _stored, true);

        await Load(Page("Scrolled", "rgb(0, 0, 255)", "rgb(0, 128, 0)", scrolled: true));
        await ElectronContext.Expect.ToHaveTitleAsync("Scrolled");
        await Expect.That(Screen.GetByTestId("near")).Not.ToBeInViewportAsync();

        // Scrolled, each element's box is 600 pixels above its place in the page: a mask placed by that box alone misses.
        await Expect
            .That(Screen)
            .ToHaveScreenshotAsync(
                _name,
                new ScreenScreenshotOptions
                {
                    FullPage = true,
                    Mask = [Screen.GetByTestId("near"), Screen.GetByTestId("far")],
                }
            );
        await Expect.That(Screen.GetByTestId("near")).Not.ToBeInViewportAsync();
    }
}
