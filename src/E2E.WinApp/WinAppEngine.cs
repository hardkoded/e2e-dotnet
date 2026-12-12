// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Reports;

namespace E2E.WinApp;

/// <summary>
/// The Windows app engine for e2e: a desktop app's body built with the public <see cref="EngineManifest.DefineEngine"/>, validated by the same
/// rules and graded by the same capabilities as any other engine, over Windows UI Automation. A test launches the pinned app with
/// <c>app.open()</c>, which is the fresh launch of the executable the target names, or attaches to the running app it names. There is no
/// upstream counterpart: upstream has no Windows engine. The surface follows upstream's <c>mobile()</c> in <c>@e2e-dev/mobile</c>, the other
/// pinned-app engine, which is a handle too. .NET-only holder name: C# has no free functions.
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
    /// Creates one Windows app engine. Starting an attempt on another operating system fails with <c>ENVIRONMENT_UNAVAILABLE</c>.
    /// A test launches the pinned app with <c>app.open()</c>; every test ends with the app closed.
    /// </summary>
    /// <param name="options">The engine's options.</param>
    public static EngineHandle Create(WinAppOptions options) => Create(new WinAppEngineAdapter(options));

    /// <summary>The engine over the in-tree engine that starts its window sessions: the seam unit tests script. .NET-only (removed with <see cref="IEngine"/>).</summary>
    internal static EngineHandle Create(WinAppEngineAdapter engine)
    {
        ArgumentNullException.ThrowIfNull(engine);
        EngineInitInfo? init = null;
        EngineAttemptContext? attempt = null;
        WindowSession? session = null;
        // Admission: one attempt at a time on a handle. `busy` is taken before the start awaits, so two starts cannot both pass, and
        // it is released by the end of the attempt that holds it, started or not. The runner ends a start it was refused too: those
        // ends only count down `refused`, so the last end of the group is the holder's and closes the session. No attempt starts
        // while the handle is held, so an end can never close another attempt's session.
        var gate = new object();
        var busy = false;
        var refused = 0;
        WindowSession Require() =>
            session ?? throw WinAppSupport.InvalidState("the Windows app engine has no attempt running");

        return EngineManifest.DefineEngine(
            new EngineSpec
            {
                Name = Name,
                Version = EngineVersion,
                Platform = Platform,
                // One worker per target: two would share one desktop and one foreground window.
                Workers = 1,
                Validate = ((IEngine)engine).Validate,
                Init = info =>
                {
                    ArgumentNullException.ThrowIfNull(info);
                    init = info;
                    return Task.CompletedTask;
                },
                StartAttempt = async context =>
                {
                    ArgumentNullException.ThrowIfNull(context);
                    lock (gate)
                    {
                        if (busy)
                        {
                            refused++;
                            throw WinAppSupport.InvalidState(
                                "an attempt is already running on this Windows app engine"
                            );
                        }

                        busy = true;
                    }

                    attempt = context;
                    var starting = AppOf(init?.App) is { } app ? engine.WithApp(app) : engine;
                    // The handle stays held by this attempt until its end, which the runner calls after a failed start: a start
                    // admitted now would share the session that end closes.
                    session = (WindowSession)
                        await starting
                            .StartAsync(
                                new EngineStartOptions
                                {
                                    RunId = init?.RunId,
                                    AttemptId = context.AttemptId,
                                    TargetName = init?.TargetName,
                                    ProjectRoot = init?.ProjectRoot,
                                    Env = init?.Env,
                                    Headed = init?.Headed ?? false,
                                    ArtifactsDir = context.ArtifactsDir,
                                    Screen = context.Screen is { } sink
                                        ? observation => sink(ToSnapshot(observation))
                                        : null,
                                    Environment = context.Environment,
                                    AppLog = context.AppLog,
                                },
                                context.Signal
                            )
                            .ConfigureAwait(false);
                },
                EndAttempt = async context =>
                {
                    ArgumentNullException.ThrowIfNull(context);
                    lock (gate)
                    {
                        // The end of a start this handle refused: the attempt that holds the handle is not this one's to close.
                        if (refused > 0)
                        {
                            refused--;
                            return;
                        }
                    }

                    var ending = session;
                    session = null;
                    attempt = null;
                    try
                    {
                        if (ending is not null)
                        {
                            await ending.CloseAsync(context.Timeout, context.Signal).ConfigureAwait(false);
                        }
                    }
                    finally
                    {
                        lock (gate)
                        {
                            busy = false;
                        }
                    }
                },
                Dispose = context =>
                {
                    ArgumentNullException.ThrowIfNull(context);
                    var ending = session;
                    session = null;
                    lock (gate)
                    {
                        busy = false;
                        refused = 0;
                    }

                    return ending is null
                        ? Task.CompletedTask
                        : ending.CloseAsync(context.CleanupTimeout, context.Signal);
                },
                Observe = async (context, options) =>
                    ToSnapshot(
                        await Require()
                            .ObserveAsync(options, context.Timeout ?? E2EDefaults.ActionTimeout, context.Signal)
                            .ConfigureAwait(false)
                    ),
                Locate = (expression, context) =>
                    Require()
                        .LocateAsync(expression, context.Timeout ?? E2EDefaults.ActionTimeout, context, context.Signal),
                Perform = (nodeRef, action, context) =>
                {
                    var current = Require();
                    // The screen root is no node of the bindings: a swipe of the viewport reaches the handler as it is.
                    var node =
                        nodeRef.Id == UiaProjection.RootId ? new SemanticNode(nodeRef) : current.Resolve(nodeRef).Node;
                    return current.PerformAsync(node, action, context, context.Signal);
                },
                Actions = [.. WindowActions.ActionKindsOf(engine.Options)],
                Keyboard = new EngineKeyboardSpec
                {
                    Type = (text, replace, context) =>
                        Require().TypeTextAsync(text, replace, context.Screen, context.Signal),
                    Press = (key, context) =>
                        Require().PressAsync(key, context.Screen, context.Signal, context.Timeout),
                },
                // No `Open`: a Windows app has no URL, so the runner serves `app.open()` with `Restart`, the fresh launch of the pinned app.
                Session = new EngineSessionSpec
                {
                    Restart = context => Require().RestartAsync(context.Signal),
                    Reset = context => Require().ClearStateAsync(context.Signal),
                },
                // No `Open`: only the app opens a window.
                Screens = new EngineScreensSpec
                {
                    List = context => Require().ScreensAsync(context, context.Signal),
                    Activate = (id, context) => Require().ActivateScreenAsync(id, context, context.Signal),
                    Close = (id, context) => Require().CloseScreenAsync(id, context, context.Signal),
                },
                Artifacts = new EngineArtifactsSpec
                {
                    Screenshot = async (options, context) =>
                        await Require().ScreenshotBlobAsync(options, context, context.Signal).ConfigureAwait(false)
                        ?? throw new EngineException(
                            EngineErrorCodes.EngineFailure,
                            "the window returned no screenshot"
                        ),
                },
                Fixtures = new Dictionary<string, Delegate>
                {
                    [FixtureName] = new Func<EngineFixtureContext, Window>(_ => Require().Window),
                },
            }
        );
    }

    /// <summary>The app the runner resolved for the target, when it names one; direct callers fall back to the factory options. .NET-only.</summary>
    private static WinAppApp? AppOf(EngineAppInfo? app) =>
        app is { AppPath: not null } or { BundleId: not null }
            ? new WinAppApp
            {
                AppPath = app.AppPath,
                BundleId = app.BundleId,
                LaunchArguments = app.LaunchArguments,
            }
            : null;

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
