// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E;
using E2E.Engine;
using static E2E.NUnit.Tests.Helpers;

namespace E2E.NUnit.Tests.Pointer;

/// <summary>
/// The tests of upstream's <c>apps/testbed/tests/pointer.e2e.ts</c> that sit outside a <c>describe</c>: a tap and a double tap at a viewport point (in pixels or percentages), a tap at a
/// position of a node, and a swipe along a path, against the playground's <c>/pointer</c> pad and <c>/board</c>.
/// </summary>
public sealed class PointerTests : E2ETest
{
    private static readonly E2EConfig FixtureConfig = E2EConfig.Parse(
        """{ "cache": { "mode": "off" } }""",
        AppContext.BaseDirectory,
        _ => null
    );

    protected override E2EConfig Config => FixtureConfig;

    protected override string? BaseUrl => E2E.Playground.Testbed.Url;

    [Test]
    public async Task Screen_tapAt_taps_a_viewport_point_with_no_node_behind_it()
    {
        await Screen.NavigateAsync("/pointer");

        var box = await BoxOf(Screen.GetByRole("image", "Pointer pad"));
        await Screen.TapAtAsync(new Point(box.X + 40, box.Y + 30));

        await Expect.That(Screen.GetByLabel("Pad state")).ToHaveTextAsync($"tapped at {MouseOffset(box, 40, 30)}");
    }

    [Test]
    public async Task Locator_tap_position_taps_at_an_offset_of_the_node()
    {
        await Screen.NavigateAsync("/pointer");
        var pad = Screen.GetByRole("image", "Pointer pad");
        var box = await BoxOf(pad);

        await pad.TapAsync(new TapOptions { Position = new Point(300, 10) });
        await Expect.That(Screen.GetByLabel("Pad state")).ToHaveTextAsync($"tapped at {MouseOffset(box, 300, 10)}");

        await pad.ClickAsync(new TapOptions { Position = new Point(0, 0) });
        await Expect
            .That(Screen.GetByLabel("Pad state"))
            .ToHaveTextAsync(new Regex($"^tapped at (0,0|{MouseOffset(box, 0, 0)})$"));
    }

    [Test]
    public async Task A_position_tap_on_a_node_the_engine_cannot_bring_into_view_fails_as_the_engine_reports()
    {
        await Screen.NavigateAsync("/pointer");

        var started = System.Diagnostics.Stopwatch.StartNew();
        var error = await Failure(() =>
            Screen
                .GetByLabel("Hidden pad")
                .TapAsync(new TapOptions { Position = new Point(1, 1), Timeout = TimeSpan.FromSeconds(1) })
        );

        Assert.That(error, Is.InstanceOf<E2EException>());
        Assert.That(((E2EException)error!).Code, Is.EqualTo("ACTION_FAILED"));
        // The call's timeout reaches the engine as the action's timeout: it fails about a second in, not after the engine's own action timeout.
        Assert.That(started.Elapsed, Is.LessThan(TimeSpan.FromSeconds(15)));
    }

    [Test]
    public async Task Screen_swipe_from_to_moves_the_pointer_along_the_path()
    {
        await Screen.NavigateAsync("/pointer");

        var box = await BoxOf(Screen.GetByRole("image", "Pointer pad"));
        await Screen.SwipeAsync(
            new SwipePathOptions { From = new Point(box.X + 10, box.Y + 20), To = new Point(box.X + 250, box.Y + 20) }
        );

        await Expect.That(Screen.GetByLabel("Pad state")).ToHaveTextAsync("swiped from 10,20 to 250,20");
    }

    [Test]
    public async Task Screen_tapAt_and_screen_swipe_take_percentages_of_the_viewport()
    {
        await WebContext.SetViewportAsync(1000, 800);
        await Screen.NavigateAsync("/pointer");
        var box = await BoxOf(Screen.GetByRole("image", "Pointer pad"));
        string OnPad(double x, double y) =>
            $"{Math.Round(x - box.X, MidpointRounding.AwayFromZero)},{Math.Round(y - box.Y, MidpointRounding.AwayFromZero)}";

        await Screen.TapAtAsync(new ScreenPoint("10%", "25%"));
        await Expect.That(Screen.GetByLabel("Pad state")).ToHaveTextAsync($"tapped at {OnPad(100, 200)}");

        await Screen.SwipeAsync(
            new SwipePathOptions { From = new ScreenPoint("10%", "25%"), To = new ScreenPoint("30%", 200) }
        );
        await Expect
            .That(Screen.GetByLabel("Pad state"))
            .ToHaveTextAsync($"swiped from {OnPad(100, 200)} to {OnPad(300, 200)}");
    }

    [Test]
    public async Task A_path_swipe_drags_and_drops_on_the_board()
    {
        await Screen.NavigateAsync("/board");

        var card = CenterOf(await BoxOf(Screen.GetByText("Design review", exact: true)));
        var done = CenterOf(await BoxOf(Screen.GetByLabel("Done column")));
        await Screen.SwipeAsync(new SwipePathOptions { From = card, To = done });

        await Expect.That(Screen.GetByLabel("Board state")).ToHaveTextAsync("Design review is done");
    }

    [Test]
    public async Task Screen_doubleTapAt_edits_a_label_beneath_a_sibling_SVG()
    {
        await Screen.NavigateAsync("/pointer");
        var label = Screen.GetByRole("textbox", "Edit label");
        var point = CenterOf(await BoxOf(label));
        var hit = await WebContext.EvaluateAsync<Dictionary<string, string?>>(
            """
            ({ x, y }) => {
              const node = document.querySelector('#diagram-node');
              node.dataset.events = '';
              for (const type of ['mousedown', 'mouseup', 'click', 'dblclick']) {
                node.addEventListener(type, (event) => {
                  node.dataset.events += `${event.type}|${event.isTrusted}|${event.button}|${event.detail}|${event.clientX},${event.clientY};`;
                });
              }
              const target = document.elementFromPoint(x, y);
              return { tag: target?.localName ?? null, node: target?.closest('#diagram-node')?.id ?? null };
            }
            """,
            new { x = point.X, y = point.Y }
        );
        Assert.That(hit, Is.EqualTo(new Dictionary<string, string?> { ["tag"] = "path", ["node"] = "diagram-node" }));

        await Screen.DoubleTapAtAsync(point);

        var events = await WebContext.EvaluateAsync<string>(
            "() => document.querySelector('#diagram-node').dataset.events ?? ''"
        );
        var at = $"{Math.Floor(point.X)},{Math.Floor(point.Y)}";
        Assert.That(
            events,
            Is.EqualTo(
                $"mousedown|true|0|1|{at};mouseup|true|0|1|{at};click|true|0|1|{at};"
                    + $"mousedown|true|0|2|{at};mouseup|true|0|2|{at};click|true|0|2|{at};dblclick|true|0|2|{at};"
            )
        );
        await label.FillAsync("Renamed");
        await Expect.That(label).ToHaveValueAsync("Renamed");
    }
}
