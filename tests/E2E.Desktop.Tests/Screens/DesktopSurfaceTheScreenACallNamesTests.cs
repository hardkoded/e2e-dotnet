// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Desktop;
using E2E.Engine;

namespace E2E.Desktop.Tests.Screens;

/// <summary>Ported from <c>describe('DesktopSurface: the screen a call names')</c> in upstream's <c>packages/desktop/tests/unit/screens.test.ts</c>.</summary>
public sealed class DesktopSurfaceTheScreenACallNamesTests : ScreensTestBase
{
    private static readonly E2E.Engine.NodeRef Root = new(DesktopNodes.RootId, "");

    [Fact]
    public async Task Keeps_reading_the_first_window_as_FIRST_SCREEN_after_a_test_made_another_one_active()
    {
        var (surface, fake, _, _) = await LaunchedApp([Main, Panel]);
        await surface.ActivateWindowAsync("102", OperationOn());
        await surface.ObserveAsync(OperationOn(OperationContext.FirstScreen), null);
        Assert.Equal("101", ReadOf(fake));
        await surface.LocateAsync(TestId("sign-in"), OperationOn(OperationContext.FirstScreen));
        Assert.Equal("101", ReadOf(fake));
        // A call that names no screen still goes to the active window.
        await surface.ObserveAsync(OperationOn(), null);
        Assert.Equal("102", ReadOf(fake));
    }

    [Fact]
    public async Task Reads_and_acts_on_a_named_background_window_through_accessibility_without_making_it_active_or_bringing_it_forward()
    {
        var (surface, fake, _, _) = await LaunchedApp([Main, Panel]);
        var username = (await surface.LocateAsync(TestId("username"), OperationOn("102")))[0];
        var remember = (await surface.LocateAsync(TestId("remember"), OperationOn("102")))[0];
        Assert.Equal("102", ReadOf(fake));
        await surface.PerformAsync(username.Ref.Id, new LocatorAction.Tap(), OperationOn("102"));
        await surface.PerformAsync(username.Ref.Id, new LocatorAction.Fill("ada", false), OperationOn("102"));
        await surface.PerformAsync(remember.Ref.Id, new LocatorAction.Check(), OperationOn("102"));
        Assert.Equal(["click", "setValue", "check"], InputsOf(fake));
        Assert.Equal("101", await ActiveOf(surface));
        await surface.ObserveAsync(OperationOn(), null);
        Assert.Equal("101", ReadOf(fake));
    }

    [Fact]
    public async Task Sends_a_root_action_to_the_named_window()
    {
        var (surface, fake, _, _) = await LaunchedApp([Main, Panel]);
        await surface.ObserveAsync(OperationOn(), null);
        await surface.PerformAsync(Root.Id, new LocatorAction.ScrollIntoView(), OperationOn("102"));
        Assert.Equal("102", ReadOf(fake));
        // The form has nothing that scrolls: the swipe still read the window it was sent to.
        await surface.ObserveAsync(OperationOn(), null);
        await Rejects(
            surface.PerformAsync(
                Root.Id,
                new LocatorAction.Swipe(ScrollDirection.Down, 0.5, TimeSpan.FromMilliseconds(400)),
                OperationOn("102")
            ),
            "NOT_ACTIONABLE",
            "nothing that scrolls"
        );
        Assert.Equal("102", ReadOf(fake));
    }

    [Fact]
    public async Task Measures_a_point_in_the_named_window_whichever_window_a_call_with_no_screen_read_last()
    {
        var (surface, fake, _, _) = await LaunchedApp([Main, Panel], physicalInput: true);
        await surface.ObserveAsync(OperationOn(), null);
        await surface.PerformAtAsync(new Point(10, 20), new PointerAction.Tap(), OperationOn("102"));
        Assert.Equal("102", fake.Of("focusWindow").Last().Args[1]);
        Assert.Equal(new object?[] { 610.0, 120.0, "tap" }, fake.Of("pointer").Last().Args);
        Assert.Equal("102", fake.PointerOptions.Last().Target!.WindowId);
    }

    [Fact]
    public async Task Refuses_a_point_in_a_named_window_once_a_sheet_opened_over_it_since_that_window_was_read()
    {
        var (surface, fake, app, _) = await LaunchedApp([Main, Panel], physicalInput: true);
        await surface.ObserveAsync(OperationOn("102"), null);
        // Another window's read in between does not stand in for this one's.
        await surface.ObserveAsync(OperationOn(), null);
        app.Open = [Main, With(Panel, ("sheet_focused", true), ("sheet_id", "sheet-1"))];
        await Rejects(
            surface.PerformAtAsync(new Point(10, 20), new PointerAction.Tap(), OperationOn("102")),
            "NOT_ACTIONABLE",
            "a sheet opened over the window"
        );
        Assert.Empty(fake.Of("pointer"));
    }

    [Fact]
    public async Task Captures_the_named_window_in_a_screenshot_and_fails_for_one_that_closed()
    {
        var (surface, fake, app, scenario) = await LaunchedApp([Main, Panel]);
        Answer Form(string windowId) =>
            Replaced(Replaced(SnapshotAnswer("macos/sign-in-form"), "w-8321", windowId), "\"secure\"", "\"required\"");
        var (width, height) = TreeSize(Form("102"));
        fake.Rescript(
            new Scenario(scenario)
            {
                ["snapshot"] = [Scripted.From((_, args) => Form(((SnapshotRequest)args[0]!).WindowId))],
                ["screenshot"] = [Capture(width, height)],
            }
        );
        Open(surface);
        await surface.ScreenshotAsync(OperationOn("102"));
        Assert.Equal(["102"], fake.Of("screenshot").Select(call => ((ScreenshotRequest)call.Args[0]!).WindowId));
        app.Open = [Main];
        await Rejects(surface.ScreenshotAsync(OperationOn("102")), "ACTION_FAILED");
        Assert.Single(fake.Of("screenshot"));
    }

    [Fact]
    public async Task Refuses_a_node_read_in_one_window_when_the_call_names_another()
    {
        var (surface, fake, _, _) = await LaunchedApp([Main, Panel]);
        var inMain = (await surface.LocateAsync(TestId("sign-in"), OperationOn(OperationContext.FirstScreen)))[0];
        await Rejects(
            surface.PerformAsync(inMain.Ref.Id, new LocatorAction.Tap(), OperationOn("102")),
            "NODE_STALE",
            "another window than the one the call names",
            retryable: true
        );
        Assert.Empty(InputsOf(fake));
        await surface.PerformAsync(inMain.Ref.Id, new LocatorAction.Tap(), OperationOn(OperationContext.FirstScreen));
        Assert.Equal(["click"], InputsOf(fake));
    }

    [Fact]
    public async Task Fails_a_call_that_names_a_closed_window_and_never_reads_another_window_or_an_empty_screen_in_its_place()
    {
        var (surface, fake, app, _) = await LaunchedApp([Main, Panel]);
        var inPanel = (await surface.LocateAsync(TestId("sign-in"), OperationOn("102")))[0];
        app.Open = [Main];
        var snapshots = fake.Of("snapshot").Count;
        await Rejects(surface.ObserveAsync(OperationOn("102"), null), "ACTION_FAILED", Closed);
        await Rejects(surface.LocateAsync(TestId("nowhere"), OperationOn("102")), "ACTION_FAILED", Closed);
        await Rejects(
            surface.PerformAsync(inPanel.Ref.Id, new LocatorAction.Tap(), OperationOn("102")),
            "ACTION_FAILED",
            Closed
        );
        await Rejects(
            surface.PerformAsync(
                Root.Id,
                new LocatorAction.Swipe(ScrollDirection.Down, 0.5, TimeSpan.FromMilliseconds(400)),
                OperationOn("102")
            ),
            "ACTION_FAILED",
            Closed
        );
        await Rejects(surface.PressKeyAsync("Enter", OperationOn("102")), "ACTION_FAILED", Closed);
        await Rejects(surface.TypeTextAsync("ada", false, OperationOn("102")), "ACTION_FAILED", Closed);
        Assert.Equal(snapshots, fake.Of("snapshot").Count);
        Assert.Empty(InputsOf(fake));
    }

    [Fact]
    public async Task Keeps_the_first_window_closed_while_another_is_open_and_names_the_next_one_once_the_app_had_none()
    {
        var (surface, fake, app, _) = await LaunchedApp([Main, Panel]);
        app.Open = [Panel];
        await Rejects(
            surface.ObserveAsync(OperationOn(OperationContext.FirstScreen), null),
            "ACTION_FAILED",
            FirstClosed
        );
        await Rejects(
            surface.LocateAsync(TestId("nowhere"), OperationOn(OperationContext.FirstScreen)),
            "ACTION_FAILED",
            FirstClosed
        );
        Assert.Equal([("102", false)], await FirstFlags(surface));
        // A call that names no screen follows the windows that are left, as before.
        await surface.ObserveAsync(OperationOn(), null);
        Assert.Equal("102", ReadOf(fake));
        app.Open = [];
        Assert.Empty(await surface.LocateAsync(TestId("nowhere"), OperationOn(OperationContext.FirstScreen)));
        app.Open = [Win("103", "Again"), Win("104", "Later")];
        await surface.ObserveAsync(OperationOn(OperationContext.FirstScreen), null);
        Assert.Equal("103", ReadOf(fake));
        Assert.Equal([("103", true), ("104", false)], await FirstFlags(surface));
    }

    [Fact]
    public async Task Does_not_take_a_locked_screen_which_lists_no_window_for_the_first_window_closing()
    {
        var (surface, fake, app, _) = await LaunchedApp([Main, Panel]);
        app.Open = [];
        fake.Locked = true;
        await Rejects(
            surface.ObserveAsync(OperationOn(OperationContext.FirstScreen), null),
            "ENGINE_FAILURE",
            "screen is locked",
            retryable: false
        );
        fake.Locked = false;
        app.Open = [Panel, Main];
        await surface.ObserveAsync(OperationOn(OperationContext.FirstScreen), null);
        Assert.Equal("101", ReadOf(fake));
    }

    [Fact]
    public async Task Names_the_first_window_of_the_new_launch_as_FIRST_SCREEN_after_a_relaunch_which_a_named_screen_never_redirects()
    {
        var (surface, fake, app, _) = await LaunchedApp([Main, Panel]);
        app.Open = [Panel];
        await Rejects(surface.ObserveAsync(OperationOn(OperationContext.FirstScreen), null), "ACTION_FAILED");
        app.Open = [Win("201", "Tools"), Win("202", "Main", focused: true)];
        // `app.open()` from the test's `app` carries the first screen, which a launch does not read by.
        await surface.OpenAppAsync(OperationOn(OperationContext.FirstScreen), restart: true);
        await surface.ObserveAsync(OperationOn(OperationContext.FirstScreen), null);
        Assert.Equal("202", ReadOf(fake));
        Assert.Equal([("202", true), ("201", false)], await FirstFlags(surface));
    }

    [Fact]
    public async Task Takes_the_window_the_launch_read_for_the_first_one_not_a_splash_window_that_closed_while_the_app_opened()
    {
        var (app, scenario) = ScriptedAppOf([Win("1", "Splash", focused: true)]);
        var fake = NewFake(
            new Scenario(scenario)
            {
                ["snapshot"] =
                [
                    Scripted.From(
                        (inner, args) =>
                        {
                            var windowId = ((SnapshotRequest)args[0]!).WindowId;
                            if (windowId != "1")
                            {
                                return scenario["snapshot"][0].Resolve(inner, args);
                            }

                            app.Open = [Win("2", "Main", focused: true)];
                            return Failure("WINDOW_NOT_FOUND", "not_delivered");
                        }
                    ),
                ],
            }
        );
        var (surface, _, _) = await Launched(fake, new LaunchOptions { Observe = false });
        var screens = await surface.ScreensAsync(OperationOn());
        Assert.Equal([new EngineScreen("2", "Main", true, true)], screens);
        await surface.ObserveAsync(OperationOn(OperationContext.FirstScreen), null);
        Assert.Equal("2", ReadOf(fake));
    }
}
