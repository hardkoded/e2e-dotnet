// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Engine;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.State;

namespace E2E.MobileExperimental;

/// <summary>
/// Agent-side tools for the targets of the experimental mobile engine. Everything a model plans through beyond the grammar verbs the engine
/// already unlocks (tap, type, scroll, screenshot, tap_at, swipe_at) lives here: opening another app and system alerts. Each tool is scoped to
/// the platforms of the engines it was built from, so a mixed suite never offers it on a browser. Port of upstream's <c>tools.ts</c>.
/// </summary>
public static class MobileTools
{
    /// <summary>Upstream's <c>TOOL_TIMEOUT_MS</c>.</summary>
    private const double ToolTimeoutMs = 60_000;

    /// <summary>
    /// Builds the tool pack for one or more mobile engines, keyed by tool name, for <c>AgentOptions.Tools</c>. Pass every device
    /// engine a config declares: tool names are fixed, so two packs cannot be merged, and each tool is offered only on the
    /// platforms those engines drive. At execution the pack dispatches to the one surface with a handle open in this worker.
    /// Mutating tools are recorded as replay gaps by the trace cache. A step that stays within the grammar verbs
    /// replays with no model turn, so prefer the engine's <c>app.bundleId</c> over <c>open_app</c> when a test always starts
    /// in the same app. Upstream's <c>mobileTools</c>.
    /// </summary>
    public static IReadOnlyDictionary<string, AgentTool> Create(params IEngineDefinition[] engines)
    {
        var (runtimes, platforms) = Pack(engines);
        var openApp = new AgentTool(
            "Bring an app to the foreground. Omit app to return to the app under test, e.g. after a system sheet or another app took over the screen; pass a bundle id, package, or display name (e.g. \"Settings\") only for another app. Set relaunch to restart it fresh. Takes an app, not a URL: a link is refused.",
            Schema(
                new JsonObject
                {
                    ["app"] = new JsonObject { ["type"] = "string", ["minLength"] = 1 },
                    ["relaunch"] = new JsonObject { ["type"] = "boolean" },
                }
            ),
            true,
            async (input, token) =>
            {
                var app = input.ContainsKey("app") ? RequireString(input, "app") : null;
                var relaunch = OptionalBoolean(input, "relaunch");
                var surface = RunningSurface(runtimes);
                var target = app ?? AppUnderTest(surface);
                try
                {
                    await surface.OpenApp(target, relaunch, ToolCall(token)).ConfigureAwait(false);
                }
                catch (Exception error) when (app is not null && Errors.IsAppNotInstalled(error))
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
        );
        var alert = new AgentTool(
            "Accept or dismiss a visible system alert or permission prompt. Use it when the alert's buttons are not listed on screen; a listed button tapped by id is the same tap and replays from the trace cache, this tool does not.",
            Schema(new JsonObject { ["action"] = Enumeration(["accept", "dismiss"]) }, "action"),
            true,
            async (input, token) =>
            {
                var name = RequireString(input, "action");
                var action = name switch
                {
                    "accept" => AlertAction.Accept,
                    "dismiss" => AlertAction.Dismiss,
                    _ => throw new TestException("INVALID_ARGUMENT", "alert takes an action of accept or dismiss"),
                };
                await RunningSurface(runtimes)
                    .ScreenCommand("alert", (driver, call) => driver.Alert(action, call), ToolCall(token))
                    .ConfigureAwait(false);
                return $"Alert {name}ed.";
            },
            platforms
        );
        return new Dictionary<string, AgentTool> { ["open_app"] = openApp, ["alert"] = alert };
    }

    /// <summary>
    /// The TV remote as an agent tool, for engines that drive an Android TV or an Apple TV: pass it the same engines as
    /// <see cref="Create"/> and merge the two. It is a pack of its own, so a config with no TV offers no remote. Tools are offered by
    /// platform: when a phone target shares the TV's platform, put the pack on a named agent that the TV tests select.
    /// Upstream's <c>tvTools</c>.
    /// </summary>
    public static IReadOnlyDictionary<string, AgentTool> TvTools(params IEngineDefinition[] engines)
    {
        var (runtimes, platforms) = Pack(engines);
        var tool = new AgentTool(
            "Press a button on the TV's remote, up to 20 times in one call. A TV has no touch screen: the D-pad (up, down, left, right) moves the focus and select activates what is focused. back and menu leave a screen, home opens the launcher, and the media keys control playback (an Apple TV has none).",
            Schema(
                new JsonObject
                {
                    ["key"] = Enumeration(Remote.Keys),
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
                var key = Named<RemoteKey>(name, "key", Remote.Keys);
                var times = input.TryGetPropertyValue("times", out var requested) ? Times(requested) : 1;
                var surface = RunningSurface(runtimes);
                var operation = ToolCall(token);
                for (var pressed = 0; pressed < times; pressed++)
                {
                    await surface
                        .ScreenCommand("tv_remote", (driver, call) => driver.PressRemote(key, call), operation)
                        .ConfigureAwait(false);
                }

                return times == 1
                    ? $"Pressed {name} on the remote."
                    : $"Pressed {name} on the remote {times.ToString(CultureInfo.InvariantCulture)} times.";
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
    public static IReadOnlyDictionary<string, AgentTool> FoldTools(params IEngineDefinition[] engines)
    {
        var (runtimes, platforms) = Pack(engines);
        string[] poses = ["closed", "half-open", "open"];
        var tool = new AgentTool(
            "Fold or unfold a foldable device. closed puts the app on the outer (cover) display, open lays the inner display flat, and half-open bends it like a book. The app moves to the other display and can change its layout, so read the screen again before the next action. On the iPhone Duo simulator a fold takes 10 to 16 seconds.",
            Schema(new JsonObject { ["pose"] = Enumeration(poses) }, "pose"),
            true,
            async (input, token) =>
            {
                var pose = Named<FoldPose>(RequireString(input, "pose"), "pose", poses);
                await RunningSurface(runtimes)
                    .ScreenCommand("fold", (driver, call) => driver.Fold(pose, call), ToolCall(token))
                    .ConfigureAwait(false);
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

    /// <summary>
    /// The open handle's raw driver session, for a custom tool that needs capabilities e2e does not wrap yet: the object a test reads from
    /// <see cref="Device.UnstableRaw"/>, with the open driver of its device. Pass every device engine the config declares. With no handle open
    /// it throws <c>INVALID_STATE</c>. Driver calls are not steps, and like <c>UnstableRaw</c> this can change in any release.
    /// Upstream's <c>unstable_deviceSession</c>.
    /// </summary>
    public static DeviceSession UnstableDeviceSession(params IEngineDefinition[] engines) =>
        Device.RawSession(RunningSurface(Pack(engines).Runtimes));

    /// <summary>Upstream's <c>pack</c>, with its <c>requireRuntime</c> for each engine.</summary>
    private static (MobileRuntime[] Runtimes, IReadOnlyList<string> Platforms) Pack(IEngineDefinition[] engines)
    {
        ArgumentNullException.ThrowIfNull(engines);
        if (engines.Length == 0)
        {
            throw new ArgumentException("A device tool pack needs at least one engine", nameof(engines));
        }

        MobileRuntime[] runtimes = [.. engines.Select(RequireRuntime)];
        return (runtimes, [.. runtimes.Select(runtime => StateCodec.WireName(runtime.Options.Platform)).Distinct()]);
    }

    /// <summary>Upstream's <c>requireRuntime</c>.</summary>
    private static MobileRuntime RequireRuntime(IEngineDefinition engine) =>
        (engine is null ? null : MobileEngine.RuntimeOf(engine))
        ?? throw new EngineException(
            EngineErrorCodes.InvalidState,
            "device tools of E2E.MobileExperimental need the engines its own MobileEngine.Create() returns; use MobileEngine.Create and MobileTools from the E2E.MobileExperimental namespace",
            retryable: false
        );

    /// <summary>Upstream's <c>runningSurface</c>.</summary>
    private static NativeMobileSurface RunningSurface(IReadOnlyList<MobileRuntime> runtimes)
    {
        var running = runtimes.SelectMany(runtime => runtime.OpenSurfaces()).Distinct().ToList();
        return running.Count == 1
            ? running[0]
            : throw new EngineException(
                EngineErrorCodes.InvalidState,
                running.Count == 0
                    ? "no mobile test is running; device tools act inside a test only"
                    : "several mobile devices are open in one worker; tools cannot pick a device",
                retryable: false
            );
    }

    /// <summary>Upstream's <c>appUnderTest</c>.</summary>
    private static string AppUnderTest(NativeMobileSurface surface) =>
        surface.PinnedApp
        ?? throw new EngineException(
            EngineErrorCodes.InvalidState,
            "this target pins no app under test (no app.bundleId or app.appPath), so open_app needs the app's bundle id, package, or display name",
            retryable: false
        );

    /// <summary>Upstream's <c>toolCall</c>.</summary>
    private static EngineCall ToolCall(CancellationToken token) =>
        new(token, TimeSpan.FromMilliseconds(ToolTimeoutMs), OperationOrigin.Agent);

    // .NET-only from here: what upstream's zod schemas check before `execute` runs.
    private static JsonObject Schema(JsonObject properties, params string[] required) =>
        new()
        {
            ["type"] = "object",
            ["properties"] = properties,
            ["required"] = new JsonArray([.. required.Select(name => (JsonNode?)JsonValue.Create(name))]),
            ["additionalProperties"] = false,
        };

    private static JsonObject Enumeration(IReadOnlyList<string> values) =>
        new()
        {
            ["type"] = "string",
            ["enum"] = new JsonArray([.. values.Select(value => (JsonNode?)JsonValue.Create(value))]),
        };

    private static T Named<T>(string name, string property, IReadOnlyList<string> names)
        where T : struct, Enum
    {
        foreach (var value in Enum.GetValues<T>())
        {
            if (JsonNamingPolicy.KebabCaseLower.ConvertName(value.ToString()) == name)
            {
                return value;
            }
        }

        throw new TestException("INVALID_ARGUMENT", $"{property} must be one of {string.Join(", ", names)}");
    }

    private static int Times(JsonNode? requested) =>
        requested is JsonValue value
        && value.GetValueKind() == JsonValueKind.Number
        && double.Parse(value.ToJsonString(), CultureInfo.InvariantCulture) is var number
        && number == Math.Floor(number)
        && number is >= 1 and <= 20
            ? (int)number
            : throw new TestException("INVALID_ARGUMENT", "times must be an integer from 1 to 20");

    private static string RequireString(JsonObject input, string name) =>
        input[name] is JsonValue value && value.TryGetValue<string>(out var text) && text.Length > 0
            ? text
            : throw new TestException("INVALID_ARGUMENT", $"{name} must be a non-empty string");

    private static bool OptionalBoolean(JsonObject input, string name) =>
        !input.TryGetPropertyValue(name, out var node) ? false
        : node is JsonValue value && value.TryGetValue<bool>(out var flag) ? flag
        : throw new TestException("INVALID_ARGUMENT", $"{name} must be a boolean");
}
