// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;
using static E2E.Mobile.Tests.EngineAttach.AttachFixture;

namespace E2E.Mobile.Tests.EngineAttach;

/// <summary>Upstream's <c>describe('a worker on an attached session')</c> of <c>engine-attach.test.ts</c>.</summary>
public sealed class AWorkerOnAnAttachedSessionTests : IDisposable
{
    private readonly string _artifactsDir = Directory.CreateTempSubdirectory("e2e-mobile-attach-").FullName;

    public void Dispose() => Directory.Delete(_artifactsDir, recursive: true);

    /// <summary>A worker started on the resource <c>provision</c> gave, with an attempt open on it.</summary>
    private async Task<(Harness H, DeviceSession Session, MobilePrepareResult Prepared)> Worker(
        Func<MobileOptions, MobileOptions>? configure = null,
        Action<Harness>? script = null
    )
    {
        var h = Attached(Listed(Open("mine")), configure);
        script?.Invoke(h);
        var prepared = await PrepareAsync(h);
        return (h, await OpenAsync(h, prepared, _artifactsDir), prepared);
    }

    private static JsonObject Opened() =>
        new()
        {
            ["session"] = "mine",
            ["appName"] = "Settings",
            ["appBundleId"] = "com.apple.Preferences",
        };

    private static int Stops(Harness h) =>
        h.Fake.Calls.Count(call =>
            call.Method == DeviceMethods.RecordingRecord && call.Args?["action"]?.GetValue<string>() == "stop"
        );

    private static int Records(Harness h) => Count(h, DeviceMethods.RecordingRecord);

    private static string ActionOf(JsonObject? args) => args?["action"]?.GetValue<string>() ?? "";

    private static JsonObject LocaleResult(JsonObject? args, string? previous) =>
        new() { ["locale"] = args?["state"]?.DeepClone(), ["previousLocale"] = previous };

    [Fact]
    public async Task Starts_on_the_sessions_device_without_a_boot_or_a_daemon_start_and_launches_the_app_in_the_session()
    {
        var (h, session, _) = await Worker();
        Assert.Equal(new BoundDevice("mine", Udid, "iPhone 17"), session.Surface.BoundDevice);
        Assert.Contains("mine", h.ClientSessions);

        // A relaunch works as on any session.
        await session.RestartAsync(CancellationToken.None);
        var launch = h.Fake.LastArgs(DeviceMethods.AppsOpen)!;
        Assert.Equal("Settings", launch["app"]!.GetValue<string>());
        Assert.Equal("ios", launch["platform"]!.GetValue<string>());
        Assert.Equal(Udid, launch["udid"]!.GetValue<string>());
        Assert.True(launch["relaunch"]!.GetValue<bool>());
        Untouched(h);

        // A launch override naming the attached device with different case still matches the primary surface.
        var cased = Attached(Listed(Open("mine")));
        var prep = await PrepareAsync(cased, overrides: new MobileLaunchOptions { Device = "iphone 17" });
        var handle = await OpenAsync(
            cased,
            prep,
            _artifactsDir,
            overrides: new MobileLaunchOptions { Device = "iphone 17" }
        );
        Assert.Equal("mine", handle.Surface.BoundDevice.Session);
        Assert.Equal(0, Count(cased, "devices.boot"));
        await handle.DisposeAsync();
        await DisposeWorkersAsync(cased);
        Assert.Equal(0, Count(cased, "sessions.close"));
    }

    [Fact]
    public async Task Refuses_app_close_which_would_end_the_session_without_a_device_command()
    {
        var (h, session, _) = await Worker();
        var before = h.Fake.Calls.Count;
        var failure = await Assert.ThrowsAsync<EngineException>(() => session.CloseAppAsync(CancellationToken.None));
        Assert.Equal("UNSUPPORTED_CAPABILITY", failure.Code);
        Assert.Contains(
            "app.close() would end agent-device session \"mine\", which this run attached to and does not own; relaunch with app.open({ restart: true }) instead",
            failure.Message
        );
        Assert.DoesNotContain("apps.close", h.Fake.Methods().Skip(before));
        Assert.Equal(0, Count(h, "sessions.close"));
    }

    [Fact]
    public async Task Never_closes_the_session_on_dispose_with_or_without_a_replacement_worker_and_still_puts_back_a_changed_locale()
    {
        foreach (
            var reuse in new CancellationToken?[]
            {
                null,
                new CancellationTokenSource().Token,
                new CancellationToken(true),
            }
        )
        {
            var (h, session, _) = await Worker();
            await session.DisposeAsync();
            await h.Engine.DisposeAsync(TimeSpan.FromSeconds(5), reuse, CancellationToken.None);
            Assert.Equal(0, Count(h, "sessions.close"));
        }

        using var revoked = new CancellationTokenSource();
        var (revokedHarness, _, _) = await Worker();
        await revokedHarness.Engine.DisposeAsync(TimeSpan.FromSeconds(5), revoked.Token, CancellationToken.None);
        await revoked.CancelAsync();
        await Task.Yield();
        Assert.Equal(0, Count(revokedHarness, "sessions.close"));

        var (localized, localizedSession, _) = await Worker(script: h =>
            h.Fake.Respond(DeviceMethods.SettingsUpdate, args => LocaleResult(args, "en-US"))
        );
        await localizedSession.Device.SetLocaleAsync("fr-FR");
        await DisposeWorkersAsync(localized);
        var restore = localized.Fake.LastArgs(DeviceMethods.SettingsUpdate)!;
        Assert.Equal("locale", restore["setting"]!.GetValue<string>());
        Assert.Equal("en-US", restore["state"]!.GetValue<string>());
        Assert.Equal(0, Count(localized, "sessions.close"));
    }

    [Fact]
    public async Task Stops_a_recording_the_last_handle_left_with_the_recorder_never_by_closing_the_session_and_fails_the_launch_when_it_will_not_stop()
    {
        var refuse = true;
        var (h, session, prepared) = await Worker(script: harness =>
            harness.Fake.Respond(DeviceMethods.RecordingRecord, args =>
            {
                if (ActionOf(args) == "start")
                {
                    return new JsonObject { ["recording"] = "started" };
                }

                return refuse
                    ? throw new AgentDeviceError("COMMAND_FAILED", "recorder busy")
                    : new JsonObject { ["recording"] = "stopped" };
            })
        );
        await session.StartVideoAsync(CancellationToken.None);

        // Recording commands on an attached session omit device selectors so a missing session fails instead of creating a recordOnlySession.
        var start = h.Fake.LastArgs(DeviceMethods.RecordingRecord)!;
        Assert.False(start.ContainsKey("udid"));
        Assert.False(start.ContainsKey("platform"));

        // The close's own stop fails, so the recording dangles into the next handle.
        await session.DisposeAsync();
        var reopened = await Assert.ThrowsAsync<EngineException>(() => OpenAsync(h, prepared, _artifactsDir));
        Assert.Equal("ENGINE_FAILURE", reopened.Code);
        Assert.Contains("this run does not reset a session it attached to", reopened.Message);
        refuse = false;
        var stops = Records(h);
        await OpenAsync(h, prepared, _artifactsDir);
        Assert.Equal(stops + 1, Records(h));
        Assert.Equal("""{"action":"stop"}""", h.Fake.LastArgs(DeviceMethods.RecordingRecord)!.ToJsonString());
        Assert.Equal(0, Count(h, "sessions.close"));

        // Disposing the worker with a recording still dangling stops it without closing the session.
        var failCloseStop = true;
        var (h2, session2, _) = await Worker(script: harness =>
            harness.Fake.Respond(DeviceMethods.RecordingRecord, args =>
            {
                if (ActionOf(args) == "start")
                {
                    return new JsonObject { ["recording"] = "started" };
                }

                if (failCloseStop)
                {
                    failCloseStop = false;
                    throw new AgentDeviceError("COMMAND_FAILED", "recorder busy");
                }

                return new JsonObject { ["recording"] = "stopped" };
            })
        );
        await session2.StartVideoAsync(CancellationToken.None);
        await session2.DisposeAsync();
        var stopsBeforeDispose = Records(h2);
        await DisposeWorkersAsync(h2);
        Assert.Equal(stopsBeforeDispose + 1, Records(h2));
        Assert.Equal("""{"action":"stop"}""", h2.Fake.LastArgs(DeviceMethods.RecordingRecord)!.ToJsonString());
        Assert.Equal(0, Count(h2, "sessions.close"));

        // If stopping the dangling recording fails at dispose too, the failure is reported and the session still stays open.
        var (h3, session3, _) = await Worker(script: harness =>
            harness.Fake.Respond(DeviceMethods.RecordingRecord, args =>
                ActionOf(args) == "start"
                    ? new JsonObject { ["recording"] = "started" }
                    : throw new AgentDeviceError("COMMAND_FAILED", "recorder wedged")
            )
        );
        await session3.StartVideoAsync(CancellationToken.None);
        await session3.DisposeAsync();
        var wedged = await Assert.ThrowsAsync<EngineException>(() => DisposeWorkersAsync(h3));
        Assert.Equal("ENGINE_FAILURE", wedged.Code);
        Assert.Contains(
            "could not stop video recording on attached session \"mine\" before worker dispose",
            wedged.Message
        );
        Assert.Equal(0, Count(h3, "sessions.close"));
    }

    [Fact]
    public async Task Never_stops_the_owners_recording_when_startVideo_is_refused_already_recording_or_rejected_late_after_abort()
    {
        var (h, session, _) = await Worker(script: harness =>
            harness.Fake.Respond(DeviceMethods.RecordingRecord, args =>
                ActionOf(args) == "start"
                    ? throw new AgentDeviceError("INVALID_ARGS", "recording already in progress")
                    : new JsonObject { ["recording"] = "stopped" }
            )
        );
        var refused = await Assert.ThrowsAsync<EngineException>(() => session.StartVideoAsync(CancellationToken.None));
        Assert.Contains("recording already in progress", refused.Message);
        Assert.Empty(await session.StopVideoAsync(CancellationToken.None));
        await session.DisposeAsync();
        await DisposeWorkersAsync(h);
        Assert.Equal(0, Stops(h));
        Assert.Equal(0, Count(h, "sessions.close"));

        // Start cancelled before the daemon rejects late: cleanup still sends no `record stop`.
        var rejectStart = new TaskCompletionSource<JsonNode?>();
        var (h2, session2, _) = await Worker(script: harness =>
            harness.Fake.RespondAsync(DeviceMethods.RecordingRecord, (args, _) =>
                ActionOf(args) == "start" ? rejectStart.Task : Task.FromResult<JsonNode?>(new JsonObject())
            )
        );
        using var controller = new CancellationTokenSource();
        var pending = session2.StartVideoAsync(controller.Token);
        await Eventually(() => Records(h2) > 0);
        await controller.CancelAsync();
        Assert.Equal("CANCELLED", (await Assert.ThrowsAsync<EngineException>(() => pending)).Code);
        rejectStart.SetException(new AgentDeviceError("INVALID_ARGS", "recording already in progress"));
        await Eventually(() => h2.Engine.Runtime.WorkerOf("ios", null, 0, null).Recording is null);
        await session2.DisposeAsync();
        await DisposeWorkersAsync(h2);
        Assert.Equal(0, Stops(h2));

        // Start still pending when dispose's budget expires, then succeeds later: the captured client stops it.
        var resolveStart = new TaskCompletionSource<JsonNode?>();
        var (h3, session3, _) = await Worker(script: harness =>
            harness.Fake.RespondAsync(DeviceMethods.RecordingRecord, (args, _) =>
                ActionOf(args) == "start"
                    ? resolveStart.Task
                    : Task.FromResult<JsonNode?>(new JsonObject { ["recording"] = "stopped" })
            )
        );
        using var startCancel = new CancellationTokenSource();
        var late = session3.StartVideoAsync(startCancel.Token);
        await Eventually(() => Records(h3) > 0);
        await startCancel.CancelAsync();
        Assert.Equal("CANCELLED", (await Assert.ThrowsAsync<EngineException>(() => late)).Code);
        using var expired = new CancellationTokenSource();
        await expired.CancelAsync();
        await DisposeWorkersAsync(h3, expired.Token);
        Assert.Equal(0, Stops(h3));
        resolveStart.SetResult(new JsonObject { ["recording"] = "started" });
        await Eventually(() => Stops(h3) == 1);
        Assert.Equal("""{"action":"stop"}""", h3.Fake.LastArgs(DeviceMethods.RecordingRecord)!.ToJsonString());
        Assert.Equal(0, Count(h3, "sessions.close"));

        // When a confirmed recording exists and a slow in-flight command exhausts the drain half-budget,
        // dispose still stops the recording using the remaining outer cleanup budget.
        var finishRead = new TaskCompletionSource<JsonNode?>();
        var (h4, session4, _) = await Worker(script: harness =>
        {
            harness.Fake.Respond(DeviceMethods.RecordingRecord, args => new JsonObject
            {
                ["recording"] = ActionOf(args) == "start" ? "started" : "stopped",
            });
            harness.Fake.RespondAsync(DeviceMethods.AppsOpen, (_, _) => finishRead.Task);
        });
        await session4.StartVideoAsync(CancellationToken.None);
        using var readCancel = new CancellationTokenSource();
        var pendingOpen = session4.RestartAsync(readCancel.Token);
        await Eventually(() => Count(h4, "apps.open") > 0);
        await readCancel.CancelAsync();
        Assert.Equal("CANCELLED", (await Assert.ThrowsAsync<EngineException>(() => pendingOpen)).Code);
        await DisposeWorkersAsync(h4, timeout: TimeSpan.FromMilliseconds(20));
        Assert.Equal(1, Stops(h4));
        finishRead.SetResult(Opened());
        await h4.Engine.FinishAsync(Harness.FinishInfo(), CancellationToken.None);
        await Eventually(() => !MobileAttach.ClaimKeys.Contains(MobileAttach.ClaimKey(h4.Engine.Runtime, "mine")));

        // If a late post-dispose stop rejects, a warning naming the session is written to stderr.
        var stderr = new StringWriter();
        var original = Console.Error;
        Console.SetError(stderr);
        try
        {
            var resolveLate = new TaskCompletionSource<JsonNode?>();
            var (h5, session5, _) = await Worker(script: harness =>
                harness.Fake.RespondAsync(DeviceMethods.RecordingRecord, (args, _) =>
                    ActionOf(args) == "start"
                        ? resolveLate.Task
                        : throw new AgentDeviceError("COMMAND_FAILED", "late stop wedged")
                )
            );
            using var c5 = new CancellationTokenSource();
            var p5 = session5.StartVideoAsync(c5.Token);
            await Eventually(() => Records(h5) > 0);
            await c5.CancelAsync();
            Assert.Equal("CANCELLED", (await Assert.ThrowsAsync<EngineException>(() => p5)).Code);
            using var exp5 = new CancellationTokenSource();
            await exp5.CancelAsync();
            await DisposeWorkersAsync(h5, exp5.Token);
            resolveLate.SetResult(new JsonObject { ["recording"] = "started" });
            await Eventually(() =>
                stderr
                    .ToString()
                    .Contains("late video recording stop failed on attached session \"mine\"", StringComparison.Ordinal)
            );
        }
        finally
        {
            Console.SetError(original);
        }
    }

    [Fact]
    public async Task Omits_the_app_close_hint_when_app_open_rejects_new_launchArguments_on_a_running_pinned_app()
    {
        var (_, session, _) = await Worker();
        await session.RestartAsync(CancellationToken.None);
        var failure = await Assert.ThrowsAsync<TestException>(() =>
            session.Surface.OpenRequestedAppAsync(
                new MobileAppOpenOptions { LaunchArguments = ["--fresh"] },
                OperationContext.Test,
                CancellationToken.None
            )
        );
        Assert.Equal("the app is already running; pass { restart: true }", failure.Message);
    }

    [Fact]
    public async Task Attaches_a_worker_started_without_provision_checked_as_provision_checks_it_and_never_closes_the_session()
    {
        var h = Attached(Listed(Open("mine")));
        var lines = new List<string>();
        var handle = await StartUnpreparedAsync(h, lines.Add);
        Assert.Equal(
            ["running inside agent-device session \"mine\" on iPhone 17, which stays open when this worker ends"],
            lines
        );
        Assert.Equal(new BoundDevice("mine", Udid, "iPhone 17"), Assert.Single(h.Engine.ActiveSurfaces).BoundDevice);
        await handle.EndAttempt!(Cleanup());
        await handle.Dispose!(
            new EngineDisposeContext { CleanupTimeout = TimeSpan.FromSeconds(5), Signal = CancellationToken.None }
        );
        Untouched(h);

        // A device another target of the run reserved, or E2E_DEVICE naming another, refuses the start.
        var reserved = Attached(Listed(Open("mine")));
        var refusal = await Assert.ThrowsAnyAsync<ConfigurationException>(() =>
            StartUnpreparedAsync(reserved, getReservedResources: () => Task.FromResult<IReadOnlyList<string>>([Udid]))
        );
        Assert.Equal("UNSUPPORTED_CAPABILITY", refusal.Code);
        var pinned = Attached(Listed(Open("mine")));
        pinned.Environment["E2E_DEVICE"] = "iPhone 16e";
        var failure = await Assert.ThrowsAnyAsync<ConfigurationException>(() => StartUnpreparedAsync(pinned));
        Assert.Equal("INVALID_CONFIG", failure.Code);
    }

    [Fact]
    public async Task Opens_a_second_context_on_another_free_device_under_a_session_of_e2es_own_and_closes_only_that_one()
    {
        var h = Attached(Listed(Open("mine")), options => options with { Devices = ["iPhone 17", "iPhone 16e"] });
        h.Fake.Respond(DeviceMethods.DevicesList, _ => new JsonArray(
            new JsonObject
            {
                ["platform"] = "ios",
                ["id"] = Udid,
                ["name"] = "iPhone 17",
                ["booted"] = true,
                ["claimedBy"] = new JsonObject { ["session"] = "mine" },
            },
            new JsonObject
            {
                ["platform"] = "ios",
                ["id"] = "U-16E",
                ["name"] = "iPhone 16e",
                ["booted"] = true,
            }
        ));
        h.Fake.Respond(DeviceMethods.DevicesBoot, args => new JsonObject
        {
            ["id"] = args?["udid"]?.DeepClone(),
            ["device"] = "iPhone 16e",
        });
        var prepared = await PrepareAsync(h);
        var env = Harness.WorkerEnv(prepared);
        var root = MobileEngine.BuildHandle(h.Engine.Runtime);
        var info = new EngineInitInfo
        {
            RunId = "run-1",
            TargetName = "ios",
            WorkerSlot = 0,
            Env = env,
            ProjectRoot = h.Root,
            Log = _ => { },
        };
        await root.Init!(info);
        await root.StartAttempt!(Attempt(h, "a1"));
        var second = root.Sibling!();
        await second.Init!(info);
        await second.StartAttempt!(Attempt(h, "a2"));
        var session = h
            .Engine.ActiveSurfaces.Single(surface => surface.BoundDevice.Session != "mine")
            .BoundDevice.Session;
        Assert.Matches(
            $"^e2e-{System.Text.RegularExpressions.Regex.Escape(SessionNames.Owner)}-ctx-[0-9a-f]{{8}}$",
            session
        );
        Assert.Equal(
            """{"platform":"ios","udid":"U-16E"}""",
            h.Fake.LastArgs(DeviceMethods.DevicesBoot)!.ToJsonString()
        );
        await second.EndAttempt!(Cleanup());
        Assert.Equal(0, Count(h, "sessions.close"));
        await root.EndAttempt!(Cleanup());
        await root.Dispose!(
            new EngineDisposeContext { CleanupTimeout = TimeSpan.FromSeconds(5), Signal = CancellationToken.None }
        );
        Assert.Equal(1, Count(h, "sessions.close"));
    }

    [Fact]
    public async Task Reclaims_a_context_session_a_dead_worker_left_beside_an_attached_session()
    {
        var h = Harness.Create(options => options with { Device = null });
        var owner = SessionNames.Owner;
        var dead = $"e2e-{owner[..owner.IndexOf('-', StringComparison.Ordinal)]}-p2000000000-ctx-0123abcd";
        h.Fake.Respond(DeviceMethods.DevicesList, _ => new JsonArray(
            new JsonObject
            {
                ["platform"] = "ios",
                ["id"] = "F",
                ["name"] = "F",
                ["booted"] = true,
                ["claimedBy"] = new JsonObject { ["session"] = dead },
            }
        ));
        Assert.Equal(["F"], Bindings(await PrepareAsync(h)).Select(binding => binding.DeviceId));
        Assert.Contains(dead, h.Sessions);
    }
}
