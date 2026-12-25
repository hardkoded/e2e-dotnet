// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;
using E2E.Internal;

namespace E2E.Electron;

/// <summary>
/// The Electron engine for e2e: an Electron app's body, an <see cref="Engine{TWorkerData}"/> whose handle declares what it can do and is
/// graded by the members it declares, as any other engine. Core imports nothing from here, and this package imports nothing from
/// another engine and no automation library: it speaks the DevTools protocol itself. Port of upstream's <c>engine.ts</c> (<c>electron()</c>
/// and <c>ElectronEngine</c>) and <c>engine-entry.ts</c>. .NET-only holder name: C# has no free functions, and a method cannot take the
/// name of its namespace.
/// </summary>
public static class ElectronEngine
{
    /// <summary>The engine's name. Upstream's <c>name</c>.</summary>
    public const string Name = "electron";

    /// <summary>The name of the fixture the engine contributes, <see cref="Electron"/>. Upstream's <c>fixtures: { electron }</c>.</summary>
    public const string FixtureName = "electron";

    /// <summary>The platform the engine drives. Upstream's <c>platform</c>.</summary>
    public const string Platform = "electron";

    /// <summary>The version of this engine, as upstream reads its package's.</summary>
    public const string EngineVersion = "0.1.0";

    /// <summary>
    /// Creates one Electron engine. A test launches the app with <c>app.open()</c>, on an empty user-data directory of its context's own;
    /// <c>app.restart()</c> relaunches it on the same data, <c>app.clearState()</c> on empty data, and every context ends with its app quit.
    /// Each <c>context.create()</c> opens another app process on a user-data directory of its own. Its windows are the screens of a context, which the
    /// agent and a screen's <c>activate()</c> switch between: <c>screen</c> stays on the first, whichever one is active. Upstream's <c>electron()</c>.
    /// </summary>
    /// <param name="options">The engine's options.</param>
    public static Engine<object> Create(ElectronOptions? options = null)
    {
        var resolved = ElectronOptionsResolver.Resolve(options);
        return new Engine<object>
        {
            Name = Name,
            Version = EngineVersion,
            Platform = Platform,
            AppIdentity = (app, projectRoot) => AppIdentityOf(app, projectRoot, resolved.ExecutablePath),
            Validate = (app, info) => Validate(app, info, resolved.ExecutablePath),
            ReplayProfile = _ => resolved.Touchscreen ? new JsonObject { ["touchscreen"] = true } : null,
            Doctor = info => new ElectronSurface(resolved).DoctorAsync(info),
            Prepare = async prepare =>
            {
                await ElectronExecutable
                    .EnsureElectronBinaryAsync(
                        prepare.ProjectRoot ?? Directory.GetCurrentDirectory(),
                        resolved.ExecutablePath,
                        EnvironmentVariables(),
                        prepare.OnNotice,
                        prepare.Signal
                    )
                    .ConfigureAwait(false);
                return new EnginePrepareResult<object>();
            },
            Start = start => StartWorkerAsync(resolved, start),
            // Each launch gets a user-data directory of its attempt's own, so a second app process shares nothing with the first.
            Sibling = () => Create(options),
        };
    }

    /// <summary>
    /// One worker: the binary resolved and the app checked once, so a wrong path is one error rather than every test's launch failing. Every
    /// handle it opens launches an app process of its own, on a user-data directory of its own. Upstream's <c>startWorker</c>.
    /// </summary>
    private static async Task<EngineWorker> StartWorkerAsync(
        ResolvedElectronOptions options,
        EngineStartOptions<object> start
    )
    {
        var probe = new ElectronSurface(options);
        await probe
            .InitAsync(
                new EngineInitInfo
                {
                    RunId = "",
                    TargetName = "",
                    WorkerSlot = 0,
                    Env = EnvironmentVariables(),
                    Headed = start.Headed,
                    ProjectRoot = start.ProjectRoot ?? Directory.GetCurrentDirectory(),
                    App = start.App ?? new EngineAppInfo(),
                    Log = start.OnNotice,
                    Signal = start.Signal,
                }
            )
            .ConfigureAwait(false);
        var facts = probe.Worker();
        var open = new List<ElectronHandle>();
        // Set before the first teardown await, so an open that arrives while the worker ends is refused.
        var disposed = false;
        return new EngineWorker
        {
            Open = async opening =>
            {
                opening.Signal.ThrowIfCancellationRequested();
                var surface = new ElectronSurface(options);
                surface.Adopt(facts);
                var handle = new ElectronHandle(surface, opening, released: self =>
                {
                    lock (open)
                    {
                        open.Remove(self);
                    }
                });
                // Added in the section that checks `disposed`, so a dispose that began has either seen this handle or refused it.
                lock (open)
                {
                    if (disposed)
                    {
                        throw new EngineException(
                            "INVALID_STATE",
                            "this Electron worker is disposed, so it opens no more contexts",
                            retryable: false
                        );
                    }

                    open.Add(handle);
                }

                try
                {
                    return await handle.StartAsync().ConfigureAwait(false);
                }
                catch
                {
                    try
                    {
                        using var cleanup = new CancellationTokenSource(E2EDefaults.CleanupTimeout);
                        await handle
                            .DisposeAsync(new EngineDisposeOptions { Signal = cleanup.Token })
                            .ConfigureAwait(false);
                    }
#pragma warning disable CA1031 // The launch's own failure is the one thrown.
                    catch (Exception cleanup)
#pragma warning restore CA1031
                    {
                        // Only the type is traced: the message may quote what the app printed.
                        System.Diagnostics.Trace.TraceWarning(
                            "e2e: ending an Electron handle that failed to start threw " + cleanup.GetType().Name
                        );
                    }

                    throw;
                }
            },
            Dispose = async dispose =>
            {
                ElectronHandle[] handles;
                lock (open)
                {
                    disposed = true;
                    handles = [.. open];
                    open.Clear();
                }

                // Every handle is disposed, whichever one fails; the first failure is the one thrown.
                var failures = new List<Exception>();
                foreach (var handle in handles)
                {
                    try
                    {
                        await handle.DisposeAsync(dispose).ConfigureAwait(false);
                    }
#pragma warning disable CA1031 // Collected and thrown below, so one failure does not skip the next handle.
                    catch (Exception cause)
#pragma warning restore CA1031
                    {
                        failures.Add(cause);
                    }
                }

                if (failures.Count > 0)
                {
                    System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failures[0]).Throw();
                }
            },
        };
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

    /// <summary>
    /// An Electron target names the app the Electron binary runs, <c>app.appPath</c> (its directory or main script), unless
    /// <paramref name="executablePath"/> names a packaged app that knows its own. It has no URL: the app loads its own pages. Upstream's
    /// <c>validate</c>.
    /// </summary>
    public static void Validate(EngineAppDeclaration app, EngineValidateOptions options, string? executablePath)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(options);
        if (options.FileApp)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "declares app.url, but an electron() target launches an app that loads its own pages; name the app with app.appPath, its directory or main script"
            );
        }

        (string Key, string? Value, string Message)[] refused =
        [
            (
                "url",
                app.Url,
                "declares app.url, but an electron() target launches an app that loads its own pages; name the app with app.appPath, its directory or main script"
            ),
            (
                "basicAuth",
                app.BasicAuth is null ? null : "set",
                "declares app.basicAuth, but an electron() target has no URL to send it to"
            ),
            (
                "linkBase",
                app.LinkBase,
                "declares app.linkBase, but an electron() target opens no links; the app loads its own pages"
            ),
            (
                "bundleId",
                app.BundleId,
                "declares app.bundleId, which an electron() target cannot launch; name the app with app.appPath"
            ),
            (
                "permissions",
                app.Permissions is null && !app.AllPermissions ? null : "set",
                "declares app.permissions, which an electron() target cannot set"
            ),
        ];
        foreach (var entry in refused)
        {
            if (entry.Value is not null)
            {
                throw new ConfigurationException("INVALID_CONFIG", entry.Message);
            }
        }

        if (app.AppPath is not null && string.IsNullOrWhiteSpace(app.AppPath))
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "app.appPath must be a path, the app's directory or main script"
            );
        }

        ElectronOptionsResolver.CheckLaunchArguments(app.LaunchArguments);

        if (app.AppPath is null && executablePath is null)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "needs app.appPath, the Electron app's directory or main script, such as app: { appPath: '.' }; or name a packaged app with electron({ executablePath })"
            );
        }
    }

    /// <summary>The <c>appPath</c>, else <paramref name="executablePath"/>, from the project root (upstream's <c>appIdentity</c>).</summary>
    internal static string AppIdentityOf(EngineAppDeclaration app, string projectRoot, string? executablePath)
    {
        ArgumentNullException.ThrowIfNull(app);
        return (app.AppPath ?? executablePath) is { } program ? Paths.PortableAppPath(program, projectRoot) : Name;
    }
}
