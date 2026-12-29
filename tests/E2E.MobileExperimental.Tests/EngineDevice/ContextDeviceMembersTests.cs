// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Reflection;
using E2E;
using E2E.Engine;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Tests.Helpers;
using static E2E.MobileExperimental.Tests.EngineDevice.EngineDeviceHelpers;

namespace E2E.MobileExperimental.Tests.EngineDevice;

/// <summary>
/// Upstream's <c>describe('context device members')</c> of
/// <c>packages/mobile-experimental/tests/unit/engine-device.test.ts</c>, outside its nested describes.
/// </summary>
public sealed class ContextDeviceMembersTests : HarnessTestBase
{
    private readonly RecordedExtensions _extensions = new();

    [Fact]
    public async Task Adds_the_device_members_to_context_flat_names_the_device_in_metadata()
    {
        var h = NewHarness();
        await h.OpenHandleAsync();
        var extension = h.Handle.Extend!(new TestStepFactory(), EngineHelpers.UnreadScreen());
        var context = Assert.IsType<Device>(extension.Context);
        Assert.NotNull(typeof(Device).GetMethod("SetLocaleAsync", BindingFlags.Public | BindingFlags.Instance));
        Assert.Null(typeof(Device).GetProperty("Locator", BindingFlags.Public | BindingFlags.Instance));
        Assert.Null(typeof(Device).GetMethod("Locator", BindingFlags.Public | BindingFlags.Instance));
        var raw = context.UnstableRaw;
        var metadata = Assert.IsType<MobileMetadata>(extension.Metadata);
        Assert.Equal(raw.DeviceId, metadata.DeviceId);
        Assert.Equal(raw.DeviceName, metadata.DeviceName);
        Assert.Equal(raw.Session, metadata.Session);
    }

    /// <summary>
    /// Partial: upstream also passes the text names <c>"toString"</c>, <c>""</c>, and <c>3</c> to the untyped
    /// <c>pressRemote</c>. A C# <see cref="RemoteKey"/> enum cannot hold text, so only values outside the enum reach the check.
    /// </summary>
    [Fact]
    public async Task Partial_Context_pressRemote_maps_keys_refuses_invalid_names_before_any_device_call_and_maps_unsupported_devices_to_UNSUPPORTED_CAPABILITY()
    {
        var h = NewHarness();
        await h.OpenHandleAsync();
        var device = _extensions.ContextFor(h);
        var before = h.Fake.Calls.Count;
        await device.PressRemoteAsync(RemoteKey.Up);
        await device.PressRemoteAsync(RemoteKey.FastForward);
        AssertSent(h.Fake, before, """[["pressRemote","up"],["pressRemote","fast-forward"]]""");

        var afterValid = h.Fake.Calls.Count;
        foreach (var bad in new[] { (RemoteKey)(-1), (RemoteKey)16, (RemoteKey)99 })
        {
            var error = await Assert.ThrowsAsync<TestException>(() => device.PressRemoteAsync(bad));
            Assert.Equal("INVALID_ARGUMENT", error.Code);
            Assert.Contains(
                "not a remote key; press one of up, down, left, right, select, back, menu, home, play",
                error.Message,
                StringComparison.Ordinal
            );
        }
        Assert.Equal(afterValid, h.Fake.Calls.Count);

        h.Fake.Respond("pressRemote", () =>
            throw new Refusal(DriverErrorCode.UnsupportedCapability, "tv-remote is not supported on this device")
        );
        var unsupported = await Assert.ThrowsAsync<EngineException>(() => device.PressRemoteAsync(RemoteKey.Menu));
        Assert.Equal("UNSUPPORTED_CAPABILITY", unsupported.Code);
    }

    [Fact]
    public async Task Screen_keyboard_types_and_presses_into_the_focused_field()
    {
        var h = NewHarness();
        await h.OpenHandleAsync();
        var before = h.Fake.Calls.Count;
        await h.Handle.Keyboard!.Type!(new EngineTypeOptions("hello"), Harness.TestCall());
        await h.Handle.Keyboard!.Press!(new EnginePressOptions("Backspace"), Harness.TestCall());
        await h.Handle.Keyboard!.Press!(new EnginePressOptions("Enter"), Harness.TestCall());
        AssertSent(
            h.Fake,
            before,
            """[["typeText",{"text":"hello","sensitive":false}],["pressKey",{"key":"Backspace"}],["pressKey",{"key":"Enter"}]]"""
        );
    }

    /// <summary>
    /// Partial: the port's test assembly cannot build core's <see cref="E2E.Keyboard"/> over a screen (its constructors are
    /// internal to E2E), so the grammar refusal of <c>hunter2</c> and <c>""</c>, the non-key strings and the non-string
    /// arguments are covered by E2E's own keyboard tests; here the <see cref="Secret"/> guard and the engine's unsupported keys
    /// are checked.
    /// </summary>
    [Fact]
    public async Task Partial_Screen_keyboard_refuses_unsupported_keys_non_key_strings_without_echoing_them_secrets_and_non_string_arguments_before_any_device_call()
    {
        var h = NewHarness();
        await h.OpenHandleAsync();
        var keyboard = EngineHelpers.KeyboardOn(h.Handle);
        var before = h.Fake.Calls.Count;

        var secret = Secret.Create("PIN", "123456");
        var secretError = await Assert.ThrowsAsync<ConfigurationException>(() => keyboard.PressAsync(secret));
        Assert.Equal("POLICY_DENIED", secretError.Code);
        Assert.Contains("screen.keyboard.press", secretError.Message, StringComparison.Ordinal);
        var tab = await Assert.ThrowsAsync<EngineException>(() =>
            h.Handle.Keyboard!.Press!(new EnginePressOptions("Tab"), Harness.TestCall())
        );
        Assert.Equal("UNSUPPORTED_CAPABILITY", tab.Code);
        var chord = await Assert.ThrowsAsync<EngineException>(() =>
            h.Handle.Keyboard!.Press!(new EnginePressOptions("Control+a"), Harness.TestCall())
        );
        Assert.Equal("UNSUPPORTED_CAPABILITY", chord.Code);
        Assert.Equal(before, h.Fake.Calls.Count);
    }

    /// <summary>
    /// Partial: upstream also passes the text names <c>"toString"</c> and <c>""</c> to the untyped <c>pressButton</c>. A
    /// C# <see cref="HardwareButton"/> enum cannot hold text, so only values outside the enum reach the check.
    /// </summary>
    [Fact]
    public async Task Partial_Context_pressButton_presses_hardware_buttons_on_the_selected_device_refuses_invalid_names_and_maps_simulator_refusals_with_hints()
    {
        var android = NewHarness(
            new HarnessOptions
            {
                Platform = Platform.Android,
                Device = ["emulator-5554"],
                BundleId = "com.example.app",
            }
        );
        await android.OpenHandleAsync();
        var androidBefore = android.Fake.Calls.Count;
        foreach (var button in new[] { HardwareButton.VolumeUp, HardwareButton.VolumeDown, HardwareButton.Power })
        {
            await _extensions.ContextFor(android).PressButtonAsync(button);
        }
        AssertSent(
            android.Fake,
            androidBefore,
            """[["pressButton","volume-up"],["pressButton","volume-down"],["pressButton","power"]]"""
        );

        var ios = NewHarness();
        await ios.OpenHandleAsync();
        var iosDevice = _extensions.ContextFor(ios);
        var iosBefore = ios.Fake.Calls.Count;
        foreach (var bad in new[] { (HardwareButton)(-1), (HardwareButton)99, (HardwareButton)3 })
        {
            var error = await Assert.ThrowsAsync<TestException>(() => iosDevice.PressButtonAsync(bad));
            Assert.Equal("INVALID_ARGUMENT", error.Code);
            Assert.Contains(
                "not a hardware button; press one of volume-up, volume-down, power",
                error.Message,
                StringComparison.Ordinal
            );
            Assert.Equal(
                ((int)bad).ToString(CultureInfo.InvariantCulture),
                _extensions.LabelOf("context.pressButton", bad)
            );
        }
        Assert.Equal(iosBefore, ios.Fake.Calls.Count);

        const string hint =
            "hardware-button volume is supported on physical iPhone and iPad; iOS Simulators refuse because XCUIDevice exposes no volume press there.";
        ios.Fake.Respond("pressButton", () =>
            throw new Refusal(
                DriverErrorCode.UnsupportedCapability,
                "hardware-button is not supported on this device",
                hint: hint
            )
        );
        var unsupported = await Assert.ThrowsAsync<EngineException>(() =>
            iosDevice.PressButtonAsync(HardwareButton.VolumeUp)
        );
        Assert.Equal("UNSUPPORTED_CAPABILITY", unsupported.Code);
        Assert.Contains(hint, unsupported.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Sends_one_keyboard_dismissal_and_leaves_its_refusal_to_the_caller()
    {
        var h = NewHarness();
        await h.OpenHandleAsync();
        var before = h.Fake.Calls.Count;
        await h.Handle.Keyboard!.Dismiss!(Harness.TestCall());
        h.Fake.Respond("dismissKeyboard", () =>
            throw new Refusal(DriverErrorCode.UnsupportedCapability, "this keyboard has no key that dismisses it")
        );
        var error = await Assert.ThrowsAsync<EngineException>(() => h.Handle.Keyboard!.Dismiss!(Harness.TestCall()));
        Assert.Equal("UNSUPPORTED_CAPABILITY", error.Code);
        Assert.Contains("no key that dismisses it", error.Message, StringComparison.Ordinal);
        Assert.Equal(["dismissKeyboard", "dismissKeyboard"], h.Fake.Methods(before));
    }

    /// <summary>
    /// Partial: upstream also invokes the agent's <c>tv_remote</c> tool through <c>remoteTool(h, 'select')</c>. The
    /// <c>tools.ts</c> agent tools are deferred to e2e-inc/e2e#4831, so that one change is left out.
    /// </summary>
    [Fact]
    public async Task Partial_Counts_a_back_home_remote_or_hardware_button_press_shake_lock_unlock_alert_keyboard_rotation_fold_or_locale_change_as_an_action_so_a_control_that_arrives_with_it_waits_out_the_transition_budget()
    {
        var clock = new TestClock { ManualTimers = true };
        var h = NewHarness(new HarnessOptions { Transition = 120, Time = clock });
        await h.OpenHandleAsync();
        await EngineHelpers.Observed(h, "Back");
        var device = _extensions.ContextFor(h);
        Func<Task>[] changes =
        [
            () => h.Handle.Back!(Harness.TestCall()),
            () => device.HomeAsync(),
            () => device.PressRemoteAsync(RemoteKey.Menu),
            () => device.PressButtonAsync(HardwareButton.VolumeUp),
            () => device.ShakeAsync(),
            () => device.LockAsync(),
            () => device.UnlockAsync(),
            () => device.AlertAsync(AlertAction.Accept),
            () => h.Handle.Keyboard!.Dismiss!(Harness.TestCall()),
            () => device.SetOrientationAsync(DeviceOrientation.LandscapeLeft),
            () => device.FoldAsync(FoldPose.HalfOpen),
            () => device.SetLocaleAsync("fr-FR"),
        ];
        foreach (var change in changes)
        {
            h.Fake.Respond("snapshot", ScreenHelpers.SettingsSnapshot);
            await EngineHelpers.Observed(h, "Back");
            await DrivenAsync(change(), clock);
            h.Fake.Respond(
                "snapshot",
                ScreenHelpers.SettingsSnapshot with
                {
                    Nodes = [.. ScreenHelpers.SettingsNodes, Submit()],
                }
            );
            var startedAt = clock.GetUtcNow();
            var submit = await EngineHelpers.Observed(h, "Submit");
            await DrivenAsync(h.Handle.Perform!(submit.Ref, new LocatorAction.Tap(), Harness.TestCall()), clock);
            Assert.True(clock.GetUtcNow() - startedAt >= TimeSpan.FromMilliseconds(100));
            Assert.Equal("Submit", Assert.IsType<TapParams>(h.Fake.Of("tap").Last()[0]).Target?.Label);
        }
        clock.Advance(100);
        await device.ClipboardAsync();
        Assert.False(await device.IsLockedAsync());
        var afterRead = clock.GetUtcNow();
        await DrivenAsync(
            h.Handle.Perform!(
                (await EngineHelpers.Observed(h, "Submit")).Ref,
                new LocatorAction.Tap(),
                Harness.TestCall()
            ),
            clock
        );
        Assert.True(clock.GetUtcNow() - afterRead < TimeSpan.FromMilliseconds(100));
    }

    [Fact]
    public async Task Sets_the_device_locale_and_puts_back_the_one_it_replaced_when_the_handle_closes()
    {
        var h = NewHarness(new HarnessOptions { Platform = Platform.Android, BundleId = "com.example.app" });
        var previous = new Queue<string>(["de-DE", "fr-FR"]);
        h.Fake.Respond("setLocale", _ => new LocaleChange
        {
            Previous = previous.Count > 0 ? previous.Dequeue() : null,
        });
        await h.OpenHandleAsync();
        var before = h.Fake.Calls.Count;
        await _extensions.ContextFor(h).SetLocaleAsync("fr-fr");
        await _extensions.ContextFor(h).SetLocaleAsync("zh-hans-cn");
        Assert.Equal("fr-FR", _extensions.LabelOf("context.setLocale", "fr-FR"));
        Assert.Equal("number", _extensions.LabelOf("context.setLocale", 42));
        await h.Handle.Dispose!(Harness.Cleanup());
        await h.OpenAsync();
        await h.Handle.Dispose!(Harness.Cleanup());
        AssertSent(h.Fake, before, """[["setLocale","fr-FR"],["setLocale","zh-Hans-CN"],["setLocale","de-DE"]]""");
    }

    [Fact]
    public async Task Resets_the_locale_when_the_device_reported_none_before_and_retries_a_failed_restore_before_the_next_handle_opens()
    {
        var h = NewHarness();
        var refuse = true;
        h.Fake.Respond("setLocale", a =>
        {
            var locale = a.Args.Length > 0 ? a.Args[0] as string : null;
            if (locale is null && refuse)
            {
                refuse = false;
                throw new Refusal(DriverErrorCode.EngineFailure, "simctl spawn failed");
            }

            return new LocaleChange { Previous = null };
        });
        await h.OpenHandleAsync();
        var before = h.Fake.Calls.Count;
        await _extensions.ContextFor(h).SetLocaleAsync("ja");
        var failed = await Assert.ThrowsAsync<EngineException>(() => h.Handle.Dispose!(Harness.Cleanup()));
        Assert.Equal("ENGINE_FAILURE", failed.Code);
        await h.OpenAsync();
        var opened = h.Fake.Calls.Count;
        await h.Handle.Dispose!(Harness.Cleanup());
        Assert.Equal(opened, h.Fake.Calls.Count);
        var calls = h.Fake.Of("setLocale", before);
        Assert.Equal(3, calls.Count);
        Assert.Equal("ja", Assert.IsType<string>(calls[0][0]));
        Assert.Null(calls[1][0]);
        Assert.Null(calls[2][0]);
    }

    [Fact]
    public async Task Puts_back_a_locale_whose_change_landed_after_its_caller_gave_up()
    {
        var h = NewHarness(new HarnessOptions { Platform = Platform.Android, BundleId = "com.example.app" });
        Deferred<LocaleChange>? land = null;
        h.Fake.RespondAsync("setLocale", async a =>
        {
            var locale = a.Args.Length > 0 ? a.Args[0] as string : null;
            if (locale != "fr-FR")
            {
                return new LocaleChange { Previous = "fr-FR" };
            }

            var pending = new Deferred<LocaleChange>();
            land = pending;
            return await pending.Promise.ConfigureAwait(false);
        });
        await h.OpenHandleAsync();
        var before = h.Fake.Calls.Count;
        using var abandon = new CancellationTokenSource();
        var change = _extensions.ContextFor(h, () => Harness.TestCall(abandon.Token, 5_000)).SetLocaleAsync("fr-FR");
        await WaitUntilAsync(() => land is not null);
        await abandon.CancelAsync();
        await Assert.ThrowsAnyAsync<Exception>(() => change);
        var closing = h.Handle.Dispose!(Harness.Cleanup());
        await Task.Delay(10);
        Assert.Equal(before + 1, h.Fake.Calls.Count);
        land!.Resolve(new LocaleChange { Previous = "de-DE" });
        await closing;
        AssertSent(h.Fake, before, """[["setLocale","fr-FR"],["setLocale","de-DE"]]""");
    }

    [Fact]
    public async Task Tries_a_restore_the_handle_could_not_make_once_more_when_the_worker_is_disposed_before_the_session_closes()
    {
        var h = NewHarness();
        var refusals = 1;
        h.Fake.Respond("setLocale", a =>
        {
            var locale = a.Args.Length > 0 ? a.Args[0] as string : null;
            if (locale == "en-GB" && refusals-- > 0)
            {
                throw new Refusal(DriverErrorCode.EngineFailure, "simctl spawn failed");
            }

            return new LocaleChange { Previous = "en-GB" };
        });
        await h.OpenHandleAsync();
        var before = h.Fake.Calls.Count;
        await _extensions.ContextFor(h).SetLocaleAsync("fr-FR");
        var failed = await Assert.ThrowsAsync<EngineException>(() => h.Handle.Dispose!(Harness.Cleanup()));
        Assert.Equal("ENGINE_FAILURE", failed.Code);
        await h.Worker.Dispose(Harness.Cleanup() with { Timeout = TimeSpan.FromMilliseconds(5_001) });
        AssertSent(h.Fake, before, """[["setLocale","fr-FR"],["setLocale","en-GB"],["setLocale","en-GB"]]""");
        Assert.Equal("close", h.Fake.Methods().Last());
    }

    /// <summary>
    /// Partial: upstream also passes the number <c>42</c> to the untyped <c>setLocale</c>; the C# method takes a
    /// <see cref="string"/>, so the null value stands for the non-locale argument it can receive.
    /// </summary>
    [Fact]
    public async Task Partial_Refuses_a_locale_that_is_not_a_language_script_and_region_tag_before_any_device_command()
    {
        var h = NewHarness();
        await h.OpenHandleAsync();
        var before = h.Fake.Calls.Count;
        foreach (var locale in new string?[] { "en_US", "de-DE-u-co-phonebk", "sl-rozaj", "", null })
        {
            var error = await Assert.ThrowsAsync<TestException>(() =>
                _extensions.ContextFor(h).SetLocaleAsync(locale!)
            );
            Assert.Equal("INVALID_ARGUMENT", error.Code);
        }
        await h.Handle.Dispose!(Harness.Cleanup());
        Assert.Equal(before, h.Fake.Calls.Count);
    }

    [Fact]
    public async Task Reads_the_harness_signal_per_call_so_teardown_after_a_body_timeout_still_drives_the_device()
    {
        var h = NewHarness();
        await h.OpenHandleAsync();
        using var timedOut = new CancellationTokenSource();
        await timedOut.CancelAsync();
        var current = timedOut.Token;
        var device = _extensions.ContextFor(h, () => Harness.TestCall(current));
        var error = await Assert.ThrowsAsync<EngineException>(() => device.HomeAsync());
        Assert.Equal("CANCELLED", error.Code);
        using var fresh = new CancellationTokenSource();
        current = fresh.Token;
        await device.HomeAsync();
        Assert.Single(h.Fake.Of("home"));
    }
}
