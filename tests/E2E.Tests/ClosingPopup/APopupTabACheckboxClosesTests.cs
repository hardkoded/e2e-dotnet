// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using static E2E.Tests.ClosingPopup.ClosingPopupPage;

namespace E2E.Tests.ClosingPopup;

/// <summary>
/// Upstream's <c>describe.each(BROWSERS)('a popup tab a checkbox closes, in $name')</c> of <c>closing-popup.test.ts</c>, one row per browser the
/// port drives with Playwright for .NET. A row of a browser that is not installed returns at once, as upstream's <c>skipIf</c> skips it. Upstream's
/// Chromium row runs its own Chromium engine, not Playwright; the port's runs the same <c>it</c>s on Playwright.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class APopupTabACheckboxClosesTests : IAsyncLifetime
{
    /// <summary>Upstream's <c>reportsClose</c>: whether the browser reports the change before its page closes.</summary>
    private static bool ReportsClose(BrowserName browser) => browser != BrowserName.Firefox;

    private TinySite _site = null!;

    public async Task InitializeAsync() => _site = await StartSiteAsync(Pages);

    public Task DisposeAsync()
    {
        _site.Dispose();
        return Task.CompletedTask;
    }

    [Theory]
    [InlineData(BrowserName.Chromium)]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public async Task Treats_a_check_or_an_uncheck_whose_change_closes_its_own_popup_tab_as_done_where_the_browser_reports_the_change(
        BrowserName browser
    )
    {
        if (!await InstalledAsync(browser))
        {
            return;
        }

        await using var session = await StartSessionAsync(_site, browser: browser);
        await session.Screen.NavigateAsync("/opener");
        (string Label, Func<WindowScreen, Task> Change)[] changes =
        [
            ("check", popup => popup.GetByRole("checkbox", "Done").CheckAsync()),
            ("uncheck", popup => popup.GetByRole("checkbox", "Keep open").UncheckAsync()),
            ("shadow root", popup => popup.GetByRole("checkbox", "Shadow done").CheckAsync()),
            ("label text", popup => popup.GetByText("Done").CheckAsync()),
            ("span in a label", popup => popup.GetByText("Span done").CheckAsync()),
            ("radio", popup => popup.GetByRole("radio", "Radio done").CheckAsync()),
            ("click stopped on its way", popup => popup.GetByRole("checkbox", "Stopped click").CheckAsync()),
        ];
        foreach (var (label, change) in changes)
        {
            var popup = await OpenAsync(session, "Open");
            if (ReportsClose(browser))
            {
                await change(popup);
            }
            else
            {
                Assert.True("ACTION_FAILED" == await FailureCodeAsync(() => change(popup)), label);
            }

            Assert.True(1 == await ScreenCountAsync(session), label);
        }
    }

    [Theory]
    [InlineData(BrowserName.Chromium)]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public async Task Fails_a_check_whose_box_refuses_the_click_or_is_set_back_as_its_popup_tab_closes(
        BrowserName browser
    )
    {
        if (!await InstalledAsync(browser))
        {
            return;
        }

        await using var session = await StartSessionAsync(_site, browser: browser);
        await session.Screen.NavigateAsync("/opener");
        string[] names = ["Refuse", "Refuse now", "Revert", "Revert on window", "Send own change", "Revert later"];
        (string Name, Func<WindowScreen, Locator> Box)[] boxes =
        [
            .. names.Select(name => (name, (Func<WindowScreen, Locator>)(popup => popup.GetByRole("checkbox", name)))),
            ("Accept behind", popup => popup.GetByText("Accept behind")),
        ];
        foreach (var (name, box) in boxes)
        {
            var popup = await OpenAsync(session, "Open");
            Assert.True("ACTION_FAILED" == await FailureCodeAsync(() => box(popup).CheckAsync()), name);
            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (await ScreenCountAsync(session) != 1 && DateTime.UtcNow < deadline)
            {
                await Task.Delay(50);
            }

            Assert.True(1 == await ScreenCountAsync(session), name);
        }
    }

    [Theory]
    [InlineData(BrowserName.Chromium)]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public async Task Fails_a_check_whose_popup_tab_closes_before_its_click_goes_out_while_a_cover_blocks_it_or_it_stays_disabled(
        BrowserName browser
    )
    {
        if (!await InstalledAsync(browser))
        {
            return;
        }

        await using var session = await StartSessionAsync(_site, browser: browser);
        await session.Screen.NavigateAsync("/opener");
        var popup = await OpenAsync(session, "Open covered");
        Assert.Equal(
            "ACTION_FAILED",
            await FailureCodeAsync(() => popup.GetByRole("checkbox", "Covered").CheckAsync())
        );
        Func<WindowScreen, Locator>[] boxes =
        [
            screen => screen.GetByRole("checkbox", "Disabled"),
            screen => screen.GetByText("Disabled"),
        ];
        foreach (var box in boxes)
        {
            var shown = await OpenAsync(session, "Open disabled");
            var error = await FailureAsync(() => box(shown).CheckAsync());
            Assert.Equal("ACTION_FAILED", error.Code);
            Assert.Contains("it is disabled", error.Message, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(BrowserName.Chromium)]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public async Task Treats_a_mouse_click_at_a_point_that_closes_its_own_popup_tab_on_the_click_or_on_the_press_as_done(
        BrowserName browser
    )
    {
        if (!await InstalledAsync(browser))
        {
            return;
        }

        await using var session = await StartSessionAsync(_site, browser: browser);
        await session.Screen.NavigateAsync("/opener");
        foreach (var point in new[] { new ScreenPoint(50, 20), new ScreenPoint(50, 60) })
        {
            var popup = await OpenAsync(session, "Open pointer");
            await popup.TapAtAsync(point);
            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (await ScreenCountAsync(session) != 1 && DateTime.UtcNow < deadline)
            {
                await Task.Delay(50);
            }

            Assert.True(1 == await ScreenCountAsync(session), $"{point.Y}");
        }
    }

    [Theory]
    [InlineData(BrowserName.Chromium)]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public async Task Removes_the_change_listener_a_check_adds_as_soon_as_the_check_fails(BrowserName browser)
    {
        if (!await InstalledAsync(browser))
        {
            return;
        }

        await using var session = await StartSessionAsync(_site, browser: browser);
        await session.Screen.NavigateAsync("/cleanup");

        // The engine listens from the world its scripts run in (an isolated one on Chromium), so the listeners are counted there and
        // published on the document, which the page's own world reads too.
        await PageWorld.PageRunAsync(
            WebEngineAdapter.SurfaceOf(session.WebSession())!.Page(),
            """
            () => {
              const active = new Set();
              const publish = () => { document.documentElement.dataset.listeners = String(active.size); };
              const add = window.addEventListener.bind(window);
              const remove = window.removeEventListener.bind(window);
              window.addEventListener = (type, listener, options) => {
                if (type === 'change') active.add(listener);
                publish();
                return add(type, listener, options);
              };
              window.removeEventListener = (type, listener, options) => {
                if (type === 'change') active.delete(listener);
                publish();
                return remove(type, listener, options);
              };
              publish();
            }
            """
        );
        Assert.Equal(
            "ACTION_FAILED",
            await FailureCodeAsync(() =>
                session
                    .Screen.GetByRole("checkbox", "Turns")
                    .CheckAsync(new ActionOptions { Timeout = TimeSpan.FromSeconds(30) })
            )
        );
        var listeners = await session
            .Screen.Members<WebScreenMembers>()
            .EvaluateAsync<System.Text.Json.JsonElement>(
                "({ during: window.during, after: Number(document.documentElement.dataset.listeners) })"
            );
        Assert.Equal(1, listeners.GetProperty("during").GetInt32());
        Assert.Equal(0, listeners.GetProperty("after").GetInt32());
    }
}
