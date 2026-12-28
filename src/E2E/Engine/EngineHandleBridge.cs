// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.CompilerServices;
using E2E.Reports;

namespace E2E.Engine;

/// <summary>
/// .NET-only, temporary (#3459): expresses an <see cref="EngineHandle"/>, which <see cref="EngineManifest.DefineEngine"/> built over an
/// <see cref="IEngine"/>, as the <see cref="EngineSessionHandle"/> contract v2 opens (upstream's <c>EngineWorker.open</c>, <c>engine/index.ts</c>), so
/// core can open an in-tree engine the way it opens a v2 engine while the engines move to <see cref="Engine{TWorkerData}"/> one per PR. It is removed
/// with <see cref="IEngine"/> and <see cref="EngineHandle"/>. Every member maps one to one; the differences are named where they are bridged:
/// <list type="bullet">
/// <item><description>One <see cref="EngineCall"/> replaces the <see cref="OperationContext"/>: its <see cref="EngineCall.ScreenId"/> is the context's <see cref="OperationContext.Screen"/>.</description></item>
/// <item><description><see cref="EngineSessionHandle.Navigate"/> is the engine's <c>Open</c>, or its <c>OpenLink</c> when it opens no URL (a device engine). An engine that declares <see cref="EngineSessionSpec.OpenApp"/> opens or foregrounds the app through it. A pinned app (no <c>Open</c>) keeps its legacy restart as <see cref="EngineSessionHandle.OpenApp"/> when it declares no <c>OpenApp</c>, so a pinned engine with a navigate beside it opens links.</description></item>
/// <item><description><see cref="EngineSessionHandle.Flush"/> settles the attempt and <see cref="EngineSessionHandle.Dispose"/> ends it, as <c>SettleAttempt</c> and <c>EndAttempt</c> do.</description></item>
/// <item><description><see cref="EngineSessionHandle.Storage"/> is the engine's <c>State</c>; the viewport intersection, keyboard, screens and artifacts keep their shape.</description></item>
/// <item><description><c>SwitchTab</c> and <c>CloseTab</c> take a tab index, which contract v2 does not have: its screens are addressed by id (<see cref="EngineScreens"/>). An engine that declares them is read as <see cref="EngineScreens.Focus"/> and <see cref="EngineScreens.Close"/>, so the handle declares them through its screens.</description></item>
/// </list>
/// </summary>
public static class EngineHandleBridge
{
    /// <summary>
    /// Builds the handle <paramref name="engine"/> opens: what it declares is what the handle declares. <paramref name="runId"/> and
    /// <paramref name="attemptId"/> name the attempt the handle serves in every call the engine hears (.NET-only: upstream names it once, in
    /// <c>EngineOpenOptions.attemptId</c>, and the port's hooks read it from the call).
    /// </summary>
    public static EngineSessionHandle ToSessionHandle(
        EngineHandle engine,
        string? runId = null,
        string? attemptId = null
    )
    {
        ArgumentNullException.ThrowIfNull(engine);
        OperationContext Operation(EngineCall call) => EngineHandleBridge.Operation(call, runId, attemptId);
        var session = engine.Session;
        var navigate = session?.Open is not null ? session.Open : session?.OpenLink;
        var navigateWithOptions = session?.Navigate;

        // Upstream's launchesPinnedApp: no open, and an app it can launch (an openApp hook, or a restart it kept from before).
        var pinned = session is { Open: null } && (session.OpenApp is not null || session.Restart is not null);
        var handle = new EngineSessionHandle
        {
            Observe = engine.Observe is { } observe ? (options, call) => observe(Operation(call), options) : null,
            Locate = engine.Locate is { } locate ? (expression, call) => locate(expression, Operation(call)) : null,
            Perform = engine.Perform is { } perform
                ? (node, action, call) => perform(node, action, Operation(call))
                : null,
            Actions =
                engine.Perform is null || engine.Actions is not { Count: > 0 } kinds
                    ? null
                    : new EngineActions { Kinds = kinds, Modifiers = engine.TapModifiers },
            PerformAt = engine.PerformAt is { } performAt
                ? (point, action, call) => performAt(point, action, Operation(call))
                : null,
            PointerActions =
                engine.PerformAt is null || engine.PointerActions is not { Count: > 0 } pointer
                    ? null
                    : new EnginePointerActions { Kinds = pointer },
            Logs = engine.Logs,
            Errors = engine.Errors,
            DomClasses = engine.DomClasses,
            MeasureViewportIntersection = engine.ViewportIntersection is { } intersect
                ? (node, call) => intersect(node, Operation(call))
                : null,
            Navigate =
                navigateWithOptions is not null ? (options, call) => navigateWithOptions(options, Operation(call))
                : navigate is null ? null
                : (options, call) =>
                {
                    // An engine without a navigate of its own takes no options beyond the timeout core strips.
                    Internal.Options.RejectUnknownOptions("screen.navigate", options.Options);
                    return navigate(options.Url, Operation(call));
                },
            OpenApp =
                session?.OpenApp is { } openApp ? (options, call) => openApp(options, Operation(call))
                : pinned && session?.Restart is { } legacyOpenApp ? (_, call) => legacyOpenApp(Operation(call))
                : null,
            LaunchesPinnedApp = pinned,
            OpensLinks = session is { Open: null, OpenLink: not null },
            Back = session?.Back is { } back ? call => back(Operation(call)) : null,
            Resize = session?.Resize is { } resize ? (size, call) => resize(size, Operation(call)) : null,
            Restart = session?.Restart is { } restart ? call => restart(Operation(call)) : null,
            Reset = session?.Reset is { } reset ? call => reset(Operation(call)) : null,
            CloseApp = session?.Close is { } close ? call => close(Operation(call)) : null,
            Flush = engine.SettleAttempt is { } settle ? call => settle(Cleanup(call, attemptId)) : null,
            Keyboard = engine.Keyboard is { } keyboard ? Keyboard(keyboard, Operation) : null,
            Screens = engine.Screens is { } screens ? Screens(screens, Operation) : null,
            Storage =
                engine.State is { } state && (state.Available?.Invoke() ?? true) ? Storage(state, Operation) : null,
            Artifacts = engine.Artifacts is { } artifacts ? Artifacts(artifacts, Operation) : null,
            Extend = engine.Extend,
            Dispose = options =>
                engine.EndAttempt is { } end
                    ? end(
                        new EngineCleanupContext(options.Signal, options.Timeout ?? Internal.Time.Unbounded)
                        {
                            AttemptId = attemptId,
                        }
                    )
                    : Task.CompletedTask,
        };
        Sources.AddOrUpdate(handle, engine);
        return handle;
    }

    /// <summary>
    /// Expresses an in-tree engine as the <see cref="Engine{TWorkerData}"/> core starts (.NET-only, temporary, removed with
    /// <see cref="IEngine"/> and <see cref="EngineHandle"/>): <c>Start</c> runs the handle's <c>Init</c> once and returns the worker whose
    /// <c>Open</c> starts one attempt (<c>StartAttempt</c>) and returns <see cref="ToSessionHandle"/> of the handle that attempt drives, and whose
    /// <c>Dispose</c> is the handle's. Everything the in-tree engines read on an attempt's start and the harness reads back from it travels in the
    /// <see cref="AttemptOpening"/> <paramref name="opening"/> names by the attempt's id.
    /// </summary>
    internal static Engine<object> ToEngine(
        string name,
        string version,
        string platform,
        EngineHandle? handle,
        IEngine? engine,
        BridgeStart start,
        Func<string, AttemptOpening> opening
    )
    {
        ArgumentNullException.ThrowIfNull(start);
        ArgumentNullException.ThrowIfNull(opening);
        return new Engine<object>
        {
            Name = name,
            Version = version,
            Platform = platform,
            Secrets = handle?.Secrets ?? engine?.Secrets,
            AppIdentity = handle?.AppIdentity ?? (engine is null ? (_, _) => name : engine.AppIdentity),
            Validate = handle?.Validate,
            Doctor = handle?.Doctor,
            ReplayProfile = handle?.ReplayProfile ?? (engine is null ? null : engine.ReplayProfile),
            Prepare = ToPrepare(handle, engine, start),
            Start = async options =>
            {
                if (handle?.Init is { } init)
                {
                    try
                    {
                        await init(
                                new EngineInitInfo
                                {
                                    RunId = start.RunId,
                                    TargetName = start.TargetName,
                                    HostId = start.HostId,
                                    WorkerSlot = start.WorkerSlot,
                                    Env = start.Env ?? new Dictionary<string, string?>(),
                                    Headed = options.Headed,
                                    ProjectRoot = options.ProjectRoot,
                                    App = options.App,
                                    Log = line => options.OnEvent(new EngineEvent.Notice(line)),
                                    GetReservedResources = options.GetReservedResources,
                                    Signal = options.Signal,
                                }
                            )
                            .ConfigureAwait(false);
                    }
                    catch
                    {
                        // A failed init still holds what it acquired before it threw: release it, and let the init's own error through.
                        if (handle.Dispose is { } release)
                        {
                            await Task.Run(() =>
                                    release(
                                        new EngineDisposeContext
                                        {
                                            CleanupTimeout = Internal.Time.Unbounded,
                                            Signal = CancellationToken.None,
                                        }
                                    )
                                )
                                .ContinueWith(
                                    static done => done.Exception,
                                    CancellationToken.None,
                                    TaskContinuationOptions.ExecuteSynchronously,
                                    TaskScheduler.Default
                                )
                                .ConfigureAwait(false);
                        }

                        throw;
                    }
                }

                return new EngineWorker
                {
                    Open = open => OpenAsync(handle, engine, start.RunId, opening(open.AttemptId!), open),
                    Dispose = dispose =>
                        handle?.Dispose is { } disposeHandle
                            ? disposeHandle(
                                new EngineDisposeContext
                                {
                                    CleanupTimeout = dispose.Timeout ?? Internal.Time.Unbounded,
                                    Signal = dispose.Signal,
                                    ReuseSignal = dispose.ReuseSignal,
                                }
                            )
                            : Task.CompletedTask,
                };
            },
        };
    }

    // .NET-only, temporary: the environment an in-tree prepare handed its workers (upstream hands it as worker data), kept beside the result.
    private static readonly ConditionalWeakTable<
        EnginePrepareResult<object>,
        IReadOnlyDictionary<string, string>
    > PreparedEnv = new();

    /// <summary>The variables an in-tree prepare left for each worker's start, empty when it left none.</summary>
    internal static IReadOnlyDictionary<string, string> EnvOf(EnginePrepareResult<object>? prepared) =>
        prepared is not null && PreparedEnv.TryGetValue(prepared, out var env) ? env : new Dictionary<string, string>();

    /// <summary>
    /// An in-tree engine's prepare hook as <see cref="Engine{TWorkerData}.Prepare"/> (.NET-only, temporary, removed with <see cref="IEngine"/> and
    /// <see cref="EngineHandle"/>): the result's <c>Dispose</c> is the engine's finish (<see cref="FinishOf"/>), which upstream's v2 contract folds into it.
    /// Null when the engine declares no prepare.
    /// </summary>
    internal static Func<EnginePrepareOptions, Task<EnginePrepareResult<object>>>? ToPrepare(
        EngineHandle? handle,
        IEngine? engine,
        BridgeStart start
    )
    {
        Func<EnginePrepareInfo, Task<EnginePrepareResult?>>? prepare =
            handle is not null ? handle.Prepare
            : engine is IPreparableEngine preparable
                ? async info => await preparable.PrepareAsync(info, info.Signal).ConfigureAwait(false)
            : null;
        if (prepare is null)
        {
            return null;
        }

        return async options =>
        {
            var result = await prepare(
                    new EnginePrepareInfo
                    {
                        RunId = options.RunId,
                        TargetName = options.TargetName,
                        HostId = start.HostId,
                        ProjectRoot = options.ProjectRoot,
                        Slots = options.MaxWorkers,
                        Env = start.Env ?? new Dictionary<string, string?>(),
                        App = options.App,
                        Headed = options.Headed,
                        Log = line => options.OnEvent(new EngineEvent.Notice(line)),
                        Signal = options.Signal,
                        ReservedResources = options.ReservedResources,
                        Overrides = options.Overrides,
                    }
                )
                .ConfigureAwait(false);
            var prepared = new EnginePrepareResult<object>
            {
                Dispose = FinishOf(handle, engine, start, line => options.OnEvent(new EngineEvent.Notice(line))),
                ReservedResources = result?.ReservedResources,
                Limit = result?.Limit,
            };
            if (result is { Env.Count: > 0 })
            {
                PreparedEnv.Add(prepared, result.Env);
            }

            return prepared;
        };
    }

    /// <summary>
    /// An in-tree engine's finish hook as the <see cref="EnginePrepareResult{TWorkerData}.Dispose"/> core calls after the last worker is gone
    /// (.NET-only, temporary): <see cref="EngineDisposeOptions.Timeout"/> is the finish's cleanup budget. Null when the engine declares no finish.
    /// </summary>
    internal static Func<EngineDisposeOptions, Task>? FinishOf(
        EngineHandle? handle,
        IEngine? engine,
        BridgeStart start,
        Action<string> log
    )
    {
        Func<EngineFinishInfo, CancellationToken, Task>? finish = handle is not null
            ? handle.Finish is { } hook
                ? (info, _) => hook(info)
                : null
            : engine is IPreparableEngine preparable
                ? preparable.FinishAsync
                : null;
        if (finish is null)
        {
            return null;
        }

        return options =>
            finish(
                new EngineFinishInfo
                {
                    RunId = start.RunId,
                    TargetName = start.TargetName,
                    HostId = start.HostId,
                    Env = start.Env ?? new Dictionary<string, string?>(),
                    CleanupTimeout = options.Timeout ?? E2EDefaults.CleanupTimeout,
                    Log = log,
                    Signal = options.Signal,
                },
                options.Signal
            );
    }

    // Starts one attempt on the handle (or on the adapter built over the in-tree engine) the way the in-tree path always did, then
    // expresses what it started as the handle contract v2 opens.
    private static async Task<EngineSessionHandle> OpenAsync(
        EngineHandle? handle,
        IEngine? engine,
        string runId,
        AttemptOpening opening,
        EngineOpenOptions open
    )
    {
        var attemptId = opening.AttemptId;
        var start = opening.Start;

        // A handle an adapter built over an in-tree engine gets the attempt's start as the in-tree path builds it (the target's start
        // options, the wrapped session, and the trace's raw screen), so the two paths start the same way.
        if (handle is not null)
        {
            EngineHandleAdapter.TryBindStart(
                handle,
                start,
                raw => EngineSession.Create(raw, runId, attemptId, handle.Name),
                opening.Traced ? opening.Sinks.Screen : null
            );
        }

        // The engine booted once per worker; the adapter is per attempt, so refs never cross attempts.
        var starter = handle
            ?? EngineHandleAdapter.ToHandle(
                engine!,
                start,
                raw => EngineSession.Create(raw, runId, attemptId, engine!.Name),
                opening.Traced ? opening.Sinks.Screen : null
            );
        opening.Starter = starter;
        if (starter.StartAttempt is { } startAttempt)
        {
            await startAttempt(
                    new EngineAttemptContext
                    {
                        AttemptId = attemptId,
                        ArtifactsDir = opening.ArtifactsDir,
                        Signal = open.Signal,
                        ResolveSecret = (secret, options) => opening.ResolveSecret(secret, options, open.Signal),
                        AppLog = opening.Sinks.AppLog,
                        Navigation = opening.Sinks.Navigation,
                        Environment = opening.Sinks.Environment,
                        OnTiming = opening.OnTiming,
                        OnEvent = open.OnEvent,
                        Download = opening.Sinks.Download,
                        Overrides = open.Overrides,
                        // A handle's screens go to the target's route, which exists once the attempt has started; an in-tree engine's go through its own sink.
                        Screen =
                            opening.Traced && handle is not null ? snapshot => opening.Screen?.Invoke(snapshot) : null,
                    }
                )
                .ConfigureAwait(false);
        }

        // A handle starts its own attempt and is the target's engine as it is; an in-tree engine's started session is bound to its handle.
        // A handle an adapter built over an in-tree engine keeps its started session for the launch record, as the in-tree path does.
        var started = EngineHandleAdapter.StartedSession(starter);
        if (handle is null && started is null)
        {
            throw new EngineException("ENGINE_FAILURE", "the engine declared no session for the attempt.");
        }

        var bound = handle is null ? EngineHandleAdapter.ToHandle(engine!, started!, opening.ArtifactsDir) : starter;
        opening.Started = started;
        return ToSessionHandle(bound, runId, attemptId);
    }

    // The handle each session handle was built over, so the worker can tell that closing a session already ended the engine's attempt.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<
        EngineSessionHandle,
        EngineHandle
    > Sources = new();

    /// <summary>The <see cref="EngineHandle"/> <paramref name="handle"/> was built over by <see cref="ToSessionHandle"/>, or null.</summary>
    internal static EngineHandle? SourceOf(EngineSessionHandle handle) =>
        Sources.TryGetValue(handle, out var source) ? source : null;

    /// <summary>The context of a call the engine's hooks read: upstream's <c>EngineCall</c> as the port's engines took it before the contract (<c>OperationContext</c>).</summary>
    internal static OperationContext Operation(EngineCall call, string? runId = null, string? attemptId = null) =>
        new(call.Origin)
        {
            RunId = runId ?? "",
            AttemptId = attemptId ?? "",
            Signal = call.Signal,
            TimeoutSignal = call.TimeoutSignal,
            // A call built from an operation with no budget carries the unbounded one, a finite budget the engine's hook can set a timer for (upstream's `timeoutMs`
            // is never infinite).
            Timeout = call.Timeout,
            Screen = call.ScreenId,
        };

    private static EngineCleanupContext Cleanup(EngineCall call, string? attemptId) =>
        new(call.Signal, call.Timeout) { AttemptId = attemptId };

    private static EngineKeyboard Keyboard(EngineKeyboardSpec keyboard, Func<EngineCall, OperationContext> Operation) =>
        new()
        {
            Type = keyboard.Type is { } type
                ? (options, call) => type(options.Text, options.Replace, Operation(call))
                : null,
            // Contract v2 splits the key from its held modifiers; the port's engines read one key in the contract's grammar.
            Press = keyboard.Press is { } press
                ? (options, call) =>
                    press(
                        options.Modifiers is { Count: > 0 } modifiers
                            ? string.Join('+', modifiers.Select(modifier => modifier.ToString()).Append(options.Key))
                            : options.Key,
                        Operation(call)
                    )
                : null,
            Dismiss = keyboard.Dismiss is { } dismiss ? call => dismiss(Operation(call)) : null,
        };

    private static EngineScreens Screens(EngineScreensSpec screens, Func<EngineCall, OperationContext> Operation) =>
        new()
        {
            List = screens.List is { } list ? call => list(Operation(call)) : null,
            Focus = screens.Activate is { } activate ? (target, call) => activate(target.Id, Operation(call)) : null,
            Close = screens.Close is { } close ? (target, call) => close(target.Id, Operation(call)) : null,
            Open = screens.Open is { } open ? call => open(Operation(call)) : null,
            Url = screens.Url is { } url ? call => url(Operation(call)) : null,
            Title = screens.Title is { } title ? call => title(Operation(call)) : null,
        };

    private static EngineStorage Storage(EngineStateSpec state, Func<EngineCall, OperationContext> Operation) =>
        new()
        {
            Get = state.Capture is { } capture ? call => capture(Operation(call)) : null,
            Set = state.Restore is { } restore ? (data, call) => restore(data, Operation(call)) : null,
        };

    private static EngineArtifacts Artifacts(
        EngineArtifactsSpec artifacts,
        Func<EngineCall, OperationContext> Operation
    ) =>
        new()
        {
            Screenshot = artifacts.Screenshot is { } screenshot
                ? (options, call) => screenshot(options, Operation(call))
                : null,
            StartVideo = artifacts.StartVideo is { } start ? call => start(Operation(call)) : null,
            StopVideo = artifacts.StopVideo is { } stop ? call => stop(Operation(call)) : null,
        };
}

/// <summary>What <see cref="EngineHandleBridge.ToEngine"/> tells the in-tree engine about its worker. .NET-only: upstream's engines read it from <c>EngineStartOptions</c> and the environment.</summary>
internal sealed record BridgeStart(string RunId, string TargetName)
{
    public string? HostId { get; init; }

    public int WorkerSlot { get; init; }

    public IReadOnlyDictionary<string, string?>? Env { get; init; }
}

/// <summary>
/// .NET-only, temporary: what one attempt's <c>EngineWorker.Open</c> reads on the in-tree path beyond <see cref="EngineOpenOptions"/> (the sinks
/// the engine reports to while it starts), and what it leaves for the harness that still drives the in-tree objects beside the handle.
/// </summary>
internal sealed class AttemptOpening
{
    public required string AttemptId { get; init; }

    public required string ArtifactsDir { get; init; }

    public required EngineStartOptions Start { get; init; }

    public required EngineAttemptSinks Sinks { get; init; }

    public bool Traced { get; init; }

    public Action<string, double>? OnTiming { get; init; }

    public required Func<Secret?, ResolveSecretOptions?, CancellationToken, Task<string>> ResolveSecret { get; init; }

    /// <summary>Takes the screen a handle pushes while it starts, once the attempt's target exists.</summary>
    public Action<EngineSnapshot>? Screen { get; set; }

    /// <summary>The handle whose <c>StartAttempt</c>, <c>SettleAttempt</c> and <c>EndAttempt</c> own the attempt; set before the attempt starts.</summary>
    public EngineHandle? Starter { get; set; }

    /// <summary>The engine session the attempt started, for an in-tree engine.</summary>
    public IEngineSession? Started { get; set; }
}
