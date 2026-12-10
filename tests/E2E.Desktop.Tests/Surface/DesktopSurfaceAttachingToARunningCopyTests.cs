// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Desktop;
using E2E.Engine;

namespace E2E.Desktop.Tests.Surface;

/// <summary>Ported from <c>describe('DesktopSurface: attaching to a running copy')</c> in upstream's <c>packages/desktop/tests/unit/surface.test.ts</c>.</summary>
public sealed class DesktopSurfaceAttachingToARunningCopyTests : SurfaceTestBase
{
    private static LaunchOptions Attach =>
        new()
        {
            Options = new DesktopOptions { Attach = true },
            LiveSession = true,
        };

    [Fact]
    public async Task Refuses_desktop_attach_outside_an_e2e_mcp_session_before_it_touches_anything()
    {
        var fake = NewFake();
        var thrown = await Assert.ThrowsAsync<ConfigurationException>(() =>
            Initialized(fake, new LaunchOptions { Options = new DesktopOptions { Attach = true } })
        );
        Assert.Equal("INVALID_CONFIG", thrown.Code);
        Assert.Matches("only an e2e mcp session may do; a test run launches its own copy", thrown.Message);
        Assert.Empty(fake.Calls);
    }

    [Fact]
    public async Task Attaches_to_the_copy_the_user_runs_drives_it_and_leaves_it_running_when_the_session_ends()
    {
        var (surface, fake, _) = await Launched(new Scenario { ["runningCopies"] = [RunningCopy()] }, Attach);
        var copy = fake.Pid;
        Assert.Empty(fake.Of("launch"));
        // The session's summary says so, rather than that the app launched fresh.
        Assert.Equal(
            $"attached to the copy of SpikeForm the user already runs (process {copy}), with the user's own documents and accounts; closing the session leaves it open",
            Logs[^1]
        );
        Assert.Equal(new RunningLookup(null, "dev.e2e.spike.form"), Last<RunningLookup>(fake, "runningCopies"));
        Assert.Equal(copy, Last<SnapshotRequest>(fake, "snapshot")!.Pid);
        // No launch record names it, so a later run's sweep never kills it.
        Assert.False(File.Exists(Path.Combine(surface.Home!, "app.json")));
        await surface.EndAttemptAsync(CancellationToken.None, 2_000);
        await surface.DisposeAsync(CancellationToken.None, 2_000);
        Assert.True(LaunchOwnership.Alive(copy));
    }

    [Fact]
    public async Task Neither_looks_for_nor_attaches_to_a_running_copy_once_the_open_has_no_budget_left()
    {
        var (surface, fake) = await Initialized(new Scenario { ["runningCopies"] = [RunningCopy()] }, Attach);
        var thrown = await Rejects(
            surface.RestartAsync(Operation(timeoutMs: 0)),
            "OPERATION_TIMEOUT",
            retryable: false
        );
        Assert.NotNull(thrown);
        Assert.Empty(fake.Of("runningCopies"));
        Assert.Empty(fake.Of("launch"));
        Assert.Empty((await surface.ObserveAsync(Operation(), null)).Roots[0].Children ?? []);
    }

    [Fact]
    public async Task Launches_its_own_copy_when_none_runs_and_quits_it_at_the_end_as_a_test_does()
    {
        var (surface, fake, _) = await Launched((Scenario?)null, Attach);
        Assert.Single(fake.Of("runningCopies"));
        Assert.DoesNotContain(Logs, line => line.StartsWith("attached", StringComparison.Ordinal));
        Assert.Single(fake.Of("launch"));
        var own = fake.Pid;
        await surface.EndAttemptAsync(CancellationToken.None, 2_000);
        Assert.True(await Gone(own));
    }

    [Fact]
    public async Task Attaches_to_the_copy_in_front_when_several_run_and_refuses_to_pick_when_none_is()
    {
        var (_, fake, _) = await Launched(new Scenario { ["runningCopies"] = [RunningCopy(false, true)] }, Attach);
        Assert.Equal(fake.Pid, Last<SnapshotRequest>(fake, "snapshot")!.Pid);
        var (unsure, other) = await Initialized(
            new Scenario { ["runningCopies"] = [RunningCopy(false, false)] },
            Attach
        );
        await Rejects(
            unsure.RestartAsync(Operation()),
            "INVALID_STATE",
            @"^2 copies of dev\.e2e\.spike\.form are running .*none is in front"
        );
        Assert.Empty(other.Of("launch"));
    }

    [Fact]
    public async Task Refuses_a_running_copy_when_the_target_declares_launch_arguments_which_it_cannot_be_given_and_drives_nothing()
    {
        var (surface, fake) = await Initialized(
            new Scenario { ["runningCopies"] = [RunningCopy()] },
            Attach with
            {
                LaunchArgumentValues = new Dictionary<string, LaunchArgumentValue>
                {
                    ["AppleLanguages"] = new[] { "fr" },
                },
            }
        );
        await Rejects(
            surface.RestartAsync(Operation()),
            "INVALID_STATE",
            "cannot give a running copy the target's launchArguments"
        );
        Assert.Empty(fake.Of("launch"));
        // The copy it found is not the session's: the screen is empty, and nothing of the copy was read.
        Assert.Empty((await surface.ObserveAsync(Operation(), null)).Roots[0].Children ?? []);
        Assert.Empty(fake.Of("snapshot"));
        Assert.True(LaunchOwnership.Alive(fake.Pid));
    }

    [Fact]
    public async Task Never_quits_an_attached_copy_on_desktop_closeApp_and_lets_it_go_when_the_app_opens_again()
    {
        var (surface, fake, _) = await Launched(new Scenario { ["runningCopies"] = [RunningCopy()] }, Attach);
        var copy = fake.Pid;
        await Rejects(surface.CloseAppAsync(Operation(timeoutMs: 2_000)), "UNSUPPORTED_CAPABILITY", "never quits it");
        await surface.RestartAsync(Operation());
        Assert.Equal(2, fake.Of("runningCopies").Count);
        Assert.True(LaunchOwnership.Alive(copy));
    }

    [Fact]
    public async Task Refuses_desktop_closeApp_that_came_while_the_attach_was_still_looking_for_the_copy()
    {
        var (surface, fake) = await Initialized(
            new Scenario { ["runningCopies"] = [Slowly(RunningCopy(), 200)] },
            Attach
        );
        var opening = surface.RestartAsync(Operation());
        var closing = surface.CloseAppAsync(Operation(timeoutMs: 2_000));
        await opening;
        await Rejects(closing, "UNSUPPORTED_CAPABILITY");
        Assert.True(LaunchOwnership.Alive(fake.Pid));
    }

    [Fact]
    public async Task Fails_the_open_at_once_on_a_locked_screen_as_a_launch_does_rather_than_hand_the_session_a_screen_it_reads_again_for_hours()
    {
        // A locked screen lists none of the copy's windows.
        var (surface, fake) = await Initialized(
            new Scenario { ["runningCopies"] = [RunningCopy()], ["listWindows"] = [Ok(Array.Empty<object>())] },
            Attach
        );
        fake.Locked = true;
        var started = DateTime.UtcNow;
        await Rejects(surface.RestartAsync(Operation()), "ENGINE_FAILURE", LockedMessage, false);
        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(5));
        await Rejects(surface.ObserveAsync(Operation(), null), "ENGINE_FAILURE", LockedMessage, false);
        Assert.True(LaunchOwnership.Alive(fake.Pid));
    }

    [Fact]
    public async Task Waits_for_the_attached_copys_window_to_become_readable_and_fails_as_a_launch_does_when_it_never_does()
    {
        var (surface, _) = await Initialized(
            new Scenario
            {
                ["runningCopies"] = [RunningCopy()],
                ["listWindows"] =
                [
                    Windows(_ =>
                        [
                            new
                            {
                                id = "w-mine",
                                is_focused = true,
                                accessible = false,
                            },
                        ]
                    ),
                ],
            },
            Attach
        );
        await Rejects(
            surface.RestartAsync(Operation(timeoutMs: 15_000)),
            "ENGINE_FAILURE",
            @"^SpikeForm runs, but its window cannot be read through accessibility: the last read listed 1 window, 1 unreadable\. The window may be off screen$"
        );
    }

    [Fact]
    public async Task Opens_an_attached_copy_with_no_window_open_on_an_empty_screen_without_waiting_for_one()
    {
        var (surface, _) = await Initialized(
            new Scenario { ["runningCopies"] = [RunningCopy()], ["listWindows"] = [Ok(Array.Empty<object>())] },
            Attach
        );
        var started = DateTime.UtcNow;
        await surface.RestartAsync(Operation());
        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(5));
        Assert.Empty((await surface.ObserveAsync(Operation(), null)).Roots[0].Children ?? []);
    }

    [Fact]
    public async Task Says_which_app_is_missing_when_the_bundle_id_names_none()
    {
        var (surface, _) = await Initialized(
            new Scenario
            {
                ["runningCopies"] =
                [
                    Failure(
                        "APP_NOT_FOUND",
                        "not_delivered",
                        "no installed app has the name or bundle id \"dev.e2e.spike.form\""
                    ),
                ],
            },
            Attach
        );
        await Rejects(
            surface.RestartAsync(Operation()),
            "ENGINE_FAILURE",
            @"check the target's app\.bundleId or app\.appPath$"
        );
    }
}
