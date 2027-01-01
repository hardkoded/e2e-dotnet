// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Internal;

namespace E2E;

/// <summary>
/// What the attempt a test runs in gives the contexts the test makes. Upstream's <c>TestLaunchHosting</c> (<c>run/test-launch.ts</c>). Its <c>restore</c> is the
/// attempt's <see cref="AttemptSessions"/>: the worker loads the saved session when the context's handle opens. Its <c>cache</c> is the replay cache of a
/// context's agent steps.
/// </summary>
/// <param name="Guests">What the attempt offers the sessions opened in it: the seat a made context takes.</param>
/// <param name="Sessions">The saved sessions the test listed, in its <c>[E2ESession]</c> and <c>[E2ESessions]</c> attributes: the ones a context may start from.</param>
/// <param name="Worker">The test's engine worker: each context opens its handle there, beside the test's.</param>
/// <param name="Env">The environment the worker was started with.</param>
/// <param name="Cache">
/// The replay cache of the agent steps of the context named <c>name</c>; <c>placed</c> says where a step of the context's own record stands in the
/// test's. Null when the attempt's cache is off.
/// </param>
/// <param name="Target">Resolves a configured target another than the test's own, for a context <see cref="TestLaunch.LaunchAsync"/> opens on it; null when the session knows none.</param>
/// <param name="ReserveHost">The run's host reservations, which a context that opens its own runtime beside the test reserves and commits through; null uses the process's.</param>
/// <param name="RunEnvironment">The run's own environment, before any engine prepare; a foreign target's context prepares on it (null falls back to <paramref name="Env"/>).</param>
/// <param name="Soft">The attempt's soft failures (upstream's <c>PublishedAttempt.soft</c>): every context keeps its own into them.</param>
/// <param name="OnLaunchCleanup">Takes what closing a context that failed to open found: the attempt's cleanup failed (upstream's <c>onLaunchCleanup</c>).</param>
/// <param name="Notice">Takes the progress lines of each context, its name in front (upstream's <c>notice</c>). Null drops them.</param>
internal sealed record TestLaunchHosting(
    IAttemptGuests Guests,
    IReadOnlyList<string> Sessions,
    EngineSessions Worker,
    IReadOnlyDictionary<string, string?>? Env,
    Func<string, Func<int, int?>, SessionTargetRuntime?, object?, AgentCacheContext?> Cache,
    Func<string, SessionTargetRuntime?>? Target = null,
    ReserveHost? ReserveHost = null,
    IReadOnlyDictionary<string, string?>? RunEnvironment = null,
    SoftFailures? Soft = null,
    Action<Exception>? OnLaunchCleanup = null,
    Action<string>? Notice = null
);

/// <summary>The runtime of a configured target a context <c>TestLaunch.LaunchAsync</c> makes can open on (.NET-only: upstream's config holds each target's engine).</summary>
internal sealed record SessionTargetRuntime(
    TargetConfig Target,
    IEngine? Engine,
    EngineHandle? Handle,
    Engine<object>? Definition,
    EngineAppInfo? HookApp,
    string? AppIdentity,
    string? TargetAppIdentity,
    Func<object?, CacheTargetIdentity>? ReplayTarget = null
)
{
    /// <summary>The values of the services the target sees (upstream's <c>servicesForTarget</c>).</summary>
    public ServiceValues Services { get; init; } = ServiceValues.Empty;

    /// <summary>A service the target needs that the run did not start; the rest of the runtime is then not resolved.</summary>
    public string? UnstartedService { get; init; }

    /// <summary>Builds the runtime of <paramref name="target"/> on the engine or handle it holds, with its app identity and hook facts resolved.</summary>
    public static SessionTargetRuntime Resolve(
        TargetConfig target,
        IEngine? engine,
        EngineHandle? handle,
        Engine<object>? definition,
        string projectRoot,
        ServiceValues services
    )
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(services);
        if (target.Needs.FirstOrDefault(name => !services.ContainsKey(name)) is { } unstarted)
        {
            // Refused before the app is resolved: a served app has no URL without its service.
            return new SessionTargetRuntime(target, engine, handle, definition, null, null, null)
            {
                UnstartedService = unstarted,
            };
        }

        // The app's name is the declared one (service:<name>, not the port of the day); what the session opens is the service's URL.
        var served = TargetApps.ServedTarget(target, services);

        var appIdentity =
            definition is not null
                ? TargetApps.ResolveTargetIdentity(target.Name, definition, projectRoot, target.AppIdentity, target.App)
            : handle is not null
                ? TargetApps.ResolveTargetIdentity(target.Name, handle, projectRoot, target.AppIdentity, target.App)
            : TargetApps.ResolveTargetIdentity(target.Name, engine!, projectRoot, target.AppIdentity, target.App);
        var resolvedApp = TargetApps.ResolveTargetApp(
            target.Name,
            target.App,
            appIdentity: appIdentity,
            environment: target.Environment
        );
        var hookApp =
            definition is null && handle is null
                ? null
                : TargetApps.EngineAppInfoOf(
                    TargetApps.ResolveTargetApp(target.Name, served.App, appIdentity, target.Environment)
                );
        var identity =
            definition is not null ? Sessions.TargetIdentity(target.Name, target.Platform, definition, resolvedApp)
            : handle is not null ? Sessions.TargetIdentity(target.Name, target.Platform, handle, resolvedApp)
            : Sessions.TargetIdentity(target.Name, target.Platform, engine!, resolvedApp);
        // What keys the recordings of a context opened here, with that context's own overrides.
        CacheTargetIdentity ReplayTarget(object? overrides)
        {
            var replay =
                definition is not null
                    ? Sessions.ReplayIdentity(target.Name, target.Platform, definition, resolvedApp, overrides)
                : handle is not null
                    ? Sessions.ReplayIdentity(target.Name, target.Platform, handle, resolvedApp, overrides)
                : Sessions.ReplayIdentity(target.Name, target.Platform, engine!, resolvedApp, overrides);
            return new CacheTargetIdentity(replay.TargetId, replay.Platform, replay.EngineName, replay.AppIdentity);
        }

        return new SessionTargetRuntime(
            served,
            engine,
            handle,
            definition,
            hookApp,
            identity.AppIdentity,
            appIdentity,
            ReplayTarget
        )
        {
            Services = services,
        };
    }
}

/// <summary>
/// The contexts a test makes beside its own with <see cref="TestLaunch.LaunchAsync"/>: each a second host of the test's target, with one session on a handle the
/// test's own engine worker opens beside the test's. It joins the attempt (<see cref="AttemptGuestSessions"/>): its
/// steps are in the test's record under its name, its video and screenshots among the test's artifacts, and it closes with the test. It is built
/// from the attempt's own options, so its agent is the test's. Upstream's <c>TestLaunch</c> (<c>run/test-launch.ts</c>).
/// </summary>
internal sealed partial class TestLaunch
{
    private readonly E2ESessionOptions _environment;
    private readonly TestLaunchHosting _hosting;
    private readonly Func<bool> _failOnAppError;
    private readonly Lock _gate = new();

    /// <summary>
    /// The names, in lower case, of the contexts the test made or is making: their files sit beside each other, on a disk that may not tell case apart.
    /// A name stays taken after its context closed, as in upstream's <c>launch()</c> (<c>run/test-launch.ts</c>). Guarded by <c>_gate</c>.
    /// </summary>
    private readonly HashSet<string> _names = [];

    /// <summary>
    /// <paramref name="environment"/> is the one the test's own session is built from, without its owner, which holds this.
    /// <paramref name="failOnAppError"/> reads the active serial member's option, since a shared session's launch value belongs to its first member.
    /// </summary>
    public TestLaunch(E2ESessionOptions environment, TestLaunchHosting hosting, Func<bool>? failOnAppError = null)
    {
        _environment = environment;
        _hosting = hosting;
        _failOnAppError = failOnAppError ?? (() => environment.FailOnAppError);
    }

    public Task<Context> LaunchAsync(TestLaunchOptions options)
    {
        CheckedContext checkedOptions;
        MadeGuest made;
        try
        {
            // Taken before anything is awaited, so a second launch() of the same name is refused however long this one takes.
            checkedOptions = CheckOptions(options);
            made = Reserve(checkedOptions.Options.Name);
        }
        catch (Exception cause) when (cause is E2EException)
        {
            return Task.FromException<Context>(cause);
        }

        // The seat is reserved before anything is awaited too, so what opens is this test's however long it takes.
        // One seat for the host and its session: the context is both, and its close ends both.
        var guest = new OwnedGuest(_hosting.Guests, made);
        return guest.Opening(OpenGuardedAsync(made, guest, checkedOptions.Options, checkedOptions.Destination));
    }

    /// <summary>
    /// Takes <paramref name="name"/> for the rest of the test, with the key its files are named after: the name, told apart from a Windows device name
    /// (<c>~CON</c>) and from a name without its trailing dot (<c>a.~</c>). <c>~</c> is in no name, so no key is another's.
    /// </summary>
    private MadeGuest Reserve(string name)
    {
        lock (_gate)
        {
            if (!_names.Add(name.ToLowerInvariant()))
            {
                throw new TestException(
                    "INVALID_ARGUMENT",
                    $"launch() already used the name \"{name}\" in this test: use a unique name even after CloseAsync()"
                );
            }

            var stem = WindowsDeviceStem().IsMatch(name) ? "~" + name : name;
            return new MadeGuest(name, stem.EndsWith('.') ? stem + "~" : stem);
        }
    }

    [GeneratedRegex(
        @"^(?:default|video)\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 2000
    )]
    private static partial Regex ReservedNames();

    [GeneratedRegex(
        @"^(?:con|prn|aux|nul|com[0-9]|lpt[0-9])(?:\.|\z)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 2000
    )]
    private static partial Regex WindowsDeviceStem();

    /// <summary>What <c>launch()</c> checked; <c>Options</c> holds the snapshot of the overrides, not the caller's object.</summary>
    private sealed record CheckedContext(SessionTargetRuntime? Destination, TestLaunchOptions Options);

    private async Task<Context> OpenGuardedAsync(
        MadeGuest made,
        OwnedGuest guest,
        TestLaunchOptions options,
        SessionTargetRuntime? destination
    )
    {
        try
        {
            return await OpenAsync(made, guest, options, destination).ConfigureAwait(false);
        }
        catch (Exception cause)
        {
            // The engine may have recorded under the name of a context whose session opened, so it stays taken. Nothing was recorded under any other's,
            // so a retry takes it again (upstream's `if (!sessionOpened) names.delete(lower)`).
            if (!guest.SessionOpened)
            {
                lock (_gate)
                {
                    _names.Remove(made.Name.ToLowerInvariant());
                }
            }

            guest.Failed(cause);
            throw;
        }
    }

    private CheckedContext CheckOptions(TestLaunchOptions? options)
    {
        if (options is null)
        {
            throw new TestException("INVALID_ARGUMENT", "launch() takes an options object with a name");
        }

        var name = ContextOptionChecks.CheckContextName(options.Name);
        if (!string.Equals(Secrecy.Redact(name), name, StringComparison.Ordinal))
        {
            throw new TestException("INVALID_ARGUMENT", "launch() name must not contain a secret");
        }

        if (ReservedNames().IsMatch(name))
        {
            throw new TestException("INVALID_ARGUMENT", $"launch() cannot use the reserved name \"{name}\"");
        }

        // Upstream's contextState: a storage that is not a Blob cannot be held by this typed record, and its signal check is
        // ContextOptionChecks.CheckSignal; an already-cancelled signal is refused before a name is taken, a session is read,
        // or an engine starts.
        ContextOptionChecks.CheckSignal("launch()", options.Signal);
        if (options.Signal is { IsCancellationRequested: true })
        {
            throw new InfrastructureException("CANCELLED", "launch() was cancelled before it started");
        }

        var overrides = ContextOptionChecks.CheckOverrides("launch()", options.Overrides);

        var ownTarget = _environment.TargetName;
        SessionTargetRuntime? destination = null;
        if (options.Target is { } requested && !string.Equals(requested, ownTarget, StringComparison.Ordinal))
        {
            destination = _hosting.Target?.Invoke(requested)
                ?? throw new ConfigurationException(
                    "UNKNOWN_TARGET",
                    $"launch() needs a configured target name, got {LocatorExpect.Quote(requested)}"
                );
            if (destination.UnstartedService is { } unstarted)
            {
                throw new ConfigurationException(
                    "UNSUPPORTED_CAPABILITY",
                    $"launch() cannot open target \"{destination.Target.Name}\": it needs service \"{unstarted}\", which this run didn't start. Add the service to the needs of target \"{ownTarget}\", or drop autoStart: false from the service"
                );
            }
        }

        if (options.Session is { } session)
        {
            if (options.Storage is not null)
            {
                throw new TestException("INVALID_ARGUMENT", "launch() takes either storage or session, never both");
            }

            if (session.Length == 0)
            {
                throw new TestException(
                    "INVALID_ARGUMENT",
                    "launch() session must be the name of a session a setup test saves"
                );
            }

            if (destination is not null)
            {
                throw new ConfigurationException(
                    "UNSUPPORTED_CAPABILITY",
                    $"launch() cannot restore session \"{session}\" on \"{destination.Target.Name}\": setup sessions run on the test's own target"
                );
            }

            if (!_hosting.Sessions.Contains(session))
            {
                throw new ConfigurationException(
                    "INVALID_CONFIG",
                    TextRules.WithHint(
                        $"launch({{ name: \"{name}\", session: \"{session}\" }}) starts from a session the test does not list, so the setup test that saves it may not have run",
                        $"add [E2ESessions(\"{session}\")] to the test"
                    )
                );
            }
        }

        return new CheckedContext(destination, options with { Overrides = overrides });
    }

    private async Task<Context> OpenAsync(
        MadeGuest made,
        OwnedGuest guest,
        TestLaunchOptions options,
        SessionTargetRuntime? destination
    )
    {
        // The app's processes run for the test's own target already; this host only drives the app, so it has no command to start.
        var (opened, _) = await HostLifecycle
            .OpenWithOutputAsync(null, "e2e-context-", HostLifecycle.WarnToProcess, output =>
                OpenSessionAsync(made, output, options, guest, destination)
            )
            .ConfigureAwait(false);
        return opened;
    }

    /// <summary>Opens the context's one session on a handle of its own, and hands both to the attempt. Closes them itself when it fails.</summary>
    private async Task<Context> OpenSessionAsync(
        MadeGuest made,
        HostOutput output,
        TestLaunchOptions options,
        OwnedGuest guest,
        SessionTargetRuntime? destination
    )
    {
        var name = made.Name;
        var environment = _environment;
        if (destination is not null)
        {
            var dest = destination.Target;
            environment = _environment with
            {
                Engine = destination.Engine,
                EngineHandle = destination.Handle,
                Definition = destination.Definition,
                TargetName = dest.Name,
                BaseUrl = dest.App.Url,
                Permissions = dest.App.Permissions,
                AllPermissions = dest.App.AllPermissions,
                BasicAuth = dest.App.BasicAuth,
                BundleId = dest.App.BundleId,
                AppPath = dest.App.AppPath,
                LinkBase = dest.App.LinkBase,
                LaunchArguments = dest.App.LaunchArguments,
                LaunchArgumentValues = LaunchArgumentsJson.WithoutNulls(dest.App.LaunchArgumentValues),
                HookApp = destination.HookApp,
                AppIdentity = destination.AppIdentity,
                TargetAppIdentity = destination.TargetAppIdentity,
                // The context's replay cache reads the engine's replay profile once its session is open (TestLaunchHosting.Cache), not here.
                ReplayAppIdentity = null,
                // The destination's own services, never the test's: its agent tools and context.Services read these.
                Services = destination.Services,
            };
        }

        var targetName = string.IsNullOrWhiteSpace(environment.TargetName)
            ? environment.EnginePlatform
            : environment.TargetName;
        EngineHandle? sibling = null;
        Engine<object>? siblingDefinition = null;
        StandaloneHost? host = null;
        StandaloneAttempt? attempt = null;
        Task<List<Exception>>? finishing = null;
        // Upstream's onCleanup: what closing a failed opening found is the attempt's only while it still waits for that opening.
        void OnCleanup(Exception error)
        {
            if (!guest.Pending)
            {
                return;
            }

            // Redacted now, while the context's secrets are still shared: the report is written after they are withdrawn.
            var redacted = Secrecy.Redact(error.Message);
            _hosting.OnLaunchCleanup?.Invoke(
                string.Equals(redacted, error.Message, StringComparison.Ordinal)
                    ? error
                    : new EngineException(
                        error is E2EException coded ? coded.Code : EngineErrorCodes.EngineFailure,
                        redacted
                    )
                    {
                        Mapped = true,
                    }
            );
        }

        var notice = _hosting.Notice is { } hosted
            ? new Action<string>(message => hosted(Secrecy.Redact($"context \"{name}\": {message}")))
            : null;
        CancellationTokenSource? linked = null;
        var released = false;
        var held = new List<Action>();
        // The context is a host of the test's target while it lives: what it learns is redacted from the sessions beside it, the test's own among them.
        var withdrawShare = Secrecy.ShareLaunchSecrets([]);
        // What the context came to know stays shared until the test ends: it may close the context and go on reading screens that show it.
        void Release()
        {
            Action[] each;
            lock (held)
            {
                released = true;
                each = [.. held];
                held.Clear();
            }

            try
            {
                foreach (var release in each)
                {
                    release();
                }
            }
            finally
            {
                withdrawShare();
            }
        }

        // A secret the context comes to know after the attempt released its others is withdrawn at once, not leaked into later tests.
        void Hold(Action release)
        {
            bool now;
            lock (held)
            {
                now = released;
                if (!now)
                {
                    held.Add(release);
                }
            }

            if (now)
            {
                release();
            }
        }

        async Task Close() =>
            HostLifecycle.ThrowClosingErrors(
                await Finish().ConfigureAwait(false),
                $"closing context \"{name}\"",
                $"context \"{name}\": "
            );

        Task<List<Exception>> Finish()
        {
            return finishing ??= FinishOnceAsync();

            async Task<List<Exception>> FinishOnceAsync()
            {
                try
                {
                    var opened = attempt;
                    return host is null
                        ? await CloseOutputAsync(output).ConfigureAwait(false)
                        : await HostLifecycle
                            .CloseHostAsync(
                                async () =>
                                    opened is null
                                        ? []
                                        : await HostLifecycle
                                            .CloseGuestSessionAsync(opened, guest)
                                            .ConfigureAwait(false),
                                host,
                                output
                            )
                            .ConfigureAwait(false);
                }
                finally
                {
                    linked?.Dispose();
                }
            }
        }

        try
        {
            // The caller's signal cancels the opening and every operation on the context, beside the seat's own (upstream's
            // AbortSignal.any); the linked source lives until Close disposes it.
            linked = options.Signal is { } signal
                ? CancellationTokenSource.CreateLinkedTokenSource(guest.Signal, signal)
                : null;
            var openingSignal = linked?.Token ?? guest.Signal;
            var state = options.Storage is { } storage
                ? StorageBlob.RestoredStorage(
                    "launch()",
                    storage,
                    Sessions.StorageIdentity(
                        new SessionIdentity(
                            targetName,
                            environment.EngineName,
                            environment.EngineVersion,
                            environment.EnginePlatform,
                            environment.AppIdentity ?? ""
                        )
                    ),
                    targetName
                )
                : null;
            // Made inside the try, so a factory that throws still frees the name and the output directory.
            // Upstream reads the engine's `sibling` for a second isolated host: the legacy handle declares it on its spec, and a v2 engine record on
            // itself (`Engine<TWorkerData>.Sibling`).
            if (environment.Definition is { } definition)
            {
                siblingDefinition = definition.Sibling?.Invoke();
            }
            else
            {
                sibling = environment.EngineHandle?.Sibling?.Invoke();
            }

            // An engine that serves one attempt per handle (or per worker) makes the context's engine itself (upstream's `sibling`), with a worker of
            // its own; any other opens a second handle on the test's own worker.
            var own = sibling is not null || siblingDefinition is not null;
            host = await Standalone
                .OpenWorkerAsync(
                    new StandaloneHostOptions
                    {
                        Engine = own ? null : environment.Engine,
                        EngineHandle = own ? sibling : environment.EngineHandle,
                        Definition = own ? siblingDefinition : environment.Definition,
                        App = own || destination is not null ? environment.HookApp : null,
                        BorrowsWorker = own || destination is not null ? null : _hosting.Worker,
                        TargetName = targetName,
                        ProjectRoot = environment.ProjectRoot ?? Directory.GetCurrentDirectory(),
                        Env = destination is not null ? _hosting.RunEnvironment ?? _hosting.Env : _hosting.Env,
                        CleanupTimeout = environment.CleanupTimeout,
                        LaunchTimeout = environment.LaunchTimeout,
                        Headed = environment.Headed,
                        Overrides = options.Overrides,
                        CancellationToken = openingSignal,
                        ReserveHost = _hosting.ReserveHost,
                        Notice = notice is null ? null : (_, message) => notice(message),
                        OnStartupCleanup = OnCleanup,
                    }
                )
                .ConfigureAwait(false);
            attempt = await host.OpenAttemptAsync(
                    SessionOptions(
                        environment,
                        made,
                        output,
                        options.Session,
                        state,
                        guest,
                        () => Close(),
                        () => attempt,
                        sibling,
                        siblingDefinition,
                        Hold,
                        options.Overrides,
                        notice
                    ),
                    openingSignal,
                    hosted: true
                )
                .ConfigureAwait(false);
            var opened = attempt;
            // After the session opened, as upstream's `createCache`: a replay profile that fails leaves the context's name taken and its video kept.
            opened.Session.CreateCache(() => _hosting.Cache(name, guest.Placed, destination, options.Overrides));
            if (_failOnAppError() && !opened.Session.TargetSession.ReportsErrors)
            {
                throw AppErrors.ContextReportsNoErrors(name, targetName, environment.EngineName);
            }

            if (!guest.Attach(new GuestSession(environment.ProjectRoot ?? "", opened, Close, Release)))
            {
                throw new EngineException(
                    EngineErrorCodes.Cancelled,
                    $"the test that made context \"{name}\" ended before it was open"
                )
                {
                    Mapped = true,
                };
            }

            return opened.Session.Context.Context!;
        }
        catch
        {
            try
            {
                // The opening's own failure is the one the caller meets; what closing after it found is the attempt's.
                foreach (var error in await Finish().ConfigureAwait(false))
                {
                    OnCleanup(error);
                }
            }
#pragma warning disable CA1031 // The opening's own failure is the one the caller meets, not the close after it.
            catch (Exception closeFailure)
#pragma warning restore CA1031
            {
                OnCleanup(closeFailure);
            }
            finally
            {
                // The attempt never took the context, so nothing will release it at the test's end.
                if (!guest.Attached)
                {
                    Release();
                }
            }

            throw;
        }
    }

    private static async Task<List<Exception>> CloseOutputAsync(HostOutput output)
    {
        await output.RemoveAsync().ConfigureAwait(false);
        return [];
    }

    private E2ESessionOptions SessionOptions(
        E2ESessionOptions baseEnvironment,
        MadeGuest made,
        HostOutput output,
        string? session,
        SavedSession? state,
        OwnedGuest guest,
        Func<Task> close,
        Func<StandaloneAttempt?> attempt,
        EngineHandle? sibling,
        Engine<object>? siblingDefinition,
        Action<Action> holdSecrets,
        object? overrides,
        Action<string>? notice
    )
    {
        var (name, key) = (made.Name, made.Key);
        return baseEnvironment with
        {
            // A sibling engine (a handle or a v2 engine record) makes the context's own engine: the attempt starts on it, beside the test's own.
            Engine = sibling is null && siblingDefinition is null ? baseEnvironment.Engine : null,
            EngineHandle = sibling ?? baseEnvironment.EngineHandle,
            Definition = siblingDefinition ?? baseEnvironment.Definition,
            // Only what the test's record lists goes to the artifact store: the copies the attempt takes of the context's video and screenshots.
            ResultsDirectory = output.Dir,
            ArtifactStore = null,
            ArtifactSegments = _ => ["context", key],
            // A context starts from a saved session, from a storage Blob restored as its state, or from nothing: the test's own
            // restore and staging are its own.
            Sessions = baseEnvironment.Sessions is { } own
                ? own with
                {
                    Restore = state is null ? session : null,
                    Staging = null,
                }
                : null,
            State = state,
            Shared = null,
            OffersGuests = false,
            // The context is no test's: it does not fail on the app's uncaught errors itself, and the test checked its handle before attaching it.
            FailOnAppError = false,
            FailOnAppErrorFromTest = false,
            Overrides = overrides,
            HoldSecrets = holdSecrets,
            LaunchesSerialGroup = false,
            EmitRunEvents = false,
            OnProgress = null,
            OnEvent = null,
            OnNotice = notice,
            OnLaunchNotice = null,
            HostId = null,
            RerunDir = null,
            Trace = new ResolvedRecording(RecordingMode.Off, RecordingSource.Default),
            Video = new ResolvedRecording(RecordingMode.Off, RecordingSource.Default),
            // The context's agent steps replay and record through the cache the test gives it once the session is open (E2ESession.CreateCache).
            Cache = null,
            CacheEnabled = false,
            CacheMode = CacheMode.Off,
            AgentCache = null,
            OnSessionOpen = guest.OnSessionOpen,
            SoftFailures = _hosting.Soft,
            // No session deadline of its own: the test's ends it, through the seat's signal.
            TestTimeout = Timeout.InfiniteTimeSpan,
            // A check that passed here confirms what the test's other contexts did before it, as one of the test's own does.
            Report = guest,
            Mirror = (progress, record) =>
            {
                guest.Mirror(progress, record);
                if (progress.Phase == StepProgressPhase.End && attempt() is { } opened)
                {
                    guest.Verified(opened.Session.Recorder.LastVerifiedStepIndex);
                }
            },
            OnScreenshot = guest.Screenshot,
            OnRecording = guest.Recording,
            OnRecordingLink = guest.RecordingLink,
            OnDownload = guest.Download,
            VideoRecording = guest.RecordsVideo ? new VideoRecording(Keep.Always, VideoPolicy.BestEffort) : null,
            CancelsOnClose = new CancelsOnClose(
                () =>
                    new EngineException(EngineErrorCodes.Cancelled, $"context \"{name}\" is closed") { Mapped = true },
                call => new EngineException(
                    EngineErrorCodes.Cancelled,
                    $"context \"{name}\" closed while {call} was running"
                )
            ),
            ContextOwner = new ContextOwner(name, key, close),
        };
    }

    // What the attempt a test runs in takes charge of: closing the context's session and cutting what it left running. Upstream's GuestSession.
    private sealed class GuestSession(string root, StandaloneAttempt attempt, Func<Task> close, Action release)
        : IGuestSession
    {
        public string Root { get; } = root;

        public AppLogStore AppLogs => attempt.Session.Recorder.AppLogs;

        public bool Busy() => attempt.Session.Recorder.Busy;

        public Exception? AbandonRunning() => attempt.Session.Recorder.AbandonRunning();

        public Task CloseAsync() => close();

        public void Release() => release();
    }

    /// <summary>
    /// A context's part in the test that made it: the seat it holds in the attempt, and where its steps and files go once the test takes it. Upstream's
    /// <c>OwnedGuest</c> and <c>ownedGuest</c> (<c>run/test-launch.ts</c>).
    /// </summary>
    private sealed class OwnedGuest : IClosingHandoff, IStepReport
    {
        private readonly IAttemptGuests _opener;
        private readonly IGuestSeat<IGuestSession, IGuestSteps> _seat;
        private readonly PendingScreenshots _screenshots = new();
        private readonly MadeGuest _made;
        private IGuestSteps? _steps;
        private int _sessionOpened;

        public OwnedGuest(IAttemptGuests opener, MadeGuest made)
        {
            _opener = opener;
            _made = made;
            _seat = opener.Session(made);
        }

        /// <summary>Whether the test took the open session (<see cref="Attach"/>).</summary>
        public bool Attached => Volatile.Read(ref _steps) is not null;

        /// <summary>Whether the context's engine session opened (<see cref="OnSessionOpen"/>).</summary>
        public bool SessionOpened => Volatile.Read(ref _sessionOpened) != 0;

        /// <summary>Upstream's <c>onSessionOpen</c>.</summary>
        public void OnSessionOpen() => Volatile.Write(ref _sessionOpened, 1);

        /// <summary>Whether the context records a video for the test.</summary>
        public bool RecordsVideo => _opener.Video;

        /// <summary>Cancelled when the test gives the context up while it opens.</summary>
        public CancellationToken Signal => _seat.Signal;

        /// <summary>
        /// Hands the opening to the attempt to wait out (<c>GuestSeat.wait</c>), and returns the caller's task of it: a fork, so the attempt's wait marks
        /// the opening handled and the caller's task rejects as one nobody handled when the caller never awaits it.
        /// </summary>
        public Task<T> Opening<T>(Task<T> work)
        {
            var fork = OpeningAsync(work);
            _seat.Wait(fork);
            return fork;
        }

        // The caller's fork of the opening: its rejection is the caller's to meet, so the attempt remembers it in case nobody does. An opening the
        // attempt cancelled was given up on already (Failed), and is not remembered.
        private async Task<T> OpeningAsync<T>(Task<T> work)
        {
            try
            {
                return await work.ConfigureAwait(false);
            }
            catch (Exception cause)
            {
                if (!_seat.Signal.IsCancellationRequested)
                {
#pragma warning disable CA1031 // The opening's rejection is remembered whole, whatever it is.
                    _opener.OpeningFailed(cause);
#pragma warning restore CA1031
                }

                throw;
            }
        }

        /// <summary>Takes the error the opening failed with: told already when the test gave the context up, else the caller's to meet, and the test's seat is given back.</summary>
        public void Failed(Exception error)
        {
            if (_seat.Signal.IsCancellationRequested)
            {
                _opener.GaveUp(error);
            }
            else
            {
                // The caller meets this rejection, so nothing of the opening is left running in the test.
                _seat.Release();
            }
        }

        /// <summary>Upstream's <c>guest.pending()</c>.</summary>
        public bool Pending => _seat.Pending;

        public int Opened => Volatile.Read(ref _steps)?.Opened ?? 0;

        public int CompletedAgentSteps => Volatile.Read(ref _steps)?.CompletedAgentSteps ?? 0;

        public int CompleteAgentStep() => Volatile.Read(ref _steps)?.CompleteAgentStep() ?? 0;

        public void Mirror(StepProgress progress, StepRecord record) =>
            Volatile.Read(ref _steps)?.Progress(progress, record);

        /// <summary>Hands over the open session. False when the test gave the context up meanwhile: it is the caller's to close.</summary>
        public bool Attach(IGuestSession session)
        {
            var steps = _seat.Take(session);
            Volatile.Write(ref _steps, steps);
            return steps is not null;
        }

        public void Screenshot(SessionScreenshot capture) =>
            _screenshots.Track(Volatile.Read(ref _steps)?.ScreenshotAsync(capture));

        public void Recording(SessionRecording capture) =>
            _screenshots.Track(Volatile.Read(ref _steps)?.RecordingAsync(capture));

        public void RecordingLink(SessionRecordingLink link) =>
            _screenshots.Track(Volatile.Read(ref _steps)?.RecordingLinkAsync(link));

        public void Download(SessionDownload capture) =>
            _screenshots.Track(Volatile.Read(ref _steps)?.DownloadAsync(capture));

        /// <summary>See <see cref="IGuestSteps.Verified"/>. Nothing before the session is attached.</summary>
        public void Verified(int index) => Volatile.Read(ref _steps)?.Verified(index);

        /// <summary>See <see cref="IGuestSteps.Placed"/>. Null before the session is attached.</summary>
        public int? Placed(int index) => Volatile.Read(ref _steps)?.Placed(index);

        public Task SettleScreenshotsAsync() => _screenshots.SettleAsync();

        public async Task VideosAsync(IReadOnlyList<SessionVideo> recordings)
        {
            foreach (var recording in recordings)
            {
                // A context that failed after its session opened has no steps: its video goes to the attempt all the same (upstream's `report.output`).
                await (
                    Volatile.Read(ref _steps) is { } steps
                        ? steps.VideoAsync(recording)
                        : _opener.VideoAsync(_made, recording)
                ).ConfigureAwait(false);
            }
        }
    }

    // The screenshot, recording and download handoffs in flight, which closing the context waits for.
    private sealed class PendingScreenshots
    {
        private readonly Lock _gate = new();
        private readonly HashSet<Task> _pending = [];

        public void Track(Task? work)
        {
            if (work is null)
            {
                return;
            }

            lock (_gate)
            {
                _pending.Add(work);
            }

            _ = work.ContinueWith(
                finished =>
                {
                    lock (_gate)
                    {
                        _pending.Remove(finished);
                    }
                },
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default
            );
        }

        public async Task SettleAsync()
        {
            while (true)
            {
                Task[] pending;
                lock (_gate)
                {
                    pending = [.. _pending];
                }

                if (pending.Length == 0)
                {
                    return;
                }

                await Task.WhenAll(pending).ConfigureAwait(false);
            }
        }
    }
}
