// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Text.Json.Nodes;
using E2E.Desktop;
using E2E.Engine;
using E2E.Reports;

namespace E2E.Desktop.Tests.Engine;

/// <summary>Ported from <c>describe('desktop(): runtime and handles')</c> in upstream's <c>packages/desktop/tests/unit/engine.test.ts</c>.</summary>
public sealed class DesktopRuntimeAndHandlesTests : EngineTestBase
{
    [Fact]
    public async Task Starts_a_runtime_says_which_driver_it_runs_and_opens_one_handle_at_a_time()
    {
        var (worker, _, notices) = await Started();
        Assert.Equal(["desktop driver 0.0.0-test on macOS"], notices);
        var first = await Open(worker);
        Assert.Equal(
            new Dictionary<string, string> { ["platform"] = "macos", ["desktop-driver"] = "0.0.0-test" },
            await first.Info!(Call())
        );
        await Rejects(Open(worker), "UNSUPPORTED_CAPABILITY", "one context at a time");
        await first.Dispose!(Disposing());
        await Rejects(Task.Run(() => first.Info!(Call())), "INVALID_STATE");
        await Rejects(Task.Run(() => first.OpenApp!(new AppOpenOptions { Restart = true }, Call())), "INVALID_STATE");
        var second = await Open(worker);
        await second.Dispose!(Disposing());
    }

    [Theory]
    [InlineData("restores the clipboard")]
    [InlineData("quits its app")]
    public async Task Keeps_the_screen_taken_while_a_closing_context_still_does_a_step_so_its_close_never_quits_the_next_ones_app(
        string step
    )
    {
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var scenario = new Scenario { ["snapshot"] = [SnapshotAnswer("macos/sign-in-form")] };
        if (step == "restores the clipboard")
        {
            scenario["releaseClipboard"] = [Ok(new ReleasedClipboard(false)) with { Until = held.Task }];
        }

        var fake = NewFake(scenario);
        var (worker, _, _) = await Started(fake);
        var first = await Open(worker);
        await first.OpenApp!(new AppOpenOptions { Restart = true }, Call());
        var firstApp = fake.Pid;
        if (step == "restores the clipboard")
        {
            // Only a Copy or Cut makes the engine hold the clipboard it restores.
            await first.Keyboard!.Press!(new EnginePressOptions("ControlOrMeta+c"), Call());
        }
        else
        {
            // The quit looks up the processes the app started before it kills any: held there, the app still runs.
            fake.HoldProcessesCarrying = held.Task;
        }

        var closing = first.Dispose!(Disposing());
        try
        {
            await WaitFor(() =>
                step == "restores the clipboard"
                    ? fake.Of("releaseClipboard").Count == 1
                    : fake.Of("processesCarrying").Count == 1
            );
            await Rejects(Open(worker), "UNSUPPORTED_CAPABILITY", "still closing");
            _ = first.Dispose!(Disposing());
            await Rejects(Open(worker), "UNSUPPORTED_CAPABILITY");
            Assert.True(LaunchOwnership.Alive(firstApp));
            Assert.Single(fake.Of("launch"));
        }
        finally
        {
            held.SetResult();
        }

        await closing;
        Assert.Single(fake.Of("releaseClipboard"));
        Assert.True(await Gone(firstApp));
        var second = await Open(worker);
        await second.OpenApp!(new AppOpenOptions { Restart = true }, Call());
        Assert.True(LaunchOwnership.Alive(fake.Pid));
        await second.Dispose!(Disposing());
    }

    [Fact]
    public async Task Frees_the_screen_for_the_next_context_when_a_close_fails()
    {
        var (worker, fake, _) = await Started();
        var first = await Open(worker);
        await first.OpenApp!(new AppOpenOptions { Restart = true }, Call());
        fake.LookupFails = true;
        await Rejects(first.Dispose!(Disposing()), "ENGINE_FAILURE");
        fake.LookupFails = false;
        var second = await Open(worker);
        await second.Dispose!(Disposing());
        Assert.True(await Gone(fake.Pid));
    }

    [Fact]
    public async Task Refuses_an_open_whose_signal_already_aborted_and_leaves_the_runtime_free_for_the_next_one()
    {
        var (worker, _, _) = await Started();
        var refused = await Rejects(
            Open(worker, new EngineOpenOptions { Signal = new CancellationToken(canceled: true) }),
            "CANCELLED",
            retryable: false
        );
        Assert.IsType<EngineException>(refused);
        var handle = await Open(worker);
        await handle.Dispose!(Disposing());
    }

    [Fact]
    public async Task Attaches_to_a_running_copy_on_macOS_in_any_session_and_refuses_attach_on_Windows()
    {
        var (worker, _, _) = await Started(options: new DesktopOptions { Settle = false, Attach = true });
        Assert.NotNull(worker);
        var windows = DesktopEngine.Create(
            new DesktopOptions { Attach = true },
            () => NewFake(),
            new DesktopHost("win32")
        );
        var thrown = await Assert.ThrowsAsync<ConfigurationException>(() => windows.Start!(Starting([])));
        Assert.Equal("INVALID_CONFIG", thrown.Code);
        Assert.Matches("attaches on macOS only", thrown.Message);
    }

    [Fact]
    public async Task Opens_a_handle_whose_own_keys_are_contract_members_only()
    {
        var (worker, _, _) = await Started(options: new DesktopOptions { Settle = false, PhysicalInput = true });
        var handle = await Open(worker);
        var keys = typeof(EngineSessionHandle)
            .GetProperties()
            .Where(property => property.GetValue(handle) is not null)
            .Select(property => property.Name)
            .Order(StringComparer.Ordinal);
        Assert.Equal(
            [
                "Actions",
                "Artifacts",
                "CloseApp",
                "Dispose",
                "Extend",
                "Info",
                "Keyboard",
                "Locate",
                "Observe",
                "OpenApp",
                "Perform",
                "PerformAt",
                "PointerActions",
                "Screens",
            ],
            keys
        );
        await handle.Dispose!(Disposing());
    }

    [Fact]
    public async Task Hands_a_screenshot_over_as_a_PNG_blob()
    {
        // The window the fake lists by default, so the read after the capture finds the same one.
        var form = Renamed("macos/sign-in-form", "w-8321", "w-mine");
        var (width, height) = TreeSize(form);
        var (worker, _, _) = await Started(
            NewFake(new Scenario { ["snapshot"] = [form], ["screenshot"] = [Capture(width, height)] })
        );
        var handle = await Open(worker);
        await handle.OpenApp!(new AppOpenOptions { Restart = true }, Call());
        var shot = await handle.Artifacts!.Screenshot!(
            new EngineScreenshotOptions(Clip: new BoundingBox(0, 0, 100, 50)),
            Call()
        );
        Assert.Equal("image/png", shot.Type);
        var image = E2E.Internal.ImageOps.DecodePng(await shot.ToArrayAsync());
        Assert.Equal((100, 50), (image.Width, image.Height));
    }

    [Fact]
    public async Task Emits_the_screen_a_locate_read_as_a_snapshot_event_and_only_when_the_handle_is_traced()
    {
        var (worker, _, _) = await Started();
        var events = new List<EngineEvent>();
        var traced = await Open(worker, new EngineOpenOptions { Traced = true, OnEvent = events.Add });
        await traced.OpenApp!(new AppOpenOptions { Restart = true }, Call());
        var button = new LocatorExpression { Role = "button" };
        await traced.Locate!(button, Call());
        Assert.IsType<EngineEvent.Snapshot>(Assert.Single(events));
        await traced.Dispose!(Disposing());
        var quiet = await Open(worker, new EngineOpenOptions { OnEvent = events.Add });
        await quiet.OpenApp!(new AppOpenOptions { Restart = true }, Call());
        await quiet.Locate!(button, Call());
        Assert.Single(events);
    }

    [Fact]
    public async Task Presses_a_key_with_its_modifiers_held_and_refuses_a_full_page_screenshot_and_observation()
    {
        var (worker, fake, _) = await Started();
        var handle = await Open(worker);
        await handle.OpenApp!(new AppOpenOptions { Restart = true }, Call());
        await handle.Keyboard!.Press!(new EnginePressOptions("a") { Modifiers = [KeyModifier.ControlOrMeta] }, Call());
        Assert.Equal("cmd+a", Last<PressRequest>(fake, "press")!.Combo);
        await Rejects(
            handle.Artifacts!.Screenshot!(new EngineScreenshotOptions(FullPage: true), Call()),
            "UNSUPPORTED_CAPABILITY"
        );
        var reads = fake.Calls.Count;
        await Rejects(
            handle.Observe!(new ObserveOptions { Pixels = true, FullPage = true }, Call()),
            "UNSUPPORTED_CAPABILITY",
            "full-page screenshot is not supported"
        );
        Assert.Equal(reads, fake.Calls.Count);
    }

    [Fact]
    public async Task Times_out_rather_than_cancels_an_open_whose_budget_ran_out()
    {
        var (worker, _, _) = await Started();
        var handle = await Open(worker);
        var spent = new CancellationToken(canceled: true);
        await Rejects(
            handle.OpenApp!(new AppOpenOptions { Restart = true }, Call(spent) with { TimeoutSignal = spent }),
            "OPERATION_TIMEOUT"
        );
    }

    /// <summary>
    /// Partial: upstream's extension adds only <c>metadata</c>; the port's also holds the context's members (<c>context.keyboard</c>,
    /// <c>context.closeApp</c>) and the deprecated <c>desktop</c> alias, so the <c>only</c> half is not asserted.
    /// </summary>
    [Fact]
    public async Task Partial_Adds_only_app_open_and_driver_metadata_both_revoked_when_the_handle_closes()
    {
        var (worker, fake, _) = await Started();
        var handle = await Open(worker);
        var extension = handle.Extend!(null!, Focused());
        var metadata = Assert.IsType<DesktopMetadata>(extension.Metadata);
        Assert.Equal("0.0.0-test", metadata.DriverVersion);
        await Rejects(Task.Run(() => handle.OpenApp!(Array.Empty<object>(), Call())), "INVALID_ARGUMENT");
        await Rejects(Task.Run(() => handle.OpenApp!(new { unknown = true }, Call())), "INVALID_ARGUMENT");
        await Rejects(Task.Run(() => handle.Observe!(null, Call())), "INVALID_STATE");
        await handle.OpenApp!(null, Call());
        await handle.Keyboard!.Press!(new EnginePressOptions("Enter"), Call());
        Assert.Equal("return", Last<PressRequest>(fake, "press")!.Combo);
        await handle.Dispose!(Disposing());
        await Rejects(Task.Run(() => handle.OpenApp!(null, Call())), "INVALID_STATE");
        Assert.Equal("INVALID_STATE", Assert.Throws<EngineException>(() => metadata.DriverVersion).Code);
    }

    /// <summary>Upstream's <c>adds the desktop members to context flat ... and keeps desktop as the deprecated alias</c> of e2e-inc/e2e#2830.</summary>
    [Fact]
    public async Task Adds_the_desktop_members_to_context_flat_whose_calls_run_on_the_open_handle_and_keeps_desktop_as_the_deprecated_alias()
    {
        var fake = NewFake();
        var engine = DesktopEngine.Create(new DesktopOptions { Settle = false }, () => fake, new DesktopHost("darwin"));
        DesktopContextMembers members;
        await using (
            var context = await E2E.Launch.LaunchAsync(
                engine,
                new E2E.LaunchOptions { App = new LaunchApp { BundleId = "dev.e2e.spike.form" } }
            )
        )
        {
            await context.App.OpenAsync();
            members = context.Members<DesktopContextMembers>();
            // What the engine adds to the context has no platform of its own and no window calls: screens replace them.
            var names = typeof(DesktopContextMembers)
                .GetProperties()
                .Select(property => property.Name)
                .Concat(typeof(DesktopContextMembers).GetMethods().Select(method => method.Name))
                .ToHashSet(StringComparer.Ordinal);
            foreach (var absent in new[] { "Platform", "WindowsAsync", "WindowAsync", "WaitForWindowAsync" })
            {
                Assert.DoesNotContain(absent, names);
            }

            Assert.Equal("macos", members.Desktop.Platform);
            Assert.Equal("0.0.0-test", Assert.IsType<DesktopMetadata>(context.Metadata).DriverVersion);
            await members.Keyboard.PressAsync("Enter");
            Assert.Equal("return", Last<PressRequest>(fake, "press")!.Combo);
        }

        await Rejects(members.Keyboard.PressAsync("Enter"), "INVALID_STATE");
        // The deprecated alias is the same object the members act through.
        var (worker, _, _) = await Started();
        var handle = await Open(worker);
        var extension = handle.Extend!(null!, Focused());
        Assert.Same(((DesktopContextMembers)extension.Context!).Desktop, extension.Aliases!["desktop"]);
        await handle.Dispose!(Disposing());
    }

    [Fact]
    public async Task Partial_Gives_clipboard_restoration_half_the_handle_disposal_budget_and_app_quit_the_full_budget()
    {
        // Partial: upstream spies on the driver call and on `AppProcess.quit` and reads their budgets (500 and 1 000). The port reads only the
        // clipboard's half off the clock: a restore that waits on another session's Copy for 5 s is cut off at about half of the 2 s cleanup.
        var fake = NewFake(
            new Scenario { ["releaseClipboard"] = [Ok(new ReleasedClipboard(true)) with { SleepMs = 5_000 }] }
        );
        var (worker, _, _) = await Started(fake);
        var handle = await Open(worker);
        await handle.OpenApp!(new AppOpenOptions { Restart = true }, Call());
        await handle.Keyboard!.Press!(new EnginePressOptions("ControlOrMeta+c"), Call());
        var started = Stopwatch.StartNew();
        await handle.Dispose!(Disposing());

        // The restore is cut off at half of the 2 s cleanup (not a quarter, not the whole), and the app still quits inside the rest.
        Assert.InRange(started.ElapsedMilliseconds, 900, 1_999);
        Assert.Matches("could not be put back.*timed out", string.Join('\n', Logs));
        Assert.True(await Gone(fake.Pid));
    }

    /// <summary>
    /// Partial: upstream spies on <c>DesktopSurface.dispose</c> and reads the budget (1 234 ms) it was given. A restore held for longer than the 2 s budget
    /// is cut off at half of it, which only the dispose's own budget explains.
    /// </summary>
    [Fact]
    public async Task Partial_Gives_the_apps_quit_the_budget_core_gave_the_runtimes_dispose()
    {
        var fake = NewFake(
            new Scenario { ["releaseClipboard"] = [Ok(new ReleasedClipboard(true)) with { SleepMs = 5_000 }] }
        );
        var (worker, _, _) = await Started(fake);
        var handle = await Open(worker);
        await handle.OpenApp!(new AppOpenOptions { Restart = true }, Call());
        await handle.Keyboard!.Press!(new EnginePressOptions("ControlOrMeta+c"), Call());
        var started = Stopwatch.StartNew();
        await worker.Dispose(Disposing());

        Assert.InRange(started.ElapsedMilliseconds, 900, 1_999);
        Assert.True(await Gone(fake.Pid));
    }

    /// <summary>
    /// .NET-only (no upstream <c>it</c>): upstream's e2e-inc/e2e#3479 memoizes the desktop runtime's dispose so a repeated dispose reports the original
    /// result, even after the driver shut down.
    /// </summary>
    [Fact]
    public async Task Reports_the_original_result_on_a_repeated_dispose()
    {
        var fake = NewFake(new Scenario { ["launch"] = [Failure("TIMEOUT", "delivered_unverified")] });
        var (worker, _, _) = await Started(fake);
        var handle = await Open(worker);
        await Rejects(handle.OpenApp!(new AppOpenOptions { Restart = true }, Call()), "ACTION_MAY_HAVE_COMMITTED");
        fake.LookupFails = true;
        await Rejects(worker.Dispose(Disposing()), message: "could not tell");
        // The first dispose shut the driver down; the repeated dispose reports the same failure rather than disposing again.
        var calls = fake.Calls.Count;
        await Rejects(worker.Dispose(Disposing()), message: "could not tell");
        Assert.Equal(calls, fake.Calls.Count);
        fake.LookupFails = false;
    }
}
