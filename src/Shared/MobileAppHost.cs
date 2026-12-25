// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Mobile;

/// <summary>
/// What <c>MobileAppTest</c> of each test framework shares: the options of the engine, the one hosted engine a run shares,
/// and the install of the build. Compiled into <c>E2E.Mobile.NUnit</c> and <c>E2E.Mobile.XUnit.V3</c>. There is no upstream
/// counterpart: the framework adapters are .NET-only.
/// </summary>
internal static class MobileAppHost
{
    // Each device keeps the build between tests, so only the first test on a device installs it.
    private static readonly SemaphoreSlim Gate = new(1, 1);

    // Guards s_engine and AttachesToRunningApp; Gate above guards InstalledDevices.
    private static readonly Lock EngineLock = new();
    private static readonly HashSet<string> InstalledDevices = new(StringComparer.Ordinal);
    private static Engine<MobileWorkerData>? s_engine;

    /// <summary>The next <see cref="ShareEngine"/> starts from no shared engine. .NET-only: a test of the host runs in a process that other tests share.</summary>
    internal static void Reset()
    {
        lock (EngineLock)
        {
            s_engine = null;
            AttachesToRunningApp = false;
        }

        Gate.Wait();
        try
        {
            InstalledDevices.Clear();
        }
        finally
        {
            Gate.Release();
        }
    }

    /// <summary>The engine whose hosted device the run shares, or null when the tests drive a local one.</summary>
    internal static Engine<MobileWorkerData>? SharedEngine => s_engine;

    /// <summary>True when the tests attach to an app that is already running (the DevFlow agent): there is no build to install and no relaunch.</summary>
    internal static bool AttachesToRunningApp { get; private set; }

    /// <summary><c>E2E_MOBILE_PLATFORM</c>, else the target's platform. A value other than <c>ios</c> or <c>android</c> fails the run.</summary>
    internal static MobilePlatform Platform(E2EConfig config)
    {
        var name = Environment.GetEnvironmentVariable("E2E_MOBILE_PLATFORM") is { Length: > 0 } variable
            ? variable
            : config.Target.Platform;
        return name.ToLowerInvariant() switch
        {
            "ios" => MobilePlatform.Ios,
            "android" => MobilePlatform.Android,
            _ => throw new InvalidOperationException(
                $"The platform must be ios or android, not {name}. Set targets[0].platform in e2e.config.json, or E2E_MOBILE_PLATFORM."
            ),
        };
    }

    /// <summary><c>E2E_MOBILE_APP_PATH</c>, else the target's <c>app.appPath</c>.</summary>
    internal static string? AppPath(E2EConfig config) =>
        Environment.GetEnvironmentVariable("E2E_MOBILE_APP_PATH") is { Length: > 0 } path
            ? path
            : config.Target.App.AppPath;

    /// <summary>The target's <c>app.bundleId</c>.</summary>
    internal static string AppId(E2EConfig config) =>
        config.Target.App.BundleId
        ?? throw new InvalidOperationException(
            "Set targets[0].app.bundleId in e2e.config.json, or override MobileAppTest.AppId."
        );

    /// <summary><c>E2E_MOBILE_DEVICE</c> names a simulator or emulator. Unset: the engine drives the booted device of the platform.</summary>
    internal static string? DeviceName() =>
        Environment.GetEnvironmentVariable("E2E_MOBILE_DEVICE") is { Length: > 0 } device ? device : null;

    /// <summary>The options of the engine: the local device, or the provider's hosted device.</summary>
    internal static MobileOptions Options(
        E2EConfig config,
        MobilePlatform platform,
        string appId,
        string? appPath,
        string? device,
        IDeviceProvider? provider
    ) =>
        new()
        {
            Platform = platform,
            Device = provider is null ? device : null,
            Provider = provider,
            TargetName = config.Target.Name,
            App = new MobileAppDeclaration
            {
                BundleId = appId,
                AppPath = appPath,
                LaunchArguments = config.Target.App.LaunchArguments,
                LaunchArgumentValues = config.Target.App.LaunchArgumentValues,
                Permissions = MobileTargetEngine.DevicePermissionsOf(config.Target.Name, config.Target.App.Permissions),
                AllPermissions = config.Target.App.AllPermissions,
            },
        };

    /// <summary>
    /// With <c>E2E_MOBILE_PROVIDER=limrun</c> or <c>devflow</c>, makes the one engine of the run, whose hosted device every test shares. It
    /// leases nothing itself: the run fixture prepares a shared engine once per process (<c>HostRun.Prepared</c>), which leases the device, and
    /// finishes it when the process ends. A second prepare here would claim the device again under another run id: the DevFlow agent refuses
    /// it as another host's lease, and a Limrun device would be leased twice. Without the variable (or with <c>local</c>) it does nothing, and
    /// each test makes its own engine.
    /// </summary>
    internal static void ShareEngine(Func<IDeviceProvider?, MobileOptions> options)
    {
        var name = Environment.GetEnvironmentVariable("E2E_MOBILE_PROVIDER")?.ToLowerInvariant();
        if (name is null or "" or "local")
        {
            return;
        }

        lock (EngineLock)
        {
            if (s_engine is not null)
            {
                return;
            }

            var provider = HostedDeviceProviders.Create(name, Environment.GetEnvironmentVariable)
                ?? throw new InvalidOperationException(
                    $"E2E_MOBILE_PROVIDER must be local, {HostedDeviceProviders.Names}, not {name}."
                );
            var engine = MobileEngine.Create(options(provider));
            AttachesToRunningApp = name == "devflow";
            s_engine = engine;
        }
    }

    /// <summary>
    /// The engine of one local test attempt. With <see cref="MobileOptions.Devices"/> set, the engine leases one device of the pool
    /// for its attempt, so parallel fixtures take distinct devices from it and a test waits while every device is in use.
    /// </summary>
    internal static Engine<MobileWorkerData> CreateLocalEngine(Func<IDeviceProvider?, MobileOptions> options)
    {
        var declared = options(null);
        var engine = MobileEngine.Create(declared);
        if (declared.Devices is { Count: > 0 } && declared.Device is null && declared.Provider is null)
        {
            MobileEngine.RuntimeOf(engine)!.DevicePoolCoordinator = MobileDevicePoolCoordinator.Shared;
        }

        return engine;
    }

    /// <summary>Checks the app <paramref name="engine"/> drives before the session starts: it may be one a test class set in code, which no config load checks.</summary>
    internal static void Validate(Engine<MobileWorkerData> engine, string? url)
    {
        var options = MobileEngine.RuntimeOf(engine)!.Options;
        MobileEngine.Validate(options.App, url, url is not null && E2E.Internal.Urls.NamesFile(url), options.Platform);
    }

    /// <summary>Gives back the pool device <paramref name="engine"/> leased for an attempt that could not start.</summary>
    internal static Task ReleaseUnstartedAttemptAsync(Engine<MobileWorkerData>? engine) =>
        engine is null || MobileEngine.RuntimeOf(engine) is not { } runtime
            ? Task.CompletedTask
            : runtime.ReleaseUnstartedAttemptAsync();

    /// <summary>Installs the build once per device, then launches the app fresh. A device keeps the build between tests.</summary>
    internal static async Task InstallAndOpenAsync(
        E2E.Context context,
        string appId,
        string? appPath,
        CancellationToken cancellationToken
    )
    {
        if (AttachesToRunningApp)
        {
            // The DevFlow agent runs inside the app you launched: there is no build to install, and an open attaches to it without a relaunch.
            await context.App.OpenAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
            return;
        }

        await Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var metadata = (MobileMetadata)context.Metadata!;
            var installedKey =
                !string.IsNullOrEmpty(metadata.DeviceId) ? metadata.DeviceId
                : !string.IsNullOrEmpty(metadata.DeviceName) ? metadata.DeviceName
                : metadata.Session;
            if (!InstalledDevices.Contains(installedKey))
            {
                if (appPath is not null)
                {
                    await context.App.Members<MobileApp>().InstallAsync().ConfigureAwait(false);
                }

                InstalledDevices.Add(installedKey);
            }
        }
        finally
        {
            Gate.Release();
        }

        // A device target has no URL: app.open() launches the pinned app fresh, and Restart keeps the fresh launch every test starts with.
        await context.App.OpenAsync(new AppOpenOptions { Restart = true }, cancellationToken).ConfigureAwait(false);
    }
}
