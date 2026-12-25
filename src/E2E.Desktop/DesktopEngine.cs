// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Internal;
using E2E.Reports;

namespace E2E.Desktop;

/// <summary>What <c>Prepare</c> hands the one worker: nothing, since it drives this machine's own screen. .NET-only: upstream's engine has no worker data.</summary>
public sealed record DesktopWorkerData;

/// <summary>
/// The desktop engine for e2e: a desktop app's engine, an <see cref="Engine{TWorkerData}"/> whose handle declares what it can do and is graded by
/// the members it declares, as any other engine. It drives the target's macOS or Windows app on this machine, one context at a time. A test launches
/// the app with <c>app.open()</c>; every test ends with the app quit. A run that includes this target stops before any test starts on any OS but
/// macOS and Windows. Port of upstream's <c>desktop()</c> in <c>@e2e-dev/desktop</c> (<c>engine.ts</c>). .NET-only holder name: C# has no free
/// functions, and a method cannot take the name of its namespace.
/// </summary>
public static partial class DesktopEngine
{
    /// <summary>The engine's name. Upstream's <c>name</c>.</summary>
    public const string Name = "desktop";

    /// <summary>The name of the deprecated fixture the engine contributes. Upstream's <c>fixtures: { desktop }</c>.</summary>
    public const string FixtureName = "desktop";

    /// <summary>The version of the engine. Upstream's <c>version</c>, read from its <c>package.json</c>.</summary>
    public const string EngineVersion = "0.0.1";

    /// <summary>
    /// What <c>perform</c> honors without physical input: the accessibility API (UI Automation on Windows), and keys sent into the app's own event queue
    /// (its window's message queue on Windows), which reach its key window while it stays in the background. On Windows a key combo with a modifier
    /// (other than Shift with a letter) needs the real keyboard, so the driver refuses it without physical input.
    /// </summary>
    private static readonly string[] s_actions =
    [
        "tap",
        "secondaryTap",
        "fill",
        "clear",
        "check",
        "uncheck",
        "focus",
        "scrollIntoView",
        "selectOption",
        "swipe",
        "press",
    ];

    /// <summary>What physical input adds: a double click and the pointer over a control, which need the real pointer, and taps at a point.</summary>
    private static readonly string[] s_physicalActions = [.. s_actions, "doubleTap", "hover"];

    private static readonly string[] s_physicalPointerActions = ["tap", "doubleTap", "secondaryTap", "hover"];

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<
        DesktopOptions,
        Engine<DesktopWorkerData>
    > s_forTests = new();

    /// <summary>
    /// Creates one desktop engine. Its platform label is the OS it runs on (<c>macos</c> or <c>windows</c>). A test launches the app with
    /// <c>app.open()</c>; every test ends with the app quit. A config can load on any OS, but preparation rejects an unsupported host before the
    /// first test. Upstream's <c>desktop()</c>.
    /// </summary>
    /// <param name="options">The engine's options.</param>
    public static Engine<DesktopWorkerData> Create(DesktopOptions? options = null) =>
        Create(options, null, DesktopHost.Current);

    /// <summary>
    /// The engine a <c>DesktopTest</c> base class runs: one per run for each set of options, since a framework builds a test class instance per test
    /// and core prepares an engine by its identity. It reserves no resource: a test class that overrides its options has an engine of its own beside
    /// the others, on the same desktop. .NET-only: upstream's config holds one engine for the run.
    /// </summary>
    internal static Engine<DesktopWorkerData> ForTests(DesktopOptions options) =>
        s_forTests.GetOrAdd(options, static key => WithoutReservation(Create(key)));

    /// <summary><paramref name="engine"/> with the desktop left unreserved. .NET-only.</summary>
    internal static Engine<DesktopWorkerData> WithoutReservation(Engine<DesktopWorkerData> engine) =>
        engine with
        {
            Prepare = async prepare =>
                await engine.Prepare!(prepare).ConfigureAwait(false) with
                {
                    ReservedResources = null,
                },
        };

    /// <summary>The engine over a driver of the caller's making and a host of the caller's naming: the seam unit tests script. Upstream's <c>defineDesktop</c>.</summary>
    internal static Engine<DesktopWorkerData> Create(
        DesktopOptions? options,
        Func<IDesktopDriver>? loadDriver,
        DesktopHost host
    )
    {
        var resolved = DesktopOptionsResolver.Resolve(options);
        // Off macOS and Windows the label is never used: the run stops in `prepare`.
        var platform = DesktopOptionsResolver.HostPlatform(host.Description) ?? "macos";
        return new Engine<DesktopWorkerData>
        {
            Name = Name,
            Version = EngineVersion,
            Platform = platform,
            AppIdentity = AppIdentityOf,
            Validate = (app, info) => Validate(app, info, platform),
            Doctor = async info =>
            {
                ArgumentNullException.ThrowIfNull(info);
                return DesktopOptionsResolver.HostPlatform(host.Description) is not null
                    ? await new DesktopSurface(resolved, platform, loadDriver).DoctorAsync(info).ConfigureAwait(false)
                    :
                    [
                        new EngineDoctorCheck(
                            "platform",
                            EngineDoctorStatus.Fail,
                            DesktopOptionsResolver.UnsupportedPlatform(host.Description)
                        ),
                    ];
            },
            Prepare = prepare =>
            {
                ArgumentNullException.ThrowIfNull(prepare);
                DesktopOptionsResolver.RequireSupportedOS(host.Description);
                new DesktopSurface(resolved, platform, loadDriver).Prepare();
                // One worker per target: two would share one screen and one app.
                return Task.FromResult(
                    new EnginePrepareResult<DesktopWorkerData>
                    {
                        Workers = [new DesktopWorkerData()],
                        Limit = 1,
                        ReservedResources = [Name],
                    }
                );
            },
            Start = start => StartWorkerAsync(resolved, platform, loadDriver, host, start),
        };
    }

    /// <summary>One worker over a started surface, which opens one handle at a time. Upstream's <c>start</c>.</summary>
    private static async Task<EngineWorker> StartWorkerAsync(
        ResolvedDesktopOptions options,
        string platform,
        Func<IDesktopDriver>? loadDriver,
        DesktopHost host,
        EngineStartOptions<DesktopWorkerData> start
    )
    {
        ArgumentNullException.ThrowIfNull(start);
        DesktopOptionsResolver.RequireSupportedOS(host.Description);
        var surface = new DesktopSurface(options, platform, loadDriver);
        try
        {
            await surface
                .StartAsync(
                    new DesktopStartOptions
                    {
                        ProjectRoot = start.ProjectRoot ?? Directory.GetCurrentDirectory(),
                        App = start.App ?? new EngineAppInfo(),
                        Headed = start.Headed,
                        Env = EnvironmentVariables(),
                        Signal = start.Signal,
                        Log = start.OnNotice,
                    }
                )
                .ConfigureAwait(false);
        }
        catch
        {
            try
            {
                await surface.DisposeAsync(start.Signal, CleanupMs(null)).ConfigureAwait(false);
            }
#pragma warning disable CA1031 // The start's own failure is the one thrown.
            catch (Exception cleanup)
#pragma warning restore CA1031
            {
                System.Diagnostics.Trace.TraceWarning(
                    "e2e: disposing a desktop surface that failed to start threw " + cleanup.GetType().Name
                );
            }

            throw;
        }

        // Upstream's `disposal ??=`: a repeated dispose reports the first one's result, even after the driver shut down.
        var gate = new object();
        Task? disposal = null;
        return new EngineWorker
        {
            Open = opening =>
            {
                ArgumentNullException.ThrowIfNull(opening);
                Internal.Options.RejectUnknownOptions("desktop launch", opening.Overrides);
                lock (gate)
                {
                    if (disposal is not null)
                    {
                        throw new EngineException(
                            "INVALID_STATE",
                            "cannot open a context on a disposed desktop runtime",
                            retryable: false
                        );
                    }

                    if (opening.Signal.IsCancellationRequested)
                    {
                        throw new EngineException(
                            "CANCELLED",
                            "opening the desktop handle was cancelled",
                            retryable: false
                        );
                    }

                    surface.Open(
                        new DesktopOpenOptions
                        {
                            Screen =
                                opening.Traced && opening.OnEvent is { } onEvent
                                    ? observation => onEvent(new EngineEvent.Snapshot(ToSnapshot(observation)))
                                    : null,
                        }
                    );
                }

                return Task.FromResult(OpenHandle(surface, options.PhysicalInput, opening.AttemptId));
            },
            Dispose = dispose =>
            {
                ArgumentNullException.ThrowIfNull(dispose);
                lock (gate)
                {
                    return disposal ??= surface.DisposeAsync(dispose.Signal, CleanupMs(dispose.Timeout));
                }
            },
        };
    }

    /// <summary>The handle over the surface, which reaches it until disposed. Upstream's <c>openHandle</c>.</summary>
    private static EngineSessionHandle OpenHandle(DesktopSurface surface, bool physical, string? attemptId)
    {
        EngineDisposeOptions? closing = null;
        var held = new RevocableHandle<DesktopSurface>(
            surface,
            () => surface.CloseAsync(closing!.Signal, CleanupMs(closing.Timeout)),
            "desktop context",
            attemptId
        );
        DesktopOperation Operation(EngineCall call) =>
            DesktopOperation.Of(
                EngineHandleBridge.Operation(call, null, attemptId),
                E2EDefaults.ActionTimeout,
                call.Signal
            );
        return new EngineSessionHandle
        {
            Observe = async (options, call) =>
                ToSnapshot(await held.Value.ObserveAsync(Operation(call), options).ConfigureAwait(false)),
            Locate = async (expression, call) =>
                await held.Value.LocateAsync(expression, Operation(call)).ConfigureAwait(false),
            Perform = async (node, action, call) =>
                await held.Value.PerformAsync(node.Id, action, Operation(call)).ConfigureAwait(false),
            Actions = new EngineActions { Kinds = ActionKinds(physical) },
            PerformAt = physical
                ? async (point, action, call) =>
                    await held.Value.PerformAtAsync(point, action, Operation(call)).ConfigureAwait(false)
                : null,
            PointerActions = physical ? new EnginePointerActions { Kinds = PointerActionKinds(physical) } : null,
            Info = _ => Task.FromResult(held.Value.Info()),
            // No `Navigate`: a desktop app loads its own windows, so the runner serves `app.open()` with `OpenApp`.
            OpenApp = async (given, call) =>
            {
                Internal.Options.RejectUnknownOptions("app.open", given, typeof(AppOpenOptions));
                var restart = (given as AppOpenOptions)?.Restart == true;
                await held.Value.OpenAppAsync(Operation(call), restart).ConfigureAwait(false);
            },
            CloseApp = async call => await held.Value.CloseAppAsync(Operation(call)).ConfigureAwait(false),
            Keyboard = new EngineKeyboard
            {
                Type = async (type, call) =>
                    await held.Value.TypeTextAsync(type.Text, type.Replace, Operation(call)).ConfigureAwait(false),
                Press = async (press, call) =>
                    await held
                        .Value.PressKeyAsync(
                            press.Modifiers is { Count: > 0 } modifiers
                                ? string.Join('+', modifiers.Select(modifier => modifier.ToString()).Append(press.Key))
                                : press.Key,
                            Operation(call)
                        )
                        .ConfigureAwait(false),
            },
            Artifacts = new EngineArtifacts
            {
                Screenshot = async (options, call) =>
                    await held
                        .Value.ScreenshotAsync(Operation(call), options?.Clip, options?.FullPage == true)
                        .ConfigureAwait(false),
            },
            // No `Open`: only the app opens a window.
            Screens = new EngineScreens
            {
                List = async call => await held.Value.ScreensAsync(Operation(call)).ConfigureAwait(false),
                Focus = async (target, call) =>
                    await held.Value.ActivateScreenAsync(target.Id, Operation(call)).ConfigureAwait(false),
                Close = async (target, call) =>
                    await held.Value.CloseScreenAsync(target.Id, Operation(call)).ConfigureAwait(false),
            },
            Extend = (_, screen) => DesktopExtension(held, screen),
            Dispose = dispose =>
            {
                ArgumentNullException.ThrowIfNull(dispose);
                Interlocked.CompareExchange(ref closing, dispose, null);
                return held.DisposeAsync();
            },
        };
    }

    /// <summary>
    /// What the handle adds over the test's context: <see cref="DesktopContextMembers"/>, the driver's version in <c>context.metadata</c>, and the
    /// deprecated <c>desktop</c> alias. Upstream's <c>extend</c>. .NET-only: the members record their calls as steps of the screen they are built
    /// over (<see cref="EngineFixtureContext"/>), as the Electron engine's do.
    /// </summary>
    private static EngineExtension DesktopExtension(RevocableHandle<DesktopSurface> held, Screen focused)
    {
        var desktop = new Desktop(
            () => held.Value,
            () =>
                new EngineFixtureContext(
                    focused,
                    () =>
                        OperationContext.Test with
                        {
                            Timeout = focused.ActionTimeout,
                            Signal = focused.Steps?.PhaseSignal ?? default,
                        },
                    held.AttemptId ?? ""
                ),
            focused.ActionTimeout
        );
        return new EngineExtension
        {
            Context = new DesktopContextMembers(desktop),
            Metadata = new DesktopMetadata(() => held.Value.DriverVersion),
            Aliases = new Dictionary<string, object> { [FixtureName] = desktop },
        };
    }

    private static int CleanupMs(TimeSpan? timeout)
    {
        var budget = timeout is { } own && own != TimeSpan.Zero ? own : E2EDefaults.CleanupTimeout;
        return (int)Math.Min(budget.TotalMilliseconds, int.MaxValue);
    }

    private static Dictionary<string, string?> EnvironmentVariables()
    {
        var env = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (System.Collections.DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            env[(string)entry.Key] = entry.Value as string;
        }

        return env;
    }

    /// <summary>The locator action kinds a desktop engine declares, with physical input or without it. Upstream's <c>actions</c>.</summary>
    internal static IReadOnlyList<string> ActionKinds(bool physicalInput) =>
        physicalInput ? s_physicalActions : s_actions;

    /// <summary>The pointer action kinds a desktop engine declares: only with physical input. Upstream's <c>pointerActions</c>.</summary>
    internal static IReadOnlyList<string> PointerActionKinds(bool physicalInput) =>
        physicalInput ? s_physicalPointerActions : [];

    /// <summary>
    /// A desktop target launches an app: <c>bundleId</c> names an installed one (a bundle id or an app name on macOS, an executable's name on
    /// Windows), or <c>appPath</c> names a built <c>.app</c> bundle or <c>.exe</c>. Either extension passes here, since a config loads on any OS;
    /// <c>init</c> refuses the other OS's. The identity that binds saved sessions is the bundle id, else the build path. Upstream's
    /// <c>validateDesktopApp</c> in <c>app.ts</c>.
    /// </summary>
    /// <param name="app">The target's declared <c>app</c>.</param>
    /// <param name="options">The engine contract's validate options.</param>
    /// <param name="platform">The OS the engine drives: <c>macos</c> or <c>windows</c>.</param>
    public static void Validate(EngineAppDeclaration app, EngineValidateOptions options, string platform)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(options);
        if (options.FileApp)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "app.url names a file, but a desktop() target drives an installed app; name it with app.bundleId or app.appPath"
            );
        }

        if (app.Url is not null)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "app.url is declared, but a desktop() target drives an installed app; name it with app.bundleId or app.appPath"
            );
        }

        if (app.LinkBase is not null)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "app.linkBase is declared, but a desktop() target opens no links; app.open() launches the app"
            );
        }

        if (app.Permissions is not null || app.AllPermissions)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "app.permissions is declared, which a desktop() target cannot set"
            );
        }

        var launchArguments = DesktopLaunchArguments.CheckLaunchArguments(
            "app.launchArguments",
            app.LaunchArguments,
            app.LaunchArgumentValues?.ToDictionary(
                pair => pair.Key,
                pair => (LaunchArgumentValue?)pair.Value,
                StringComparer.Ordinal
            )
        );

        if (app.BundleId is not null && app.BundleId.Length == 0)
        {
            throw new ConfigurationException("INVALID_CONFIG", "app.bundleId must be a non-empty string");
        }

        if (app.BundleId is null && app.AppPath is null)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "a desktop() target needs app.bundleId or app.appPath: it launches an installed app, such as app: { bundleId: 'com.example.app' } or app: { appPath: 'build/Example.app' }"
            );
        }

        if (app.AppPath is not null && !AppPathKind().IsMatch(app.AppPath))
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"app.appPath must name a macOS .app bundle or a Windows .exe, got {System.Text.Json.JsonSerializer.Serialize(app.AppPath)}"
            );
        }

        if (platform == "windows" && launchArguments?.Values is not null)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "app.launchArguments is an object, which only a macOS app reads, as user defaults; a Windows desktop() target takes a list of command-line arguments, such as ['--profile', 'test']"
            );
        }
    }

    /// <summary>The bundle id, else the build path from the project root (upstream's <c>appIdentity</c> in <c>desktop/src/engine.ts</c>).</summary>
    internal static string AppIdentityOf(EngineAppDeclaration app, string projectRoot)
    {
        ArgumentNullException.ThrowIfNull(app);
        return app.BundleId ?? (app.AppPath is null ? Name : Paths.PortableAppPath(app.AppPath, projectRoot));
    }

    /// <summary>
    /// The snapshot of an observation: the one window root, its viewport, and the pixels the engine took. .NET-only: the surface reads the
    /// observation the port's session returns, and upstream's returns the snapshot.
    /// </summary>
    private static EngineSnapshot ToSnapshot(Observation observation) =>
        new(
            observation.Roots.Count > 0
                ? observation.Roots[0]
                : new SemanticNode(new NodeRef(DesktopNodes.RootId, ""), Role: "window"),
            new ViewportSize { Width = observation.Viewport?.Width ?? 0, Height = observation.Viewport?.Height ?? 0 }
        )
        {
            Location = observation.Location,
            Tabs = observation.Tabs,
            Truncated = observation.Truncated,
            KeyboardVisible = observation.KeyboardVisible,
            Pixels = observation.Pixels is { } pixels
                ? new ObservationPixels(
                    pixels.Png,
                    "image/png",
                    PngDimension(pixels.Png, 16),
                    PngDimension(pixels.Png, 20),
                    pixels.Scale,
                    pixels.Scroll
                )
                : null,
            MaskedRegionCount = observation.Pixels?.MaskedRegionCount ?? observation.MaskedRegionCount,
        };

    /// <summary>One big-endian dimension of a PNG's header: width at offset 16, height at 20. 0 for bytes too short to hold one.</summary>
    private static int PngDimension(byte[] png, int offset) =>
        png.Length < offset + 4
            ? 0
            : (png[offset] << 24) | (png[offset + 1] << 16) | (png[offset + 2] << 8) | png[offset + 3];

    [GeneratedRegex(
        @"(\.app[/\\]?|\.exe)\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex AppPathKind();
}

/// <summary>The machine's OS, by Node's <c>process.platform</c> name. .NET-only: upstream reads <c>process.platform</c>, which its tests replace.</summary>
internal sealed record DesktopHost(string Description)
{
    public static DesktopHost Current { get; } = new(DesktopOptionsResolver.ProcessPlatform());
}
