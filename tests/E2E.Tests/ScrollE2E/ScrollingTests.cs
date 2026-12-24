// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.ScrollE2E;

/// <summary>
/// Upstream's <c>test.describe('scrolling')</c> (<c>apps/testbed/tests/scroll.e2e.ts</c>) against a real Chromium. The port has no
/// testbed, so each test opens a small page of its own with the same roles and names as the testbed's <c>/scroll</c> page: a
/// page of rows that render as the page scrolls, and a <c>Pane</c> list that does the same inside itself. The page counts
/// rows up to 150 and pane items up to 60, which stand in for the testbed's longer lists.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class ScrollingTests
{
    private const string ScrollPage = """
        <!DOCTYPE html>
        <html><body style="margin:0">
        <div style="position:fixed;right:0;bottom:0;width:240px;background:#fff">
          <div role="status" aria-label="Scroll position" id="pos">0</div>
          <div role="status" aria-label="Pane position" id="panepos">0</div>
          <div role="status" aria-label="Picked row" id="picked"></div>
        </div>
        <ul role="list" aria-label="Pane" id="pane" style="position:absolute;top:260px;left:400px;margin:0;padding:0;list-style:none;width:300px;height:200px;overflow:auto"></ul>
        <div id="rows"></div>
        <script>
          const pick = (label) => () => { document.getElementById("picked").textContent = "picked " + label; };
          const rows = document.getElementById("rows");
          const pane = document.getElementById("pane");
          let rowCount = 0;
          let itemCount = 0;
          function fill() {
            while (rowCount < 150 && rows.offsetTop + rows.offsetHeight < scrollY + innerHeight + 1500) {
              rowCount += 1;
              const button = document.createElement("button");
              button.type = "button";
              button.style.cssText = "display:block;height:40px;width:200px";
              button.textContent = "Row " + rowCount;
              button.onclick = pick("Row " + rowCount);
              rows.appendChild(button);
            }
            while (itemCount < 60 && pane.scrollHeight < pane.scrollTop + pane.clientHeight + 700) {
              itemCount += 1;
              const item = document.createElement("li");
              const button = document.createElement("button");
              button.type = "button";
              button.style.cssText = "display:block;height:40px;width:200px";
              button.textContent = "Item " + itemCount;
              button.onclick = pick("Item " + itemCount);
              item.appendChild(button);
              pane.appendChild(item);
            }
          }
          addEventListener("scroll", () => { document.getElementById("pos").textContent = String(Math.round(scrollY)); fill(); });
          pane.addEventListener("scroll", () => { document.getElementById("panepos").textContent = String(Math.round(pane.scrollTop)); fill(); });
          fill();
        </script>
        </body></html>
        """;

    [Fact]
    public async Task ScrollUntilVisible_pages_the_viewport_until_a_row_far_down_renders()
    {
        using var site = await TinySite.StartAsync(ScrollPage);
        var session = await WebEngineTests.StartAsync(
            site,
            new ScriptedModel(_ => ModelResponses.Done("passed", "unused")),
            cache: null
        );
        await WebEngineTests.RunAsync(session, async () =>
        {
            await session.Screen.NavigateAsync("/");
            var screen = session.Screen;
            var row = screen.GetByRole("button", "Row 100");
            await Expect.That(row).ToHaveCountAsync(0);

            await screen.ScrollUntilVisibleAsync(row);
            await Expect.That(screen.GetByRole("status", "Scroll position")).Not.ToHaveTextAsync("0");
            await row.TapAsync();
            await Expect.That(screen.GetByRole("status", "Picked row")).ToHaveTextAsync("picked Row 100");
        });
    }

    [Fact]
    public async Task ScrollUntilVisible_on_a_node_pages_that_node_and_leaves_the_page_where_it_was()
    {
        using var site = await TinySite.StartAsync(ScrollPage);
        var session = await WebEngineTests.StartAsync(
            site,
            new ScriptedModel(_ => ModelResponses.Done("passed", "unused")),
            cache: null
        );
        await WebEngineTests.RunAsync(session, async () =>
        {
            await session.Screen.NavigateAsync("/");
            var screen = session.Screen;
            var pane = screen.GetByRole("list", "Pane");
            var item = screen.GetByRole("button", "Item 40");
            await Expect.That(item).ToHaveCountAsync(0);

            await pane.ScrollUntilVisibleAsync(item);
            await Expect.That(screen.GetByRole("status", "Pane position")).Not.ToHaveTextAsync("0");
            await Expect.That(screen.GetByRole("status", "Scroll position")).ToHaveTextAsync("0");
            await item.TapAsync();
            await Expect.That(screen.GetByRole("status", "Picked row")).ToHaveTextAsync("picked Item 40");
        });
    }

    /// <summary>The Pane sits under the viewport's center: the screen still scrolls the page.</summary>
    [Fact]
    public async Task ScrollTo_jumps_the_page_to_its_bottom_and_back_to_its_top()
    {
        using var site = await TinySite.StartAsync(ScrollPage);
        var session = await WebEngineTests.StartAsync(
            site,
            new ScriptedModel(_ => ModelResponses.Done("passed", "unused")),
            cache: null
        );
        await WebEngineTests.RunAsync(session, async () =>
        {
            await session.Screen.NavigateAsync("/");
            var screen = session.Screen;
            var position = screen.GetByRole("status", "Scroll position");
            await screen.ScrollToAsync(ScrollEdge.Bottom);
            await Expect.That(position).Not.ToHaveTextAsync("0");
            await screen.GetByRole("button", "Row 120").TapAsync();
            await Expect.That(screen.GetByRole("status", "Picked row")).ToHaveTextAsync("picked Row 120");
            await Expect.That(screen.GetByRole("status", "Pane position")).ToHaveTextAsync("0");

            await screen.ScrollToAsync(ScrollEdge.Top);
            await Expect.That(position).ToHaveTextAsync("0");
        });
    }

    [Fact]
    public async Task ScrollTo_scrolls_a_page_opened_after_an_earlier_scrollTo()
    {
        using var site = await TinySite.StartAsync(ScrollPage);
        var session = await WebEngineTests.StartAsync(
            site,
            new ScriptedModel(_ => ModelResponses.Done("passed", "unused")),
            cache: null
        );
        await WebEngineTests.RunAsync(session, async () =>
        {
            await session.Screen.NavigateAsync("/");
            var screen = session.Screen;
            var position = screen.GetByRole("status", "Scroll position");
            await screen.ScrollToAsync(ScrollEdge.Bottom);
            // No read in between: a read of the new page would name its root before the scroll does. A new URL, so the browser restores no scroll position.
            await screen.NavigateAsync("/scroll?again");
            await screen.ScrollToAsync(ScrollEdge.Bottom);
            await Expect.That(position).Not.ToHaveTextAsync("0");
        });
    }

    [Fact]
    public async Task ScrollTo_on_a_node_scrolls_that_node_to_its_end_and_leaves_the_page_where_it_was()
    {
        using var site = await TinySite.StartAsync(ScrollPage);
        var session = await WebEngineTests.StartAsync(
            site,
            new ScriptedModel(_ => ModelResponses.Done("passed", "unused")),
            cache: null
        );
        await WebEngineTests.RunAsync(session, async () =>
        {
            await session.Screen.NavigateAsync("/");
            var screen = session.Screen;
            await screen.GetByRole("list", "Pane").ScrollToAsync(ScrollEdge.Bottom);
            await Expect.That(screen.GetByRole("status", "Pane position")).Not.ToHaveTextAsync("0");
            await Expect.That(screen.GetByRole("status", "Scroll position")).ToHaveTextAsync("0");
            await screen.GetByRole("button", "Item 40").TapAsync();
            await Expect.That(screen.GetByRole("status", "Picked row")).ToHaveTextAsync("picked Item 40");
        });
    }

    [Fact]
    public async Task ScrollUntilVisible_reaches_every_row_of_a_long_list_in_turn()
    {
        using var site = await TinySite.StartAsync(ScrollPage);
        var session = await WebEngineTests.StartAsync(
            site,
            new ScriptedModel(_ => ModelResponses.Done("passed", "unused")),
            cache: null
        );
        await WebEngineTests.RunAsync(session, async () =>
        {
            await session.Screen.NavigateAsync("/");
            var screen = session.Screen;
            var pane = screen.GetByRole("list", "Pane");
            for (var index = 1; index <= 40; index++)
            {
                var item = screen.GetByRole("button", $"Item {index}", new RoleOptions { Exact = true });
                await pane.ScrollUntilVisibleAsync(item);
                await Expect.That(item).ToBeInViewportAsync();
            }

            for (var index = 1; index <= 120; index++)
            {
                var row = screen.GetByRole("button", $"Row {index}", new RoleOptions { Exact = true });
                await screen.ScrollUntilVisibleAsync(row);
                await Expect.That(row).ToBeInViewportAsync();
            }
        });
    }

    [Fact]
    public async Task A_screen_swipe_scrolls_the_container_under_the_screen_centre_like_a_mouse_wheel()
    {
        using var site = await TinySite.StartAsync(ScrollPage);
        await using var session = await new WebEngineAdapter(headless: true).StartAsync(
            new EngineStartOptions(),
            CancellationToken.None
        );
        await session.OpenAsync(site.Url, CancellationToken.None);
        var page = WebEngineAdapter.SurfaceOf(session)!.Page();
        await session.ObserveAsync(CancellationToken.None);
        // The pane is under the screen's centre, so it scrolls half of its 200 px. The page doesn't scroll.
        await session.SwipeAsync(
            new LocatorAction.Swipe(ScrollDirection.Down, 0.5, TimeSpan.FromMilliseconds(400)),
            CancellationToken.None
        );
        await Expect
            .Poll(
                async () => await page.Locator("#panepos").TextContentAsync() == "100",
                new PollOptions { Timeout = TimeSpan.FromSeconds(5) }
            )
            .ToBeAsync(true);
        Expect.That(await page.Locator("#pos").TextContentAsync()).ToBe("0");

        await page.Mouse.WheelAsync(0, 600);
        await Expect
            .Poll(
                async () => await page.Locator("#panepos").TextContentAsync() == "700",
                new PollOptions { Timeout = TimeSpan.FromSeconds(5) }
            )
            .ToBeAsync(true);

        await session.SwipeAsync(
            new LocatorAction.Swipe(ScrollDirection.Up, 0.5, TimeSpan.FromMilliseconds(400)),
            CancellationToken.None
        );
        await Expect
            .Poll(
                async () => await page.Locator("#panepos").TextContentAsync() == "600",
                new PollOptions { Timeout = TimeSpan.FromSeconds(5) }
            )
            .ToBeAsync(true);
    }

    [Fact]
    public async Task A_node_swipe_scrolls_only_inside_a_scrollable_node()
    {
        using var site = await TinySite.StartAsync(ScrollPage);
        var session = await WebEngineTests.StartAsync(
            site,
            new ScriptedModel(_ => ModelResponses.Done("passed", "unused")),
            cache: null
        );
        await WebEngineTests.RunAsync(session, async () =>
        {
            await session.Screen.NavigateAsync("/");
            var screen = session.Screen;
            await screen
                .GetByRole("list", "Pane")
                .SwipeAsync(new SwipeOptions { Direction = ScrollDirection.Down, Distance = 0.25 });
            await Expect.That(screen.GetByRole("status", "Pane position")).Not.ToHaveTextAsync("0");
            await Expect.That(screen.GetByRole("status", "Scroll position")).ToHaveTextAsync("0");
        });
    }
}
