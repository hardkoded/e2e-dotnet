// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Engine;
using E2E.Internal;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.State;

namespace E2E.MobileExperimental;

/// <summary>Select one local device by name, simulator UDID or Android serial for this launch. Upstream's <c>MobileLaunchOptions</c>.</summary>
public sealed record MobileLaunchOptions
{
    /// <summary>The device name, UDID, or serial.</summary>
    public required string Device { get; init; }
}

/// <summary>
/// The managed mobile engine for e2e: an <see cref="Engine{TWorkerData}"/> whose worker data is a <see cref="MobileResource"/>, one
/// device per worker, a test launching the pinned app with <c>app.open()</c>. Port of upstream's <c>mobile()</c> in
/// <c>@e2e-dev/mobile-experimental</c> (<c>engine.ts</c>). .NET-only holder name: C# has no free functions.
/// </summary>
public static class MobileEngine
{
    /// <summary>The engine's name. Upstream's <c>name</c>.</summary>
    public const string Name = "mobile";

    /// <summary>The version of the engine. Upstream's <c>version</c>, read from its <c>package.json</c>.</summary>
    public const string EngineVersion = "0.0.0";

    private static readonly JsonSerializerOptions s_json = new(JsonSerializerDefaults.Web);

    private static readonly ConditionalWeakTable<IEngineDefinition, MobileRuntime> Runtimes = new();

    private static readonly ConcurrentDictionary<string, Engine<MobileResource>> ForTestsEngines = new(
        StringComparer.Ordinal
    );

    private static readonly Dictionary<Platform, string> LoopbackNotes = new()
    {
        [Platform.Ios] = "a simulator shares this machine's loopback, and an iPhone or iPad cannot reach it at all",
        [Platform.Android] =
            "127.0.0.1 on an Android emulator is the emulator itself (this machine is 10.0.2.2), and a phone cannot reach this machine's loopback at all",
    };

    /// <summary>
    /// Creates one mobile engine: one device per worker; a test launches the pinned app with <c>app.open()</c>. Upstream's
    /// <c>mobile(options)</c>. Needs a platform, <c>ios</c> or <c>android</c>, and an app with a bundle id or a build path.
    /// </summary>
    /// <param name="options">The engine's options.</param>
    /// <exception cref="ConfigurationException"><c>INVALID_CONFIG</c>: the options are invalid.</exception>
    public static Engine<MobileResource> Create(MobileOptions options)
    {
        if (options is null || !Enum.IsDefined(options.Platform))
        {
            var got = options is null ? "no platform" : ((int)options.Platform).ToString(CultureInfo.InvariantCulture);
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"mobile() needs platform: 'ios' or 'android', got {got}"
            );
        }

        return BuildEngine(MobileRuntime(options, new NativeDriver()));
    }

    /// <summary>
    /// The engine a <c>MobileAppTest</c> base class runs: one per run for each set of options, since a framework builds a test class
    /// instance per test and core prepares an engine by its identity. .NET-only: upstream's config holds one engine for the run.
    /// </summary>
    internal static Engine<MobileResource> ForTests(MobileOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var key = OptionsKey(options);
        return ForTestsEngines.GetOrAdd(key, _ =>
        {
            var copy = MobileOptionsOf(options);
            return Create(copy);
        });
    }

    private static MobileOptions MobileOptionsOf(MobileOptions options) => options;

    private static string OptionsKey(MobileOptions options)
    {
        var builder = new StringBuilder();
        builder.Append("platform=").Append(StateCodec.WireName(options.Platform));
        builder.Append(";session=").Append(JsonSerializer.Serialize(options.Session, s_json));
        builder.Append(";snapshot=").Append(options.Snapshot);
        builder.Append(";coordinates=").Append(options.Coordinates);
        builder.Append(";settle=").Append(options.Settle);
        builder.Append(";skipSettle=").Append(options.SkipSettle);
        builder.Append(";transition=").Append(options.Transition);
        builder.Append(";videoTouches=").Append(options.VideoTouches);
        builder.Append(";device=").Append(JsonSerializer.Serialize(options.Device, s_json));
        var app = options.App;
        builder.Append(";bundleId=").Append(JsonSerializer.Serialize(app.BundleId, s_json));
        builder.Append(";appPath=").Append(JsonSerializer.Serialize(app.AppPath, s_json));
        builder.Append(";linkBase=").Append(JsonSerializer.Serialize(app.LinkBase, s_json));
        builder.Append(";launchArguments=").Append(JsonSerializer.Serialize(app.LaunchArguments, s_json));
        builder.Append(";launchArgumentValues=");
        if (app.LaunchArgumentValues is { } values)
        {
            foreach (var pair in values.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            {
                builder.Append(pair.Key).Append('=').Append(pair.Value?.ToString() ?? "<null>").Append(',');
            }
        }

        builder.Append(";permissions=");
        if (app.Permissions is { } permissions)
        {
            if (permissions.Named is null)
            {
                builder.Append("all");
            }
            else
            {
                foreach (var pair in permissions.Named.OrderBy(pair => pair.Key))
                {
                    builder.Append(pair.Key).Append('=').Append(pair.Value).Append(',');
                }
            }
        }

        return builder.ToString();
    }

    /// <summary>
    /// Assembles the v2 engine for one runtime, which <see cref="Create"/> returns: the seam unit tests script. Upstream's
    /// <c>buildEngine</c>: <c>Prepare</c> binds a device per worker slot and hands each worker its <see cref="MobileResource"/>,
    /// <c>Start</c> starts one worker scope on it, and each <c>Open</c> of that worker is one attempt's handle (the first on the worker's
    /// own device, a further one, as upstream's <c>openAnother</c>, on another free device).
    /// </summary>
    internal static Engine<MobileResource> BuildEngine(MobileRuntime runtime)
    {
        ArgumentNullException.ThrowIfNull(runtime);
        var platform = StateCodec.WireName(runtime.Options.Platform);
        var engine = new Engine<MobileResource>
        {
            Name = Name,
            Version = EngineVersion,
            Platform = platform,
            AppIdentity = (app, projectRoot) =>
                runtime.App.BundleId ?? Paths.PortableAppPath(runtime.App.AppPath ?? string.Empty, projectRoot),
            Validate = (app, info) =>
            {
                ArgumentNullException.ThrowIfNull(app);
                ArgumentNullException.ThrowIfNull(info);
                runtime.Pool.LaunchDevice(info.Overrides);
                Validate(app, info, runtime.Options.Platform);
            },
            ReplayProfile = _ => null,
            Doctor = info =>
            {
                ArgumentNullException.ThrowIfNull(info);
                return Doctor.MobileDoctor(
                    runtime,
                    new DoctorInfo(info.ProjectRoot, info.Signal, message =>
                        info.OnEvent(new EngineEvent.Notice(message))
                    )
                );
            },
            Prepare = options => PrepareAsync(runtime, options),
            Start = options => Worker.StartWorker(runtime, options),
        };
        Runtimes.AddOrUpdate(engine, runtime);
        return engine;
    }

    /// <summary>The runtime <paramref name="engine"/> was built over, or null for an engine <see cref="Create"/> did not make. Upstream's <c>runtimeOf</c>.</summary>
    internal static MobileRuntime? RuntimeOf(IEngineDefinition engine)
    {
        ArgumentNullException.ThrowIfNull(engine);
        return Runtimes.TryGetValue(engine, out var runtime) ? runtime : null;
    }

    /// <summary>Upstream's <c>mobileRuntime</c>.</summary>
    internal static MobileRuntime MobileRuntime(MobileOptions options, IMobileDriver driver, NamedMobileApp? app = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(driver);
        var settings = SurfaceSettings.From(options);
        return new MobileRuntime
        {
            Options = options,
            App = app ?? App.ValidateApp(options.App, options.Platform),
            Pool = new DevicePool(options, driver),
            Settings = settings,
        };
    }

    private static async Task<EnginePrepareResult<MobileResource>> PrepareAsync(
        MobileRuntime runtime,
        EnginePrepareOptions options
    )
    {
        ArgumentNullException.ThrowIfNull(options);
        var held = await runtime
            .Pool.PrepareAsync(
                new PoolPrepareInfo
                {
                    Slots = options.MaxWorkers,
                    Device = runtime.Pool.LaunchDevice(options.Overrides),
                    ReservedDevices = runtime.Pool.Reservations(options.ReservedResources),
                    Signal = options.Signal,
                    Log = message => options.OnEvent(new EngineEvent.Notice(message)),
                }
            )
            .ConfigureAwait(false);
        if (held.Count == 0)
        {
            return new EnginePrepareResult<MobileResource>();
        }

        var receiptDir = MobileStateLifecycle.ReceiptDirectory();
        return new EnginePrepareResult<MobileResource>
        {
            Workers =
            [
                .. held.Select(
                    (device, slot) =>
                        new MobileResource(
                            device.Binding,
                            runtime.Pool.SessionFor(options.RunId, slot, options.TargetName),
                            receiptDir
                        )
                ),
            ],
            ReservedResources = [.. runtime.Pool.Reservations([.. held.Select(device => device.Binding.DeviceId)])],
            Dispose = _ =>
            {
                MobileStateLifecycle.PruneDirtySlotLedger(receiptDir);
                foreach (var device in held)
                {
                    device.Release();
                }

                return Task.CompletedTask;
            },
        };
    }

    /// <summary>
    /// The app checks of the engine's <c>validate</c> over the target's declaration: no URL, a bundle id or build, at most one launch
    /// argument form, a valid link base and known permissions. Upstream's <c>validateApp</c> (<c>app.ts</c>) as the engine reads it.
    /// </summary>
    internal static void Validate(EngineAppDeclaration app, EngineValidateOptions options, Platform platform)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(options);
        if (options.FileApp)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "app.url names a file on this machine, and a mobile() target drives an installed app, not a local file; test the app with app.bundleId or app.appPath"
            );
        }

        if (app.Url is not null)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"app.url is declared, but a mobile() target cannot open a website in the device's browser yet; test the installed app with app.bundleId or app.appPath. When it lands, note that {LoopbackNotes[platform]}"
            );
        }

        App.ValidateApp(AppOptionsOf(app, platform), platform);
    }

    /// <summary>
    /// The target's app as the engine's options: the declaration with its permissions mapped to <see cref="LaunchPermissions"/> and
    /// checked by <see cref="App.ValidateApp(MobileAppOptions?, Platform)"/>. Upstream's <c>validateApp</c> (<c>app.ts</c>).
    /// </summary>
    internal static MobileAppOptions AppOptionsOf(EngineAppDeclaration app, Platform platform)
    {
        ArgumentNullException.ThrowIfNull(app);
        return new MobileAppOptions
        {
            BundleId = app.BundleId,
            AppPath = app.AppPath,
            LaunchArguments = app.LaunchArguments,
            LaunchArgumentValues = app.LaunchArgumentValues?.ToDictionary(
                pair => pair.Key,
                pair => (LaunchArgumentValue?)pair.Value,
                StringComparer.Ordinal
            ),
            Permissions = PermissionsOf(app.Permissions, app.AllPermissions),
            LinkBase = app.LinkBase,
        };
    }

    private static LaunchPermissions? PermissionsOf(
        IReadOnlyDictionary<string, AppPermissionState>? permissions,
        bool allPermissions
    )
    {
        if (allPermissions)
        {
            return LaunchPermissions.All;
        }

        if (permissions is null)
        {
            return null;
        }

        var known = MobileOptions.DevicePermissions.ToDictionary(
            permission => JsonNamingPolicy.KebabCaseLower.ConvertName(permission.ToString()),
            permission => permission,
            StringComparer.Ordinal
        );
        var names = known.Keys.ToList();
        var named = new Dictionary<Permission, PermissionState>();
        foreach (var (key, state) in permissions)
        {
            if (!known.TryGetValue(key, out var permission))
            {
                var hint = Suggestions.DidYouMean(key, names);
                throw new ConfigurationException(
                    "INVALID_CONFIG",
                    $"app.permissions has unknown key \"{key}\""
                        + (hint.Length == 0 ? "; expected one of " + string.Join(", ", names) : hint)
                );
            }

            var mapped = (PermissionState)(int)state;
            Permissions.AssertPermission("app.permissions", permission, mapped, "INVALID_CONFIG");
            named[permission] = mapped;
        }

        return LaunchPermissions.Of(named);
    }
}
