// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using static E2E.NUnit.Tests.Helpers;

namespace E2E.NUnit.Tests.MovingTarget;

/// <summary><c>test.describe('actions on moving elements')</c> of upstream's <c>apps/testbed/tests/moving-target.e2e.ts</c>.</summary>
public sealed class ActionsOnMovingElementsTests : PlaywrightTest
{
    private static string RecordsWhen(string on) =>
        $"on{on}=\"window.when = document.querySelector('#target').getAnimations().length === 0 ? 'still' : 'moving'\"";

    [Test]
    public async Task Hover_reaches_a_sliding_element_once_it_stops()
    {
        await WebContext.GotoAsync(
            Content(
                $$"""
                <style>#target { position: absolute; left: 100px; top: 100px; width: 100px; height: 40px; transition: left 800ms linear; }</style>
                <div id=target {{RecordsWhen("mouseenter")}}>Slide</div>
                """
            )
        );
        await WebContext.EvaluateAsync<object>(
            """
            () => {
              const target = document.querySelector('#target');
              target.getBoundingClientRect();
              target.style.left = '300px';
              return null;
            }
            """
        );
        await WebContext.Locator("#target").HoverAsync();
        Assert.That(await WebContext.EvaluateAsync<string>("window.when"), Is.EqualTo("still"));
    }

    [Test]
    public async Task Click_waits_for_a_requestAnimationFrame_slide_in_while_an_installed_clock_runs()
    {
        await WebContext.Clock.InstallAsync(
            new BrowserClockInstallOptions { Time = new DateTimeOffset(2024, 2, 2, 8, 0, 0, TimeSpan.Zero) }
        );
        await WebContext.GotoAsync(
            Content(
                """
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
                """
            )
        );
        await WebContext.Locator("#open").TapAsync();
        await WebContext.Locator("#apply").TapAsync();
        Assert.That(await WebContext.EvaluateAsync<double>("window.appliedAt"), Is.EqualTo(0));
    }

    [Test]
    public async Task Check_reaches_a_visually_hidden_checkbox_once_its_sliding_label_stops()
    {
        await WebContext.GotoAsync(
            Content(
                $$"""
                <style>
                  #target { position: absolute; left: 0; top: 0; width: 100px; height: 40px; transition: left 800ms linear; }
                  input { position: absolute; width: 0; height: 0; margin: 0; opacity: 0; }
                </style>
                <input id=box type=checkbox {{RecordsWhen("change")}}>
                <label id=target for=box>Agree</label>
                """
            )
        );
        await WebContext.EvaluateAsync<object>(
            """
            () => {
              const target = document.querySelector('#target');
              target.getBoundingClientRect();
              target.style.left = '200px';
              return null;
            }
            """
        );
        await WebContext.Locator("#box").CheckAsync();
        Assert.That(await WebContext.EvaluateAsync<bool>("document.querySelector('#box').checked"), Is.True);
        Assert.That(await WebContext.EvaluateAsync<string>("window.when"), Is.EqualTo("still"));
    }

    [Test]
    public async Task Tap_fails_saying_the_element_is_still_moving_when_it_never_stops()
    {
        await WebContext.GotoAsync(
            Content(
                """
                <style>
                  @keyframes sway { from { left: 0; } to { left: 200px; } }
                  button { position: absolute; top: 0; width: 100px; height: 40px; animation: sway 500ms linear infinite; }
                </style>
                <button onclick="window.clicks = (window.clicks ?? 0) + 1">Sway</button>
                """
            )
        );
        var error = await Failure(() =>
            WebContext.Locator("button").TapAsync(new ActionOptions { Timeout = TimeSpan.FromSeconds(1) })
        );
        Assert.That(error, Is.InstanceOf<TestException>());
        Assert.That(((TestException)error!).Code, Is.EqualTo("ACTION_FAILED"));
        Assert.That(error.Message, Does.Match("still moving|not stable"));
        Assert.That(await WebContext.EvaluateAsync<bool>("window.clicks === undefined"), Is.True);
    }

    [Test]
    public async Task Click_waits_for_an_offscreen_element_to_stop_moving_before_it_scrolls_to_it()
    {
        await WebContext.GotoAsync(
            Content(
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
                """
            )
        );
        var error = await Failure(() =>
            Screen.GetByRole("button", "Review").TapAsync(new ActionOptions { Timeout = TimeSpan.FromSeconds(1) })
        );
        Assert.That(error, Is.InstanceOf<TestException>());
        Assert.That(((TestException)error!).Code, Is.EqualTo("ACTION_FAILED"));
        // Upstream's CDP engine says "still moving"; Playwright, which the port drives, says "not stable".
        Assert.That(error.Message, Does.Match("still moving|not stable"));
        Assert.That(await WebContext.EvaluateAsync<int>("window.clicks ?? 0"), Is.EqualTo(0));
        Assert.That(await WebContext.EvaluateAsync<double>("document.querySelector('#pane').scrollTop"), Is.EqualTo(0));
    }
}
