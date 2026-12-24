// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;
using static E2E.Mobile.Tests.Screens;

namespace E2E.Mobile.Tests.EngineDevice;

/// <summary>Upstream's <c>describe('context device members')</c> of <c>engine-device.test.ts</c> (e2e-inc/e2e#2830).</summary>
public sealed class ContextDeviceMembersTests
{
    [Fact]
    public async Task Adds_the_device_members_to_context_flat_names_the_device_in_metadata_and_keeps_device_as_the_deprecated_alias()
    {
        var harness = Harness.Create();
        var handle = await Started(harness);
        try
        {
            var session = Assert.Single(harness.Engine.ActiveSessions);
            var screen = new Screen(
                session.ObserveAsync,
                session.PerformAsync,
                () => CancellationToken.None,
                () => { },
                TimeSpan.FromSeconds(5),
                TimeSpan.FromSeconds(5),
                locate: async (expression, timeout, token) =>
                    (await session.LocateAsync(expression, timeout, token)).ToArray()
            );
            var members = handle.Members!;
            var fixture = new EngineFixtureContext(screen);
            var init = new ContextInit(
                "default",
                "ios",
                null!,
                screen,
                () => null!,
                new EngineMembers("the context", members.Context, () => fixture)
            );

            var context = Assert.IsType<MobileContext>(members.ContextFactory!(init));

            Assert.NotNull(context.SetLocaleAsync("fr-FR"));
            var deprecated = Assert.IsType<Func<EngineFixtureContext, Device>>(
                handle.Fixtures![MobileEngine.FixtureName]
            );
            Assert.Same(context.Device, deprecated(fixture));
            Assert.Same(session.Device, context.Device);
            var raw = context.UnstableRaw;
            Assert.Equal(new MobileMetadata(raw.DeviceId, raw.DeviceName, raw.Session), context.Metadata);
        }
        finally
        {
            await Ended(handle);
        }
    }

    [Fact]
    public async Task Gives_a_screen_swipe_the_remaining_transition_budget_after_an_alert_is_dismissed()
    {
        var h = Harness.Create(options => options with { TransitionMilliseconds = 120 });
        var session = await OpenAttempt(h);
        h.Clock.Advance(TimeSpan.FromMilliseconds(150));
        await RootOf(session);
        await session.Device.AlertAsync(AlertAction.Accept);
        var dismissedAt = h.Clock.GetUtcNow();
        var screen = await RootOf(session);
        h.Clock.Advance(TimeSpan.FromMilliseconds(30));

        await session.PerformAsync(
            screen,
            new LocatorAction.Swipe(ScrollDirection.Down, 0.5, TimeSpan.FromMilliseconds(400)),
            OperationContext.Test,
            CancellationToken.None
        );

        Assert.Equal(TimeSpan.FromMilliseconds(120), h.Clock.GetUtcNow() - dismissedAt);
        JsonAssert.Args("""{"x":195,"y":633,"dx":0,"dy":-422,"durationMs":400}""", h.Fake.LastArgs("interactions.pan"));
    }

    [Fact]
    public async Task Counts_a_back_home_remote_or_hardware_button_press_shake_lock_unlock_alert_keyboard_rotation_fold_or_locale_change_as_an_action_so_a_control_that_arrives_with_it_waits_out_the_transition_budget()
    {
        var h = Harness.Create(options => options with { TransitionMilliseconds = 120 });
        var session = await OpenAttempt(h);
        await Observed(session, "Back");
        var device = session.Device;
        Func<Task>[] changes =
        [
            () => device.BackAsync(),
            () => device.HomeAsync(),
            () => device.PressRemoteAsync(RemoteKey.Menu),
            () => RemoteTool(h, "select"),
            () => device.PressButtonAsync(HardwareButton.VolumeUp),
            () => device.ShakeAsync(),
            () => device.LockAsync(),
            () => device.UnlockAsync(),
            () => device.AlertAsync(AlertAction.Accept),
            () => device.DismissKeyboardAsync(),
            () => device.SetOrientationAsync(DeviceOrientation.LandscapeLeft),
            () => device.FoldAsync(FoldPose.HalfOpen),
            () => device.SetLocaleAsync("fr-FR"),
        ];
        foreach (var change in changes)
        {
            h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => FakeDeviceClient.SettingsSnapshot());
            await Observed(session, "Back");
            await change();

            // The next look shows a control that was not there before the change: the screen it revealed.
            h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => FakeDeviceClient.SettingsSnapshotWith(Submit()));
            var delays = h.Delays.Count;
            await Tap(session, await Observed(session, "Submit"));
            Assert.True(h.Delays.Skip(delays).Sum(delay => delay.TotalMilliseconds) >= 100);
            JsonAssert.Args("""{"ref":"@e11"}""", h.Fake.LastArgs("interactions.press"));
        }

        // Reads leave the budget alone: clipboard and isLocked change no screen.
        h.Fake.Respond(DeviceMethods.CommandLockScreen, _ => new JsonObject
        {
            ["action"] = "lock-screen",
            ["state"] = "unlocked",
            ["message"] = "Screen is unlocked",
        });
        h.Clock.Advance(TimeSpan.FromMilliseconds(100));
        await device.ClipboardAsync();
        Assert.False(await device.IsLockedAsync());
        var read = h.Delays.Count;
        await Tap(session, await Observed(session, "Submit"));
        Assert.Equal(read, h.Delays.Count);
    }

    [Fact]
    public async Task Reads_the_harness_signal_per_call_so_teardown_after_a_body_timeout_still_drives_the_device()
    {
        var h = Harness.Create();
        var session = await OpenAttempt(h);
        var device = session.Device;

        // The body's signal is dead...
        using var timedOut = new CancellationTokenSource();
        await timedOut.CancelAsync();
        var failure = await Assert.ThrowsAsync<EngineException>(() => device.HomeAsync(timedOut.Token));
        Assert.Equal("CANCELLED", failure.Code);

        // ...and the same fixture instance follows the harness into the afterEach budget.
        await device.HomeAsync(CancellationToken.None);
        Assert.Single(h.Fake.Methods(), "command.home");
    }

    [Theory]
    [InlineData(HardwareButton.VolumeUp, "volume-up")]
    [InlineData(HardwareButton.VolumeDown, "volume-down")]
    [InlineData(HardwareButton.Power, "power")]
    public async Task ContextPressButton_presses_that_agent_device_hardware_button_on_the_selected_device(
        HardwareButton button,
        string name
    )
    {
        var h = Harness.Create(
            options => options with { Platform = MobilePlatform.Android, Device = "emulator-5554" },
            true,
            app => app with { BundleId = "com.example.app" }
        );
        var session = await OpenAttempt(h);
        var before = h.Fake.Calls.Count;
        await session.Device.PressButtonAsync(button);
        JsonAssert.Calls(
            h.Fake.Calls,
            before,
            ("command.hardwareButton", $$"""{"platform":"android","serial":"emulator-5554","button":"{{name}}"}""")
        );
    }

    // Upstream also refuses text names such as "VolumeUp" and "mute"; a HardwareButton enum cannot hold those, so only a value outside the enum reaches this check.
    [Theory]
    [InlineData(3)]
    [InlineData(-1)]
    [InlineData(99)]
    public async Task Partial_ContextPressButton_refuses_a_name_outside_the_list_before_any_device_call(int value)
    {
        var h = Harness.Create();
        var session = await OpenAttempt(h);
        var before = h.Fake.Calls.Count;
        var failure = await Assert.ThrowsAsync<TestException>(() =>
            session.Device.PressButtonAsync((HardwareButton)value)
        );
        Assert.Equal("INVALID_ARGUMENT", failure.Code);
        Assert.Contains("not a hardware button; press one of volume-up, volume-down, power", failure.Message);
        Assert.Equal(before, h.Fake.Calls.Count);
    }

    [Fact]
    public async Task Maps_agent_devices_refusal_of_a_simulators_hardware_button_to_UNSUPPORTED_CAPABILITY_with_its_hint()
    {
        var h = Harness.Create();
        var session = await OpenAttempt(h);

        // agent-device 0.21.42's own refusal on an iOS simulator, as an iPhone 18 Pro simulator returned it.
        const string hint =
            "hardware-button volume is supported on physical iPhone and iPad; iOS Simulators refuse because XCUIDevice exposes no volume press there.";
        h.Fake.Respond(DeviceMethods.CommandHardwareButton, _ =>
            throw new AgentDeviceError(
                "UNSUPPORTED_OPERATION",
                "hardware-button is not supported on this device",
                new Dictionary<string, object?> { ["reason"] = "unsupported-device-kind", ["hint"] = hint }
            )
        );
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            session.Device.PressButtonAsync(HardwareButton.VolumeUp)
        );
        Assert.Equal("UNSUPPORTED_CAPABILITY", failure.Code);
        Assert.Contains(hint, failure.Message);
        Assert.Contains("command.hardwareButton", h.Fake.Methods());
    }

    [Theory]
    [InlineData(RemoteKey.Up, "up")]
    [InlineData(RemoteKey.Down, "down")]
    [InlineData(RemoteKey.Left, "left")]
    [InlineData(RemoteKey.Right, "right")]
    [InlineData(RemoteKey.Select, "select")]
    [InlineData(RemoteKey.Back, "back")]
    [InlineData(RemoteKey.Menu, "menu")]
    [InlineData(RemoteKey.Home, "home")]
    [InlineData(RemoteKey.Play, "media-play")]
    [InlineData(RemoteKey.Pause, "media-pause")]
    [InlineData(RemoteKey.PlayPause, "media-play-pause")]
    [InlineData(RemoteKey.Stop, "media-stop")]
    [InlineData(RemoteKey.Rewind, "media-rewind")]
    [InlineData(RemoteKey.FastForward, "media-fast-forward")]
    [InlineData(RemoteKey.Next, "media-next")]
    [InlineData(RemoteKey.Previous, "media-previous")]
    public async Task ContextPressRemote_presses_the_agent_device_tv_remote_button(RemoteKey key, string button)
    {
        var h = Harness.Create();
        var session = await OpenAttempt(h);
        var before = h.Fake.Calls.Count;
        await session.Device.PressRemoteAsync(key);
        JsonAssert.Calls(h.Fake.Calls, before, ("command.tvRemote", $$"""{"platform":"ios","button":"{{button}}"}"""));
    }

    // Upstream reads the labels off the declared `keyboard.type` and `keyboard.press` operations. The port records each fixture call as a step, so the labels are read off the steps. The null and numeric labels upstream checks cannot be passed to a string parameter.
    [Fact]
    public async Task ContextKeyboard_types_and_presses_into_the_focused_field_labelling_each_step_without_the_text()
    {
        var (h, session, screen) = await WithSteps();
        var device = session.Device;
        var before = h.Fake.Calls.Count;
        await device.Keyboard.TypeAsync("hello");
        await device.Keyboard.PressAsync("Backspace");
        await device.Keyboard.PressAsync("Enter");
        JsonAssert.Calls(
            h.Fake.Calls,
            before,
            ("interactions.type", """{"text":"hello"}"""),
            ("interactions.type", """{"text":"\b"}"""),
            ("command.keyboard", """{"action":"enter"}""")
        );
        Assert.Equal("5 chars", screen.Steps!.All()[^3].Label);
        Assert.Equal("Backspace", screen.Steps!.All()[^2].Label);
        await device.Keyboard.PressAsync("a");
        // A character is typed input, so its label keeps only the length.
        Assert.Equal("1 chars", screen.Steps!.All()[^1].Label);
        await device.Keyboard.PressAsync("7");
        await Assert.ThrowsAsync<TestException>(() => device.Keyboard.PressAsync("hunter2"));
        Assert.Equal("7 chars", screen.Steps!.All()[^1].Label);
    }

    [Theory]
    [InlineData("Tab", "UNSUPPORTED_CAPABILITY")]
    [InlineData("Control+a", "UNSUPPORTED_CAPABILITY")]
    [InlineData("Backspace2", "INVALID_ARGUMENT")]
    [InlineData("", "INVALID_ARGUMENT")]
    public async Task Partial_ContextKeyboardPress_fails_before_any_device_call(string key, string code)
    {
        var h = Harness.Create();
        var session = await OpenAttempt(h);
        var before = h.Fake.Calls.Count;
        var failure = await Assert.ThrowsAnyAsync<Exception>(() => session.Device.Keyboard.PressAsync(key));
        Assert.Equal(code, failure is TestException test ? test.Code : ((EngineException)failure).Code);
        Assert.Equal(before, h.Fake.Calls.Count);
    }

    [Fact]
    public async Task ContextKeyboardPress_names_a_string_that_is_no_key_by_its_length_only_since_it_may_be_typed_input()
    {
        var h = Harness.Create();
        var session = await OpenAttempt(h);
        var failure = await Assert.ThrowsAsync<TestException>(() => session.Device.Keyboard.PressAsync("hunter2"));
        Assert.Equal("INVALID_ARGUMENT", failure.Code);
        Assert.Contains("a string of 7 chars", failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("hunter2", failure.Message, StringComparison.Ordinal);
    }

    // Upstream also refuses text names such as "Menu" and "toString"; a RemoteKey enum cannot hold those, so only a value outside the enum reaches this check.
    [Theory]
    [InlineData(16)]
    [InlineData(-1)]
    [InlineData(99)]
    public async Task Partial_ContextPressRemote_refuses_a_name_outside_the_list_before_any_device_call(int value)
    {
        var h = Harness.Create();
        var session = await OpenAttempt(h);
        var before = h.Fake.Calls.Count;
        var failure = await Assert.ThrowsAsync<TestException>(() => session.Device.PressRemoteAsync((RemoteKey)value));
        Assert.Equal("INVALID_ARGUMENT", failure.Code);
        Assert.Contains(
            "not a remote key; press one of up, down, left, right, select, back, menu, home, play",
            failure.Message
        );
        Assert.Equal(before, h.Fake.Calls.Count);
    }

    [Fact]
    public async Task Fails_a_remote_key_the_device_has_no_button_for_with_UNSUPPORTED_CAPABILITY()
    {
        var h = Harness.Create();
        var session = await OpenAttempt(h);
        h.Fake.Respond(DeviceMethods.CommandTvRemote, _ =>
            throw new AgentDeviceError("UNSUPPORTED_OPERATION", "tv-remote is not supported on this device")
        );
        var failure = await Assert.ThrowsAsync<EngineException>(() => session.Device.PressRemoteAsync(RemoteKey.Menu));
        Assert.Equal("UNSUPPORTED_CAPABILITY", failure.Code);
        Assert.Contains("command.tvRemote", h.Fake.Methods());
    }

    [Fact]
    public async Task Sets_the_device_locale_through_agent_device_and_puts_back_the_one_it_replaced_when_the_attempt_ends()
    {
        var h = Android("com.example.app");
        Queue<string> previous = new(["de-DE", "fr-FR"]);
        h.Fake.Respond(DeviceMethods.SettingsUpdate, args =>
            args?["setting"]?.GetValue<string>() == "locale"
                ? LocaleResult(args, previous.TryDequeue(out var held) ? held : null)
                : new JsonObject()
        );
        var session = await OpenAttempt(h);
        var before = h.Fake.Calls.Count;
        await session.Device.SetLocaleAsync("fr-fr");
        await session.Device.SetLocaleAsync("zh-hans-cn");
        await h.Engine.EndAttemptAsync(TimeSpan.FromSeconds(5), CancellationToken.None);

        // A later attempt that changes nothing restores nothing.
        await h.Boot();
        await h.Engine.EndAttemptAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
        JsonAssert.Calls(
            h.Fake.Calls,
            before,
            ("settings.update", """{"platform":"android","setting":"locale","state":"fr-FR"}"""),
            ("settings.update", """{"platform":"android","setting":"locale","state":"zh-Hans-CN"}"""),
            // The locale before the attempt's first change, not the one before its last.
            ("settings.update", """{"platform":"android","setting":"locale","state":"de-DE"}""")
        );
    }

    [Fact]
    public async Task Resets_the_locale_when_agent_device_reported_none_before_and_retries_a_failed_restore_before_the_next_attempt_runs()
    {
        var h = Harness.Create();
        var refuse = true;
        h.Fake.Respond(DeviceMethods.SettingsUpdate, args =>
        {
            if (args?["state"]?.GetValue<string>() == "reset" && refuse)
            {
                refuse = false;
                throw new AgentDeviceError("COMMAND_FAILED", "simctl spawn failed");
            }

            return LocaleResult(args, null);
        });
        var session = await OpenAttempt(h);
        var before = h.Fake.Calls.Count;
        await session.Device.SetLocaleAsync("ja");
        var ending = await Assert.ThrowsAsync<EngineException>(() =>
            h.Engine.EndAttemptAsync(TimeSpan.FromSeconds(5), CancellationToken.None)
        );
        Assert.Equal("ENGINE_FAILURE", ending.Code);
        await h.Boot();

        // The retry went out before the second attempt's test could run in Japanese.
        var started = h.Fake.Calls.Count;
        await h.Engine.EndAttemptAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
        Assert.Equal(started, h.Fake.Calls.Count);
        Assert.Equal("settings.update:ja,settings.update:reset,settings.update:reset", LocaleCalls(h, before));
    }

    [Fact]
    public async Task Puts_back_a_locale_whose_change_landed_after_its_caller_gave_up()
    {
        var h = Android("com.example.app");
        var land = new TaskCompletionSource<JsonNode?>();
        h.Fake.RespondAsync(DeviceMethods.SettingsUpdate, (args, _) =>
            args?["state"]?.GetValue<string>() == "fr-FR"
                ? land.Task
                : Task.FromResult<JsonNode?>(LocaleResult(args, "de-DE"))
        );
        var session = await OpenAttempt(h);
        var before = h.Fake.Calls.Count;
        using var abandon = new CancellationTokenSource();
        var change = session.Device.SetLocaleAsync("fr-FR", abandon.Token);
        while (h.Fake.Calls.Count == before)
        {
            await Task.Delay(5);
        }

        await abandon.CancelAsync();
        await Assert.ThrowsAnyAsync<Exception>(() => change);
        var ending = h.Engine.EndAttemptAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
        await Task.Delay(50);

        // Nothing is restored while the change is still on its way.
        Assert.Equal(before + 1, h.Fake.Calls.Count);
        land.SetResult(LocaleResult(new JsonObject { ["state"] = "fr-FR" }, "de-DE"));
        await ending;
        Assert.Equal("settings.update:fr-FR,settings.update:de-DE", LocaleCalls(h, before));
    }

    [Fact]
    public async Task Tries_a_restore_the_attempt_could_not_make_once_more_when_the_worker_is_disposed_before_the_session_closes()
    {
        var h = Harness.Create();
        var refusals = 1;
        h.Fake.Respond(DeviceMethods.SettingsUpdate, args =>
        {
            if (args?["state"]?.GetValue<string>() == "en-GB" && refusals-- > 0)
            {
                throw new AgentDeviceError("COMMAND_FAILED", "simctl spawn failed");
            }

            return LocaleResult(args, "en-GB");
        });
        var session = await OpenAttempt(h);
        var before = h.Fake.Calls.Count;
        await session.Device.SetLocaleAsync("fr-FR");
        await Assert.ThrowsAsync<EngineException>(() =>
            h.Engine.EndAttemptAsync(TimeSpan.FromSeconds(5), CancellationToken.None)
        );

        // An odd budget halves to a fraction, which a timeout must not refuse.
        await h.Engine.DisposeAsync(TimeSpan.FromMilliseconds(5001), CancellationToken.None);
        Assert.Equal(
            "settings.update:fr-FR,settings.update:en-GB,settings.update:en-GB,sessions.close:",
            LocaleCalls(h, before)
        );
    }

    [Fact]
    public async Task Refuses_a_locale_that_is_not_a_language_script_and_region_tag_before_any_device_command()
    {
        var h = Harness.Create();
        var session = await OpenAttempt(h);
        var before = h.Fake.Calls.Count;
        foreach (var locale in new string?[] { "en_US", "de-DE-u-co-phonebk", "sl-rozaj", "", "not a locale", null })
        {
            var refused = await Assert.ThrowsAsync<TestException>(() => session.Device.SetLocaleAsync(locale!));
            Assert.Equal("INVALID_ARGUMENT", refused.Code);
        }

        await h.Engine.EndAttemptAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
        Assert.Equal(before, h.Fake.Calls.Count);
    }

    private static Task Tap(DeviceSession session, SemanticNode node) =>
        session.PerformAsync(node, new LocatorAction.Tap(), OperationContext.Test, CancellationToken.None);

    /// <summary>One <c>tv_remote</c> call, as the agent makes it.</summary>
    private static Task<string> RemoteTool(Harness h, string key) =>
        MobileTools
            .TvTools(h.Engine)["tv_remote"]
            .ExecuteAsync(new JsonObject { ["key"] = key }, CancellationToken.None);

    private static Harness Android(string? bundleId = null, bool pinned = true) =>
        Harness.Create(
            options => options with { Platform = MobilePlatform.Android },
            pinned,
            app => bundleId is null ? app : app with { BundleId = bundleId }
        );

    private static async Task<(Harness H, DeviceSession Session, Screen Screen)> WithSteps()
    {
        var h = Harness.Create();
        var session = await OpenAttempt(h);
        var screen = new Screen(
            session.ObserveAsync,
            session.PerformAsync,
            () => CancellationToken.None,
            () => { },
            TimeSpan.FromSeconds(5),
            TimeSpan.FromSeconds(5),
            locate: async (expression, timeout, token) =>
                (await session.LocateAsync(expression, timeout, token)).ToArray()
        )
        {
            Steps = new StepRecorder("attempt"),
        };
        ((IEngineFixtureHost)session).CreateFixtures(new EngineFixtureContext(screen));
        return (h, session, screen);
    }

    private static JsonObject LocaleResult(JsonObject? args, string? previous) =>
        new() { ["locale"] = args?["state"]?.DeepClone(), ["previousLocale"] = previous };

    private static string LocaleCalls(Harness h, int skip) =>
        string.Join(
            ",",
            h.Fake.Calls.Skip(skip).Select(call => call.Method + ":" + call.Args?["state"]?.GetValue<string>())
        );

    private static async Task<EngineHandle> Started(Harness harness)
    {
        var handle = MobileEngine.BuildEngine(harness.Engine.Runtime);
        await handle.Init!(
            new EngineInitInfo
            {
                RunId = "run",
                TargetName = "ios",
                WorkerSlot = 0,
                Env = new Dictionary<string, string?>(),
                ProjectRoot = harness.Root,
                Log = _ => { },
            }
        );
        await handle.StartAttempt!(
            new EngineAttemptContext
            {
                AttemptId = "a1",
                ArtifactsDir = Path.Combine(harness.Root, "artifacts"),
                ResolveSecret = (_, _) => throw new InvalidOperationException("no secrets"),
                AppLog = _ => { },
                Navigation = _ => { },
                Environment = _ => { },
            }
        );
        return handle;
    }

    private static async Task Ended(EngineHandle handle)
    {
        await handle.EndAttempt!(new EngineCleanupContext(CancellationToken.None, TimeSpan.FromSeconds(5)));
        await handle.Dispose!(
            new EngineDisposeContext { CleanupTimeout = TimeSpan.FromSeconds(5), Signal = CancellationToken.None }
        );
    }
}
