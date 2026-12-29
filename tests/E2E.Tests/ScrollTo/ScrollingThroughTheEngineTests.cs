// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using Microsoft.Playwright;

namespace E2E.Tests.ScrollTo;

/// <summary>
/// Upstream's <c>describe('scrolling through the engine')</c> (<c>packages/web/tests/integration/scroll-to.test.ts</c>): the reason an endless feed
/// ran out of budget survives the engine's classification, on the screen and the locator form. The screen form is the port's
/// <see cref="IEngineSession.ScrollToAsync(ScrollEdge, OperationContext, CancellationToken)"/>, which stands for upstream's
/// <c>perform(root.ref, scrollTo)</c>: the port's engine has no node for the observation root.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class ScrollingThroughTheEngineTests
{
    private static readonly string Endless = $$"""
        <!doctype html><div data-testid="feed">{{ScrollToPage.Rows}}</div>
        <script>addEventListener('scroll', () => document.body.insertAdjacentHTML('beforeend', '<p style="height: 400px">More</p>'));</script>
        """;

    /// <summary>A fresh engine session on a page holding <paramref name="html"/> (upstream's <c>testPage(handle)</c> and <c>shown.setContent</c>).</summary>
    private static async Task OnPageAsync(string html, Func<IEngineSession, IPage, Task> body)
    {
        using var site = await TinySite.StartAsync(Endless);
        await using var session = await new WebEngineAdapter(headless: true).StartAsync(
            new EngineStartOptions(),
            CancellationToken.None
        );
        await session.OpenAsync(site.Url, CancellationToken.None);
        var page = WebEngineAdapter.SurfaceOf(session)!.Page();
        await page.SetContentAsync(html);
        await body(session, page);
    }

    /// <summary>Upstream's <c>operation()</c> of this describe: the action timeout its <c>perform</c> calls share.</summary>
    private static OperationContext Operation() => OperationContext.Test with { Timeout = TimeSpan.FromSeconds(1) };

    [Fact]
    public Task Pages_without_measuring_non_clipping_wrappers_on_every_swipe() =>
        OnPageAsync(
            $$"""
            <!doctype html><main><div id="list" style="height:320px;overflow:auto">{{ScrollToPage.Rows}}</div></main>
            <script>
              const list = document.getElementById('list');
              list.onscroll = () => requestAnimationFrame(() => {
                list.dataset.first = list.children[Math.floor(list.scrollTop / 40)].textContent;
              });
            </script>
            """,
            async (session, page) =>
            {
                var list = Assert.Single(
                    await session.LocateAsync(
                        WebLocators.SelectorNode("#list"),
                        TimeSpan.FromSeconds(10),
                        CancellationToken.None
                    )
                );
                await page.EvaluateAsync(
                    """
                    () => {
                      const wrapper = document.querySelector('main');
                      const read = wrapper.getBoundingClientRect.bind(wrapper);
                      wrapper.getBoundingClientRect = () => { wrapper.dataset.measured = 'yes'; return read(); };
                    }
                    """
                );

                foreach (var row in new[] { "Row 7", "Row 13", "Row 19" })
                {
                    await session.PerformAsync(
                        list,
                        new LocatorAction.Swipe(ScrollDirection.Down, 0.75, TimeSpan.FromMilliseconds(400)),
                        Operation(),
                        CancellationToken.None
                    );
                    Assert.Equal(
                        row,
                        await page.EvaluateAsync<string>("() => document.getElementById('list').dataset.first")
                    );
                }

                Assert.Equal(
                    "no",
                    await page.EvaluateAsync<string>("() => document.querySelector('main').dataset.measured ?? 'no'")
                );
            }
        );

    [Fact]
    public Task Still_scrolls_an_absolute_list_into_view_through_a_scaled_clipping_ancestor() =>
        OnPageAsync(
            $$"""
            <!doctype html><div id="outer" style="height:280px;overflow:hidden;transform:scale(.8);transform-origin:top left">
              <main style="position:relative;height:540px">
                <div id="list" style="position:absolute;top:300px;left:0;right:0;height:240px;overflow:auto">{{ScrollToPage.Rows}}</div>
              </main>
              </div>
            """,
            async (session, page) =>
            {
                var list = Assert.Single(
                    await session.LocateAsync(
                        WebLocators.SelectorNode("#list"),
                        TimeSpan.FromSeconds(10),
                        CancellationToken.None
                    )
                );
                Assert.Equal(
                    0,
                    (await session.ViewportIntersectionAsync(list, Operation(), CancellationToken.None)).Ratio
                );
                await session.PerformAsync(
                    list,
                    new LocatorAction.Swipe(ScrollDirection.Down, 0.75, TimeSpan.FromMilliseconds(400)),
                    Operation(),
                    CancellationToken.None
                );
                Assert.Equal(260, await page.EvaluateAsync<double>("() => document.getElementById('outer').scrollTop"));
                Assert.Equal(144, await page.EvaluateAsync<double>("() => document.getElementById('list').scrollTop"));
            }
        );

    [Fact]
    public Task Swipes_a_list_through_its_gutter_not_a_pane_inside_it_that_covers_its_centre_and_keeps_its_own_scroll() =>
        OnPageAsync(
            """
            <!doctype html><div id="list" style="position:relative;width:400px;height:200px;overflow:auto">
              <aside id="pane" style="position:absolute;top:8px;left:8px;right:8px;height:184px;overflow:auto;overscroll-behavior:contain"><div style="height:500px">Notes</div></aside>
              <div style="height:950px"></div>
            </div>
            """,
            async (session, page) =>
            {
                var list = Assert.Single(
                    await session.LocateAsync(
                        WebLocators.SelectorNode("#list"),
                        TimeSpan.FromSeconds(10),
                        CancellationToken.None
                    )
                );
                await session.PerformAsync(
                    list,
                    new LocatorAction.Swipe(ScrollDirection.Down, 0.5, TimeSpan.FromMilliseconds(400)),
                    Operation(),
                    CancellationToken.None
                );
                await Expect
                    .Poll(
                        async () =>
                            await page.EvaluateAsync<string>(
                                "() => JSON.stringify([document.getElementById('list').scrollTop, document.getElementById('pane').scrollTop])"
                            ),
                        new PollOptions { Timeout = TimeSpan.FromSeconds(5) }
                    )
                    .ToBeAsync("[100,0]");
            }
        );

    [Theory]
    [InlineData("visible clip")]
    [InlineData("clip")]
    public Task Keeps_the_pane_above_still_for_a_list_clipped_only_across_x(string overflow) =>
        OnPageAsync(
            $$"""
            <!doctype html><div id="outer" style="height:480px;overflow:auto">
              <div style="height:170px"></div>
              <div style="width:200px;height:240px;border:12px solid;overflow:{{overflow}}">
                <div id="list" style="width:260px;height:240px;overflow:auto">{{ScrollToPage.Rows}}</div>
              </div>
              <div style="height:400px"></div>
            </div>
            """,
            async (session, page) =>
            {
                var list = Assert.Single(
                    await session.LocateAsync(
                        WebLocators.SelectorNode("#list"),
                        TimeSpan.FromSeconds(10),
                        CancellationToken.None
                    )
                );
                await session.PerformAsync(
                    list,
                    new LocatorAction.Swipe(ScrollDirection.Down, 0.75, TimeSpan.FromMilliseconds(400)),
                    Operation(),
                    CancellationToken.None
                );
                Assert.Equal(0, await page.EvaluateAsync<double>("() => document.getElementById('outer').scrollTop"));
                Assert.Equal(180, await page.EvaluateAsync<double>("() => document.getElementById('list').scrollTop"));
            }
        );

    [Theory]
    [InlineData("clip visible")]
    [InlineData("clip")]
    public Task Keeps_the_pane_above_still_for_a_list_the_wrapper_clips_down_x(string overflow) =>
        OnPageAsync(
            $$"""
            <!doctype html><div id="outer" style="height:480px;overflow:auto">
              <div style="height:170px"></div>
              <div style="width:240px;height:200px;border:12px solid;overflow:{{overflow}}">
                <div id="list" style="width:240px;height:260px;overflow:auto">{{ScrollToPage.Rows}}</div>
              </div>
              <div style="height:400px"></div>
            </div>
            """,
            async (session, page) =>
            {
                var list = Assert.Single(
                    await session.LocateAsync(
                        WebLocators.SelectorNode("#list"),
                        TimeSpan.FromSeconds(10),
                        CancellationToken.None
                    )
                );
                await session.PerformAsync(
                    list,
                    new LocatorAction.Swipe(ScrollDirection.Down, 0.75, TimeSpan.FromMilliseconds(400)),
                    Operation(),
                    CancellationToken.None
                );
                Assert.Equal(0, await page.EvaluateAsync<double>("() => document.getElementById('outer').scrollTop"));
                Assert.Equal(195, await page.EvaluateAsync<double>("() => document.getElementById('list').scrollTop"));
            }
        );

    [Theory]
    [InlineData("screen")]
    [InlineData("locator")]
    public async Task Keeps_the_reason_an_endless_feed_ran_out_of_budget_on_the_x_form(string form)
    {
        using var site = await TinySite.StartAsync(Endless);
        await using var session = await new WebEngineAdapter(headless: true).StartAsync(
            new EngineStartOptions(),
            CancellationToken.None
        );
        await session.OpenAsync(site.Url, CancellationToken.None);
        var operation = OperationContext.Test with { Timeout = TimeSpan.FromSeconds(1) };
        var observation = await session.ObserveAsync(CancellationToken.None);

        var failure = await Assert.ThrowsAsync<EngineException>(async () =>
        {
            if (form == "screen")
            {
                await session.ScrollToAsync(ScrollEdge.Bottom, operation, CancellationToken.None);
                return;
            }

            var feed = Assert.Single(
                await session.LocateAsync(
                    LocatorExpression.For("testid", "feed", new TextMatchOptions(), "testId"),
                    TimeSpan.FromSeconds(10),
                    CancellationToken.None
                )
            );
            await session.PerformAsync(
                feed,
                new LocatorAction.ScrollTo(ScrollEdge.Bottom),
                operation,
                CancellationToken.None
            );
        });

        Assert.NotEmpty(observation.Roots);
        Assert.Equal(EngineErrorCodes.OperationTimeout, failure.Code);
        Assert.Contains("more content kept loading at the bottom edge", failure.Message);
    }
}
