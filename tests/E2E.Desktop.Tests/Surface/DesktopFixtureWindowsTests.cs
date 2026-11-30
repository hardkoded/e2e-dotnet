// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Desktop;
using E2E.Engine;

namespace E2E.Desktop.Tests.Surface;

/// <summary>Ported from <c>describe('desktop fixture: windows')</c> in upstream's <c>packages/desktop/tests/unit/surface.test.ts</c>.</summary>
public sealed class DesktopFixtureWindowsTests : SurfaceTestBase
{
    private static readonly object Mine = new
    {
        id = "w-mine",
        title = "Sign In",
        is_focused = true,
    };

    private static readonly object Panel = new { id = "w-panel", title = "Controls" };

    [Fact]
    public async Task Hands_out_one_handle_per_window_which_reads_its_title_and_whether_it_is_active_or_closed()
    {
        var (surface, _, _) = await Launched(new Scenario { ["listWindows"] = [Windows(_ => [Mine, Panel])] });
        var desktop = FixtureOf(surface);
        var windows = await desktop.WindowsAsync();
        var (first, second) = (windows[0], windows[1]);
        Assert.Equal(
            ["Sign In", "True", "Controls", "False"],
            [
                await first.TitleAsync(),
                (await first.IsActiveAsync()).ToString(),
                await second.TitleAsync(),
                (await second.IsActiveAsync()).ToString(),
            ]
        );
        Assert.Same(second, (await desktop.WindowsAsync())[1]);
        await second.ActivateAsync();
        var states = new[] { await first.IsActiveAsync(), await second.IsActiveAsync(), await second.IsClosedAsync() };
        Assert.Equal([false, true, false], states);
    }

    [Fact]
    public async Task Reads_a_closed_window_as_closed_and_not_active_and_refuses_its_title_and_activate()
    {
        var both = Windows(_ => [Mine, Panel]);
        var (surface, _, _) = await Launched(
            new Scenario { ["listWindows"] = [both, both, both, Windows(_ => [Mine])] }
        );
        var closed = (await FixtureOf(surface).WindowsAsync())[1];
        var states = new[] { await closed.IsClosedAsync(), await closed.IsActiveAsync() };
        Assert.Equal([true, false], states);
        await Rejects(closed.TitleAsync(), "ACTION_FAILED", "has closed");
        await Rejects(closed.ActivateAsync(), "NOT_ACTIONABLE", "has closed");
    }

    [Fact]
    public async Task Closes_a_window_through_its_handle_and_leaves_one_that_already_closed_alone()
    {
        var (surface, fake, _) = await Launched(
            new Scenario
            {
                ["listWindows"] = [Windows(_ => [Mine, Panel])],
                ["closeWindow"] = [Ok(new { }), Failure("WINDOW_NOT_FOUND", "not_delivered", "the app has no window")],
            }
        );
        var controls = (await FixtureOf(surface).WindowsAsync())[1];
        await controls.CloseAsync();
        Assert.Equal(
            [
                [fake.Pid, "w-panel"],
            ],
            fake.Of("closeWindow").Select(call => call.Args).ToArray()
        );
        await controls.CloseAsync();
    }

    [Fact]
    public async Task Reports_a_window_that_stayed_open_as_a_close_that_may_have_landed_and_refuses_one_with_no_close_button_or_that_accessibility_cannot_read()
    {
        var (surface, _, _) = await Launched(
            new Scenario
            {
                ["listWindows"] = [Windows(_ => [Mine, Panel])],
                ["closeWindow"] =
                [
                    Failure("ACTION_FAILED", "delivered_unverified", "the window stayed open"),
                    Failure(
                        "WINDOW_NOT_FOUND",
                        "not_delivered",
                        "no accessibility element",
                        new Dictionary<string, object?> { ["kind"] = "window_without_accessibility_element" }
                    ),
                    Failure("ACTION_NOT_SUPPORTED", "not_delivered", "the window has no close button"),
                ],
            }
        );
        await Rejects(surface.CloseWindowAsync("w-panel", Operation()), "ACTION_MAY_HAVE_COMMITTED", "stayed open");
        await Rejects(surface.CloseWindowAsync("w-panel", Operation()), "NOT_ACTIONABLE", "no accessibility element");
        await Rejects(surface.CloseWindowAsync("w-panel", Operation()), "NOT_ACTIONABLE", "no close button");
    }

    [Fact]
    public async Task Waits_for_a_window_by_its_title_a_string_exactly_or_a_RegExp_and_leaves_the_active_window_as_it_is()
    {
        var alone = Windows(_ => [Mine]);
        var (surface, fake, _) = await Launched(
            new Scenario { ["listWindows"] = [alone, alone, alone, Windows(_ => [Mine, Panel])] }
        );
        var desktop = FixtureOf(surface);
        var found = await desktop.WindowAsync(new WindowMatcher { Title = "Controls" });
        Assert.Equal("Controls", await found.TitleAsync());
        Assert.Same(
            found,
            await desktop.WindowAsync(new WindowMatcher { TitlePattern = new Regex("^contr", RegexOptions.IgnoreCase) })
        );
        Assert.False(await found.IsActiveAsync());
        await surface.ObserveAsync(Operation(), null);
        Assert.Equal("w-mine", Last<SnapshotRequest>(fake, "snapshot")!.WindowId);
    }

    [Fact]
    public async Task Names_the_open_windows_when_none_gets_the_title_in_time_and_refuses_a_matcher_with_no_title()
    {
        var (surface, _, _) = await Launched(new Scenario { ["listWindows"] = [Windows(_ => [Mine])] });
        var desktop = FixtureOf(surface);
        var thrown = await Assert.ThrowsAsync<TestException>(() =>
            desktop.WindowAsync(new WindowMatcher { Title = "Controls" }, TimeSpan.FromMilliseconds(300))
        );
        Assert.Equal(
            ("ACTION_FAILED", "no window has the title \"Controls\"; open: \"Sign In\""),
            (thrown.Code, thrown.Message)
        );
        var refused = await Assert.ThrowsAsync<ConfigurationException>(() => desktop.WindowAsync(new WindowMatcher()));
        Assert.Equal("INVALID_ARGUMENT", refused.Code);
    }

    [Fact]
    public async Task Runs_a_trigger_waits_for_the_window_it_opens_and_makes_that_window_active()
    {
        var alone = Windows(_ => [Mine]);
        var opened = false;
        var (surface, fake, _) = await Launched(
            new Scenario { ["listWindows"] = [alone, alone, alone, Windows(_ => opened ? [Mine, Panel] : [Mine])] }
        );
        var controls = await FixtureOf(surface)
            .WaitForWindowAsync(() =>
            {
                opened = true;
                return Task.CompletedTask;
            });
        Assert.Equal(["Controls", "True"], [await controls.TitleAsync(), (await controls.IsActiveAsync()).ToString()]);
        await surface.ObserveAsync(Operation(), null);
        Assert.Equal("w-panel", Last<SnapshotRequest>(fake, "snapshot")!.WindowId);
    }

    [Fact]
    public async Task Still_looks_for_the_window_once_with_a_real_read_when_the_trigger_used_up_the_wait()
    {
        var alone = Windows(_ => [Mine]);
        var (surface, _, _) = await Launched(
            new Scenario { ["listWindows"] = [alone, alone, alone, Windows(_ => [Mine, Panel], 50)] }
        );
        var controls = await FixtureOf(surface)
            .WaitForWindowAsync(() => Task.Delay(400), TimeSpan.FromMilliseconds(300));
        Assert.Equal("Controls", await controls.TitleAsync());
    }

    [Fact]
    public async Task Reads_again_when_the_app_does_not_answer_its_window_list_while_the_window_opens()
    {
        var alone = Windows(_ => [Mine]);
        var busy = Failure(
            "APP_UNRESPONSIVE",
            "not_delivered",
            "the app did not answer its window list in time",
            new Dictionary<string, object?> { ["retryable"] = true }
        );
        var (surface, _, _) = await Launched(
            new Scenario { ["listWindows"] = [alone, alone, alone, busy, Windows(_ => [Mine, Panel])] }
        );
        var opened = await FixtureOf(surface).WaitForWindowAsync(() => Task.CompletedTask);
        Assert.Equal("Controls", await opened.TitleAsync());
    }

    [Fact]
    public async Task Takes_the_new_window_of_the_app_not_a_dialog_macOS_put_over_it_or_a_window_accessibility_cannot_read()
    {
        var alone = Windows(_ => [Mine]);
        var after = Windows(_ =>
            [
                new
                {
                    id = "w-siri",
                    title = "",
                    system = true,
                },
                new
                {
                    id = "w-ghost",
                    title = "Ghost",
                    accessible = false,
                },
                Mine,
                Panel,
            ]
        );
        var (surface, _, _) = await Launched(new Scenario { ["listWindows"] = [alone, alone, alone, after] });
        var opened = await FixtureOf(surface).WaitForWindowAsync(() => Task.CompletedTask);
        Assert.Equal("Controls", await opened.TitleAsync());
    }

    [Fact]
    public async Task Fails_when_the_trigger_opens_no_window_in_time_and_reports_a_failing_trigger_as_it_is()
    {
        var (surface, _, _) = await Launched(new Scenario { ["listWindows"] = [Windows(_ => [Mine])] });
        var desktop = FixtureOf(surface);
        var timedOut = await Assert.ThrowsAsync<TestException>(() =>
            desktop.WaitForWindowAsync(() => Task.CompletedTask, TimeSpan.FromMilliseconds(300))
        );
        Assert.Equal("ACTION_FAILED", timedOut.Code);
        Assert.Matches(@"^no window opened within 300ms; the trigger resolved after \d+ms\z", timedOut.Message);
        var thrown = new InvalidOperationException("the button is gone");
        var reported = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            desktop.WaitForWindowAsync(() => Task.FromException(thrown))
        );
        Assert.Same(thrown, reported);
    }
}
