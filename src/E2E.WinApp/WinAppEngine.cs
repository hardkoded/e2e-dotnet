// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Reports;

namespace E2E.WinApp;

/// <summary>What <c>Prepare</c> hands the one worker: nothing, since it drives this machine's own desktop. .NET-only: upstream's <c>DesktopWorkerData</c> is an empty record too.</summary>
public sealed record WinAppWorkerData;

/// <summary>
/// The Windows app engine for e2e: a desktop app's engine, an <see cref="Engine{TWorkerData}"/> over Windows UI Automation. A test launches the
/// pinned app with <c>app.open()</c>, which is the fresh launch of the executable the target names, or attaches to the running app it names. There
/// is no upstream counterpart: upstream has no Windows engine. The engine follows upstream's <c>desktop()</c> in <c>@e2e-dev/desktop</c>
/// (<c>engine.ts</c>), the other pinned-app engine on a desktop. .NET-only holder name: C# has no free functions.
/// </summary>
public static class WinAppEngine
{
    /// <summary>The engine's name.</summary>
    public const string Name = "windows";

    /// <summary>The name of the fixture the engine contributes, <see cref="Window"/>.</summary>
    public const string FixtureName = "window";

    /// <summary>The version of the engine.</summary>
    public const string EngineVersion = WinAppEngineAdapter.EngineVersion;

    /// <summary>The platform the engine drives.</summary>
    public const string Platform = "windows";

    /// <summary>
    /// Creates one Windows app engine. Opening a handle on another operating system fails with <c>ENVIRONMENT_UNAVAILABLE</c>.
    /// A test launches the pinned app with <c>app.open()</c>; every test ends with the app closed.
    /// </summary>
    /// <param name="options">The engine's options.</param>
    public static Engine<WinAppWorkerData> Create(WinAppOptions options) => Create(new WinAppEngineAdapter(options));

    /// <summary>The engine over the in-tree surface factory that starts its window sessions: the seam unit tests script. .NET-only.</summary>
    internal static Engine<WinAppWorkerData> Create(WinAppEngineAdapter engine)
    {
        ArgumentNullException.ThrowIfNull(engine);
        return new Engine<WinAppWorkerData>
        {
            Name = Name,
            Version = EngineVersion,
            Platform = Platform,
            AppIdentity = (app, projectRoot) =>
                WinAppEngineAdapter.AppIdentityOf(OrOptionsApp(app, engine.Options.App), projectRoot),
            Validate = (app, options) => WinAppEngineAdapter.Validate(OrOptionsApp(app, engine.Options.App), options),
            Sibling = () => Create(engine.WithApp(engine.Options.App)),
            // One worker per target: two would share one desktop and one foreground window.
            Prepare = _ =>
                Task.FromResult(new EnginePrepareResult<WinAppWorkerData> { Workers = [new WinAppWorkerData()] }),
            Start = options =>
            {
                ArgumentNullException.ThrowIfNull(options);
                var app = StartApp(engine.Options.App, options.App);
                // The engine itself when the app is its own: its sessions then show in its ActiveSessions, where WinAppTools looks.
                var starting = app == engine.Options.App ? engine : engine.WithApp(app);
                var projectRoot = options.ProjectRoot ?? Directory.GetCurrentDirectory();
                // Admission: one handle at a time on a worker. `current` is taken before the start awaits, so two opens cannot both pass,
                // and it is released by the dispose of the handle that holds it.
                var gate = new object();
                var taken = false;
                var disposed = false;
                WindowSession? held = null;
                return Task.FromResult(
                    new EngineWorker
                    {
                        Open = async open =>
                        {
                            ArgumentNullException.ThrowIfNull(open);
                            lock (gate)
                            {
                                if (disposed)
                                {
                                    throw WinAppSupport.InvalidState(
                                        "this Windows app worker is disposed, so it opens no more contexts"
                                    );
                                }

                                if (taken)
                                {
                                    throw WinAppSupport.Unsupported(
                                        "the Windows app engine supports one context at a time on this desktop"
                                    );
                                }

                                taken = true;
                            }

                            try
                            {
                                var session = await starting
                                    .StartAsync(projectRoot, open.OnEvent, open.Signal)
                                    .ConfigureAwait(false);
                                bool refused;
                                lock (gate)
                                {
                                    // A worker disposed while the start awaited holds no session to close: this one is closed here, not leaked.
                                    refused = disposed;
                                    if (!refused)
                                    {
                                        held = session;
                                    }
                                }

                                if (refused)
                                {
                                    await session
                                        .CloseAsync(E2EDefaults.CleanupTimeout, CancellationToken.None)
                                        .ConfigureAwait(false);
                                    throw WinAppSupport.InvalidState(
                                        "this Windows app worker is disposed, so it opens no more contexts"
                                    );
                                }

                                return OpenHandle(starting, session, open, async options =>
                                {
                                    try
                                    {
                                        await session
                                            .CloseAsync(options.Timeout ?? E2EDefaults.CleanupTimeout, options.Signal)
                                            .ConfigureAwait(false);
                                    }
                                    finally
                                    {
                                        // Only the handle that holds the slot frees it: a second dispose of an earlier handle frees none.
                                        lock (gate)
                                        {
                                            if (ReferenceEquals(held, session))
                                            {
                                                taken = false;
                                                held = null;
                                            }
                                        }
                                    }
                                });
                            }
                            catch
                            {
                                lock (gate)
                                {
                                    taken = false;
                                }

                                throw;
                            }
                        },
                        Dispose = async options =>
                        {
                            WindowSession? ending;
                            lock (gate)
                            {
                                disposed = true;
                                ending = held;
                                held = null;
                            }

                            if (ending is not null)
                            {
                                await ending
                                    .CloseAsync(options.Timeout ?? E2EDefaults.CleanupTimeout, options.Signal)
                                    .ConfigureAwait(false);
                            }
                        },
                    }
                );
            },
        };
    }

    /// <summary>The handle over one window session, open until disposed. Upstream's <c>openHandle</c> of the desktop engine.</summary>
    private static EngineSessionHandle OpenHandle(
        WinAppEngineAdapter engine,
        WindowSession session,
        EngineOpenOptions open,
        Func<EngineDisposeOptions, Task> dispose
    )
    {
        OperationContext Operation(EngineCall call) => EngineHandleBridge.Operation(call, null, open.AttemptId);
        return new EngineSessionHandle
        {
            Observe = async (options, call) =>
            {
                var snapshot = ToSnapshot(
                    await session.ObserveAsync(options, call.Timeout, call.Signal).ConfigureAwait(false)
                );
                if (open.Traced)
                {
                    open.OnEvent?.Invoke(new EngineEvent.Snapshot(snapshot));
                }

                return snapshot;
            },
            Locate = (expression, call) => session.LocateAsync(expression, call.Timeout, Operation(call), call.Signal),
            Perform = (nodeRef, action, call) =>
            {
                // The screen root is no node of the bindings: a swipe of the viewport reaches the handler as it is.
                var node =
                    nodeRef.Id == UiaProjection.RootId ? new SemanticNode(nodeRef) : session.Resolve(nodeRef).Node;
                return session.PerformAsync(node, action, Operation(call), call.Signal);
            },
            Actions = new EngineActions { Kinds = [.. WindowActions.ActionKindsOf(session.Options)] },
            Info = _ => Task.FromResult(WindowSession.Info()),
            // No `Navigate`: a Windows app has no URL, so the runner serves `app.open()` with `OpenApp`, the fresh launch of the pinned app.
            OpenApp = (_, call) => session.RestartAsync(call.Signal),
            Restart = call => session.RestartAsync(call.Signal),
            Keyboard = new EngineKeyboard
            {
                Type = (options, call) =>
                    session.TypeTextAsync(options.Text, options.Replace, call.ScreenId, call.Signal),
                Press = (options, call) =>
                    session.PressAsync(
                        string.Join(
                            '+',
                            [.. (options.Modifiers ?? []).Select(modifier => modifier.ToString()), options.Key]
                        ),
                        call.ScreenId,
                        call.Signal,
                        call.Timeout
                    ),
            },
            // No `Open`: only the app opens a window.
            Screens = new EngineScreens
            {
                List = call => session.ScreensAsync(Operation(call), call.Signal),
                Focus = (target, call) => session.ActivateScreenAsync(target.Id, Operation(call), call.Signal),
                Close = (target, call) => session.CloseScreenAsync(target.Id, Operation(call), call.Signal),
            },
            Artifacts = new EngineArtifacts
            {
                Screenshot = async (options, call) =>
                    await session.ScreenshotBlobAsync(options, Operation(call), call.Signal).ConfigureAwait(false)
                    ?? throw new EngineException(EngineErrorCodes.EngineFailure, "the window returned no screenshot"),
            },
            Extend = (_, _) =>
                new EngineExtension
                {
                    Context = session.Window,
                    Aliases = new Dictionary<string, object> { [FixtureName] = session.Window },
                    AgentTools = WinAppTools.Create(engine),
                },
            Dispose = dispose,
        };
    }

    /// <summary>
    /// The declared app, or the app the engine was created over when the target declares none (a code override of the app, as the test base
    /// classes take). .NET-only.
    /// </summary>
    private static EngineAppDeclaration OrOptionsApp(EngineAppDeclaration declared, WinAppApp app) =>
        declared.AppPath is null && declared.BundleId is null
            ? declared with
            {
                AppPath = app.AppPath,
                BundleId = app.BundleId,
                LaunchArguments = declared.LaunchArguments ?? app.LaunchArguments,
            }
            : declared;

    /// <summary>
    /// The app a worker starts its sessions with. An app the engine was created over (its options, which a test base class or
    /// <c>E2E_WINAPP_APP_PATH</c> set) wins over the one the runner resolved for the target, and the declared launch arguments win over the
    /// engine's when the target names no app itself. With no app in the options, the runner's app is the one. .NET-only.
    /// </summary>
    private static WinAppApp StartApp(WinAppApp own, EngineAppInfo? declared)
    {
        var declaredNamesApp = declared is { AppPath: not null } or { BundleId: not null };
        if (own is { AppPath: not null } or { BundleId: not null })
        {
            return own with
            {
                LaunchArguments = declaredNamesApp
                    ? own.LaunchArguments ?? declared!.LaunchArguments
                    : declared?.LaunchArguments ?? own.LaunchArguments,
            };
        }

        return declaredNamesApp
            ? new WinAppApp
            {
                AppPath = declared!.AppPath,
                BundleId = declared.BundleId,
                LaunchArguments = declared.LaunchArguments,
            }
            : own;
    }

    /// <summary>
    /// The snapshot of an observation: the one screen root and its viewport. .NET-only: the session returns the port's observation, and
    /// upstream's surface returns the snapshot.
    /// </summary>
    private static EngineSnapshot ToSnapshot(Observation observation) =>
        new(
            observation.Roots.Count == 1
                ? observation.Roots[0]
                : new SemanticNode(
                    new NodeRef(UiaProjection.RootId, ""),
                    Role: "window",
                    Children: [.. observation.Roots]
                ),
            new E2E.Reports.ViewportSize
            {
                Width = observation.Viewport?.Width ?? 0,
                Height = observation.Viewport?.Height ?? 0,
            }
        )
        {
            Location = observation.Location,
            Truncated = observation.Truncated,
            KeyboardVisible = observation.KeyboardVisible,
            Pixels =
                observation.Pixels is { } pixels && E2E.Pixels.ReadPngSize(pixels.Png) is { } size
                    ? new ObservationPixels(
                        pixels.Png,
                        "image/png",
                        size.Width,
                        size.Height,
                        pixels.Scale,
                        pixels.Scroll
                    )
                    : null,
            MaskedRegionCount = observation.Pixels?.MaskedRegionCount ?? observation.MaskedRegionCount,
        };
}
