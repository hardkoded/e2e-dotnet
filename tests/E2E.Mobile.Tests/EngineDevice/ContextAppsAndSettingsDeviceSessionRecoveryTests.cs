// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;
using static E2E.Mobile.Tests.Screens;

namespace E2E.Mobile.Tests.EngineDevice;

/// <summary>Upstream's nested <c>describe('device session recovery before app.open()')</c> of <c>engine-device-apps.test.ts</c>.</summary>
public sealed class ContextAppsAndSettingsDeviceSessionRecoveryTests
{
    private sealed class SessionState
    {
        public bool Active { get; set; }
    }

    private static AgentDeviceError NoActiveSession(string session = "e2e-ios-0") =>
        new(
            "SESSION_NOT_FOUND",
            $"No active session \"{session}\". Run agent-device open <app> --session {session} first, or omit --session to run against a device selector."
        );

    private static async Task Eventually(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "the condition never held");
            await Task.Delay(5);
        }
    }

    /// <summary>
    /// Scripts a fake client that mirrors agent-device's session store: generic device commands reject with SESSION_NOT_FOUND until an
    /// <c>apps.open</c> opens the session, and <c>sessions.close</c> or <c>apps.close</c> removes it again.
    /// </summary>
    private static SessionState StatefulSession(Harness h)
    {
        var state = new SessionState();
        T Require<T>(Func<T> answer) => state.Active ? answer() : throw NoActiveSession();
        h.Fake.Respond(DeviceMethods.AppsOpen, args =>
        {
            var app = args?["app"]?.GetValue<string>();
            if (state.Active && app is null)
            {
                throw new AgentDeviceError(
                    "INVALID_ARGS",
                    "Session already active. Close it first or pass a new --session name."
                );
            }

            state.Active = true;
            return app is null
                ? new JsonObject { ["session"] = "s", ["identifiers"] = new JsonObject() }
                : new JsonObject
                {
                    ["session"] = "s",
                    ["appName"] = "Settings",
                    ["appBundleId"] = "com.apple.Preferences",
                    ["identifiers"] = new JsonObject(),
                };
        });
        h.Fake.Respond(DeviceMethods.SessionsClose, _ =>
        {
            state.Active = false;
            return new JsonObject();
        });
        h.Fake.Respond(DeviceMethods.AppsClose, _ =>
        {
            state.Active = false;
            return new JsonObject();
        });
        h.Fake.Respond(DeviceMethods.CommandOrientation, _ => Require(() => new JsonObject()));
        h.Fake.Respond(DeviceMethods.CommandHome, _ => Require(() => new JsonObject()));
        h.Fake.Respond(DeviceMethods.CommandLockScreen, args =>
        {
            var action = args?["action"]?.GetValue<string>() ?? "";
            return Require(() =>
                new JsonObject
                {
                    ["action"] = "lock-screen",
                    ["state"] = action == "lock" ? "locked" : "unlocked",
                    ["message"] = "done",
                }
            );
        });
        h.Fake.Respond(DeviceMethods.CommandShake, _ => Require(() => new JsonObject()));
        h.Fake.Respond(DeviceMethods.CommandFold, _ => Require(() => new JsonObject()));
        h.Fake.Respond(DeviceMethods.CommandHardwareButton, _ => Require(() => new JsonObject()));
        h.Fake.Respond(DeviceMethods.CommandTvRemote, _ => Require(() => new JsonObject()));
        h.Fake.Respond(DeviceMethods.CommandAlert, _ => Require(() => new JsonObject()));
        h.Fake.Respond(DeviceMethods.CommandClipboard, args =>
        {
            var action = args?["action"]?.GetValue<string>();
            return Require(() =>
                action == "read"
                    ? new JsonObject { ["action"] = "read", ["text"] = "copied" }
                    : new JsonObject { ["action"] = "write", ["textLength"] = 2 }
            );
        });
        h.Fake.Respond(DeviceMethods.CommandAppState, _ => Require(() =>
                new JsonObject
                {
                    ["platform"] = "ios",
                    ["appName"] = "Settings",
                    ["appBundleId"] = "com.apple.Preferences",
                }
            ));
        return state;
    }

    private static async Task<object?> Run(Device device, string name)
    {
        switch (name)
        {
            case "setOrientation":
                await device.SetOrientationAsync(DeviceOrientation.Portrait);
                return null;
            case "home":
                await device.HomeAsync();
                return null;
            case "lock":
                await device.LockAsync();
                return null;
            case "unlock":
                await device.UnlockAsync();
                return null;
            case "shake":
                await device.ShakeAsync();
                return null;
            case "fold":
                await device.FoldAsync(FoldPose.Open);
                return null;
            case "pressButton":
                await device.PressButtonAsync(HardwareButton.VolumeUp);
                return null;
            case "pressRemote":
                await device.PressRemoteAsync(RemoteKey.Home);
                return null;
            case "isLocked":
                return await device.IsLockedAsync();
            case "alert":
                await device.AlertAsync(AlertAction.Accept);
                return null;
            case "clipboard":
                return await device.ClipboardAsync();
            case "setClipboard":
                await device.SetClipboardAsync("hi");
                return null;
            default:
                throw new ArgumentOutOfRangeException(nameof(name), name, "unknown device method");
        }
    }

    private static string MethodFor(string name) =>
        name switch
        {
            "setOrientation" => DeviceMethods.CommandOrientation,
            "home" => DeviceMethods.CommandHome,
            "lock" or "unlock" or "isLocked" => DeviceMethods.CommandLockScreen,
            "shake" => DeviceMethods.CommandShake,
            "fold" => DeviceMethods.CommandFold,
            "pressButton" => DeviceMethods.CommandHardwareButton,
            "pressRemote" => DeviceMethods.CommandTvRemote,
            "alert" => DeviceMethods.CommandAlert,
            "clipboard" or "setClipboard" => DeviceMethods.CommandClipboard,
            _ => throw new ArgumentOutOfRangeException(nameof(name), name, "unknown device method"),
        };

    [Theory]
    [InlineData("setOrientation")]
    [InlineData("home")]
    [InlineData("lock")]
    [InlineData("unlock")]
    [InlineData("shake")]
    [InlineData("fold")]
    [InlineData("pressButton")]
    [InlineData("pressRemote")]
    [InlineData("isLocked")]
    [InlineData("alert")]
    [InlineData("clipboard")]
    [InlineData("setClipboard")]
    public async Task Opens_a_device_only_session_without_launching_an_app_and_retries_context_method_before_app_open(
        string name
    )
    {
        var h = Harness.Create(options => options with { Device = "iPhone 16e" });
        StatefulSession(h);
        var session = await h.Boot();
        var before = h.Fake.Calls.Count;

        object? expected = name switch
        {
            "isLocked" => false,
            "clipboard" => "copied",
            _ => null,
        };
        Assert.Equal(expected, await Run(session.Device, name));

        var method = MethodFor(name);
        var recorded = h.Fake.Calls.Skip(before).ToList();
        Assert.Equal([method, DeviceMethods.AppsOpen, method], recorded.Select(call => call.Method));
        JsonAssert.Args("""{"platform":"ios","device":"iPhone 16e","snapshot":false}""", recorded[1].Args);
        Assert.False(recorded[1].Args!.ContainsKey("app"));

        // Opening a device-only session must not satisfy requireApp(): screen reads still require app.open().
        var observed = await Assert.ThrowsAsync<EngineException>(() => session.ObserveAsync(CancellationToken.None));
        Assert.Equal("INVALID_STATE", observed.Code);
        Assert.Contains("the app is not open", observed.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Recovers_the_session_on_a_recycled_worker_after_a_failed_test_disposed_the_previous_worker()
    {
        var h = Harness.Create(
            options => options with { Device = "iPhone 16e" },
            app: app => app with { BundleId = "com.apple.Preferences" }
        );
        var state = StatefulSession(h);

        // Worker 1 opens the app, then fails and is recycled: disposing it closes the daemon session.
        var first = await OpenAttempt(h);
        Assert.True(state.Active);
        await first.DisposeAsync();
        await h.Engine.DisposeAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
        Assert.False(state.Active);

        // Worker 2 starts fresh (devices.boot only, no active session yet) and runs the next file's first test.
        var second = await h.Boot();
        Assert.False(state.Active);
        var beforeDeviceCall = h.Fake.Calls.Count;

        await second.Device.SetOrientationAsync(DeviceOrientation.Portrait);
        Assert.True(state.Active);
        JsonAssert.Calls(
            h.Fake.Calls,
            beforeDeviceCall,
            ("command.orientation", """{"platform":"ios","device":"iPhone 16e","orientation":"portrait"}"""),
            ("apps.open", """{"platform":"ios","device":"iPhone 16e","snapshot":false}"""),
            ("command.orientation", """{"platform":"ios","device":"iPhone 16e","orientation":"portrait"}""")
        );

        // Screen reads still require app.open() even after the device-only session opened.
        var observed = await Assert.ThrowsAsync<EngineException>(() => second.ObserveAsync(CancellationToken.None));
        Assert.Equal("INVALID_STATE", observed.Code);
        Assert.Contains("the app is not open", observed.Message, StringComparison.Ordinal);

        // Subsequent app.open() still launches the app fresh (relaunch: true) inside the active session.
        await second.Surface.RestartAsync(CancellationToken.None);
        JsonAssert.Args(
            """{"platform":"ios","device":"iPhone 16e","app":"com.apple.Preferences","snapshot":false,"relaunch":true}""",
            h.Fake.LastArgs(DeviceMethods.AppsOpen)
        );
        var afterOpen = await second.ObserveAsync(CancellationToken.None);
        Assert.Equal(new TraceViewport(390, 844), afterOpen.Viewport);
    }

    [Fact]
    public async Task Does_not_auto_open_a_device_session_for_context_foregroundApp()
    {
        var h = Harness.Create(options => options with { Device = "iPhone 16e" });
        StatefulSession(h);
        var session = await h.Boot();
        var before = h.Fake.Calls.Count;

        var failure = await Assert.ThrowsAsync<EngineException>(() => session.Device.ForegroundAppAsync());
        Assert.Equal("INVALID_STATE", failure.Code);
        JsonAssert.Calls(h.Fake.Calls, before, ("command.appState", "{}"));
    }

    [Fact]
    public async Task Does_not_auto_open_a_device_session_after_app_close_on_the_same_handle()
    {
        var h = Harness.Create(options => options with { Device = "iPhone 16e" });
        StatefulSession(h);
        var session = await OpenAttempt(h);
        await session.CloseAppAsync(CancellationToken.None);
        var before = h.Fake.Calls.Count;

        var locked = await Assert.ThrowsAsync<EngineException>(() => session.Device.IsLockedAsync());
        Assert.Equal("INVALID_STATE", locked.Code);
        var orientation = await Assert.ThrowsAsync<EngineException>(() =>
            session.Device.SetOrientationAsync(DeviceOrientation.Portrait)
        );
        Assert.Equal("INVALID_STATE", orientation.Code);
        JsonAssert.Calls(
            h.Fake.Calls,
            before,
            ("command.lockScreen", """{"platform":"ios","device":"iPhone 16e","action":"status"}"""),
            ("command.orientation", """{"platform":"ios","device":"iPhone 16e","orientation":"portrait"}""")
        );

        // Opening an app again clears the closed marker and restores device commands.
        await session.Surface.RestartAsync(CancellationToken.None);
        Assert.False(await session.Device.IsLockedAsync());
    }

    [Fact]
    public async Task Serializes_concurrent_device_calls_before_app_open_so_apps_open_runs_only_once()
    {
        var h = Harness.Create(options => options with { Device = "iPhone 16e" });
        h.Fake.Immediate = true;
        var openGate = new TaskCompletionSource<JsonNode?>(TaskCreationOptions.RunContinuationsAsynchronously);
        int active = 0;
        h.Fake.RespondAsync(DeviceMethods.AppsOpen, async (_, _) =>
        {
            var result = await openGate.Task.ConfigureAwait(false);
            Volatile.Write(ref active, 1);
            return result;
        });
        h.Fake.Respond(DeviceMethods.CommandOrientation, _ =>
        {
            if (Volatile.Read(ref active) == 0)
            {
                throw NoActiveSession();
            }

            return new JsonObject();
        });
        h.Fake.Respond(DeviceMethods.CommandHome, _ =>
        {
            if (Volatile.Read(ref active) == 0)
            {
                throw NoActiveSession();
            }

            return new JsonObject();
        });
        var session = await h.Boot();
        var device = session.Device;
        var before = h.Fake.Calls.Count;

        var first = device.SetOrientationAsync(DeviceOrientation.Portrait);
        var second = device.HomeAsync();
        await Eventually(() => h.Fake.Calls.Skip(before).Count(call => call.Method == DeviceMethods.AppsOpen) == 1);
        // Both concurrent device calls must have been dispatched (and refused for the missing session) before the
        // single recovery open is released, so they share that open instead of opening a second one.
        await Eventually(
            () =>
            {
                var methods = h.Fake.Calls.Skip(before).Select(call => call.Method).ToList();
                return methods.Contains(DeviceMethods.CommandOrientation) && methods.Contains(DeviceMethods.CommandHome);
            }
        );
        openGate.SetResult(new JsonObject { ["session"] = "s", ["identifiers"] = new JsonObject() });
        await Task.WhenAll(first, second);

        var opens = h.Fake.Calls.Skip(before).Where(call => call.Method == DeviceMethods.AppsOpen).ToList();
        var open = Assert.Single(opens);
        JsonAssert.Args("""{"platform":"ios","device":"iPhone 16e","snapshot":false}""", open.Args);
    }

    [Fact]
    public async Task Retries_and_succeeds_when_the_device_only_apps_open_races_with_an_already_active_session()
    {
        var h = Harness.Create(options => options with { Device = "iPhone 16e" });
        int orientationCalls = 0;
        h.Fake.Respond(DeviceMethods.CommandOrientation, _ =>
        {
            if (Interlocked.Increment(ref orientationCalls) == 1)
            {
                throw NoActiveSession();
            }

            return new JsonObject();
        });
        h.Fake.Respond(DeviceMethods.AppsOpen, _ =>
            throw new AgentDeviceError(
                "INVALID_ARGS",
                "Session already active. Close it first or pass a new --session name."
            )
        );
        var session = await h.Boot();
        var before = h.Fake.Calls.Count;

        await session.Device.SetOrientationAsync(DeviceOrientation.Portrait);
        JsonAssert.Calls(
            h.Fake.Calls,
            before,
            ("command.orientation", """{"platform":"ios","device":"iPhone 16e","orientation":"portrait"}"""),
            ("apps.open", """{"platform":"ios","device":"iPhone 16e","snapshot":false}"""),
            ("command.orientation", """{"platform":"ios","device":"iPhone 16e","orientation":"portrait"}""")
        );
    }

    [Fact]
    public async Task Cancels_promptly_if_the_signal_aborts_while_waiting_to_open_the_device_session()
    {
        var h = Harness.Create(options => options with { Device = "iPhone 16e" });
        var openGate = new TaskCompletionSource<JsonNode?>(TaskCreationOptions.RunContinuationsAsynchronously);
        h.Fake.Respond(DeviceMethods.CommandOrientation, _ => throw NoActiveSession());
        h.Fake.RespondAsync(DeviceMethods.AppsOpen, (_, _) => openGate.Task);
        var session = await h.Boot();
        using var controller = new CancellationTokenSource();

        var pending = session.Device.SetOrientationAsync(DeviceOrientation.Portrait, controller.Token);
        await Eventually(() => h.Fake.Methods().Contains(DeviceMethods.AppsOpen));
        await controller.CancelAsync();
        var failure = await Assert.ThrowsAsync<EngineException>(() => pending);
        Assert.Equal("CANCELLED", failure.Code);

        // Rejecting the abandoned open later must settle cleanly without unhandled rejections.
        openGate.SetException(new AgentDeviceError("COMMAND_FAILED", "late failure"));
        await Task.Delay(20);
    }

    [Fact]
    public async Task Keeps_context_foregroundApp_failing_with_INVALID_STATE_after_device_only_recovery_until_app_open()
    {
        var h = Harness.Create(options => options with { Device = "iPhone 16e" });
        StatefulSession(h);
        // On iOS, agent-device answers COMMAND_FAILED for appState on an identity-free device-only session.
        h.Fake.Respond(DeviceMethods.CommandAppState, _ =>
            throw new AgentDeviceError("COMMAND_FAILED", "No foreground app is tracked for this iOS session")
        );
        var session = await h.Boot();
        var device = session.Device;

        await device.SetOrientationAsync(DeviceOrientation.Portrait);
        var before = h.Fake.Calls.Count;
        var failure = await Assert.ThrowsAsync<EngineException>(() => device.ForegroundAppAsync());
        Assert.Equal("INVALID_STATE", failure.Code);
        // Refused locally without querying agent-device for the identity-free session.
        JsonAssert.Calls(h.Fake.Calls, before);

        // Once app.open() launches an app, foregroundApp() queries agent-device again.
        h.Fake.Respond(DeviceMethods.CommandAppState, _ => new JsonObject
        {
            ["appName"] = "Settings",
            ["appBundleId"] = "com.apple.Preferences",
        });
        await session.Surface.RestartAsync(CancellationToken.None);
        Assert.Equal(new ForegroundApp("Settings", "com.apple.Preferences"), await device.ForegroundAppAsync());
    }

    [Fact]
    public async Task Closes_a_late_device_only_recovery_open_after_dispose_without_closing_a_replacement_worker_session()
    {
        // Without reuseSignal (final teardown): even if dispose times out before the recovery open settles, close runs once it lands.
        var h1 = Harness.Create(options => options with { Device = "iPhone 16e" });
        var openGate1 = new TaskCompletionSource<JsonNode?>(TaskCreationOptions.RunContinuationsAsynchronously);
        h1.Fake.Respond(DeviceMethods.CommandOrientation, _ => throw NoActiveSession());
        h1.Fake.RespondAsync(DeviceMethods.AppsOpen, (_, _) => openGate1.Task);
        var session1 = await h1.Boot();
        using var stepAbort1 = new CancellationTokenSource();
        var pending1 = session1.Device.SetOrientationAsync(DeviceOrientation.Portrait, stepAbort1.Token);
        await Eventually(() => h1.Fake.Methods().Contains(DeviceMethods.AppsOpen));
        await stepAbort1.CancelAsync();
        var cancelled1 = await Assert.ThrowsAsync<EngineException>(() => pending1);
        Assert.Equal("CANCELLED", cancelled1.Code);

        using var disposeAbort1 = new CancellationTokenSource();
        var disposing1 = h1.Engine.DisposeAsync(TimeSpan.FromSeconds(5), disposeAbort1.Token);
        await disposeAbort1.CancelAsync();
        await disposing1;
        Assert.DoesNotContain(DeviceMethods.SessionsClose, h1.Fake.Methods());
        openGate1.SetResult(new JsonObject { ["session"] = "s", ["identifiers"] = new JsonObject() });
        await Eventually(() => h1.Fake.Methods().Contains(DeviceMethods.SessionsClose));

        // With a live reuseSignal (replacement worker): a late open after dispose's budget expired must not race-close the replacement's session.
        var h2 = Harness.Create(options => options with { Device = "iPhone 16e" });
        var openGate2 = new TaskCompletionSource<JsonNode?>(TaskCreationOptions.RunContinuationsAsynchronously);
        h2.Fake.Respond(DeviceMethods.CommandOrientation, _ => throw NoActiveSession());
        h2.Fake.RespondAsync(DeviceMethods.AppsOpen, (_, _) => openGate2.Task);
        var session2 = await h2.Boot();
        using var stepAbort2 = new CancellationTokenSource();
        var pending2 = session2.Device.SetOrientationAsync(DeviceOrientation.Portrait, stepAbort2.Token);
        await Eventually(() => h2.Fake.Methods().Contains(DeviceMethods.AppsOpen));
        await stepAbort2.CancelAsync();
        var cancelled2 = await Assert.ThrowsAsync<EngineException>(() => pending2);
        Assert.Equal("CANCELLED", cancelled2.Code);

        using var disposeAbort2 = new CancellationTokenSource();
        using var reuse2 = new CancellationTokenSource();
        var disposing2 = h2.Engine.DisposeAsync(TimeSpan.FromSeconds(5), reuse2.Token, disposeAbort2.Token);
        await disposeAbort2.CancelAsync();
        await disposing2;
        openGate2.SetResult(new JsonObject { ["session"] = "s", ["identifiers"] = new JsonObject() });
        await Task.Delay(50);
        Assert.DoesNotContain(DeviceMethods.SessionsClose, h2.Fake.Methods());
    }

    [Fact]
    public async Task Closes_a_device_only_recovered_session_on_app_close_and_suppresses_further_recovery_on_the_handle()
    {
        var h = Harness.Create(options => options with { Device = "iPhone 16e" });
        StatefulSession(h);
        var session = await h.Boot();
        var device = session.Device;

        await device.SetOrientationAsync(DeviceOrientation.Portrait);
        var beforeClose = h.Fake.Calls.Count;
        await session.CloseAppAsync(CancellationToken.None);
        JsonAssert.Calls(h.Fake.Calls, beforeClose, ("sessions.close", "null"));

        var afterClose = h.Fake.Calls.Count;
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            device.SetOrientationAsync(DeviceOrientation.LandscapeLeft)
        );
        Assert.Equal("INVALID_STATE", failure.Code);
        JsonAssert.Calls(
            h.Fake.Calls,
            afterClose,
            ("command.orientation", """{"platform":"ios","device":"iPhone 16e","orientation":"landscape-left"}""")
        );
    }

    [Fact]
    public async Task Propagates_missing_session_errors_instead_of_opening_an_app_less_session_when_an_app_is_already_open_on_the_handle()
    {
        var h = Harness.Create(options => options with { Device = "iPhone 16e" });
        var session = await OpenAttempt(h);
        // Simulate daemon losing the active app session after app.open() succeeded.
        h.Fake.Respond(DeviceMethods.CommandOrientation, _ => throw NoActiveSession());
        var before = h.Fake.Calls.Count;

        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            session.Device.SetOrientationAsync(DeviceOrientation.LandscapeLeft)
        );
        Assert.Equal("INVALID_STATE", failure.Code);
        JsonAssert.Calls(
            h.Fake.Calls,
            before,
            ("command.orientation", """{"platform":"ios","device":"iPhone 16e","orientation":"landscape-left"}""")
        );
    }

    [Fact]
    public async Task Preserves_deviceOnlySession_across_handle_reuse_so_foregroundApp_still_fails_with_INVALID_STATE_and_app_close_closes_the_session()
    {
        var h = Harness.Create(options => options with { Device = "iPhone 16e" });
        StatefulSession(h);
        h.Fake.Respond(DeviceMethods.CommandAppState, _ =>
            throw new AgentDeviceError("COMMAND_FAILED", "No foreground app is tracked for this iOS session")
        );
        var first = await h.Boot();

        // First handle opens a device-only session and closes without launching an app.
        await first.Device.SetOrientationAsync(DeviceOrientation.Portrait);
        await h.Engine.EndAttemptAsync(TimeSpan.FromSeconds(5), CancellationToken.None);

        // Second handle on the same worker inherits the still-open device-only session.
        var second = await h.Boot();
        var device = second.Device;
        var beforeForeground = h.Fake.Calls.Count;
        var failure = await Assert.ThrowsAsync<EngineException>(() => device.ForegroundAppAsync());
        Assert.Equal("INVALID_STATE", failure.Code);
        JsonAssert.Calls(h.Fake.Calls, beforeForeground);

        var beforeClose = h.Fake.Calls.Count;
        await second.CloseAppAsync(CancellationToken.None);
        JsonAssert.Calls(h.Fake.Calls, beforeClose, ("sessions.close", "null"));
    }

    [Fact]
    public async Task Marks_appClosed_when_app_close_is_called_on_a_fresh_handle_so_subsequent_device_commands_do_not_auto_open_a_session()
    {
        var h = Harness.Create(options => options with { Device = "iPhone 16e" });
        StatefulSession(h);
        var session = await h.Boot();
        await session.CloseAppAsync(CancellationToken.None);

        var before = h.Fake.Calls.Count;
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            session.Device.SetOrientationAsync(DeviceOrientation.Portrait)
        );
        Assert.Equal("INVALID_STATE", failure.Code);
        JsonAssert.Calls(
            h.Fake.Calls,
            before,
            ("command.orientation", """{"platform":"ios","device":"iPhone 16e","orientation":"portrait"}""")
        );
    }

    [Fact]
    public async Task Does_not_leave_appClosed_set_when_app_close_aborts_while_waiting_for_an_in_flight_recovery_open()
    {
        var h = Harness.Create(options => options with { Device = "iPhone 16e" });
        var openGate = new TaskCompletionSource<JsonNode?>(TaskCreationOptions.RunContinuationsAsynchronously);
        int hasSession = 0;
        h.Fake.Respond(DeviceMethods.CommandOrientation, _ =>
        {
            if (Volatile.Read(ref hasSession) == 0)
            {
                throw NoActiveSession();
            }

            return new JsonObject();
        });
        h.Fake.RespondAsync(DeviceMethods.AppsOpen, async (_, _) =>
        {
            var result = await openGate.Task.ConfigureAwait(false);
            Volatile.Write(ref hasSession, 1);
            return result;
        });
        var session = await h.Boot();
        var device = session.Device;

        var pendingRotate = device.SetOrientationAsync(DeviceOrientation.Portrait);
        await Eventually(() => h.Fake.Methods().Contains(DeviceMethods.AppsOpen));

        using var closeAbort = new CancellationTokenSource();
        var pendingClose = session.CloseAppAsync(closeAbort.Token);
        await Task.Delay(10);
        await closeAbort.CancelAsync();
        var closeCancelled = await Assert.ThrowsAsync<EngineException>(() => pendingClose);
        Assert.Equal("CANCELLED", closeCancelled.Code);

        // Once the recovery open finishes after the aborted close, the waiting device command still succeeds.
        openGate.SetResult(new JsonObject { ["session"] = "s", ["identifiers"] = new JsonObject() });
        await pendingRotate;
    }
}
