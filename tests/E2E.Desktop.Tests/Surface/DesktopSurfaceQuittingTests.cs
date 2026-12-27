// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Text.Json;
using E2E.Desktop;

namespace E2E.Desktop.Tests.Surface;

/// <summary>Ported from <c>describe('DesktopSurface: quitting')</c> in upstream's <c>packages/desktop/tests/unit/surface.test.ts</c>.</summary>
public sealed class DesktopSurfaceQuittingTests : SurfaceTestBase
{
    [Fact]
    public async Task Quits_the_process_it_launched_at_the_end_of_the_attempt_and_only_that_one()
    {
        var theirs = StandIn();
        var (surface, fake, _) = await Launched();
        await surface.CloseAsync(CancellationToken.None, 5_000);
        Assert.True(await Gone(fake.Pid));
        Assert.False(await Gone(theirs, 300));
        Assert.Equal([(object)fake.Pid], fake.Of("forgetProcess").Select(call => call.Args[0]!).ToArray());
    }

    [Fact]
    public async Task Quits_the_processes_the_app_started_with_it_by_its_launch_token_and_leaves_the_token_of_another_launch_alone()
    {
        var (surface, fake, _) = await Launched([], new LaunchOptions { Observe = false });
        var token = Last<LaunchRequest>(fake, "launch")!.Token;
        var helper = StandIn();
        fake.Carriers[helper] = token;
        var other = StandIn();
        fake.Carriers[other] = "another-token";
        await surface.CloseAsync(CancellationToken.None, 5_000);
        Assert.True(await Gone(fake.Pid));
        Assert.True(await Gone(helper));
        Assert.False(await Gone(other, 300));
    }

    [Fact]
    public async Task Keeps_the_app_its_own_when_the_processes_it_started_cannot_be_looked_up_and_quits_them_on_the_next_try()
    {
        var (surface, fake, _) = await Launched([], new LaunchOptions { Observe = false });
        var token = Last<LaunchRequest>(fake, "launch")!.Token;
        var helper = StandIn();
        fake.Carriers[helper] = token;
        fake.LookupFails = true;
        await Rejects(surface.CloseAppAsync(Operation(timeoutMs: 5_000)), "ENGINE_FAILURE", "launch token");
        fake.LookupFails = false;
        await surface.CloseAppAsync(Operation(timeoutMs: 5_000));
        Assert.True(await Gone(fake.Pid));
        Assert.True(await Gone(helper));
    }

    [Fact]
    public async Task Closes_the_app_on_context_closeApp_and_opens_it_fresh_again()
    {
        var (surface, fake, _) = await Launched([], new LaunchOptions { Observe = false });
        var first = fake.Pid;
        await surface.CloseAppAsync(Operation(timeoutMs: 5_000));
        Assert.True(await Gone(first));
        await surface.OpenAppAsync(Operation(), restart: true);
        Assert.NotEqual(first, fake.Pid);
    }

    [Fact]
    public async Task Kills_nothing_on_a_context_closeApp_cancelled_before_the_kill_and_quits_the_app_on_the_next_try()
    {
        var (surface, fake, _) = await Launched([], new LaunchOptions { Observe = false });
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await Rejects(surface.CloseAppAsync(Operation(timeoutMs: 5_000, signal: cancelled.Token)), "CANCELLED");
        Assert.False(await Gone(fake.Pid, 300));
        await surface.CloseAppAsync(Operation(timeoutMs: 5_000));
        Assert.True(await Gone(fake.Pid));
    }

    /// <summary>
    /// .NET-only (no upstream <c>it</c>): upstream tells a budget that ran out from a caller's cancel by the abort reason of the call's signal. The port
    /// carries that in <see cref="DesktopOperation.TimeoutSignal"/>, which a close cut off by its budget must read as a timeout, not a cancel (#4528).
    /// </summary>
    [Fact]
    public async Task Kills_nothing_on_a_context_closeApp_cut_off_by_its_budget_and_quits_the_app_on_the_next_try()
    {
        var (surface, fake, _) = await Launched([], new LaunchOptions { Observe = false });
        using var spent = new CancellationTokenSource();
        await spent.CancelAsync();
        await Rejects(
            surface.CloseAppAsync(Operation(timeoutMs: 5_000, signal: spent.Token, timeoutSignal: spent.Token)),
            "OPERATION_TIMEOUT"
        );
        Assert.False(await Gone(fake.Pid, 300));
        await surface.CloseAppAsync(Operation(timeoutMs: 5_000));
        Assert.True(await Gone(fake.Pid));
    }

    [Fact]
    public async Task Refuses_a_key_naming_no_quit_when_the_app_runs_on_with_no_window()
    {
        var (surface, fake, _) = await Launched(
            new Scenario
            {
                ["listWindows"] = [Windows(_ => [new { id = "w-mine", is_focused = true }]), Ok(Array.Empty<object>())],
            },
            new LaunchOptions { Observe = false }
        );
        await Rejects(surface.PressKeyAsync("ControlOrMeta+n", Operation()), "NOT_ACTIONABLE", "has no window");
        Assert.Empty(fake.Of("press"));
        // A locked screen lists no window of the app either: that is no proof it has none, and the call reads again.
        fake.Locked = true;
        await Rejects(surface.PressKeyAsync("ControlOrMeta+n", Operation()), "ENGINE_FAILURE", LockedMessage, false);
        Open(surface);
        await Rejects(surface.ScreenshotAsync(Operation()), "ENGINE_FAILURE", LockedMessage, false);
    }

    [Fact]
    public async Task Presses_a_key_into_the_apps_window_through_context_keyboard_press_for_an_app_with_no_control_that_takes_focus()
    {
        var (surface, fake, _) = await Launched();
        await FixtureOf(surface).Keyboard.PressAsync("ControlOrMeta+2");
        var press = Last<PressRequest>(fake, "press")!;
        Assert.Equal(("w-mine", "cmd+2", false), (press.WindowId, press.Combo, press.Physical));
    }

    [Fact]
    public async Task Types_into_the_focused_field_through_context_keyboard_type_without_clearing_it()
    {
        var (surface, fake, _) = await Launched();
        await FixtureOf(surface).Keyboard.TypeAsync("ada");
        var typed = Last<ActRequest>(fake, "act")!;
        Assert.Equal(("type", "ada", false), (typed.Action, typed.Value, typed.Physical));
        Assert.Empty(fake.Of("press"));
    }

    [Fact]
    public async Task Kills_nothing_when_the_app_already_quit_on_its_own()
    {
        var (surface, fake, _) = await Launched([], new LaunchOptions { Observe = false });
        Process.GetProcessById(fake.Pid).Kill();
        Assert.True(await Gone(fake.Pid));
        await surface.CloseAsync(CancellationToken.None, 5_000);
    }

    [Fact]
    public async Task Removes_the_launch_record_once_the_app_quit_and_the_state_directory_at_dispose()
    {
        var (surface, _, _) = await Launched([], new LaunchOptions { Observe = false });
        var home = surface.Home!;
        var record = JsonDocument.Parse(File.ReadAllText(Path.Combine(home, "app.json"))).RootElement;
        Assert.Equal(JsonValueKind.String, record.GetProperty("token").ValueKind);
        Assert.Equal(JsonValueKind.Number, record.GetProperty("pid").ValueKind);
        Assert.Equal(JsonValueKind.Number, record.GetProperty("started").ValueKind);
        await surface.CloseAsync(CancellationToken.None, 5_000);
        Assert.False(File.Exists(Path.Combine(home, "app.json")));
        await surface.DisposeAsync(CancellationToken.None, 5_000);
        Assert.False(Directory.Exists(home));
    }
}
