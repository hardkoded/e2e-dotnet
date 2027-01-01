// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Encodings.Web;
using System.Text.Json;
using E2E.Engine;
using E2E.Internal;
using E2E.MobileExperimental.Core;

namespace E2E.MobileExperimental;

/// <summary>How <c>app.install()</c> puts a build on the device. Upstream's <c>InstallAppOptions</c>.</summary>
public sealed record InstallAppOptions
{
    /// <summary>Bundle id or package of the build. <see cref="Reinstall"/> removes that app before installing. Defaults to the pinned app.</summary>
    public string? App { get; init; }

    /// <summary>Remove the installed app first so the build starts with no data.</summary>
    public bool Reinstall { get; init; }
}

/// <summary>What an install put on the device. Upstream's <c>InstalledApp</c>.</summary>
public sealed record InstalledApp(string App, string? BundleId = null);

/// <summary>The options of a call that opens an app. Upstream's <c>AppLaunchOptions</c>.</summary>
internal sealed record AppLaunchOptions
{
    public string? App { get; init; }

    public bool Restart { get; init; }

    public IReadOnlyList<string>? LaunchArguments { get; init; }

    /// <summary>.NET-only: upstream's <c>launchArguments</c> in its object form.</summary>
    public IReadOnlyDictionary<string, LaunchArgumentValue?>? LaunchArgumentValues { get; init; }

    public LaunchPermissions? Permissions { get; init; }
}

/// <summary>Whether an app that was in front may have stopped. Upstream's <c>Suspicion</c>.</summary>
internal enum Suspicion
{
    Ended,
    Unknown,
}

/// <summary>Whether an app is running. Upstream's <c>Running</c>: yes, no, or a <see cref="Suspicion"/>.</summary>
internal enum Running
{
    Yes,
    No,
    Ended,
    Unknown,
}

/// <summary>What a surface hands <see cref="SurfaceApps"/>. Upstream's <c>AppsHost</c>; <c>I</c> is the port's interface prefix.</summary>
internal interface IAppsHost
{
    MobileOptions Options { get; }

    DriverLink Link { get; }

    ScreenRest Rest { get; }

    Task<Screens.Capture> ReadInteractive(EngineCall operation, InputBudget input);

    void ScreenReplaced();
}

/// <summary>Upstream's <c>surface-apps.ts</c>: opening, closing, installing and granting to the app under test.</summary>
internal sealed class SurfaceApps
{
    /// <summary>Upstream's <c>UNINSTALLED_BUILD</c>.</summary>
    private const string UninstalledBuild =
        "the build the engine's `app.appPath` names installed first with `app.install()`";

    /// <summary>Upstream's <c>LAUNCH_READ_RETRY_MS</c>.</summary>
    private const double LaunchReadRetryMs = 200;

    /// <summary>Upstream's <c>LAUNCH_READ_RETRY_CAP_MS</c>.</summary>
    private const double LaunchReadRetryCapMs = 10_000;

    private static readonly JsonSerializerOptions s_json = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly IAppsHost _host;
    private readonly Platform _platform;
    private readonly DriverLink _link;
    private readonly LifecycleQueue _operations = new();
    private OpenApps? _open;
    private string? _identity;
    private bool _launching;

    public SurfaceApps(IAppsHost host)
    {
        ArgumentNullException.ThrowIfNull(host);
        _host = host;
        _platform = host.Options.Platform;
        _link = host.Link;
    }

    public MobileAppDeclaration Declared { get; set; } = new();

    public string ProjectRoot { get; set; } = Directory.GetCurrentDirectory();

    /// <summary>
    /// The bundle id of the build <see cref="Declared"/>.AppPath installed, when it is known. Upstream's <c>installedApp</c>,
    /// renamed because <see cref="InstalledApp"/> is a type.
    /// </summary>
    public string? InstalledAppId { get; set; }

    public string? PinnedApp => Declared.BundleId ?? InstalledAppId;

    public bool IsLaunching => _launching;

    public void OpenHandle() =>
        _open = new OpenApps
        {
            Launched = new Dictionary<string, string>(StringComparer.Ordinal),
            Suspects = new Dictionary<string, Suspicion>(StringComparer.Ordinal),
        };

    public void CloseHandle() => _open = null;

    public void ForgetDevice()
    {
        _identity = null;
        InstalledAppId = null;
    }

    public void RequireApp()
    {
        if (_open?.Session is null)
        {
            throw Support.InvalidState("the app is not open; call app.open() or screen.navigate() first");
        }
    }

    public Action SameHandle()
    {
        var open = _open;
        return () =>
        {
            if (!ReferenceEquals(_open, open))
            {
                throw Support.InvalidState("the handle has closed");
            }
        };
    }

    public void NoteForeground(RawSnapshot raw)
    {
        ArgumentNullException.ThrowIfNull(raw);
        _launching = false;
        _identity = raw.AppBundleId ?? raw.AppName ?? _identity;
    }

    public void NoteStopped(string? app)
    {
        if (app is not null)
        {
            Forget(app, true);
            return;
        }

        _launching = false;
        _host.ScreenReplaced();
    }

    public Task OpenApp(string app, bool relaunch, EngineCall operation) => Lifecycle(operation.Signal, async () =>
        {
            async Task<Running> Brought()
            {
                var running = await IsRunning(app, operation).ConfigureAwait(false);
                return running == Running.No ? Running.Yes : running;
            }

            var running = relaunch ? Running.No : await Brought().ConfigureAwait(false);
            await OpenReadable(
                    app,
                    running,
                    new StartOptions(),
                    operation,
                    new EngineCall(operation.Signal, TimeSpan.FromMilliseconds(LaunchReadRetryCapMs), operation.Origin)
                )
                .ConfigureAwait(false);
        });

    public Task Lifecycle(
        CancellationToken signal,
        Func<Task> work,
        bool beforeOpen = false,
        Func<Exception>? aborted = null
    ) =>
        Lifecycle(
            signal,
            async () =>
            {
                await work().ConfigureAwait(false);
                return true;
            },
            beforeOpen,
            aborted
        );

    public async Task<T> Lifecycle<T>(
        CancellationToken signal,
        Func<Task<T>> work,
        bool beforeOpen = false,
        Func<Exception>? aborted = null
    )
    {
        ArgumentNullException.ThrowIfNull(work);
        if (!beforeOpen)
        {
            RequireOpen("app operation");
        }

        var sameHandle = SameHandle();
        Exception Cancelled() => aborted?.Invoke() ?? Errors.Cancelled("operation cancelled");
        if (signal.IsCancellationRequested)
        {
            throw Cancelled();
        }

        var turn = _operations.RunAsync(
            async () =>
            {
                if (signal.IsCancellationRequested)
                {
                    throw Cancelled();
                }

                sameHandle();
                return await work().ConfigureAwait(false);
            },
            CancellationToken.None
        );
        _ = turn.ContinueWith(
            static task => _ = task.Exception,
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted,
            TaskScheduler.Default
        );
        try
        {
            return await turn.WaitAsync(signal).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (signal.IsCancellationRequested)
        {
            throw Cancelled();
        }
    }

    public Task SetPermission(Permission permission, PermissionState state, EngineCall operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        Permissions.AssertPermission("context.setPermission", permission, state, "INVALID_ARGUMENT");
        var app = AppArgument("context.setPermission", null);
        return Guarded();
        async Task Guarded()
        {
            var open = _open;
            var id = open?.Launched.GetValueOrDefault(app);
            var wasInFront = id is not null && await IsInFront(id, operation).ConfigureAwait(false) == true;
            await ApplyPermission(permission, state, app, operation).ConfigureAwait(false);
            if (wasInFront && open is not null && id is not null)
            {
                open.Suspects[id] =
                    await IsInFront(id, operation).ConfigureAwait(false) == false ? Suspicion.Ended : Suspicion.Unknown;
            }
        }
    }

    public Task CloseApp(EngineCall operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        return Lifecycle(operation.Signal, async () =>
        {
            var pinned = PinnedApp;
            var open = _open;
            var running =
                pinned is not null && open?.Launched.ContainsKey(pinned) == true
                    ? await FindApp(pinned, operation).ConfigureAwait(false)
                    : null;
            if (running is null && open?.Session is null)
            {
                return;
            }

            if (running is not null)
            {
                await AppCommand("app.close", (driver, call) => driver.CloseApp(running, call), operation)
                    .ConfigureAwait(false);
            }

            Forget(running, true);
        });
    }

    public Task OpenRequestedApp(AppLaunchOptions options, EngineCall call)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(call);
        var clock = _host.Rest.Time;
        var endsAt = clock.GetUtcNow() + call.Timeout;
        EngineCall Remaining() => Support.Within(call, endsAt, clock);
        return Lifecycle(call.Signal, async () =>
        {
            var app = options.App ?? PinnedApp;
            if (app is null)
            {
                throw Support.Unsupported($"app.open() needs the target's `app.bundleId`, or {UninstalledBuild}");
            }

            var running =
                options.Restart == true ? Running.No : await IsRunning(app, Remaining()).ConfigureAwait(false);
            if (running is Running.Yes or Running.Unknown && HasLaunchOptions(options))
            {
                var hint = app == PinnedApp ? " or call app.close() first" : "";
                var problem =
                    running == Running.Yes
                        ? "the app is already running"
                        : "the app may still be running after its permission changed";
                throw new TestException("INVALID_ARGUMENT", $"{problem}; pass {{ restart: true }}{hint}");
            }

            await OpenReadable(
                    app,
                    running,
                    new StartOptions(options.LaunchArguments, options.LaunchArgumentValues, options.Permissions),
                    Remaining(),
                    Remaining()
                )
                .ConfigureAwait(false);
        });
    }

    public async Task Navigate(Uri url, string? app, EngineCall call, InputBudget input)
    {
        ArgumentNullException.ThrowIfNull(url);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(call);
        var clock = _host.Rest.Time;
        var endsAt = clock.GetUtcNow() + call.Timeout;
        EngineCall Remaining() => Support.Within(call, endsAt, clock);
        using var timeout = new CancellationTokenSource();
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(call.Signal, timeout.Token);
        Exception? failure = null;
        await Lifecycle(
                linked.Token,
                () => NavigateWork(url, app, Remaining, input, timeout, value => failure = value),
                aborted: () => failure ?? Errors.Cancelled("operation cancelled")
            )
            .ConfigureAwait(false);
    }

    public Task<InstalledApp> InstallApp(string? appPath, InstallAppOptions options, EngineCall operation)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(operation);
        return Lifecycle(operation.Signal, () => Install(appPath, options, operation), beforeOpen: true);
    }

    public Task<bool> UninstallApp(string? app, EngineCall operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        return Lifecycle(operation.Signal, async () =>
        {
            var target = AppArgument("app.uninstall()", app);
            var bundleId = await FindApp(target, operation).ConfigureAwait(false);
            var removed = false;
            if (bundleId is not null)
            {
                var id = bundleId;
                removed = await AppCommand(
                        $"uninstall {target}",
                        (driver, call) => driver.UninstallApp(id, call),
                        operation
                    )
                    .ConfigureAwait(false);
            }

            Forget(target);
            if (bundleId is not null)
            {
                Forget(bundleId);
            }

            if (target == InstalledAppId || bundleId == InstalledAppId)
            {
                InstalledAppId = null;
            }

            return removed;
        });
    }

    public async Task<bool> IsAppInstalled(string? app, EngineCall operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        var target = AppArgument("app.isInstalled()", app);
        var apps = await _link
            .Command("list apps", (driver, call) => driver.ListApps(call), operation)
            .ConfigureAwait(false);
        return apps.Any(entry => entry.BundleId == target || entry.Name == target);
    }

    public Task Reset(EngineCall operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        return Lifecycle(operation.Signal, async () =>
        {
            var app = PinnedApp;
            if (app is null)
            {
                throw Support.Unsupported(
                    $"context.storage.clear() needs the target's `app.bundleId`, or {UninstalledBuild}"
                );
            }

            var bundleId = await BundleIdOf(app, operation, "clear app state of").ConfigureAwait(false);
            try
            {
                await AppCommand("clear app state", (driver, call) => driver.ClearAppData(bundleId, call), operation)
                    .ConfigureAwait(false);
            }
            catch (Exception error)
            {
                throw Errors.AppNotInstalled(error, app, _link.Where, "clear app state of");
            }

            Forget(app, true);
            if (_platform != Platform.Ios)
            {
                return;
            }

            try
            {
                await ApplyPermission(Permission.All, PermissionState.Reset, bundleId, operation).ConfigureAwait(false);
            }
            catch (Exception cause)
            {
                if (cause is not EngineException { Code: EngineErrorCodes.UnsupportedCapability })
                {
                    throw;
                }
            }
        });
    }

    public string? Location(RawSnapshot raw)
    {
        ArgumentNullException.ThrowIfNull(raw);
        var foreground = raw.AppBundleId ?? raw.AppName ?? _identity;
        var pinned = PinnedApp;
        if (foreground is null || pinned is null)
        {
            return foreground;
        }

        string Canonical(string app) => _open?.Launched.GetValueOrDefault(app) ?? app;
        var pinnedId = _open?.PinnedId ?? Canonical(pinned);
        var isPinned = raw.AppBundleId is null ? Canonical(foreground) == pinnedId : raw.AppBundleId == pinnedId;
        return isPinned ? "app" : foreground;
    }

    public void Forget(string? app, bool closed = false)
    {
        var open = _open;
        if (open is null)
        {
            return;
        }

        var launched = open.Launched;
        var id = app is null ? null : launched.GetValueOrDefault(app) ?? app;
        if (closed || id == open.Session?.Id)
        {
            open.Session = null;
        }

        if (id == open.PinnedId)
        {
            open.PinnedId = null;
        }

        _identity = null;
        _launching = false;
        _host.ScreenReplaced();
        foreach (var alias in launched.Where(pair => pair.Value == id).Select(pair => pair.Key).ToList())
        {
            launched.Remove(alias);
        }
    }

    private async Task NavigateWork(
        Uri url,
        string? app,
        Func<EngineCall> remaining,
        InputBudget input,
        CancellationTokenSource timeout,
        Action<Exception> aborted
    )
    {
        var open = _open;
        var pinned = PinnedApp;
        var sameHandle = SameHandle();
        var target = app ?? pinned;
        if (target is null && _platform == Platform.Ios)
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                "screen.navigate() needs an app on iOS: pass { app }, or pin one with the engine's app.bundleId or app.appPath; the session observes the app a link is opened into"
            );
        }

        var starts = target is not null && target == pinned && _open?.Launched.ContainsKey(target) != true;
        var linkStarts = starts && Declared.LaunchArguments is null;
        if (linkStarts && target is not null && Declared.Permissions is not null)
        {
            await PresetPermissions(target, Declared.Permissions, remaining).ConfigureAwait(false);
        }

        if (starts && !linkStarts && target is not null)
        {
            await StartApp(target, Running.No, new StartOptions(), remaining()).ConfigureAwait(false);
        }

        var bundleId = target is null ? null : await BundleIdOf(target, remaining(), "open").ConfigureAwait(false);
        var parameters = new AppOpenParams
        {
            BundleId = bundleId,
            Url = Links.Href(url),
            Relaunch = linkStarts,
            Arguments = [],
            Environment = new Dictionary<string, string>(StringComparer.Ordinal),
        };
        var driver = _link.RequireDriver();
        Task<Envelope<ForegroundAppInfo>>? pending = null;
        try
        {
            var opened = await input
                .Send(bounded => pending = driver.OpenApp(parameters, bounded))
                .ConfigureAwait(false);
            sameHandle();
            Launched(target, opened);
        }
        catch (Exception cause)
        {
            var failure = LinkFailure(
                Errors.TranslateError(cause, "screen.navigate", _link.Where),
                url,
                target,
                _link.Where
            );
            if (pending is not null && failure is E2EException { Code: EngineErrorCodes.ActionMayHaveCommitted })
            {
                aborted(failure);
                await timeout.CancelAsync().ConfigureAwait(false);
                var late = await pending.ConfigureAwait(false);
                if (late.Ok && ReferenceEquals(_open, open))
                {
                    Launched(target, late.Value!);
                }
            }

            throw failure;
        }
    }

    private async Task<InstalledApp> Install(string? appPath, InstallAppOptions options, EngineCall operation)
    {
        var build = appPath ?? Declared.AppPath;
        if (build is null)
        {
            throw Support.InvalidState(
                "app.install() needs a build: pass a path, or name one with the engine's app.appPath"
            );
        }

        var resolved = Path.GetFullPath(build, ProjectRoot);
        if (
            appPath is not null
            && (string.IsNullOrWhiteSpace(appPath) || !(File.Exists(resolved) || Directory.Exists(resolved)))
        )
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                $"app.install({JsonSerializer.Serialize(appPath, s_json)}): no build at {resolved}; the path resolves against the project root"
            );
        }

        var reinstall = options.Reinstall;
        var engineBuild =
            appPath is null
            || (Declared.AppPath is not null && resolved == Path.GetFullPath(Declared.AppPath, ProjectRoot));
        var app = options.App ?? (engineBuild ? Declared.BundleId : null) ?? (reinstall ? PinnedApp : null);
        if (reinstall && app is null)
        {
            throw Support.InvalidState(
                "reinstall needs an app: pass `app`, or pin one with the engine's app.bundleId or app.appPath"
            );
        }

        var bundleId =
            app is null || app.Contains('.') || !reinstall ? app : await FindApp(app, operation).ConfigureAwait(false);
        var namedBundle = bundleId?.Contains('.') == true ? bundleId : null;
        var installed = await AppCommand(
                $"install {resolved}",
                (driver, call) =>
                    driver.InstallApp(
                        new AppInstallParams
                        {
                            Path = resolved,
                            Reinstall = reinstall,
                            BundleId = namedBundle,
                        },
                        call
                    ),
                operation
            )
            .ConfigureAwait(false);
        if (reinstall)
        {
            Forget(app);
        }

        if (reinstall || _open?.Launched.ContainsKey(installed.BundleId) == true)
        {
            Forget(installed.BundleId);
        }

        if (engineBuild)
        {
            var pinned = PinnedApp;
            InstalledAppId = installed.BundleId;
            if (_open is not null && PinnedApp != pinned)
            {
                _open.PinnedId = null;
            }
        }

        return new InstalledApp(installed.BundleId, installed.BundleId);
    }

    private string AppArgument(string method, string? app)
    {
        var target = app ?? PinnedApp;
        if (target is null)
        {
            throw Support.InvalidState(
                $"{method} needs an app: pass a bundle id or package, pin one with the engine's app.bundleId, or {UninstalledBuild}"
            );
        }

        return target;
    }

    private async Task<bool> PresetPermissions(string app, LaunchPermissions permissions, Func<EngineCall> remaining)
    {
        if (permissions.Named is null)
        {
            await ApplyPermission(Permission.All, PermissionState.Grant, app, remaining()).ConfigureAwait(false);
            return true;
        }

        var entries = permissions.Named.ToList();
        foreach (var (permission, state) in entries)
        {
            await ApplyPermission(permission, state, app, remaining()).ConfigureAwait(false);
        }

        return entries.Count > 0;
    }

    private async Task ApplyPermission(Permission permission, PermissionState state, string app, EngineCall operation)
    {
        var label = $"permission {WireName(permission)} {WireName(state)}";
        var bundleId = await BundleIdOf(app, operation, $"{label} for").ConfigureAwait(false);
        if (_open is not null && !_open.Suspects.ContainsKey(bundleId))
        {
            _open.Suspects[bundleId] = Suspicion.Unknown;
        }

        try
        {
            await _link
                .Command(
                    label,
                    (driver, call) =>
                        driver.SetPermission(
                            new PermissionParams
                            {
                                BundleId = bundleId,
                                Permission = permission,
                                State = state,
                            },
                            call
                        ),
                    operation
                )
                .ConfigureAwait(false);
        }
        catch (Exception error)
        {
            throw Errors.AppNotInstalled(error, app, _link.Where, $"{label} for");
        }
    }

    private static string WireName(Permission permission) =>
        permission switch
        {
            Permission.All => "all",
            Permission.Camera => "camera",
            Permission.Microphone => "microphone",
            Permission.Photos => "photos",
            Permission.Contacts => "contacts",
            Permission.Notifications => "notifications",
            Permission.Calendar => "calendar",
            Permission.Location => "location",
            Permission.Reminders => "reminders",
            Permission.Motion => "motion",
            Permission.Siri => "siri",
            Permission.MediaLibrary => "media-library",
            _ => throw new ArgumentOutOfRangeException(nameof(permission), permission, "Unknown permission."),
        };

    private static string WireName(PermissionState state) =>
        state switch
        {
            PermissionState.Grant => "grant",
            PermissionState.Deny => "deny",
            PermissionState.Reset => "reset",
            _ => throw new ArgumentOutOfRangeException(nameof(state), state, "Unknown permission state."),
        };

    private async Task StartApp(string app, Running running, StartOptions options, EngineCall operation)
    {
        Links.AssertAppId(app);
        if (options.Permissions is not null)
        {
            Permissions.AssertPermissions("app.open({ permissions })", options.Permissions, "INVALID_ARGUMENT");
        }

        var clock = _host.Rest.Time;
        var endsAt = clock.GetUtcNow() + operation.Timeout;
        EngineCall Remaining() => Support.Within(operation, endsAt, clock);
        var relaunch = running == Running.No;
        var declared = app == PinnedApp ? Declared : new MobileAppDeclaration();
        var launchArguments = LaunchArguments.LaunchArgumentsForOpen(
            _platform,
            options.LaunchArguments,
            options.LaunchArgumentValues
        ) ?? (running == Running.Yes ? null : declared.LaunchArguments);
        var permissions = options.Permissions ?? (running == Running.No ? declared.Permissions : null);
        var preset =
            permissions is not null && await PresetPermissions(app, permissions, Remaining).ConfigureAwait(false);
        try
        {
            await _link.Timed("launch", LaunchApp(app, relaunch, launchArguments, Remaining())).ConfigureAwait(false);
        }
        catch (Exception cause)
        {
            if (!preset || _platform != Platform.Android || cause is not EngineException engine)
            {
                throw;
            }

            throw new EngineException(
                engine.Code,
                $"{engine.Message}\nAndroid permission presets ran before launch and may have changed app permissions.",
                retryable: engine.Retryable,
                engine.InnerException ?? engine
            );
        }
    }

    private async Task LaunchApp(
        string app,
        bool relaunch,
        ResolvedLaunchArguments? launchArguments,
        EngineCall operation
    )
    {
        var bundleId = await BundleIdOf(app, operation, "open").ConfigureAwait(false);
        var parameters = new AppOpenParams
        {
            BundleId = bundleId,
            Relaunch = relaunch,
            Arguments = LaunchArguments.LaunchArgumentList(_platform, launchArguments),
            Environment = new Dictionary<string, string>(StringComparer.Ordinal),
        };
        ForegroundAppInfo opened;
        try
        {
            opened = await AppCommand($"open {app}", (driver, call) => driver.OpenApp(parameters, call), operation)
                .ConfigureAwait(false);
        }
        catch (Exception error)
        {
            throw Errors.AppNotInstalled(error, app, _link.Where);
        }

        Launched(app, opened);
        if (relaunch)
        {
            _host.Rest.NoteRelaunch();
        }
    }

    private async Task<Screens.Capture> EnsureReadable(string app, EngineCall operation)
    {
        var label = $"open {app}";
        var sameHandle = SameHandle();
        var signal = operation.Signal;
        var clock = _host.Rest.Time;
        var until = Timing.WaitDeadline(operation.Timeout, clock);
        Exception? last = null;
        while (!until.Expired(clock.GetUtcNow()))
        {
            sameHandle();
            if (signal.IsCancellationRequested)
            {
                throw Errors.Cancelled($"{label} cancelled");
            }

            try
            {
                var read = new EngineCall(signal, until.Remaining(clock.GetUtcNow()), operation.Origin);
                return await _host.ReadInteractive(read, _host.Rest.InputBudget(label, read)).ConfigureAwait(false);
            }
            catch (Exception cause)
            {
                if (signal.IsCancellationRequested)
                {
                    throw;
                }

                if (cause is EngineException { Code: EngineErrorCodes.OperationTimeout })
                {
                    break;
                }

                if (!Errors.IsUnreadableScreen(cause) && !Errors.IsAppNotOpen(cause))
                {
                    throw;
                }

                last = cause;
                if (Errors.IsAppNotOpen(cause))
                {
                    until = Deadline.Min(until, new Deadline(TimeSpan.FromMilliseconds(LaunchReadRetryCapMs), clock));
                }

                if (until.Remaining(clock.GetUtcNow()).TotalMilliseconds <= LaunchReadRetryMs)
                {
                    break;
                }

                await Support.Sleep(LaunchReadRetryMs, signal, clock).ConfigureAwait(false);
            }
        }

        sameHandle();
        if (signal.IsCancellationRequested)
        {
            throw Errors.Cancelled($"{label} cancelled");
        }

        var detail = last is null ? "could not be read before the timeout" : $"stayed unreadable: {last.Message}";
        throw new EngineException(
            EngineErrorCodes.EngineFailure,
            $"{label} launched the app, but its screen {detail}",
            retryable: false,
            last
        );
    }

    /// <summary>Upstream's <c>openReadable</c>: one <c>open</c> that also restarts an Android app stuck behind its crash dialog.</summary>
    private async Task OpenReadable(
        string app,
        Running running,
        StartOptions options,
        EngineCall operation,
        EngineCall readOperation
    )
    {
        var resumes = running != Running.No;
        var android = _platform == Platform.Android;
        var before = resumes && android ? await FrontPackage(operation) : null;
        await StartApp(app, running, options, operation).ConfigureAwait(false);
        var opened = await EnsureReadable(app, readOperation).ConfigureAwait(false);
        if (!android || !Nodes.ShowsCrashDialog(opened.Raw.Nodes))
        {
            return;
        }

        var id = _open?.Launched.GetValueOrDefault(app) ?? app;
        if (resumes)
        {
            if (before is null || before == id)
            {
                return;
            }

            await StartApp(app, Running.No, options, operation).ConfigureAwait(false);
            opened = await EnsureReadable(app, readOperation).ConfigureAwait(false);
        }

        var front = await FrontPackage(operation);
        var crashed = Nodes.ShowsCrashDialog(opened.Raw.Nodes)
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

    /// <summary>Upstream's <c>frontPackage</c>: the identity of the app in front, when the device can say.</summary>
    private async Task<string?> FrontPackage(EngineCall operation)
    {
        ForegroundAppInfo? front;
        try
        {
            front = await _link
                .Command("foreground app", (driver, call) => driver.ForegroundApp(call), operation)
                .ConfigureAwait(false);
        }
        catch (Exception)
        {
            if (operation.Signal.IsCancellationRequested)
            {
                throw;
            }

            return null;
        }

        return front?.BundleId is { Length: > 0 } bundleId ? bundleId : front?.Name;
    }

    private async Task<T> AppCommand<T>(string label, Run<T> run, EngineCall operation)
    {
        operation.Signal.ThrowIfCancellationRequested();
        var sameHandle = SameHandle();
        var driver = _link.RequireDriver();
        async Task<T> Answer()
        {
            var envelope = await run(driver, Support.BoundedCall(operation, _host.Rest.Time)).ConfigureAwait(false);
            return Errors.Answered(envelope);
        }

        var result = await Errors
            .RunCommand(label, () => _link.Track(Answer()), CancellationToken.None, _link.Where)
            .ConfigureAwait(false);
        sameHandle();
        return result;
    }

    private async Task<string?> FindApp(string app, EngineCall operation)
    {
        if (app.Contains('.'))
        {
            return app;
        }

        if (_open is not null && _open.Launched.TryGetValue(app, out var known))
        {
            return known;
        }

        var apps = await _link
            .Command("list apps", (driver, call) => driver.ListApps(call), operation)
            .ConfigureAwait(false);
        var name = app.ToLowerInvariant();
        return (
            apps.FirstOrDefault(entry => entry.BundleId == app || entry.Name == app)
            ?? apps.FirstOrDefault(entry => entry.Name?.ToLowerInvariant() == name)
        )?.BundleId;
    }

    private async Task<string> BundleIdOf(string app, EngineCall operation, string action)
    {
        var bundleId = await FindApp(app, operation).ConfigureAwait(false);
        if (bundleId is not null)
        {
            return bundleId;
        }

        throw Errors.AppNotInstalled(
            new DriverCallException(new DriverFailure(DriverErrorCode.AppNotInstalled, $"{app} is not installed")),
            app,
            _link.Where,
            action
        );
    }

    private async Task<Running> IsRunning(string app, EngineCall operation)
    {
        var id = _open?.Launched.GetValueOrDefault(app);
        if (id is null)
        {
            return Running.No;
        }

        if (_open is null || !_open.Suspects.TryGetValue(id, out var suspicion))
        {
            return Running.Yes;
        }

        return await IsInFront(id, operation).ConfigureAwait(false) == true ? Running.Yes
            : suspicion == Suspicion.Ended ? Running.Ended
            : Running.Unknown;
    }

    [SlopwatchSuppress(
        "SW003",
        "As upstream: a foreground app that cannot be read says nothing about which app is in front"
    )]
    private async Task<bool?> IsInFront(string id, EngineCall operation)
    {
        ForegroundAppInfo? front;
        try
        {
            front = await _link
                .Command("foreground app", (driver, call) => driver.ForegroundApp(call), operation)
                .ConfigureAwait(false);
        }
#pragma warning disable CA1031 // As upstream: a read that fails does not say which app is in front.
        catch (Exception)
#pragma warning restore CA1031
        {
            return null;
        }

        return front?.BundleId == id;
    }

    private void Launched(string? target, ForegroundAppInfo foreground)
    {
        var open = RequireOpen("launch");
        var launched = open.Launched;
        var known = target is null ? null : launched.GetValueOrDefault(target) ?? target;
        var id = foreground.BundleId == "" ? known : foreground.BundleId;
        open.Session = new OpenSession(id);
        if (id is not null && target is not null)
        {
            if (target == PinnedApp)
            {
                open.PinnedId = id;
            }

            launched[id] = id;
            launched[target] = id;
            if (foreground.Name is not null)
            {
                launched[foreground.Name] = id;
            }
        }

        if (id is not null)
        {
            open.Suspects.Remove(id);
            _identity = id;
        }

        _launching = true;
        _host.ScreenReplaced();
        _host.Rest.NoteOpened();
    }

    private OpenApps RequireOpen(string what) => _open ?? throw Support.InvalidState($"{what} outside an open handle");

    private static bool HasLaunchOptions(AppLaunchOptions options) =>
        options.LaunchArguments is not null
        || options.LaunchArgumentValues is not null
        || options.Permissions is not null;

    private static Exception LinkFailure(Exception cause, Uri url, string? target, string? where)
    {
        ArgumentNullException.ThrowIfNull(cause);
        ArgumentNullException.ThrowIfNull(url);
        if (target is not null && Errors.IsAppNotInstalled(cause))
        {
            return new ConfigurationException(
                "TEST_SETUP_FAILED",
                Errors.Message(Errors.AppNotInstalled(cause, target, where))
            );
        }

        if (cause is ConfigurationException)
        {
            return cause;
        }

        if (cause is not EngineException engine)
        {
            return new EngineException(
                EngineErrorCodes.EngineFailure,
                "screen.navigate failed to open the link",
                retryable: false
            );
        }

        var href = Links.Href(url);
        var label = Links.LinkLabel(href);
        var text = engine.Message.Replace(href, label, StringComparison.Ordinal);
        if (url.UserInfo.Length > 0 && href.Length > url.Scheme.Length + 2)
        {
            text = text.Replace(href[(url.Scheme.Length + 2)..], label, StringComparison.Ordinal);
        }

        if (url.Query.Length > 1)
        {
            text = text.Replace(url.Query, "", StringComparison.Ordinal);
        }

        if (url.Fragment.Length > 1)
        {
            text = text.Replace(url.Fragment, "", StringComparison.Ordinal);
        }

        return new EngineException(engine.Code, text, retryable: engine.Retryable);
    }

    private sealed record StartOptions(
        IReadOnlyList<string>? LaunchArguments = null,
        IReadOnlyDictionary<string, LaunchArgumentValue?>? LaunchArgumentValues = null,
        LaunchPermissions? Permissions = null
    );

    private sealed record OpenSession(string? Id);

    private sealed class OpenApps
    {
        public required Dictionary<string, string> Launched { get; init; }

        public required Dictionary<string, Suspicion> Suspects { get; init; }

        public string? PinnedId { get; set; }

        public OpenSession? Session { get; set; }
    }
}
