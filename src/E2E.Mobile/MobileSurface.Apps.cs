// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Internal;

namespace E2E.Mobile;

/// <summary>Hinge poses <see cref="MobileSurface.FoldAsync"/> accepts: <see cref="Closed"/> lights the outer display, <see cref="HalfOpen"/> and <see cref="Open"/> the inner one.</summary>
public enum FoldPose
{
    Closed,
    HalfOpen,
    Open,
}

/// <summary>How <see cref="MobileSurface.InstallAppAsync"/> puts a build on the device.</summary>
public sealed record InstallAppOptions
{
    /// <summary>
    /// Bundle id or package of the build. <see cref="Reinstall"/> needs one: agent-device removes that app before
    /// installing. Defaults to the pinned app.
    /// </summary>
    public string? App { get; init; }

    /// <summary>Remove the installed app first so the build starts with no data.</summary>
    public bool Reinstall { get; init; }
}

/// <summary>What an install put on the device, as agent-device identified it.</summary>
/// <param name="App">The bundle id or package to open the app by.</param>
/// <param name="BundleId">The identity agent-device reported, when it reported one.</param>
public sealed record InstalledApp(string App, string? BundleId = null);

/// <summary>How <see cref="MobileSurface.OpenAppAsync"/> launches an app. Upstream's internal <c>StartAppOptions</c>.</summary>
internal sealed record OpenAppOptions
{
    /// <summary>Terminate the app first, so it starts fresh. Without it a running app is brought forward as it is.</summary>
    public bool Relaunch { get; init; }

    /// <summary>
    /// Arguments this launch hands the app: its process arguments on iOS, <c>am start</c> arguments on Android.
    /// Replaces the target's <c>LaunchArguments</c> for a relaunch of the pinned app.
    /// </summary>
    public IReadOnlyList<string>? LaunchArguments { get; init; }

    /// <summary>
    /// Arguments this launch hands the app, as an object of argument name to value; see <see cref="AppConfig.LaunchArgumentValues"/>. Replaces the
    /// target's launch arguments for a relaunch of the pinned app. At most one of this and <see cref="LaunchArguments"/> is set.
    /// </summary>
    public IReadOnlyDictionary<string, LaunchArgumentValue?>? LaunchArgumentValues { get; init; }

    /// <summary>
    /// Permissions the app holds before this launch, each granted, denied, or reset. Replaces the target's
    /// <c>Permissions</c> for a relaunch of the pinned app.
    /// </summary>
    public IReadOnlyDictionary<DevicePermission, PermissionState>? Permissions { get; init; }

    /// <summary>
    /// Grants every permission before this launch, in one agent-device <c>all</c> grant (upstream's <c>permissions: 'all'</c>), in place of
    /// <see cref="Permissions"/>. agent-device expands it: the app's declared permissions on Android, each privacy service on iOS.
    /// </summary>
    public bool AllPermissions { get; init; }
}

internal sealed partial class MobileSurface
{
    private static readonly Regex ListedApp = new(
        @"^(.*) \(([^()]+)\)\z",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1)
    );

    /// <summary>
    /// Opens an app in the session, remembering its identity for the path anchor. A link is refused before the device
    /// sees it: agent-device would open it as a URL, and <see cref="OpenLinkAsync(Uri, string?, CancellationToken)"/> is the path that carries the
    /// navigation rule. The engine's own launch options belong to a fresh launch of the pinned app: a foreground-only
    /// open of a running app takes no arguments, and a permission change there would terminate the app it means to keep.
    /// </summary>
    public async Task OpenAppAsync(
        string app,
        OpenAppOptions? options = null,
        CancellationToken cancellationToken = default,
        InputBudget? budget = null
    ) => await OpenReadableAsync(app, options, cancellationToken, budget).ConfigureAwait(false);

    /// <summary>
    /// Launches <paramref name="app"/> and reads its screen. An Android app that sits behind its crash dialog after that is
    /// restarted once, and an app that crashes as it starts fails the call. Upstream's <c>openReadable</c>.
    /// </summary>
    private async Task OpenReadableAsync(
        string app,
        OpenAppOptions? options,
        CancellationToken cancellationToken,
        InputBudget? budget
    )
    {
        options ??= new OpenAppOptions();
        var resumes = !options.Relaunch;
        var android = Options.Platform == MobilePlatform.Android;
        var before = resumes && android ? await FrontPackageAsync(cancellationToken).ConfigureAwait(false) : null;
        await StartAppAsync(app, options, cancellationToken).ConfigureAwait(false);
        var opened = await EnsureReadableAsync(app, cancellationToken, budget).ConfigureAwait(false);
        if (!android || !SnapshotProjection.ShowsCrashDialog(opened.Nodes))
        {
            return;
        }

        var id = _launchedIds.GetValueOrDefault(app) ?? app;
        if (resumes)
        {
            if (before is null || before == id)
            {
                return;
            }

            await StartAppAsync(app, options with { Relaunch = true }, cancellationToken).ConfigureAwait(false);
            opened = await EnsureReadableAsync(app, cancellationToken, budget).ConfigureAwait(false);
        }

        var front = await FrontPackageAsync(cancellationToken).ConfigureAwait(false);
        var crashed = SnapshotProjection.ShowsCrashDialog(opened.Nodes)
            ? front is not null || resumes
            : front is not null && front == before;
        if (front != id && crashed)
        {
            throw new EngineException(
                EngineErrorCodes.EngineFailure,
                $"open {app} failed: the app crashed as it started",
                retryable: false
            );
        }
    }

    /// <summary>The package of the app in front, when the device can say. Upstream's <c>frontPackage</c>.</summary>
    private async Task<string?> FrontPackageAsync(CancellationToken cancellationToken)
    {
        try
        {
            var front = await CommandAsync(
                    "foreground app",
                    DeviceMethods.CommandAppState,
                    new JsonObject(),
                    cancellationToken
                )
                .ConfigureAwait(false);
            return Text(front?["package"]);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    /// <summary>Applies the launch options and permissions, then launches <paramref name="app"/>, in the caller's lifecycle operation. Upstream's <c>startApp</c>.</summary>
    private async Task StartAppAsync(string app, OpenAppOptions? options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(app);
        DeviceLinks.AssertAppId(app);
        options ??= new OpenAppOptions();
        if (options.Permissions is { } given)
        {
            // Before any device command, so one unknown name leaves the permissions of the others unchanged (upstream's `assertPermissions`).
            foreach (var (permission, state) in given)
            {
                Permissions.AssertPermission("app.open({ permissions })", permission, state, "INVALID_ARGUMENT");
            }
        }

        var relaunch = options.Relaunch;
        var configured = relaunch && app == PinnedApp;
        var launchArguments = DeviceLaunchArguments.LaunchArgumentsForOpen(
            Options.Platform,
            options.LaunchArguments,
            options.LaunchArgumentValues
        )
            ?? (
                configured
                    ? DeviceLaunchArguments.CheckLaunchArguments(
                        "app.launchArguments",
                        _app.LaunchArguments,
                        _app.LaunchArgumentValues
                    )
                    : null
            );
        // The launch's own permissions win over the target's, as upstream's `options.permissions ?? configuredPermissions(app)`.
        var all = options.AllPermissions || (options.Permissions is null && configured && _app.AllPermissions);
        var permissions = options.Permissions ?? (configured ? _app.Permissions : null);
        // Before the launch, never after: iOS terminates a running app whose permission changed, and Android one
        // whose permission was revoked, so a change after the launch would leave the test on no screen.
        await PresetPermissionsAsync(app, all, permissions, cancellationToken).ConfigureAwait(false);

        await TimedAsync("launch", () => LaunchAsync(app, relaunch, launchArguments, cancellationToken))
            .ConfigureAwait(false);
    }

    /// <summary>Sets the permissions an app holds before it starts. Upstream's <c>presetPermissions</c>.</summary>
    private async Task PresetPermissionsAsync(
        string app,
        bool all,
        IReadOnlyDictionary<DevicePermission, PermissionState>? permissions,
        CancellationToken cancellationToken
    )
    {
        if (all)
        {
            // 'all' is one agent-device `all` grant on either platform.
            await SetAllPermissionsAsync(app, PermissionState.Grant, cancellationToken).ConfigureAwait(false);
        }
        else if (permissions is not null)
        {
            foreach (var (permission, state) in permissions)
            {
                await SetPermissionAsync(permission, state, app, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>Pause between readiness snapshot retries after a launch whose snapshot hit a transient startup state.</summary>
    private static readonly TimeSpan LaunchReadRetry = TimeSpan.FromMilliseconds(200);

    /// <summary>Cap on repeated <c>APP_NOT_RUNNING</c> retries (and the budget of an open that has none).</summary>
    private static readonly TimeSpan LaunchReadRetryCap = TimeSpan.FromSeconds(10);

    /// <summary>Whether a launch readiness snapshot error is a transient startup state that may clear once the app finishes rendering. Upstream's <c>isTransientLaunchRead</c>.</summary>
    private static bool IsTransientLaunchRead(Exception error) =>
        error is not null
        && (
            DeviceErrors.IsAppNotRunning(error)
            || DeviceErrors.IsUnreadableCapture(error)
            || DeviceErrors.IsIncompleteAndroidCapture(error)
            || DeviceErrors.IsSnapshotPresentationFailure(error)
        );

    /// <summary>
    /// Reads the launched app's screen before <c>app.open()</c> returns, retrying while the app is still arriving. Repeated
    /// <c>APP_NOT_RUNNING</c> errors stop after <see cref="LaunchReadRetryCap"/> so a crashing app fails promptly instead of burning
    /// the full timeout. Upstream's <c>ensureReadable</c>.
    /// </summary>
    private async Task<RawSnapshot> EnsureReadableAsync(
        string app,
        CancellationToken cancellationToken,
        InputBudget? budget
    )
    {
        var label = $"open {app}";
        var held = Held;
        var clock = _runtime.Clock;
        var deadline =
            budget is null ? new Deadline(LaunchReadRetryCap, clock)
            : budget.Remaining >= Time.Unbounded ? new Deadline(DateTimeOffset.MaxValue)
            : Timing.WaitDeadline(budget.Remaining, clock);
        var until = deadline;
        Exception? last = null;
        while (!until.Expired(clock.GetUtcNow()))
        {
            AssertHandleOpen(held);
            if (cancellationToken.IsCancellationRequested)
            {
                throw DeviceSupport.Cancelled($"{label} cancelled");
            }

            var left = until.Remaining(clock.GetUtcNow());
            var reads = InputBudget(label, left >= Time.Unbounded ? Time.Unbounded : left, cancellationToken);
            try
            {
                return await SnapshotAsync(true, reads, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception cause)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }

                if (cause is EngineException { Code: EngineErrorCodes.OperationTimeout })
                {
                    break;
                }

                if (!IsTransientLaunchRead(cause))
                {
                    throw;
                }

                last = cause;
                if (DeviceErrors.IsAppNotRunning(cause))
                {
                    until = Deadline.Min(until, new Deadline(LaunchReadRetryCap, clock));
                }

                if (until.Remaining(clock.GetUtcNow()) <= LaunchReadRetry)
                {
                    break;
                }

                await _runtime.Delay(LaunchReadRetry, cancellationToken).ConfigureAwait(false);
            }
        }

        AssertHandleOpen(held);
        if (cancellationToken.IsCancellationRequested)
        {
            throw DeviceSupport.Cancelled($"{label} cancelled");
        }

        var detail = last is null ? "could not be read before the timeout" : $"stayed unreadable: {last.Message}";
        throw new EngineException(
            EngineErrorCodes.EngineFailure,
            $"{label} launched the app, but its screen {detail}",
            retryable: false,
            last
        );
    }

    /// <summary>The <c>INVALID_STATE</c> of a handle that closed under a wait (upstream's <c>this.handle !== handle</c>).</summary>
    private static void AssertHandleOpen(RevocableHandle<MobileSurface>? held)
    {
        if (held is { Current: null })
        {
            throw DeviceSupport.InvalidState("the handle has closed");
        }
    }

    /// <summary>One <c>open</c> of an app, remembered as the session's app and as the screen's replacement.</summary>
    private async Task LaunchAsync(
        string app,
        bool relaunch,
        ResolvedLaunchArguments? launchArguments,
        CancellationToken cancellationToken
    )
    {
        var launchArgs = DeviceLaunchArguments.LaunchArgumentList(Options.Platform, launchArguments);
        JsonNode? result;
        try
        {
            result = await CommandAsync(
                    $"open {app}",
                    DeviceMethods.AppsOpen,
                    Selection.ToArgs(
                        ("app", JsonValue.Create(app)),
                        // Launch reconciles without the caller token; EnsureReadableAsync bounds the initial snapshot right after.
                        ("snapshot", JsonValue.Create(false)),
                        ("relaunch", relaunch ? JsonValue.Create(true) : null),
                        (
                            "launchArgs",
                            launchArgs is { Count: > 0 }
                                ? new JsonArray([
                                    .. launchArgs.Select(argument => (JsonNode?)JsonValue.Create(argument)),
                                ])
                                : null
                        )
                    ),
                    cancellationToken
                )
                .ConfigureAwait(false);
        }
        catch (Exception error) when (DeviceErrors.IsAppNotInstalled(error))
        {
            throw DeviceErrors.AppNotInstalled(error, app, _where);
        }

        RememberApp(app, Text(result?["appBundleId"]), Text(result?["appName"]));
        Launched(Text(result?["appBundleId"]) ?? Text(result?["appName"]) ?? app);
    }

    /// <summary>Associates the launch argument and display name with the canonical bundle id (upstream's <c>rememberApp</c>).</summary>
    private void RememberApp(string? target, string? bundle, string? name)
    {
        _worker.DeviceOnlySession = false;
        _appClosed = false;
        var id = bundle ?? (target is null ? null : _launchedIds.GetValueOrDefault(target) ?? target);
        if (id is null || target is null)
        {
            return;
        }

        if (target == PinnedApp)
        {
            _pinnedId = id;
        }

        _launchedIds[id] = id;
        _launchedIds[target] = id;
        if (name is not null)
        {
            _launchedIds[name] = id;
        }
    }

    /// <summary>Observations and traces use the same title rules, even when the capture lacks screen coordinates. Upstream's <c>locationFor</c>.</summary>
    private string? LocationFor(RawSnapshot raw, ProjectedSnapshot projected, ViewportSize viewport)
    {
        var title = SnapshotProjection.ScreenTitle(
            projected,
            Options.Platform,
            projected.OriginUnknown ? null : viewport
        );
        return DeviceSupport.ScreenLocation(LocationApp(raw), title);
    }

    /// <summary>
    /// The app a capture's location names. The pinned app is <c>app</c>: a recording anchors on the location, and the bundle id of a build
    /// flavor (<c>com.example.app.pr123</c>) would keep it from replaying on any other build the cache key already matched. Any other app in
    /// the foreground keeps its own id, so a step never replays there. Upstream's <c>locationApp</c>.
    /// </summary>
    private string? LocationApp(RawSnapshot raw)
    {
        var foreground = raw.AppBundleId ?? raw.AppName ?? _appIdentity;
        var pinned = PinnedApp;
        if (foreground is null || pinned is null)
        {
            return foreground;
        }

        string Canonical(string app) => _launchedIds.GetValueOrDefault(app) ?? app;

        var pinnedId = _pinnedId ?? Canonical(pinned);

        // A reported bundle id is already an id: read through the aliases, another app whose id is the target's display name would pass.
        var isPinned = raw.AppBundleId is null ? Canonical(foreground) == pinnedId : raw.AppBundleId == pinnedId;
        return isPinned ? "app" : foreground;
    }

    /// <summary>
    /// What a launch leaves behind. The identity is the app agent-device named. A link the OS routed keeps the last
    /// known one until the next snapshot reports the foreground app.
    /// </summary>
    private void Launched(string? identity)
    {
        if (identity is not null)
        {
            _appIdentity = identity;
        }

        _appSession = true;
        _launching = true;
        ScreenReplaced();
        _launchRestUntil = Options.Platform == MobilePlatform.Android ? DateTimeOffset.MaxValue : null;
    }

    /// <summary>
    /// One permission change for <c>context.setPermission</c>: on the pinned app, else on the app agent-device's session is on.
    /// The name and state are checked before any device command (upstream's <c>assertPermission</c>), a state the enum does
    /// not define refused.
    /// </summary>
    /// <exception cref="TestException"><c>INVALID_ARGUMENT</c>: a permission or state outside <see cref="DevicePermission"/> and <see cref="PermissionState"/>.</exception>
    public async Task SetPermissionAsync(
        DevicePermission permission,
        PermissionState state,
        CancellationToken cancellationToken = default
    )
    {
        // A cast number is the port's non-string name: upstream refuses a name that is not a string by its type (`got type number`).
        if (!Enum.IsDefined(permission))
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                $"context.setPermission permission must be one of {PermissionNames()}, got type number"
            );
        }

        Permissions.AssertPermission("context.setPermission", permission, state, "INVALID_ARGUMENT");
        await SetPermissionAsync(permission, state, PinnedApp, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// One permission change for <c>context.setPermission</c> by name and state, the string form of
    /// <see cref="SetPermissionAsync(DevicePermission, PermissionState, CancellationToken)"/>. A name or state agent-device does not
    /// set is refused before any device command: a misspelled name with the name it means, a missing state as <c>undefined</c>.
    /// </summary>
    /// <exception cref="TestException"><c>INVALID_ARGUMENT</c>: a name or state that is not one of the wire names.</exception>
    public async Task SetPermissionAsync(
        string? permission,
        string? state,
        CancellationToken cancellationToken = default
    )
    {
        Permissions.AssertPermission("context.setPermission", permission, state, "INVALID_ARGUMENT");
        var states = Enum.GetValues<PermissionState>();
        await SetPermissionAsync(
                Enum.GetValues<DevicePermission>()[Array.IndexOf(DevicePermissions.WireNames, permission!)],
                states[Array.FindIndex(states, known => known.WireName() == state)],
                cancellationToken
            )
            .ConfigureAwait(false);
    }

    private static string PermissionNames() => string.Join(", ", DevicePermissions.WireNames);

    /// <summary>
    /// One <c>all</c> change on <paramref name="app"/>: the grant of <c>app.permissions: 'all'</c> (<see cref="MobileAppDeclaration.AllPermissions"/>
    /// says what it grants on each platform), or the reset of an iOS storage clear.
    /// </summary>
    private async Task SetAllPermissionsAsync(string app, PermissionState state, CancellationToken cancellationToken)
    {
        var label = $"permission all {state.WireName()}";
        try
        {
            await DeviceCommandAsync(
                    label,
                    (client, token) =>
                        client.CallAsync(
                            DeviceMethods.SettingsUpdate,
                            Selection.ToArgs(
                                ("setting", JsonValue.Create("permission")),
                                ("permission", JsonValue.Create("all")),
                                ("state", JsonValue.Create(state.WireName())),
                                ("app", JsonValue.Create(app))
                            ),
                            token
                        ),
                    cancellationToken
                )
                .ConfigureAwait(false);
        }
        catch (Exception error) when (DeviceErrors.IsAppNotInstalled(error))
        {
            throw DeviceErrors.AppNotInstalled(error, app, _where, $"{label} for");
        }
    }

    /// <summary>One permission change on <paramref name="app"/>, which needs no running app and no open in the session.</summary>
    private async Task SetPermissionAsync(
        DevicePermission permission,
        PermissionState state,
        string? app,
        CancellationToken cancellationToken
    )
    {
        try
        {
            await DeviceCommandAsync(
                    $"permission {permission.WireName()} {state.WireName()}",
                    (client, token) =>
                        client.CallAsync(
                            DeviceMethods.SettingsUpdate,
                            Selection.ToArgs(
                                ("setting", JsonValue.Create("permission")),
                                ("permission", JsonValue.Create(permission.WireName())),
                                ("state", JsonValue.Create(state.WireName())),
                                ("app", app is null ? null : JsonValue.Create(app))
                            ),
                            token
                        ),
                    cancellationToken
                )
                .ConfigureAwait(false);
        }
        catch (Exception error) when (app is not null && DeviceErrors.IsAppNotInstalled(error))
        {
            throw DeviceErrors.AppNotInstalled(
                error,
                app,
                _where,
                $"permission {permission.WireName()} {state.WireName()} for"
            );
        }
    }

    /// <summary>
    /// Opens a link on the device, into <paramref name="app"/> (the pinned app when none is named). Bound to an app,
    /// agent-device hands the link to it and the session observes that app afterwards: iOS launches the app first for
    /// a web link and then opens the URL, Android starts a VIEW intent on the package. Without an app the OS routes the
    /// link to the scheme's app, a verified app link owner, or the browser. iOS needs the app: an unbound
    /// <c>open &lt;url&gt;</c> there leaves no app session, so the next snapshot would fail, and agent-device refuses a
    /// deep link without one on a physical device anyway. An unbound open reports the URL as its app name, which is no
    /// identity, and the package that took the link as its bundle id when the OS told it. The next snapshot names the
    /// foreground app either way.
    /// </summary>
    public Task OpenLinkAsync(Uri url, string? app = null, CancellationToken cancellationToken = default) =>
        OpenLinkAsync(url, app, cancellationToken, null);

    /// <summary><see cref="OpenLinkAsync(Uri, string?, CancellationToken)"/> under <paramref name="input"/>, the budget of <c>session.openLink</c> (upstream's <c>inputBudget('open link', operation)</c>).</summary>
    internal async Task OpenLinkAsync(Uri url, string? app, CancellationToken cancellationToken, InputBudget? input)
    {
        ArgumentNullException.ThrowIfNull(url);
        var target = app ?? PinnedApp;
        if (target is null && Options.Platform == MobilePlatform.Ios)
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                "screen.navigate() needs an app on iOS: pass { app }, or pin one with the target's app.bundleId or app.appPath; the session observes the app a link is opened into"
            );
        }

        // A pinned app this handle has not launched yet starts fresh, so the link reaches a clean process rather than one
        // an earlier test left behind. The link itself starts it, so the app can build the screens behind the linked one;
        // an app with launch arguments is launched first, since the link carries none.
        var starts = target is not null && target == PinnedApp && !_launchedIds.ContainsKey(target);
        var linkStarts = starts && _app.LaunchArguments is null && _app.LaunchArgumentValues is null;
        if (linkStarts)
        {
            await PresetPermissionsAsync(target!, _app.AllPermissions, _app.Permissions, cancellationToken)
                .ConfigureAwait(false);
        }
        else if (starts)
        {
            await StartAppAsync(target!, new OpenAppOptions { Relaunch = true }, cancellationToken)
                .ConfigureAwait(false);
        }

        var args = target is null
            ? Selection.ToArgs(("app", JsonValue.Create(url.AbsoluteUri)), ("snapshot", JsonValue.Create(false)))
            : Selection.ToArgs(
                ("app", JsonValue.Create(target)),
                ("snapshot", JsonValue.Create(false)),
                ("url", JsonValue.Create(url.AbsoluteUri))
            );
        if (linkStarts)
        {
            args["relaunch"] = true;
        }

        JsonNode? result;
        try
        {
            Task<JsonNode?> Deliver() =>
                CommandAsync(
                    "screen.navigate",
                    (client, token) =>
                        SendInputAsync(input, () => client.CallAsync(DeviceMethods.AppsOpen, args, token), token),
                    cancellationToken
                );
            result = await (linkStarts ? TimedAsync("launch", Deliver) : Deliver()).ConfigureAwait(false);
        }
        catch (Exception error) when (target is not null && DeviceErrors.IsAppNotInstalled(error))
        {
            throw DeviceErrors.AppNotInstalled(error, target, _where);
        }
        catch (EngineException cause)
        {
            // A device can echo the full link in both its message and its nested cause.
            var label = DeviceLinks.LinkLabel(url.AbsoluteUri);
            var message = cause.Message.Replace(url.AbsoluteUri, label, StringComparison.Ordinal);
            // A driver may echo only the path joined onto a scheme-only link base.
            if (!string.IsNullOrEmpty(url.UserInfo))
            {
                message = message.Replace(url.AbsoluteUri[(url.Scheme.Length + 1)..], label, StringComparison.Ordinal);
                message = message.Replace(url.UserInfo, "", StringComparison.Ordinal);
            }

            if (url.Query.Length > 1)
            {
                message = message.Replace(url.Query, "", StringComparison.Ordinal);
            }

            if (url.Fragment.Length > 1)
            {
                message = message.Replace(url.Fragment, "", StringComparison.Ordinal);
            }

            throw new EngineException(cause.Code, message, cause.Retryable);
        }

        RememberApp(target, Text(result?["appBundleId"]), Text(result?["appName"]));
        Launched(Text(result?["appBundleId"]) ?? (target is null ? null : Text(result?["appName"]) ?? target));
    }

    /// <summary>
    /// Terminates the session's app, then ends the session. agent-device's bare <c>close</c> ends the session and
    /// leaves the app running, so the next <see cref="OpenAppAsync"/> would resume it mid-flow. A close that names the
    /// app terminates it first. The app is the pinned one when this handle launched it; after a link or device-only recovery
    /// ended the session without launching it, only the session ends. A handle with no session open sends nothing. Upstream's
    /// <c>closeApp</c>.
    /// </summary>
    public Task CloseAppAsync(CancellationToken cancellationToken = default) =>
        AppOperationAsync(cancellationToken, () => CloseAppCoreAsync(cancellationToken));

    private async Task CloseAppCoreAsync(CancellationToken cancellationToken)
    {
        if (Options.Provider is { AttachesToRunningApp: true } || IsAttached)
        {
            throw DeviceSupport.Unsupported(
                $"app.close() would end agent-device session \"{_name}\", which this run attached to and does not own; relaunch with app.open({{ restart: true }}) instead"
            );
        }

        // Block new recovery opens while close is in flight, but commit appClosed only once close succeeds or confirms nothing is open.
        _closingApp = true;
        try
        {
            while (true)
            {
                Task? opening;
                lock (_worker.OpeningDeviceSessionGate)
                {
                    opening = _worker.OpeningDeviceSession;
                }

                if (opening is null)
                {
                    break;
                }

                await Timing
                    .RaceAbortAsync(
                        () =>
                            opening.ContinueWith(
                                static _ => { },
                                CancellationToken.None,
                                TaskContinuationOptions.ExecuteSynchronously,
                                TaskScheduler.Default
                            ),
                        cancellationToken,
                        "app.close"
                    )
                    .ConfigureAwait(false);
            }

            var app = PinnedApp;
            if (app is null || !_launchedIds.ContainsKey(app))
            {
                if (!_appSession && !_worker.DeviceOnlySession)
                {
                    _appClosed = true;
                    return;
                }

                // A link or device-only recovery may have opened a session without launching the pinned app. Leave other app processes running.
                await CommandAsync("app.close", DeviceMethods.SessionsClose, null, cancellationToken)
                    .ConfigureAwait(false);
                ForgetRemovedApp(null, null, closed: true);
                _worker.DeviceOnlySession = false;
                _appClosed = true;
                return;
            }

            await CommandAsync(
                    "app.close",
                    DeviceMethods.AppsClose,
                    Selection.ToArgs(("app", JsonValue.Create(app))),
                    cancellationToken
                )
                .ConfigureAwait(false);
            ForgetRemovedApp(app, app, closed: true);
            _worker.DeviceOnlySession = false;
            _appClosed = true;
        }
        finally
        {
            _closingApp = false;
        }
    }

    /// <summary>Forgets the launch aliases and session marker of an app uninstalled, reset, or closed; <paramref name="closed"/> clears the app session too. Upstream's <c>forgetRemovedApp</c>.</summary>
    private void ForgetRemovedApp(string? target, string? removed, bool closed = false)
    {
        string? Canonical(string? name) => name is null ? null : _launchedIds.GetValueOrDefault(name) ?? name;
        var ids = new HashSet<string?> { Canonical(target), Canonical(removed) };
        if (closed)
        {
            _appSession = false;
        }

        if (_pinnedId is not null && ids.Contains(_pinnedId))
        {
            _pinnedId = null;
        }

        _appIdentity = null;
        _launching = false;
        ScreenReplaced();
        foreach (var (alias, id) in _launchedIds.ToList())
        {
            if (ids.Contains(id))
            {
                _launchedIds.Remove(alias);
            }
        }
    }

    /// <summary>
    /// Installs a build on the session's device. <see cref="InstallAppOptions.Reinstall"/> removes the app named by
    /// <see cref="InstallAppOptions.App"/> (else the pinned app) first, so the build starts with no data. A plain
    /// install replaces the binary and keeps its data. Without a path the target's <c>AppPath</c> is installed. A leased
    /// daemon can resolve an absolute path on its own filesystem. Other explicit paths must exist on the runner.
    /// </summary>
    public Task<InstalledApp> InstallAppAsync(
        string? appPath = null,
        InstallAppOptions? options = null,
        CancellationToken cancellationToken = default
    ) => AppOperationAsync(cancellationToken, () => InstallAppCoreAsync(appPath, options, cancellationToken));

    private async Task<InstalledApp> InstallAppCoreAsync(
        string? appPath,
        InstallAppOptions? options,
        CancellationToken cancellationToken
    )
    {
        options ??= new InstallAppOptions();
        var build = appPath
            ?? _app.AppPath
            ?? throw DeviceSupport.InvalidState(
                "installApp needs a build: pass a path, or name one with the target's app.appPath"
            );
        var resolved = Path.GetFullPath(build, _projectRoot);

        // The remote client uploads a runner-visible build and forwards an absent path to the leased daemon. Relative
        // paths belong to the project root.
        var daemonCanResolve = _binding?.Daemon is not null && Path.IsPathRooted(build);
        if (
            appPath is not null
            && (
                appPath.Trim().Length == 0
                || (!daemonCanResolve && !(File.Exists(resolved) || Directory.Exists(resolved)))
            )
        )
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                $"app.install({JsonSerializer.Serialize(appPath)}): no build at {resolved}; the path resolves against the project root"
            );
        }

        var engineBuild =
            appPath is null || (_app.AppPath is not null && resolved == Path.GetFullPath(_app.AppPath, _projectRoot));
        var app = options.App ?? (engineBuild ? _app.BundleId : null) ?? (options.Reinstall ? PinnedApp : null);
        if (options.Reinstall && app is null)
        {
            throw DeviceSupport.InvalidState(
                "reinstall needs an app: pass `app`, or pin one with the target's app.bundleId or app.appPath"
            );
        }

        var result = await CommandAsync(
                $"install {resolved}",
                options.Reinstall && app is not null ? DeviceMethods.AppsReinstall : DeviceMethods.AppsInstall,
                Selection.ToArgs(
                    ("app", app is null ? null : JsonValue.Create(app)),
                    ("appPath", JsonValue.Create(resolved))
                ),
                cancellationToken
            )
            .ConfigureAwait(false);
        var identity = Text(result?["bundleId"]) ?? Text(result?["package"]);
        var opensBy = identity
            ?? app
            ?? throw new EngineException(
                EngineErrorCodes.EngineFailure,
                $"installed {resolved}, but agent-device reported no bundle id or package for it, so nothing can open it: name the app with the target's `app.bundleId` or installApp's `app` option",
                retryable: false
            );
        var installed = new InstalledApp(opensBy, identity);

        // The engine's own build, installed: without an app, this is what app.open() launches from here on.
        if (engineBuild)
        {
            var pinned = PinnedApp;
            InstalledApp = installed.App;

            // A build under another id is now the pinned app, so the old launch no longer says which app that is.
            if (PinnedApp != pinned)
            {
                _pinnedId = null;
            }
        }

        return installed;
    }

    /// <summary>
    /// Removes an app (default: the pinned one) from the session's device and resolves to whether it was installed; an app
    /// named by id that is not there is no error (a missing display name is <c>APP_NOT_INSTALLED</c>). Removing an app drops
    /// the nodes read from the session's screen, and removing the build <see cref="InstallAppAsync"/> pinned without an
    /// <c>app.bundleId</c> unpins it, so <c>app.open()</c> asks for an install instead of launching an app that is gone.
    /// </summary>
    public Task<bool> UninstallAppAsync(string? app = null, CancellationToken cancellationToken = default) =>
        AppOperationAsync(cancellationToken, () => UninstallAppCoreAsync(app, cancellationToken));

    private async Task<bool> UninstallAppCoreAsync(string? app, CancellationToken cancellationToken)
    {
        var target = AppArgument("uninstallApp", app);
        var result = await CommandAsync(
                $"uninstall {target}",
                DeviceMethods.AppsUninstall,
                Selection.ToArgs(("app", JsonValue.Create(target))),
                cancellationToken
            )
            .ConfigureAwait(false);

        // agent-device resolves display names too: compare the id it removed, not only the string the caller passed.
        var removed = Text(result?["appId"]) ?? target;

        // The identity may be a display name no id comparison matches, so it always goes: the next snapshot fills it again.
        _appIdentity = null;
        string? CanonicalOf(string? name) => name is null ? null : _launchedIds.GetValueOrDefault(name) ?? name;
        var gone = new HashSet<string?> { CanonicalOf(target), CanonicalOf(removed) };
        if (_pinnedId is not null && gone.Contains(_pinnedId))
        {
            _pinnedId = null;
        }

        foreach (var (alias, id) in _launchedIds.ToList())
        {
            if (gone.Contains(id))
            {
                _launchedIds.Remove(alias);
            }
        }

        _launching = false;
        ScreenReplaced();
        if (target == InstalledApp || removed == InstalledApp)
        {
            InstalledApp = null;
        }

        return result?["wasInstalled"] is JsonValue installed
            && installed.TryGetValue<bool>(out var wasInstalled)
            && wasInstalled;
    }

    /// <summary>
    /// Whether an app (default: the pinned one) is on the session's device, system apps included. <paramref name="app"/> is
    /// a bundle id or package, or the exact name agent-device lists the app under.
    /// </summary>
    public async Task<bool> IsAppInstalledAsync(string? app = null, CancellationToken cancellationToken = default)
    {
        var target = AppArgument("isAppInstalled", app);
        var apps = await CommandAsync(
                "list apps",
                DeviceMethods.AppsList,
                Selection.ToArgs(("appsFilter", JsonValue.Create("all"))),
                cancellationToken
            )
            .ConfigureAwait(false);
        return apps is JsonArray entries && entries.Any(entry => ListsApp(Text(entry), target));
    }

    /// <summary>
    /// Whether one line of agent-device's app list names <paramref name="app"/>. A line reads <c>Name (id)</c>, the bundle id
    /// or package in the parentheses, or carries the id alone; either the id or the whole name matches.
    /// </summary>
    internal static bool ListsApp(string? entry, string app)
    {
        if (entry is null)
        {
            return false;
        }

        if (entry == app)
        {
            return true;
        }

        var named = ListedApp.Match(entry);
        return named.Success && (named.Groups[2].Value == app || named.Groups[1].Value == app);
    }

    /// <summary>The app a <c>device</c> method names, else the pinned one; neither is <c>INVALID_STATE</c>.</summary>
    private string AppArgument(string method, string? app) =>
        app
        ?? PinnedApp
        ?? throw DeviceSupport.InvalidState(
            $"{method} needs an app: pass a bundle id or package, pin one with the target's app.bundleId, or {UninstalledBuild}"
        );

    /// <summary>
    /// Sends a foldable simulator's or emulator's hinge to a pose. agent-device confirms it before it answers: the
    /// hinge angle through CoreDevice on iOS, the device state the guest commits on Android. The pose moves the app to
    /// another panel, so it counts as an action like a rotation. A device without a hinge comes back from agent-device
    /// as <c>UNSUPPORTED_OPERATION</c>.
    /// </summary>
    public Task FoldAsync(FoldPose pose, CancellationToken cancellationToken = default) =>
        DeviceScreenCommandAsync(
            "context.fold",
            (client, token) =>
                client.CallAsync(
                    DeviceMethods.CommandFold,
                    Selection.ToArgs(("pose", JsonValue.Create(pose.WireName()))),
                    token
                ),
            cancellationToken
        );

    /// <summary>
    /// Sets the whole device's language and region through agent-device's <c>settings locale</c>. The locale it replaced is kept for
    /// <see cref="RestoreLocaleAsync(CancellationToken)"/> the first time, inside the tracked request, so a change that lands after its caller gave up is still
    /// put back. It counts as an action: Android redraws a running app in the new language at once. Upstream's surface <c>setLocale</c>.
    /// </summary>
    public async Task SetLocaleAsync(string? locale, CancellationToken cancellationToken = default)
    {
        var tag = E2E.Mobile.Locale.RequireLocale(locale);
        await DeviceScreenCommandAsync(
                "context.setLocale",
                (client, token) =>
                {
                    var change = ChangeLocaleAsync(client, tag, token);
                    lock (_worker.LocaleChanges)
                    {
                        _worker.LocaleChanges.Add(change);
                    }

                    _ = change.ContinueWith(
                        settled =>
                        {
                            lock (_worker.LocaleChanges)
                            {
                                _worker.LocaleChanges.Remove(settled);
                            }
                        },
                        CancellationToken.None,
                        TaskContinuationOptions.ExecuteSynchronously,
                        TaskScheduler.Default
                    );
                    return change;
                },
                cancellationToken
            )
            .ConfigureAwait(false);
    }

    private async Task<JsonNode?> ChangeLocaleAsync(
        IDeviceClient client,
        string tag,
        CancellationToken cancellationToken
    )
    {
        var result = await client
            .CallAsync(
                DeviceMethods.SettingsUpdate,
                Selection.ToArgs(("setting", JsonValue.Create("locale")), ("state", JsonValue.Create(tag))),
                cancellationToken
            )
            .ConfigureAwait(false);
        _worker.LocaleToRestore ??= new LocaleRestore(E2E.Mobile.Locale.PreviousLocale(result));
        return result;
    }

    /// <summary>
    /// Puts back the locale the device held before the first <c>context.setLocale</c> since the last restore; <c>reset</c> when agent-device
    /// reported none. A change still pending settles first, so it cannot land after the restore, and its locale is the one kept. Upstream's
    /// surface <c>restoreLocale</c>.
    /// </summary>
    internal Task RestoreLocaleAsync(CancellationToken cancellationToken) =>
        RestoreLocaleAsync(_runtime, _worker, _where, cancellationToken);

    internal static async Task RestoreLocaleAsync(
        MobileRuntime runtime,
        DeviceWorker worker,
        string? where,
        CancellationToken cancellationToken
    )
    {
        Task[] pending;
        lock (worker.LocaleChanges)
        {
            pending = [.. worker.LocaleChanges];
        }

        if (pending.Length > 0)
        {
            try
            {
                await Task.WhenAll(
                        pending.Select(task =>
                            task.ContinueWith(
                                static _ => { },
                                CancellationToken.None,
                                TaskContinuationOptions.ExecuteSynchronously,
                                TaskScheduler.Default
                            )
                        )
                    )
                    .WaitAsync(cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw DeviceSupport.Cancelled("settling a device locale change cancelled");
            }
        }

        var restore = worker.LocaleToRestore;
        if (restore is null || (worker.Tracked ?? worker.Client) is not { } client)
        {
            return;
        }

        await DeviceErrors
            .RunCommandAsync(
                "restore the device locale",
                token =>
                    client.CallAsync(
                        DeviceMethods.SettingsUpdate,
                        DevicePool
                            .DeviceSelectionFor(runtime.Options.Platform, worker.Binding)
                            .ToArgs(
                                ("setting", JsonValue.Create("locale")),
                                ("state", JsonValue.Create(restore.Locale ?? "reset"))
                            ),
                        token
                    ),
                cancellationToken,
                where
            )
            .ConfigureAwait(false);
        if (ReferenceEquals(worker.LocaleToRestore, restore))
        {
            worker.LocaleToRestore = null;
        }
    }

    /// <summary>
    /// Resets the simulator's keychain through agent-device. simctl resets the whole simulator's, not one app's, and only
    /// a simulator has one to reset: Android is refused before any device command.
    /// </summary>
    public Task ClearKeychainAsync(CancellationToken cancellationToken = default)
    {
        if (Options.Platform != MobilePlatform.Ios)
        {
            return Task.FromException(
                DeviceSupport.Unsupported(
                    "context.clearKeychain resets an iOS simulator keychain; Android has none to reset"
                )
            );
        }

        return DeviceCommandAsync(
            "context.clearKeychain",
            (client, token) =>
                client.CallAsync(
                    DeviceMethods.SettingsUpdate,
                    Selection.ToArgs(
                        ("setting", JsonValue.Create("reset-keychain")),
                        ("state", JsonValue.Create("clear"))
                    ),
                    token
                ),
            cancellationToken
        );
    }
}

/// <summary>The names agent-device knows a hinge pose by.</summary>
public static class FoldPoses
{
    public static string WireName(this FoldPose pose) =>
        pose switch
        {
            FoldPose.Closed => "closed",
            FoldPose.HalfOpen => "half-open",
            FoldPose.Open => "open",
            _ => throw new ArgumentOutOfRangeException(nameof(pose), pose, "Unknown hinge pose."),
        };
}
