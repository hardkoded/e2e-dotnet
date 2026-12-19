// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.ScrollE2E;

/// <summary>
/// Upstream's <c>packages/e2e/tests/integration/scroll-until-visible-web.test.ts</c>: <c>scrollUntilVisible</c> in a real browser.
/// A row of a page that isn't windowed is in the tree and reads as visible below the fold, so the first read finds it, and the
/// search brings it into the viewport without a wheel step. A button that fits inside its frame, in a frame that runs past the
/// page's fold, comes into view the same way.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class ScrollUntilVisibleWebTests
{
    private static readonly string Rows = string.Join(
        "",
        Enumerable
            .Range(1, 80)
            .Select(index => $"""<button style="display: block; height: 40px">Row {index}</button>""")
    );

    private static readonly string RowsPage = $$"""
        <!doctype html>
        <title>Rows</title>
        <body style="margin: 0">
          <p role="status" aria-label="Wheel events" style="position: fixed; top: 0; right: 0; margin: 0">0</p>
          {{Rows}}
          <script>
            let wheels = 0;
            addEventListener('wheel', () => {
              wheels += 1;
              document.querySelector('[role=status]').textContent = String(wheels);
            });
          </script>
        </body>
        """;

    // The frame starts 60 px above the fold, and its button sits 300 px down in it.
    private const string FramePage = """
        <!doctype html>
        <title>Frame</title>
        <body style="margin: 0">
          <div style="height: calc(100vh - 60px)"></div>
          <iframe style="display: block; height: 400px; border: 0" srcdoc="<body style='margin: 0'><div style='height: 300px'></div><button>Framed</button></body>"></iframe>
          <div style="height: 2000px"></div>
        </body>
        """;

    [Fact]
    public async Task Brings_a_row_below_the_fold_of_a_page_that_is_not_windowed_into_the_viewport_with_no_wheel_step()
    {
        using var site = await TinySite.StartAsync(RowsPage);
        var session = await WebEngineTests.StartAsync(
            site,
            new ScriptedModel(_ => ModelResponses.Done("passed", "unused")),
            cache: null
        );
        await WebEngineTests.RunAsync(session, async () =>
        {
            await session.Screen.NavigateAsync("/");
            var screen = session.Screen;
            var row = screen.GetByRole("button", "Row 60", new RoleOptions { Exact = true });
            await Expect.That(row).Not.ToBeInViewportAsync();
            await screen.ScrollUntilVisibleAsync(row);
            await Expect.That(row).ToBeInViewportAsync(ratio: 1);
            await Expect.That(screen.GetByRole("status", "Wheel events")).ToHaveTextAsync("0");
        });
    }

    [Fact]
    public async Task Brings_a_button_that_fits_in_its_frame_into_the_viewport_when_the_frame_runs_past_the_fold()
    {
        using var site = await TinySite.StartAsync(FramePage);
        var session = await WebEngineTests.StartAsync(
            site,
            new ScriptedModel(_ => ModelResponses.Done("passed", "unused")),
            cache: null
        );
        await WebEngineTests.RunAsync(session, async () =>
        {
            await session.Screen.NavigateAsync("/");
            var screen = session.Screen;
            var button = ((WindowScreen)screen)
                .Members<WebScreenMembers>()
                .FrameLocator("iframe")
                .GetByRole("button", "Framed", new RoleOptions { Exact = true });
            await Expect.That(button).Not.ToBeInViewportAsync();
            await screen.ScrollUntilVisibleAsync(button);
            await Expect.That(button).ToBeInViewportAsync(ratio: 1);
        });
    }
}
