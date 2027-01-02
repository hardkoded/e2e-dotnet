// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;

namespace E2E.Mobile;

/// <summary>
/// Agent-side tools for device targets. Everything a model plans through beyond the grammar verbs the engine already
/// unlocks (tap, type, scroll, screenshot, tap_at, swipe_at) lives here: opening another app and system alerts.
/// Each tool is scoped to the platforms of the engines it was built from, so a mixed suite never offers it on a browser.
/// </summary>
public static class MobileTools
{
    /// <summary>
    /// Builds the tool pack for one or more device engines, keyed by tool name, for <c>AgentOptions.Tools</c>. Pass every device
    /// engine a config declares: tool names are fixed, so two packs cannot be merged, and each tool is offered only on the
    /// platforms those engines drive. At execution the pack dispatches to the session of the calling attempt, so tests that run in parallel in
    /// one process each drive their own. Mutating tools are recorded as replay gaps by the trace cache. A step that stays within the grammar verbs
    /// replays with no model turn, so prefer the target's <c>app.bundleId</c> over <c>open_app</c> when a test always starts
    /// in the same app.
    /// </summary>
    public static IReadOnlyDictionary<string, AgentTool> Create(params IEngineDefinition[] handles)
    {
        var runtimes = RequireRuntimes(handles, "mobileTools");

        var platforms = runtimes.Select(runtime => runtime.Options.Platform.WireName()).Distinct().ToList();

        MobileSurface Active() => RunningSession(runtimes);

        var tools = new (string Name, AgentTool Tool)[]
        {
            (
                "open_app",
                new AgentTool(
                    "Bring an app to the foreground. Omit app to return to the app under test, e.g. after a system sheet or another app took over the screen; pass a bundle id, package, or display name (e.g. \"Settings\") only for another app. Set relaunch to restart it fresh. Takes an app, not a URL: a link is refused.",
                    Schema(
                        new JsonObject
                        {
                            ["app"] = Primitive("string", minLength: 1),
                            ["relaunch"] = Primitive("boolean"),
                        }
                    ),
                    true,
                    async (input, token) =>
                    {
                        var app = OptionalString(input, "app");
                        var session = Active();
                        var target = app ?? AppUnderTest(session);
                        try
                        {
                            await session
                                .OpenAppAsync(
                                    target,
                                    new OpenAppOptions { Relaunch = OptionalBoolean(input, "relaunch") },
                                    token
                                )
                                .ConfigureAwait(false);
                        }
                        catch (Exception error) when (app is not null && DeviceErrors.IsAppNotInstalled(error))
                        {
                            throw new TestException(
                                "INVALID_ARGUMENT",
                                $"open {target} failed: no installed app matches that name. Omit app to return to the app under test, or pass an installed app's exact bundle id or package.",
                                error
                            );
                        }

                        return app is null ? $"Opened the app under test ({target})." : $"Opened {app}.";
                    },
                    platforms
                )
            ),
            (
                "alert",
                new AgentTool(
                    "Accept or dismiss a visible system alert or permission prompt. Use it when the alert's buttons are not listed on screen; a listed button tapped by id is the same tap and replays from the trace cache, this tool does not.",
                    Schema(
                        new JsonObject
                        {
                            ["action"] = new JsonObject
                            {
                                ["type"] = "string",
                                ["enum"] = new JsonArray("accept", "dismiss"),
                            },
                        },
                        "action"
                    ),
                    true,
                    async (input, token) =>
                    {
                        var action = RequireString(input, "action");
                        if (action is not ("accept" or "dismiss"))
                        {
                            throw new TestException("INVALID_ARGUMENT", "alert takes an action of accept or dismiss");
                        }

                        var session = Active();
                        await session
                            .DeviceCommandAsync(
                                "alert",
                                (client, signal) =>
                                    client.CallAsync(
                                        DeviceMethods.CommandAlert,
                                        session.Selection.ToArgs(("action", JsonValue.Create(action))),
                                        signal
                                    ),
                                token
                            )
                            .ConfigureAwait(false);
                        return $"Alert {action}ed.";
                    },
                    platforms
                )
            ),
        };
        return tools.ToDictionary(pair => pair.Name, pair => pair.Tool);
    }

    /// <summary>
    /// The TV remote as an agent tool, for engines that drive an Android TV or an Apple TV: pass it the same engines as
    /// <see cref="Create"/> and merge the two. It is a pack of its own, so a config with no TV offers no remote. Tools are offered by
    /// platform: when a phone target shares the TV's platform, put the pack on a named agent that the TV tests select.
    /// Upstream's <c>tvTools</c>.
    /// </summary>
    public static IReadOnlyDictionary<string, AgentTool> TvTools(params IEngineDefinition[] handles)
    {
        var runtimes = RequireRuntimes(handles, "tvTools");

        var platforms = runtimes.Select(runtime => runtime.Options.Platform.WireName()).Distinct().ToList();
        var tool = new AgentTool(
            "Press a button on the TV's remote, up to 20 times in one call. A TV has no touch screen: the D-pad (up, down, left, right) moves the focus and select activates what is focused. back and menu leave a screen, home opens the launcher, and the media keys control playback (an Apple TV has none).",
            Schema(
                new JsonObject
                {
                    ["key"] = new JsonObject
                    {
                        ["type"] = "string",
                        ["enum"] = new JsonArray([
                            .. Remote.RemoteKeys.Select(key => (JsonNode?)JsonValue.Create(key.WireName())),
                        ]),
                    },
                    ["times"] = new JsonObject
                    {
                        ["type"] = "integer",
                        ["minimum"] = 1,
                        ["maximum"] = 20,
                    },
                },
                "key"
            ),
            true,
            async (input, token) =>
            {
                var name = RequireString(input, "key");
                var key = Remote
                    .RemoteKeys.Cast<RemoteKey?>()
                    .FirstOrDefault(candidate => candidate!.Value.WireName() == name)
                    ?? throw new TestException(
                        "INVALID_ARGUMENT",
                        $"key must be one of {string.Join(", ", Remote.RemoteKeys.Select(candidate => candidate.WireName()))}"
                    );
                var times = 1;
                if (input.TryGetPropertyValue("times", out var requested))
                {
                    times =
                        requested is JsonValue value
                        && value.TryGetValue<double>(out var number)
                        && number == Math.Floor(number)
                        && number is >= 1 and <= 20
                            ? (int)number
                            : throw new TestException("INVALID_ARGUMENT", "times must be an integer from 1 to 20");
                }

                if (times is < 1 or > 20)
                {
                    throw new TestException("INVALID_ARGUMENT", "times must be an integer from 1 to 20");
                }

                var session = RunningSession(runtimes);
                for (var pressed = 0; pressed < times; pressed++)
                {
                    await session
                        .DeviceScreenCommandAsync(
                            "tv_remote",
                            (client, signal) => Remote.PressRemoteAsync(client, key, session.Selection, signal),
                            token
                        )
                        .ConfigureAwait(false);
                }

                return times == 1
                    ? $"Pressed {name} on the remote."
                    : $"Pressed {name} on the remote {times.ToString(System.Globalization.CultureInfo.InvariantCulture)} times.";
            },
            platforms
        );
        return new Dictionary<string, AgentTool> { ["tv_remote"] = tool };
    }

    /// <summary>
    /// The hinge as an agent tool, for engines that drive a foldable: the iPhone Duo simulator or a foldable Android emulator. Pass it
    /// the same engines as <see cref="Create"/> and merge the two. It is a pack of its own, so a config with no foldable offers no hinge.
    /// Tools are offered by platform: when a device without a hinge shares the foldable's platform, put the pack on a named agent that
    /// the foldable tests select, since that device answers <c>UNSUPPORTED_CAPABILITY</c>. Upstream's <c>foldTools</c>.
    /// </summary>
    public static IReadOnlyDictionary<string, AgentTool> FoldTools(params IEngineDefinition[] handles)
    {
        var runtimes = RequireRuntimes(handles, "foldTools");

        var platforms = runtimes.Select(runtime => runtime.Options.Platform.WireName()).Distinct().ToList();
        var tool = new AgentTool(
            "Fold or unfold a foldable device. closed puts the app on the outer (cover) display, open lays the inner display flat, and half-open bends it like a book. The app moves to the other display and can change its layout, so read the screen again before the next action. On the iPhone Duo simulator a fold takes 10 to 16 seconds.",
            Schema(
                new JsonObject
                {
                    ["pose"] = new JsonObject
                    {
                        ["type"] = "string",
                        ["enum"] = new JsonArray([
                            .. Enum.GetValues<FoldPose>().Select(pose => (JsonNode?)JsonValue.Create(pose.WireName())),
                        ]),
                    },
                },
                "pose"
            ),
            true,
            async (input, token) =>
            {
                var name = RequireString(input, "pose");
                var pose = Enum.GetValues<FoldPose>()
                    .Cast<FoldPose?>()
                    .FirstOrDefault(candidate => candidate!.Value.WireName() == name)
                    ?? throw new TestException(
                        "INVALID_ARGUMENT",
                        $"pose must be one of {string.Join(", ", Enum.GetValues<FoldPose>().Select(candidate => candidate.WireName()))}"
                    );
                await RunningSession(runtimes).FoldAsync(pose, token).ConfigureAwait(false);
                return pose switch
                {
                    FoldPose.Closed => "Folded the device closed; the app is on the outer display.",
                    FoldPose.HalfOpen => "Folded the device half-open; the app is on the inner display.",
                    _ => "Unfolded the device flat; the app is on the inner display.",
                };
            },
            platforms
        );
        return new Dictionary<string, AgentTool> { ["fold"] = tool };
    }

    /// <summary>The app the target pins for <c>app.open()</c>, which <c>open_app</c> returns to when the model names none.</summary>
    private static string AppUnderTest(MobileSurface session) =>
        session.PinnedApp
        ?? throw new EngineException(
            EngineErrorCodes.InvalidState,
            "this target pins no app under test (no app.bundleId or app.appPath), so open_app needs the app's bundle id, package, or display name",
            retryable: false
        );

    /// <summary>
    /// The running attempt's raw driver session, for a custom tool that needs capabilities e2e does not wrap yet: the object a test reads from
    /// <see cref="Device.UnstableRaw"/>, with a client bound to the engine's daemon, lease, and session (upstream's <c>unstable_deviceSession</c>).
    /// Pass every device engine the config declares. Outside an attempt it throws <c>INVALID_STATE</c>. Client calls are not steps, and like
    /// <c>UnstableRaw</c> this can change in any release.
    /// </summary>
    public static RawDeviceSession UnstableDeviceSession(params IEngineDefinition[] handles)
    {
        var runtimes = RequireRuntimes(handles, "unstable_deviceSession");

        return Device.RawSession(RunningSession(runtimes));
    }

    /// <summary>Upstream's <c>requireRuntime</c>: every engine must be one <see cref="MobileEngine.Create"/> returned, else <c>INVALID_STATE</c>.</summary>
    private static MobileRuntime[] RequireRuntimes(IEngineDefinition[] handles, string tool)
    {
        ArgumentNullException.ThrowIfNull(handles);
        if (handles.Length == 0)
        {
            throw new ArgumentException($"{tool} needs at least one engine", nameof(handles));
        }

        return
        [
            .. handles.Select(handle =>
                (handle is null ? null : MobileEngine.RuntimeOf(handle))
                ?? throw new EngineException(
                    EngineErrorCodes.InvalidState,
                    "device tools of E2E.Mobile need the engines its own MobileEngine.Create() returns; use MobileEngine.Create and MobileTools from the E2E.Mobile namespace",
                    retryable: false
                )
            ),
        ];
    }

    /// <summary>The session a tool call made in the current flow acts on: the only open surface, or the calling attempt's own surface when several are open. A serial group member acts on its group's surface, since its attempt id is the group's id plus <c>:member:…</c>.</summary>
    private static MobileSurface RunningSession(MobileRuntime[] runtimes)
    {
        var running = runtimes.Distinct().SelectMany(runtime => runtime.ActiveSurfaces).ToList();
        if (running.Count > 1)
        {
            // Several surfaces are open: a call made in an attempt's flow drives that attempt's own surface.
            var attemptId = Attempts.CurrentAttempt()?.AttemptId;
            if (attemptId is not null)
            {
                var own = running.Where(surface => surface.AttemptId == attemptId).ToList();
                if (own.Count == 1)
                {
                    return own[0];
                }

                if (own.Count == 0)
                {
                    // No surface of the calling attempt is open: a serial group member's
                    // attempt id is its group's id plus ":member:…", so it acts on its group's surface.
                    var grouped = running.Where(surface => IsMemberOf(attemptId, surface.AttemptId)).ToList();
                    if (grouped.Count == 1)
                    {
                        return grouped[0];
                    }

                    throw new EngineException(
                        EngineErrorCodes.InvalidState,
                        "no mobile device is open for the calling attempt; device tools act inside a test attempt only",
                        retryable: false
                    );
                }
            }

            throw new EngineException(
                EngineErrorCodes.InvalidState,
                "several mobile devices are open in one worker; tools cannot pick a device",
                retryable: false
            );
        }

        return running.Count == 1
            ? running[0]
            : throw new EngineException(
                EngineErrorCodes.InvalidState,
                "no mobile test is running; device tools act inside a test only",
                retryable: false
            );
    }

    /// <summary>Whether the attempt id is a member of the attempt id of the surface's group: a serial group's member ids are the group's id plus <c>:member:…</c>.</summary>
    private static bool IsMemberOf(string attemptId, string groupAttemptId)
    {
        return attemptId.Length > groupAttemptId.Length
            && attemptId.StartsWith(groupAttemptId, StringComparison.Ordinal)
            && attemptId[groupAttemptId.Length] == ':';
    }

    private static JsonObject Schema(JsonObject properties, params string[] required) =>
        new()
        {
            ["type"] = "object",
            ["properties"] = properties,
            ["required"] = new JsonArray([.. required.Select(name => (JsonNode?)JsonValue.Create(name))]),
            ["additionalProperties"] = false,
        };

    private static JsonObject Primitive(string type, int? minLength = null)
    {
        var schema = new JsonObject { ["type"] = type };
        if (minLength is { } length)
        {
            schema["minLength"] = length;
        }

        return schema;
    }

    private static string RequireString(JsonObject input, string name) =>
        input[name] is JsonValue value && value.TryGetValue<string>(out var text) && text.Length > 0
            ? text
            : throw new TestException("INVALID_ARGUMENT", $"{name} must be a non-empty string");

    private static string? OptionalString(JsonObject input, string name) =>
        input.ContainsKey(name) ? RequireString(input, name) : null;

    private static bool OptionalBoolean(JsonObject input, string name) =>
        input[name] is JsonValue value && value.TryGetValue<bool>(out var flag) && flag;
}
