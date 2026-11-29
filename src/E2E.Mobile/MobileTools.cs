// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;

namespace E2E.Mobile;

/// <summary>
/// Agent-side tools for device targets. Everything a model plans through beyond the grammar verbs the engine already
/// unlocks (tap, type, scroll, screenshot, tap_at) lives here: opening another app, a free-form swipe, and system alerts.
/// Each tool is scoped to the platforms of the engines it was built from, so a mixed suite never offers it on a browser.
/// </summary>
public static class MobileTools
{
    /// <summary>
    /// Builds the tool pack for one or more device engines, keyed by tool name, for <c>AgentOptions.Tools</c>. Pass every device
    /// engine a config declares: tool names are fixed, so two packs cannot be merged, and each tool is offered only on the
    /// platforms those engines drive. A worker runs one attempt at a time, so at execution the pack dispatches to the session whose attempt
    /// is running. Mutating tools are recorded as replay gaps by the trace cache. A step that stays within the grammar verbs
    /// replays with no model turn, so prefer the target's <c>app.bundleId</c> over <c>open_app</c> when a test always starts
    /// in the same app.
    /// </summary>
    public static IReadOnlyDictionary<string, AgentTool> Create(params IEngine[] handles)
    {
        var engines = RequireEngines(handles, "mobileTools");

        var platforms = engines.Select(engine => engine.Platform).Distinct().ToList();

        DeviceSession Active() => RunningSession(engines);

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
                        catch (EngineException error) when (app is not null && DeviceErrors.IsAppNotInstalled(error))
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
                "swipe",
                new AgentTool(
                    "Swipe from one screen point to another in logical pixels, e.g. to reveal a row action (swipe the row far left) or to dismiss a sheet.",
                    Schema(new JsonObject { ["from"] = PointSchema(), ["to"] = PointSchema() }, "from", "to"),
                    true,
                    async (input, token) =>
                    {
                        var from = RequirePoint(input, "from");
                        var to = RequirePoint(input, "to");
                        await Active()
                            .CommandAsync(
                                "swipe",
                                DeviceMethods.InteractionsSwipe,
                                DeviceArgs.Of(
                                    ("from", DeviceSession.PointNode(from)),
                                    ("to", DeviceSession.PointNode(to))
                                ),
                                token
                            )
                            .ConfigureAwait(false);
                        return $"Swiped from ({DeviceSession.Invariant(from.X)}, {DeviceSession.Invariant(from.Y)}) to ({DeviceSession.Invariant(to.X)}, {DeviceSession.Invariant(to.Y)}).";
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
                            .CommandAsync(
                                "alert",
                                DeviceMethods.CommandAlert,
                                session.Selection.ToArgs(("action", JsonValue.Create(action))),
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
    public static IReadOnlyDictionary<string, AgentTool> TvTools(params IEngine[] handles)
    {
        var engines = RequireEngines(handles, "tvTools");

        var platforms = engines.Select(engine => engine.Platform).Distinct().ToList();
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

                var session = RunningSession(engines);
                for (var pressed = 0; pressed < times; pressed++)
                {
                    await session
                        .ScreenCommandAsync(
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

    /// <summary>The app the target pins for <c>app.open()</c>, which <c>open_app</c> returns to when the model names none.</summary>
    private static string AppUnderTest(DeviceSession session) =>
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
    public static RawDeviceSession UnstableDeviceSession(params IEngine[] handles)
    {
        var engines = RequireEngines(handles, "unstable_deviceSession");

        return Device.RawSession(RunningSession(engines));
    }

    /// <summary>Upstream's <c>requireSurface</c>: every handle must be a <see cref="MobileEngine"/>, else <c>INVALID_STATE</c>.</summary>
    private static MobileEngine[] RequireEngines(IEngine[] handles, string tool)
    {
        ArgumentNullException.ThrowIfNull(handles);
        if (handles.Length == 0)
        {
            throw new ArgumentException($"{tool} needs at least one engine", nameof(handles));
        }

        return
        [
            .. handles.Select(handle =>
                handle as MobileEngine
                ?? throw new EngineException(
                    EngineErrorCodes.InvalidState,
                    "device tools need handles returned by mobile()",
                    retryable: false
                )
            ),
        ];
    }

    /// <summary>The one session whose attempt is running. A worker runs one attempt at a time, so a tool call made inside a step belongs to that attempt.</summary>
    private static DeviceSession RunningSession(MobileEngine[] engines)
    {
        var running = engines.SelectMany(engine => engine.ActiveSessions).ToList();
        return running.Count == 1
            ? running[0]
            : throw new EngineException(
                EngineErrorCodes.InvalidState,
                running.Count == 0
                    ? "no mobile attempt is running; device tools act inside a test attempt only"
                    : "several mobile attempts are running in one worker; tools cannot pick a device",
                retryable: false
            );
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

    private static JsonObject PointSchema() =>
        Schema(new JsonObject { ["x"] = Primitive("number"), ["y"] = Primitive("number") }, "x", "y");

    private static string RequireString(JsonObject input, string name) =>
        input[name] is JsonValue value && value.TryGetValue<string>(out var text) && text.Length > 0
            ? text
            : throw new TestException("INVALID_ARGUMENT", $"{name} must be a non-empty string");

    private static string? OptionalString(JsonObject input, string name) =>
        input.ContainsKey(name) ? RequireString(input, name) : null;

    private static bool OptionalBoolean(JsonObject input, string name) =>
        input[name] is JsonValue value && value.TryGetValue<bool>(out var flag) && flag;

    private static Point RequirePoint(JsonObject input, string name) =>
        input[name] is JsonObject point && Number(point["x"]) is { } x && Number(point["y"]) is { } y
            ? new Point(x, y)
            : throw new TestException("INVALID_ARGUMENT", $"{name} must be a point with a number x and y");

    private static double? Number(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<double>(out var number) ? number : null;
}
