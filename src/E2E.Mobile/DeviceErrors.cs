// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using E2E.Engine;

namespace E2E.Mobile;

/// <summary>
/// Translation of agent-device failures onto the engine error contract.
/// <list type="table">
/// <listheader><term>agent-device failure</term><description>Code</description></listheader>
/// <item><term>already an engine, test, or configuration error</term><description>passed through untouched</description></item>
/// <item><term>cancellation</term><description>CANCELLED</description></item>
/// <item><term>SESSION_NOT_FOUND, or a session-or-device-selector refusal</term><description>INVALID_STATE</description></item>
/// <item><term>UNSUPPORTED_OPERATION, NOT_IMPLEMENTED, UNSUPPORTED_PLATFORM, or "not supported on this device" under any code</term><description>UNSUPPORTED_CAPABILITY</description></item>
/// <item><term>a daemon with no runtime for the command (<c>details.reason</c>)</term><description>UNSUPPORTED_CAPABILITY</description></item>
/// <item><term>a stale-ref refusal, by <c>details.reason</c> (action paths only)</term><description>NODE_STALE (retryable)</description></item>
/// <item><term><c>target_still_moving</c> with <c>details.dispatched: no</c></term><description>NODE_STALE (retryable)</description></item>
/// <item><term>a covered or keyboard-occluded target, <c>dispatched: no</c></term><description>NOT_ACTIONABLE, with the hint</description></item>
/// <item><term>a target with no screen origin to aim at, <c>dispatched: no</c></term><description>NOT_ACTIONABLE, with the hint</description></item>
/// <item><term>the iOS runner busy, wedged, or past its watchdog; a snapshot the runner acquired but could not present</term><description>ENGINE_FAILURE, naming the runner and the recovery</description></item>
/// <item><term>APP_NOT_INSTALLED on an open, clear-state, or app-targeted permission</term><description>TEST_SETUP_FAILED, naming the app</description></item>
/// <item><term>anything else, agent-device's own timeouts included</term><description>ENGINE_FAILURE with the text</description></item>
/// </list>
/// <c>OPERATION_TIMEOUT</c> is never produced here. In the contract it means the harness budget expired,
/// which <see cref="RunCommandAsync{T}"/> already reports as cancelled, and core replaces its message with
/// a bare <c>operation timed out</c>. A timeout agent-device itself reports (a simulator boot, the runner
/// connecting, an app launch) is a device-side fault whose text is the diagnosis, so it stays
/// <c>ENGINE_FAILURE</c> and keeps its message and hint.
/// </summary>
public static partial class DeviceErrors
{
    /// <summary>
    /// The snapshot warning agent-device 0.21.37 adds, word for word, when a capture could not place its window on the
    /// screen. It refuses its own ref actions on that capture with <c>window-origin-unknown</c>, but takes points a caller
    /// sends, so a gesture aimed from the capture's rects is checked here.
    /// </summary>
    internal const string OriginWarning =
        "This snapshot cannot establish the window origin on screen. Coordinate-derived element interactions are unavailable until a capture measures the viewport.";

    /// <summary>What that capture means for a caller, after "The " or "the ": the one wording a refused tap and a refused node swipe share.</summary>
    internal const string OriginUnknownBounds =
        "app's window has no known position on the screen, so node bounds, boundingBox() included, may be offset from screen coordinates.";

    private const string PresentationCode = "IOS_SNAPSHOT_ENGINE_FAILED";

    private const string RunnerRecovery =
        "If the next run meets it again, stop the daemon (`npx agent-device daemon stop`) and reboot the simulator (`xcrun simctl shutdown <udid>`, then `boot`).";

    /// <summary>
    /// The <c>details.reason</c> agent-device refuses a command with when it has no session and no device selector
    /// to fall back on (0.21.21).
    /// </summary>
    private const string NoSessionReason = "session_or_device_selector_required";

    /// <summary>
    /// The code agent-device answers with when a command matches several devices and no selector narrows it
    /// down. Upstream adds nothing to it. The port adds a line that names the engine's option (.NET-only).
    /// </summary>
    private const string AmbiguousMatchCode = "AMBIGUOUS_MATCH";

    private const string AmbiguousMatchHint = "Set MobileOptions.Device to a device id, or boot exactly one device.";

    /// <summary>
    /// The <c>details.reason</c> an agent-device daemon fails a command with when it has no runtime for it: a daemon
    /// older than the command, such as one a device provider pinned to an earlier version. The daemon reports it as
    /// <c>COMMAND_FAILED</c>, but nothing was sent and the backend cannot do it.
    /// </summary>
    private const string RuntimeMissingReason = "generic-route-runtime-missing";

    /// <summary>
    /// The <c>details.reason</c> agent-device refuses a gesture with, before anything is sent, when a point of its path leaves the viewport
    /// it checks against: the rect in <c>details.viewport</c>, the refused point in <c>details.sample.point</c>. Upstream's <c>OUT_OF_BOUNDS_REASON</c>.
    /// </summary>
    private const string OutOfBoundsReason = "GESTURE_TRAJECTORY_OUT_OF_BOUNDS";

    /// <summary>
    /// Why agent-device refused a command in density-independent pixels on Android, before sending any input: the device reported no
    /// display density to convert with. Its own hint names client settings the engine sets for the user, so the message names the
    /// <see cref="MobileOptions.Coordinates"/> option instead. Upstream's <c>DENSITY_UNKNOWN_REASON</c>.
    /// </summary>
    private const string DensityUnknownReason = "coordinate_unit_density_unknown";

    /// <summary>
    /// Why the agent-device client refused a command in density-independent pixels without sending it: the daemon is older than 0.21.47
    /// and does not convert. It refuses every command the same way, a close included, so the daemon never opens a session. Upstream's
    /// <c>DP_UNSUPPORTED_REASON</c>.
    /// </summary>
    public const string DpUnsupportedReason = "dp_coordinates_unsupported";

    /// <summary>The <see cref="Exception.Data"/> key of the refusal <see cref="DensityUnknown"/> builds. .NET-only: <see cref="EngineException"/> is sealed, so upstream's <c>DensityUnknownError</c> subclass is a marker.</summary>
    private const string DensityUnknownMarker = "e2e.densityUnknown";

    internal const string PixelsOption =
        "new MobileOptions { Platform = MobilePlatform.Android, Coordinates = MobileCoordinates.Px }";

    private static readonly HashSet<string> UnsupportedCodes =
    [
        "UNSUPPORTED_OPERATION",
        "NOT_IMPLEMENTED",
        "UNSUPPORTED_PLATFORM",
    ];

    /// <summary>
    /// The <c>details.reason</c> values agent-device refuses an <c>@ref</c> with: the ref names no node of
    /// the session's tree, or belongs to a capture the session has since moved past (a newer snapshot, or
    /// an action that expired its refs). agent-device raises each one while resolving or admitting the
    /// ref, before the action reaches the device.
    /// </summary>
    private static readonly HashSet<string> StaleRefReasons =
    [
        "ref_not_found",
        "ref_frame_expired",
        "ref_generation_mismatch",
        "plain_ref_requires_complete_frame",
        "ref_not_issued",
    ];

    /// <summary>
    /// The <c>details.reason</c> values agent-device refuses an action with, nothing sent, on a healthy device, each with
    /// the hint the failure carries: <c>null</c> keeps agent-device's own, and a string replaces it.
    /// <list type="bullet">
    /// <item><c>target_covered</c>, <c>tap_keyboard_occludes_target</c>: an overlay its occlusion scan found over the target
    /// (<c>coveredBy</c> names it), or the soft keyboard over the target's touch point. The test has to move the cover or
    /// the target first, and agent-device's hint says how.</item>
    /// <item><c>window-origin-unknown</c> (0.21.37): the capture the ref came from could not place its window on the
    /// screen, so its bounds may be offset from screen coordinates by the window's position (a placed iPad window).
    /// agent-device's hint names its CLI (<c>snapshot</c>, <c>screenshot</c>); a point tap is not aimed from the capture,
    /// and agent-device takes it, but a point read from <c>BoundingBox()</c> carries the same offset.</item>
    /// </list>
    /// </summary>
    private static readonly Dictionary<string, string?> NotActionableReasons = new()
    {
        ["target_covered"] = null,
        ["tap_keyboard_occludes_target"] = null,
        ["target_not_hittable"] = null,
        ["target_receiver_unconfirmed"] = null,
        ["window-origin-unknown"] =
            $"Nothing was sent. The {OriginUnknownBounds} For a tap, tap a screen point with screen.tapAt(), not one taken from those bounds.",
    };

    /// <summary>The <c>details.reason</c> values agent-device refuses a target with when a view or the keyboard covers it. Upstream's <c>COVER_REASONS</c>.</summary>
    private static readonly HashSet<string> CoverReasons = ["target_covered", "tap_keyboard_occludes_target"];

    /// <summary>
    /// Whether agent-device refused an action because a view or the keyboard covers the target, with nothing dispatched. Upstream's
    /// <c>isCoveredRefusal</c>: a locator action on a test's own step waits for the cover to go and tries again.
    /// </summary>
    internal static bool IsCoveredRefusal(Exception? cause)
    {
        var details = Details(cause);
        return details.GetValueOrDefault("reason") is string reason
            && CoverReasons.Contains(reason)
            && details.GetValueOrDefault("dispatched") is "no";
    }

    /// <summary>
    /// Appends the cover that refused the earlier tries to a failure of a later try that went out (a timeout, or a refusal after input
    /// was sent), so the message names both. Upstream's <c>afterCover</c>.
    /// </summary>
    internal static Exception AfterCover(Exception failure, Exception cover)
    {
        ArgumentNullException.ThrowIfNull(failure);
        ArgumentNullException.ThrowIfNull(cover);
        if (failure is not EngineException engine)
        {
            return failure;
        }

        var stop = engine.Message.Length > 0 && engine.Message[^1] is '.' or '!' or '?' ? "" : ".";
        return new EngineException(
            engine.Code,
            $"{engine.Message}{stop} Earlier tries were refused: {cover.Message}",
            retryable: engine.Retryable,
            engine
        );
    }

    /// <summary>
    /// What the iOS automation runner reported about itself, by the code agent-device emits for it:
    /// <c>RUNNER_WEDGED</c> at the top level, <c>RUNNER_BUSY</c> and <c>MAIN_THREAD_TIMEOUT</c> in
    /// <c>details.runnerErrorCode</c> under <c>COMMAND_FAILED</c>, the shape the daemon folds runner wire
    /// codes into. Each value is the headline and the first move; the app is fine in every case.
    /// </summary>
    private static readonly Dictionary<string, RunnerStateText> RunnerStates = new(StringComparer.Ordinal)
    {
        ["RUNNER_BUSY"] = new(
            "the iOS automation runner is still finishing a command that overran its watchdog",
            "Wait a few seconds and rerun."
        ),
        ["MAIN_THREAD_TIMEOUT"] = new(
            "the iOS automation runner's main thread overran its watchdog on this command",
            "Rerun once it has drained."
        ),
        ["RUNNER_WEDGED"] = new(
            "the iOS automation runner is wedged: its main thread is stuck in abandoned work",
            "agent-device restarts the runner; rerun."
        ),
    };

    /// <summary>
    /// The reasons of a snapshot the iOS runner acquired but could not present. Upstream raises it as
    /// <c>IOS_SNAPSHOT_ENGINE_FAILED</c> and rethrows it to the client as <c>COMMAND_FAILED</c> with the
    /// check that failed in <c>details.reason</c>: a per-capture presentation check, not a property of the
    /// app or the screen. The reasons are agent-device's (<c>ios-snapshot-runtime</c>,
    /// <c>runner-presentation</c>): the viewport checks, a malformed graph, which the presenter rewraps as
    /// <c>invalid-presented-payload</c> on the presented tree and <c>invalid-quality-payload</c> on the
    /// quality tree, and the payload checks it raises as <c>invalid-presented-payload</c> directly (a parent
    /// outside the payload, a disabled or off-viewport node marked actionable).
    /// </summary>
    private static readonly HashSet<string> PresentationReasons =
    [
        "invalid-viewport",
        "missing-viewport",
        "malformed-graph",
        "invalid-presented-payload",
        "invalid-quality-payload",
    ];

    /// <summary>The <c>errorType</c> the Android helper reports when it captured no hierarchy at startup.</summary>
    private const string IncompleteCaptureException =
        "com.callstack.agentdevice.snapshothelper.AccessibilityCaptureStabilizer$IncompleteCaptureException";

    /// <summary>
    /// The <c>details.androidSnapshotHelperFailureReason</c> values agent-device gives up on a capture with when the foreground
    /// holds too little to read: the helper returned nothing, only a system window, or an app window with almost no content. A
    /// cold-starting app on a slow emulator does this until it renders. Mirrors agent-device's <c>isUnreadableCaptureContentError</c>,
    /// which its root entry does not export (0.21.25).
    /// </summary>
    private static readonly HashSet<string> UnreadableCaptureReasons =
    [
        "empty-helper-output",
        "system-window-only",
        "content-poor-app-window",
    ];

    private static readonly RunnerStateText Presentation = new(
        "the iOS automation runner could not present the accessibility snapshot",
        "Rerun."
    );

    /// <summary>A failure's message in agent-device's normalized form.</summary>
    public static string Message(Exception cause) => AgentDeviceErrors.Normalize(cause).Message;

    /// <summary>Whether agent-device refused a command because its session does not exist: closed already, or never opened. Upstream's <c>isNoSession</c>.</summary>
    public static bool IsNoSession(Exception cause) =>
        AgentDeviceErrors.Normalize(cause).Code == "SESSION_NOT_FOUND"
        || Details(cause).GetValueOrDefault("reason") is NoSessionReason;

    /// <summary>Whether agent-device refused a device-only <c>apps.open</c> because the named session is already active (for example, a concurrent open won the race). Upstream's <c>isSessionAlreadyActive</c>.</summary>
    public static bool IsSessionAlreadyActive(Exception cause) => SessionAlreadyActive().IsMatch(Message(cause));

    [GeneratedRegex(@"\bsession already active\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex SessionAlreadyActive();

    /// <summary>
    /// Fails <paramref name="operation"/> on an Android device that reports no display density to convert its coordinates to
    /// density-independent pixels (dp) with, naming <c>Coordinates = Px</c>. Upstream's <c>densityUnknown</c>.
    /// </summary>
    public static EngineException DensityUnknown(string operation, Exception? cause = null)
    {
        var error = new EngineException(
            EngineErrorCodes.UnsupportedCapability,
            $"{operation} failed: this Android device reports no display density, so its coordinates can't be converted to density-independent pixels (dp). Use physical pixels on it with {PixelsOption}",
            retryable: false,
            cause
        );
        error.Data[DensityUnknownMarker] = true;
        return error;
    }

    /// <summary>Whether <paramref name="error"/> is the refusal <see cref="DensityUnknown"/> builds. Upstream's <c>isDensityUnknown</c>.</summary>
    public static bool IsDensityUnknown(Exception? error) => error?.Data[DensityUnknownMarker] is true;

    /// <summary>Whether the agent-device client refused a command, unsent, because the daemon does not convert Android coordinates to dp. Upstream's <c>isDpUnsupported</c>.</summary>
    public static bool IsDpUnsupported(Exception? cause) =>
        cause is not null && Details(cause).GetValueOrDefault("reason") is DpUnsupportedReason;

    /// <summary>
    /// Translates an unexpected agent-device error at the contract boundary. <paramref name="where"/> names
    /// the session and device the command ran under, for the messages whose recovery is per device.
    /// </summary>
    public static Exception TranslateError(Exception cause, string operation, string? where = null)
    {
        if (IsClassified(cause))
        {
            return cause;
        }

        if (cause is OperationCanceledException)
        {
            return DeviceSupport.Cancelled($"{operation} cancelled");
        }

        var normalized = AgentDeviceErrors.Normalize(cause);
        var text = $"{operation} failed: {WithHint(cause, normalized.Message)}";
        if (IsNoSession(cause))
        {
            return new EngineException(EngineErrorCodes.InvalidState, text, retryable: false, cause);
        }

        if (Details(cause).GetValueOrDefault("reason") is DensityUnknownReason)
        {
            return DensityUnknown(operation, cause);
        }

        if (IsDpUnsupported(cause))
        {
            return new ConfigurationException(
                EngineErrorCodes.UnsupportedCapability,
                $"{operation} failed: the agent-device daemon doesn't convert Android coordinates to density-independent pixels (dp). Upgrade the daemon to agent-device 0.21.47 or newer, or use physical pixels with {PixelsOption}",
                cause
            );
        }

        if (
            UnsupportedCodes.Contains(normalized.Code)
            || Unsupported().IsMatch(normalized.Message)
            || Details(cause).GetValueOrDefault("reason") is RuntimeMissingReason
        )
        {
            return new EngineException(EngineErrorCodes.UnsupportedCapability, text, retryable: false, cause);
        }

        if (RunnerState(cause) is { } state)
        {
            return new EngineException(
                EngineErrorCodes.EngineFailure,
                RunnerMessage(operation, where, state, cause),
                retryable: false,
                cause
            );
        }

        if (IsPresentationFailure(cause))
        {
            return new EngineException(
                EngineErrorCodes.EngineFailure,
                RunnerMessage(operation, where, Presentation, cause),
                retryable: false,
                cause
            );
        }

        return new EngineException(EngineErrorCodes.EngineFailure, text, retryable: false, cause);
    }

    /// <summary>
    /// True for a translated failure of the iOS automation runner itself: busy, wedged, or past its
    /// watchdog. The runner, not the app, is what needs attention, so a caller that tolerates a runner that
    /// did not start (warm-up) must not tolerate this.
    /// </summary>
    public static bool IsRunnerFailure(Exception? error) =>
        error?.InnerException is { } cause && RunnerState(cause) is not null;

    /// <summary>
    /// True for a translated snapshot the iOS runner acquired but could not present. The check is per
    /// capture and the capture is a read, so one retry is safe and usually enough.
    /// </summary>
    public static bool IsSnapshotPresentationFailure(Exception? error) =>
        error?.InnerException is { } cause && IsPresentationFailure(cause);

    /// <summary>
    /// True for a translated snapshot agent-device took on Android but found too little foreground content in to read. The
    /// screen is still arriving, so a caller that polls may read it as nothing there yet.
    /// </summary>
    public static bool IsUnreadableCapture(Exception? error) =>
        error?.InnerException is { } cause
        && Details(cause).GetValueOrDefault("androidSnapshotHelperFailureReason") is string reason
        && UnreadableCaptureReasons.Contains(reason);

    private static readonly HashSet<string> EnterFallbackRunnerCodes =
    [
        "TEXT_INPUT_NOT_FOCUSED",
        "TEXT_INPUT_SYNTHESIS_UNAVAILABLE",
    ];

    /// <summary>
    /// True for a newline the iOS runner refused to type before dispatching it, so Enter may go out through the keyboard
    /// command instead. Upstream's <c>canFallbackEnter</c>.
    /// </summary>
    internal static bool CanFallbackEnter(Exception? cause) =>
        Details(cause).GetValueOrDefault("runnerErrorCode") is string code && EnterFallbackRunnerCodes.Contains(code);

    /// <summary>True for a keyboard status the device cannot report. Upstream's <c>isKeyboardStatusUnavailable</c>.</summary>
    internal static bool IsKeyboardStatusUnavailable(Exception? cause) =>
        cause is AgentDeviceError error
        && (
            Details(error).GetValueOrDefault("runnerErrorCode") is "OBSERVATION_UNAVAILABLE"
            || Details(error).GetValueOrDefault("reason") is "observation-unavailable"
            || AgentDeviceErrors.Normalize(error).Code == "UNSUPPORTED_OPERATION"
        );

    /// <summary>
    /// The <c>details.reason</c> the client's transport fails a request with after sending it, when the daemon's reply could not be
    /// read or parsed. agent-device 0.22.0 leaves <c>details.daemonRequestSent</c> off both.
    /// </summary>
    private static readonly HashSet<string> UnreadReplyReasons =
    [
        "daemon_response_read_failure",
        "daemon_response_invalid",
    ];

    /// <summary>
    /// Whether a translated command reached the agent-device daemon, as the client's transport reports it: <c>false</c> when the
    /// request never left this process, <c>true</c> when it was sent and no usable answer came back, so the command may still take
    /// effect. Sent is <c>details.daemonRequestSent: true</c>, a reply the transport could not read or parse, or
    /// <c>details.dispatched: 'unknown'</c>. Null for any other failure, the daemon's own answer included. <c>dispatched: 'no'</c>
    /// proves nothing here: the client stamps it on a sent <c>record</c>, a command that does not act on the app. Upstream's
    /// <c>daemonRequestSent</c>.
    /// </summary>
    public static bool? DaemonRequestSent(Exception? error)
    {
        if (error?.InnerException is not { } cause)
        {
            return null;
        }

        var details = Details(cause);
        var sent = details.GetValueOrDefault("daemonRequestSent");
        if (sent is bool flag)
        {
            return flag;
        }

        if (sent is JsonValue json && json.TryGetValue<bool>(out var jsonFlag))
        {
            return jsonFlag;
        }

        return
            details.GetValueOrDefault("dispatched") is "unknown"
            || (details.GetValueOrDefault("reason") is string reason && UnreadReplyReasons.Contains(reason))
            ? true
            : null;
    }

    /// <summary>
    /// Whether a failed step of a keyboard dismissal proved that nothing reached the device: not a cancelled or possibly
    /// committed one, not one the budget cut off, and not a failure that left the request sent. Upstream's <c>dismissalRefused</c>.
    /// </summary>
    internal static bool DismissalRefused(Exception error, CancellationToken signal)
    {
        if (
            error
            is OperationCanceledException
                or EngineException { Code: EngineErrorCodes.Cancelled or EngineErrorCodes.ActionMayHaveCommitted }
        )
        {
            return false;
        }

        if (signal.IsCancellationRequested && error is EngineException { Code: EngineErrorCodes.OperationTimeout })
        {
            return false;
        }

        if (DaemonRequestSent(error) is { } sent)
        {
            return !sent;
        }

        return error is not EngineException { Code: EngineErrorCodes.EngineFailure }
            || Details(error.InnerException).GetValueOrDefault("dispatched") is "no"
            || IsDaemonUnavailable(error);
    }

    /// <summary>
    /// True for a translated <c>record</c> stop the agent-device daemon refused because it holds no recording for the session:
    /// <c>INVALID_ARGS</c> with the message <c>no active recording</c> (0.22.0), which carries no <c>details.reason</c> to read
    /// instead. Upstream's <c>isNoActiveRecording</c>.
    /// </summary>
    public static bool IsNoActiveRecording(Exception? error) =>
        error?.InnerException is AgentDeviceError cause
        && AgentDeviceErrors.Normalize(cause) is { Code: "INVALID_ARGS" } normalized
        && NoActiveRecording().IsMatch(normalized.Message);

    [GeneratedRegex(@"\bno active recording\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex NoActiveRecording();

    /// <summary>
    /// True for a translated failure of the Android helper before it captured a hierarchy at startup. Only launch readiness may
    /// retry this: reading it as an empty screen in a locator could let an assertion about a missing element pass. Upstream's
    /// <c>isIncompleteAndroidCapture</c>.
    /// </summary>
    public static bool IsIncompleteAndroidCapture(Exception? error)
    {
        if (error?.InnerException is not AgentDeviceError { Code: "COMMAND_FAILED" } cause)
        {
            return false;
        }

        // Instrumentation reports the exception directly. Persistent sessions nest it under helper.
        var details = Details(cause);
        var type = details.GetValueOrDefault("errorType")
            ?? (
                details.GetValueOrDefault("helper") is IReadOnlyDictionary<string, object?> helper
                    ? helper.GetValueOrDefault("errorType")
                    : null
            );
        return type is IncompleteCaptureException;
    }

    /// <summary>
    /// True for a translated read the iOS runner refused because XCTest sees the app as not running. A physical device
    /// answers <c>devicectl</c> launch before that state catches up, so this follows an <c>open</c> or <c>restart</c> for a
    /// moment; any other time the app has exited.
    /// </summary>
    public static bool IsAppNotRunning(Exception? error) =>
        error?.InnerException is { } cause && Details(cause).GetValueOrDefault("runnerErrorCode") is "APP_NOT_RUNNING";

    /// <summary>
    /// The <c>DEVICE_IN_USE</c> reasons that mean another live session holds the device: a claim agent-device verified, a workspace
    /// session, or a session of the same daemon, which carries no reason. A dead owner awaiting recovery, a claim it cannot verify,
    /// and a device under human control or provider release are left out: each comes with its own advice.
    /// </summary>
    private static readonly HashSet<string?> LiveHolderReasons =
    [
        null,
        "DEVICE_CLAIM_LIVE_OWNER",
        "WORKSPACE_SESSION_SCOPE_CONFLICT",
    ];

    /// <summary>How agent-device names the claim one command (boot, prepare, install, push) takes for its own length: <c>transient:&lt;command&gt;</c>. It ends with the command.</summary>
    private const string TransientHolder = "transient:";

    /// <summary>
    /// The session holding the device, for a translated command agent-device refused because another live session holds that
    /// device, as its claim (<c>owner.session</c>) or its daemon (<c>session</c>) names it, a short-lived command's claim included;
    /// null for any other failure. Upstream's <c>deviceHolder</c>.
    /// </summary>
    internal static string? DeviceHolder(Exception? error)
    {
        if (
            error?.InnerException is not AgentDeviceError cause
            || AgentDeviceErrors.Normalize(cause).Code != "DEVICE_IN_USE"
        )
        {
            return null;
        }

        var details = Details(cause);
        if (!LiveHolderReasons.Contains(details.GetValueOrDefault("reason") as string))
        {
            return null;
        }

        return details.GetValueOrDefault("owner") is IReadOnlyDictionary<string, object?> or JsonObject
            ? OwnerSession(details)
            : details.GetValueOrDefault("session") as string;
    }

    /// <summary>Whether agent-device refused a command because no compatible daemon is running to attach to. Upstream's <c>isDaemonUnavailable</c>.</summary>
    internal static bool IsDaemonUnavailable(Exception? error)
    {
        var cause = error?.InnerException is { } inner ? inner : error;
        return cause is not null
            && Details(cause).GetValueOrDefault("reason") is "daemon-not-running" or "daemon-incompatible";
    }

    /// <summary>
    /// True when <see cref="DeviceHolder"/> reads a short-lived command's claim: agent-device writes <c>transient:&lt;command&gt;</c>
    /// only as a claim refusal's <c>owner.session</c>, and the claim ends with the command. A session of the same daemon or a
    /// workspace session is a live holder whatever its name. Upstream's <c>isShortLivedClaim</c>.
    /// </summary>
    internal static bool IsShortLivedClaim(Exception? error) =>
        DeviceHolder(error) is not null
        && error?.InnerException is AgentDeviceError cause
        && OwnerSession(Details(cause)) is { } session
        && session.StartsWith(TransientHolder, StringComparison.Ordinal);

    private static string? OwnerSession(IReadOnlyDictionary<string, object?> details) =>
        details.GetValueOrDefault("owner") switch
        {
            IReadOnlyDictionary<string, object?> owner => owner.GetValueOrDefault("session") as string,
            JsonObject owner => owner["session"] is JsonValue value && value.TryGetValue<string>(out var text)
                ? text
                : null,
            _ => null,
        };

    /// <summary>
    /// True when an iOS simulator refused a privacy change because the runtime does not let <c>simctl privacy</c> set that
    /// service (notifications, on current runtimes). agent-device 0.22.9 skips such a service while setting every permission
    /// (<c>all</c>); the pinned 0.21.36 daemon hands <c>all</c> to simctl in one call, which leaves some services unchanged, so the
    /// port's RPC client sets them one by one and skips the same refusal.
    /// </summary>
    internal static bool IsIosSimulatorPrivacyRefusal(Exception? error)
    {
        var cause = error as AgentDeviceError ?? error?.InnerException as AgentDeviceError;
        if (
            cause is null
            || cause.Code != "COMMAND_FAILED"
            || Details(cause).GetValueOrDefault("stderr") is not string stderr
        )
        {
            return false;
        }

        var text = stderr.ToLowerInvariant();
        return PrivacyRefusal().IsMatch(text) && text.Contains("operation not permitted", StringComparison.Ordinal);
    }

    /// <summary>True for a translated failure a device provider refused. Upstream's <c>isProviderRefusal</c>.</summary>
    internal static bool IsProviderRefusal(Exception? error) =>
        error?.InnerException is { } cause && Details(cause).GetValueOrDefault("reason") is "provider-refused";

    /// <summary>
    /// True for a translated failure agent-device refused as <c>APP_NOT_INSTALLED</c> (an <c>open</c>, or the <c>settings.update</c> of a
    /// permission or clear-state wrap), or the <c>TEST_SETUP_FAILED</c> that <see cref="AppNotInstalled"/> builds from one (it keeps that error as its inner exception).
    /// </summary>
    public static bool IsAppNotInstalled(Exception? error) =>
        error?.InnerException is AgentDeviceError cause
        && AgentDeviceErrors.Normalize(cause).Code == "APP_NOT_INSTALLED";

    /// <summary>
    /// Reports a missing app as a setup failure with e2e install instructions.
    /// Keeps the original cause and passes other failures through unchanged.
    /// </summary>
    public static Exception AppNotInstalled(Exception error, string app, string? where, string operation = "open")
    {
        if (!IsAppNotInstalled(error))
        {
            return error;
        }

        var location = where is null ? "" : $" ({where})";
        return new ConfigurationException(
            "TEST_SETUP_FAILED",
            $"{operation} {app} failed: {app} is not installed on the device{location}. Check the bundle id or package name. Install the build with app.install(path), or set the target's app.appPath and call app.install().",
            error.InnerException!
        );
    }

    /// <summary>
    /// Runs one agent-device command under a cancellation token and translates its failure onto the engine
    /// taxonomy: the one boundary every command crosses.
    /// </summary>
    public static async Task<T> RunCommandAsync<T>(
        string label,
        Func<CancellationToken, Task<T>> work,
        CancellationToken cancellationToken,
        string? where = null,
        CancellationToken timeoutSignal = default,
        Func<bool>? inputSent = null
    )
    {
        Task<T>? running = null;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            running = work(cancellationToken);
            return await running.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
            when (Timing.CallAborted(cancellationToken, timeoutSignal, label).Code == EngineErrorCodes.OperationTimeout)
        {
            // The operation's own budget ended the wait (upstream's `callAborted`), not the caller. A command that already failed with its own
            // classified error (an input that may have landed) keeps it,
            // and one whose input went out may have landed.
            throw running is { IsFaulted: true } && running.Exception!.InnerException is { } failed
                ? TranslateError(failed, label, where)
            : inputSent?.Invoke() == true
                ? new EngineException(
                    EngineErrorCodes.ActionMayHaveCommitted,
                    $"{label} timed out before the device answered; its input may have been dispatched",
                    retryable: false
                )
            : new EngineException(EngineErrorCodes.OperationTimeout, $"{label} timed out", retryable: false);
        }
        catch (Exception cause)
        {
            throw TranslateError(cause, label, where);
        }
    }

    /// <summary>
    /// Like <see cref="TranslateError"/>, but a ref agent-device refused as stale becomes retryable
    /// <c>NODE_STALE</c>: nothing was dispatched, so the harness may re-observe and re-resolve the node
    /// instead of failing the action. Existing stale-ref reasons are sufficient on their own: Android dialog
    /// recovery can mark a refused drag as <c>dispatched: unknown</c>. A <c>target_still_moving</c> refusal
    /// additionally requires <c>dispatched: no</c>; missing or unknown dispatch is not retryable.
    /// A target agent-device refused for a reason in <see cref="NotActionableReasons"/> with nothing dispatched is
    /// <c>NOT_ACTIONABLE</c>, with the move that gets past it: an action failure on a healthy device, never an infrastructure one.
    /// </summary>
    public static Exception StaleOr(Exception cause, string operation, string? where = null)
    {
        if (IsClassified(cause))
        {
            return cause;
        }

        var details = Details(cause);
        if (
            details.GetValueOrDefault("reason") is string reason
            && (
                StaleRefReasons.Contains(reason)
                || (reason == "target_still_moving" && details.GetValueOrDefault("dispatched") is "no")
            )
        )
        {
            return new EngineException(
                EngineErrorCodes.NodeStale,
                $"{operation}: {Message(cause)}",
                retryable: true,
                cause
            );
        }

        if (
            details.GetValueOrDefault("reason") is string refusal
            && NotActionableReasons.TryGetValue(refusal, out var hint)
            && details.GetValueOrDefault("dispatched") is "no"
        )
        {
            var text = hint is null ? WithHint(cause, Message(cause)) : $"{Message(cause)} Hint: {hint}";
            return new EngineException(
                EngineErrorCodes.NotActionable,
                $"{operation} failed: {text}",
                retryable: false,
                cause
            );
        }

        return TranslateError(cause, operation, where);
    }

    /// <summary>
    /// A <c>screen.swipe({ from, to })</c> agent-device refused for a path outside its viewport: <c>NOT_ACTIONABLE</c>, since nothing was
    /// sent and the device is fine. The keyboard hint shows only when the keyboard is what refused it. A test is told to pass
    /// <c>duration</c>; the agent, whose swipe takes none, is told to dismiss the keyboard or end the swipe above it. The keyboard refused
    /// it for an untimed swipe whose refused point lies inside the screen (<paramref name="screen"/>, read fresh, with agent-device's
    /// 1-point inset) but below the viewport's cut bottom edge, the only point a timed pan would take. Any other refusal keeps
    /// agent-device's own hint (an edge point, screenshot pixels), and an error with another reason is returned unchanged.
    /// </summary>
    public static async Task<Exception> RefusedSwipePathAsync(
        Exception cause,
        string operation,
        bool timed,
        OperationOrigin origin,
        Func<Task<ViewportSize>> screen
    )
    {
        ArgumentNullException.ThrowIfNull(cause);
        ArgumentNullException.ThrowIfNull(screen);
        var details = Details(cause);
        if (details.GetValueOrDefault("reason") is not string reason || reason != OutOfBoundsReason)
        {
            return cause;
        }

        var checkedRect = RectIn(details.GetValueOrDefault("viewport"));
        double? x = null;
        double? y = null;
        if (details.GetValueOrDefault("sample") is JsonObject sample && sample["point"] is JsonObject point)
        {
            x = NumberIn(point["x"]);
            y = NumberIn(point["y"]);
        }

        var inDp =
            details.GetValueOrDefault("coordinates") is JsonObject coordinates
            && coordinates["unit"] is JsonValue unit
            && unit.TryGetValue<string>(out var unitName)
            && unitName == "dp";
        var text = WithHint(cause, Message(cause));
        if (checkedRect is { } rect && x is { } px && y is { } py)
        {
            var belowCut = !timed && px >= rect.X + 1 && px <= rect.X + rect.Width && py > rect.Y + rect.Height;
            ViewportSize? size = null;
            if (belowCut)
            {
                try
                {
                    size = await screen().ConfigureAwait(false);
                }
                catch (Exception read) when (read is not OperationCanceledException)
                {
                    size = null;
                }
            }

            var offset = rect.X == 0 && rect.Y == 0 ? "" : $" at ({Hundredths(rect.X)}, {Hundredths(rect.Y)})";
            var refused = inDp
                ? $"Gesture point ({Hundredths(px)}, {Hundredths(py)}) is outside the usable area of the {Hundredths(rect.Width)}x{Hundredths(rect.Height)} dp viewport{offset}."
                : Message(cause);

            // `screen` reports whole dp, so under dp the widths only have to agree to within one.
            bool SameWidth(double width) => inDp ? Math.Abs(rect.Width - width) < 1 : rect.Width == width;

            if (
                size is { } screenSize
                && SameWidth(screenSize.Width)
                && rect.Height < screenSize.Height
                && py <= screenSize.Height - 1
            )
            {
                text =
                    $"{refused} Hint: Nothing was sent. The open soft keyboard cuts the {Number(screenSize.Height)}-{(inDp ? "dp" : "point")} screen to that viewport for a swipe with no duration; {(origin == OperationOrigin.Agent ? "dismiss the keyboard first, or end the swipe above it" : "pass duration to send the path as given, across the keyboard")}.";
            }
            else if (inDp)
            {
                text =
                    $"{refused} Hint: Nothing was sent. {(origin == OperationOrigin.Agent ? "Choose a point farther inside the screenshot, away from its edges." : "Use the density-independent pixels (dp) the screen reports, not screenshot pixels, and move the gesture away from the edge.")}";
            }
        }

        return new EngineException(
            EngineErrorCodes.NotActionable,
            $"{operation} failed: {text}",
            retryable: false,
            cause
        );
    }

    /// <summary>A number as agent-device writes it in a refusal: to two decimal places. Upstream's <c>hundredths</c>.</summary>
    private static string Hundredths(double value) => Number(Math.Round(value * 100) / 100);

    private static string Number(double value) => value.ToString("R", CultureInfo.InvariantCulture);

    private static (double X, double Y, double Width, double Height)? RectIn(object? value)
    {
        if (value is not JsonObject node)
        {
            return null;
        }

        return
            NumberIn(node["x"]) is { } x
            && NumberIn(node["y"]) is { } y
            && NumberIn(node["width"]) is { } width
            && NumberIn(node["height"]) is { } height
            ? (x, y, width, height)
            : null;
    }

    private static double? NumberIn(JsonNode? node) =>
        node is JsonValue value
        && value.GetValueKind() == JsonValueKind.Number
        && double.TryParse(value.ToJsonString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
            ? number
            : null;

    /// <summary>
    /// True for an error that already carries its classification: an engine, test, or configuration error.
    /// Those cross the boundary untouched; re-wrapping one would turn a <c>POLICY_DENIED</c> into an
    /// infrastructure failure.
    /// </summary>
    private static bool IsClassified(Exception cause) => cause is E2EException;

    /// <summary>The details bag the failure itself declared; the normalizer lifts some keys off it, so it is read raw.</summary>
    private static IReadOnlyDictionary<string, object?> Details(Exception? cause) =>
        cause is AgentDeviceError { Details: { } details } ? details : new Dictionary<string, object?>();

    /// <summary>
    /// The normalized message followed by the hint the failure itself declared. That hint is the recovery
    /// path (press return, tap the app's own Done control) and the model only ever sees the error text, so
    /// dropping it leaves the agent retrying the same refused action. The per-code default hint the
    /// normalizer would add is CLI advice (<c>Run apps to discover...</c>) and stays out, also when the daemon carries it
    /// over in <c>details.hint</c>, and so does agent-device's generic hint.
    /// </summary>
    private static string WithHint(Exception cause, string text)
    {
        if (
            Details(cause).GetValueOrDefault("hint") is string hint
            && hint.Trim().Length > 0
            && !CliAdvice().IsMatch(hint)
        )
        {
            if (hint.Trim() != AgentDeviceErrors.DefaultHintForCode(AgentDeviceErrors.Normalize(cause).Code))
            {
                text = $"{text} Hint: {hint.Trim()}";
            }
        }

        return AgentDeviceErrors.Normalize(cause).Code == AmbiguousMatchCode ? $"{text} {AmbiguousMatchHint}" : text;
    }

    /// <summary>The runner-state entry for a failure, by top-level code or the folded runner wire code.</summary>
    private static RunnerStateText? RunnerState(Exception cause)
    {
        if (RunnerStates.TryGetValue(AgentDeviceErrors.Normalize(cause).Code, out var byCode))
        {
            return byCode;
        }

        return
            Details(cause).GetValueOrDefault("runnerErrorCode") is string wire
            && RunnerStates.TryGetValue(wire, out var byWire)
            ? byWire
            : null;
    }

    /// <summary>True when the iOS runner acquired a snapshot and failed its own presentation check on it.</summary>
    private static bool IsPresentationFailure(Exception cause)
    {
        if (AgentDeviceErrors.Normalize(cause).Code == PresentationCode)
        {
            return true;
        }

        return Details(cause).GetValueOrDefault("reason") is string reason && PresentationReasons.Contains(reason);
    }

    /// <summary>
    /// The message for a fault of the automation runner itself: what the runner is doing, where (the
    /// session and device when the caller knows them), agent-device's own text, then the recovery. The
    /// harness reports an engine fault under the agent as <c>APP_UNREACHABLE</c>, so the message has to say
    /// the app is not the part that failed.
    /// </summary>
    private static string RunnerMessage(string operation, string? where, RunnerStateText state, Exception cause)
    {
        var location = where is null ? "" : $" ({where})";
        return $"{operation} failed: {state.Headline}{location}: {Message(cause)} The app is fine. {state.FirstMove} {RunnerRecovery}";
    }

    [GeneratedRegex(
        @"\b(?:is )?not supported\b|\bunsupported\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    )]
    private static partial Regex Unsupported();

    /// <summary>agent-device's generic hint (<c>Check command arguments and run --help</c>) is CLI advice.</summary>
    [GeneratedRegex(@"--help|command arguments", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CliAdvice();

    /// <summary>The stderr lines <c>simctl privacy</c> writes when the runtime refuses a service, matching agent-device 0.22's check.</summary>
    [GeneratedRegex(
        @"failed to ((set|grant|revoke|reset) access|create tcc authorization record)",
        RegexOptions.CultureInvariant
    )]
    private static partial Regex PrivacyRefusal();

    private sealed record RunnerStateText(string Headline, string FirstMove);
}
