// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using static E2E.Tests.CheckActions.CheckPage;

namespace E2E.Tests.MovingTarget;

/// <summary><c>describe('actions on moving elements')</c> of upstream's testbed <c>moving-target.e2e.ts</c>.</summary>
[Collection(BrowserCollection.Name)]
public sealed class ActionsOnMovingElementsTests
{
    private static string RecordsWhen(string @event) =>
        $"on{@event}=\"window.when = document.querySelector('#target').getAnimations().length === 0 ? 'still' : 'moving'\"";

    [Fact]
    public async Task Hover_reaches_a_sliding_element_once_it_stops()
    {
        await RunWithScreenAsync(
            $$"""
            <style>#target { position: absolute; left: 100px; top: 100px; width: 100px; height: 40px; transition: left 800ms linear; }</style>
            <div id=target {{RecordsWhen("mouseenter")}}>Slide</div>
            """,
            async session =>
            {
                await session
                    .Web()
                    .EvaluateAsync<object>(
                        """
                        () => {
                          const target = document.querySelector('#target');
                          target.getBoundingClientRect();
                          target.style.left = '300px';
                        }
                        """
                    );
                await session.Web().Locator("#target").HoverAsync();
                Assert.Equal("still", await session.Web().EvaluateAsync<string>("window.when"));
            }
        );
    }

    [Fact]
    public async Task Click_waits_for_a_requestAnimationFrame_slide_in_while_an_installed_clock_runs()
    {
        using var site = await TinySite.StartAsync(
            """
            <!DOCTYPE html><html><body>
            <button id=open>Open</button>
            <div id=drawer style="position: fixed; top: 100px; left: -300px; width: 300px; height: 200px"><button id=apply style="margin: 20px">Apply</button></div>
            <script>
              const drawer = document.querySelector('#drawer');
              document.querySelector('#open').onclick = () => {
                const start = performance.now();
                const step = () => {
                  const progress = Math.min(1, (performance.now() - start) / 600);
                  drawer.style.left = -300 + 300 * progress + 'px';
                  if (progress < 1) requestAnimationFrame(step);
                };
                requestAnimationFrame(step);
              };
              document.querySelector('#apply').onclick = () => { window.appliedAt = drawer.getBoundingClientRect().left; };
            </script>
            </body></html>
            """
        );
        await RunWithScreenAsync(string.Empty, async session =>
        {
            await session
                .Web()
                .Clock.InstallAsync(
                    new BrowserClockInstallOptions
                    {
                        Time = DateTimeOffset.Parse(
                            "2024-02-02T08:00:00Z",
                            System.Globalization.CultureInfo.InvariantCulture
                        ),
                    }
                );
            await session.Web().GotoAsync(site.Url);
            await session.Web().Locator("#open").ClickAsync();
            await session.Web().Locator("#apply").ClickAsync();
            Assert.Equal(0, await session.Web().EvaluateAsync<double>("window.appliedAt"));
        });
    }

    [Fact]
    public async Task Check_reaches_a_visually_hidden_checkbox_once_its_sliding_label_stops()
    {
        await RunWithScreenAsync(
            $$"""
            <style>
              #target { position: absolute; left: 0; top: 0; width: 100px; height: 40px; transition: left 800ms linear; }
              input { position: absolute; width: 0; height: 0; margin: 0; opacity: 0; }
            </style>
            <input id=box type=checkbox {{RecordsWhen("change")}}>
            <label id=target for=box>Agree</label>
            """,
            async session =>
            {
                await session
                    .Web()
                    .EvaluateAsync<object>(
                        """
                        () => {
                          const target = document.querySelector('#target');
                          target.getBoundingClientRect();
                          target.style.left = '200px';
                        }
                        """
                    );
                await session.Web().Locator("#box").CheckAsync();
                Assert.True(await session.Web().EvaluateAsync<bool>("document.querySelector(\"#box\").checked"));
                Assert.Equal("still", await session.Web().EvaluateAsync<string>("window.when"));
            }
        );
    }

    [Fact]
    public async Task Tap_fails_saying_the_element_is_still_moving_when_it_never_stops()
    {
        await RunWithScreenAsync(
            """
            <style>
              @keyframes sway { from { left: 0; } to { left: 200px; } }
              button { position: absolute; top: 0; width: 100px; height: 40px; animation: sway 500ms linear infinite; }
            </style>
            <button onclick="window.clicks = (window.clicks ?? 0) + 1">Sway</button>
            """,
            async session =>
            {
                var error = await Assert.ThrowsAsync<TestException>(() =>
                    session.Web().Locator("button").TapAsync(new ActionOptions { Timeout = TimeSpan.FromSeconds(1) })
                );
                Assert.Equal("ACTION_FAILED", error.Code);
                Assert.Matches("still moving|not stable", error.Message);
                Assert.True(await session.Web().EvaluateAsync<bool>("window.clicks === undefined"));
            }
        );
    }

    // Partial: upstream's message says "still moving". Playwright, which clicks here, says the element is not stable.
    [Fact]
    public async Task Partial_Click_waits_for_an_offscreen_element_to_stop_moving_before_it_scrolls_to_it()
    {
        await RunWithScreenAsync(
            """
            <style>
              #pane { width: 300px; height: 200px; overflow: auto; }
              #spacer { height: 400px; }
              .nudge { animation: nudge 180ms linear infinite alternate; }
              @keyframes nudge { to { transform: translateX(30px); } }
            </style>
            <div id=pane><div id=spacer></div><button class=nudge onclick="window.clicks = (window.clicks ?? 0) + 1">Review</button></div>
            <script>
              const button = document.querySelector('button');
              new IntersectionObserver(([entry]) => { if (entry.isIntersecting) button.classList.remove('nudge'); }, { root: document.querySelector('#pane') }).observe(button);
            </script>
            """,
            async session =>
            {
                var error = await Assert.ThrowsAsync<TestException>(() =>
                    session
                        .Screen.GetByRole("button", "Review")
                        .ClickAsync(new ActionOptions { Timeout = TimeSpan.FromSeconds(1) })
                );
                Assert.Equal("ACTION_FAILED", error.Code);
                Assert.Matches("still moving|not stable", error.Message);
                var state = await session
                    .Web()
                    .EvaluateAsync<int[]>("[window.clicks ?? 0, document.querySelector(\"#pane\").scrollTop]");
                Assert.Equal([0, 0], state!);
            }
        );
    }
}
