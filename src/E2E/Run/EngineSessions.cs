// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using E2E.Engine;
using E2E.Internal;

namespace E2E;

/// <summary>
/// What a worker's engine sessions need: the engine, its target, and the worker's place in the run. Upstream's <c>EngineSessionsOptions</c>
/// (<c>run/engine-sessions.ts</c>). The port has no resolved config or target, so the budgets and the target's name come as values, and
/// <see cref="Start"/> is the app and environment the port's engines take on the attempt's start (upstream hands them to <c>init</c>).
/// </summary>
internal sealed record EngineSessionsOptions
{
    /// <summary>The target's engine. Upstream's <c>target.engine</c>.</summary>
    public IEngine? Engine { get; init; }

    /// <summary>
    /// The target's engine when it is an <see cref="EngineHandle"/> (served over the protocol, as <c>ProtocolClient.ProtocolEngine</c> does). Set
    /// this or <see cref="Engine"/>. Upstream's <c>target.engine</c>, which is always a handle.
    /// </summary>
    public EngineHandle? Handle { get; init; }

    /// <summary>The target's name. Upstream's <c>target.name</c>.</summary>
    public required string TargetName { get; init; }

    /// <summary>The id of the run. Upstream's <c>runId</c>.</summary>
    public required string RunId { get; init; }

    /// <summary>The budget of the engine's start and of restoring a session. Upstream's <c>config.launchTimeout</c>.</summary>
    public TimeSpan LaunchTimeout { get; init; } = Timeout.InfiniteTimeSpan;

    /// <summary>The budget of every cleanup call. Upstream's <c>config.cleanupTimeout</c>.</summary>
    public TimeSpan CleanupTimeout { get; init; } = Timeout.InfiniteTimeSpan;

    /// <summary>
    /// .NET-only (#2341): the target's app, the project root, the worker's environment and whether it shows its surface, as
    /// <see cref="IEngine.StartAsync"/> takes them. Upstream's engines read them from <c>engineAppInfo(target.app)</c> and <c>init</c>.
    /// </summary>
    public required EngineStartOptions Start { get; init; }
}

/// <summary>
/// What one attempt's session opens with: the saved session to restore, and what the attempt captures: the video it records, and whether it
/// keeps a trace, which decides whether screens are taken at all. Upstream's <c>SessionPlan</c> (<c>run/engine-sessions.ts</c>), whose
/// <c>session</c> is a name in the run's store or a state a session holds, and whose <c>recordings</c> are <see cref="Video"/> and <see cref="Traced"/>.
/// </summary>
internal sealed record SessionPlan
{
    /// <summary>The name of a saved session in <see cref="Store"/>. Upstream's <c>session</c> as a string.</summary>
    public string? Session { get; init; }

    /// <summary>A state a session holds, handed back to a launch. Upstream's <c>session</c> as a <c>RestoredState</c>.</summary>
    public SavedSession? State { get; init; }

    /// <summary>The run's store, which <see cref="Session"/> names a session of. Upstream's <c>options.sessionStore</c>.</summary>
    public SessionStore? Store { get; init; }

    /// <summary>The identity a stored session is bound to. Upstream's <c>sessionIdentity</c>.</summary>
    public SessionIdentity? Identity { get; init; }

    /// <summary>The video the attempt records, or null for none. Upstream's <c>recordings.video</c>.</summary>
    public VideoRecording? Video { get; init; }

    /// <summary>Whether the attempt keeps a trace. Upstream's <c>recordings.trace !== undefined</c>.</summary>
    public bool Traced { get; init; }
}

/// <summary>What closing an attempt's session needs besides its verdict: the video it started. Upstream's <c>SessionClose</c>.</summary>
internal sealed record SessionClose(string AttemptId, ExecuteVideo? Video);

/// <summary>The slice of an attempt's record a session close reads and writes. Upstream's <c>ClosingRecord</c>.</summary>
internal sealed class ClosingRecord
{
    /// <summary>The verdict the caller has already reached.</summary>
    public required AttemptStatus Status { get; init; }

    /// <summary>Whether a cleanup the close ran failed.</summary>
    public bool CleanupFailed { get; set; }
}

/// <summary>
/// .NET-only (#2341): where the engine and the attempt report what they learn while the engine starts, before the attempt's scope exists.
/// Upstream's <c>launchSession</c> pushes to the session's own <c>appLog</c>, <c>screens</c>, <c>environment</c> and secrets ledger.
/// </summary>
internal sealed record EngineAttemptSinks
{
    public required Action<AppLogEntry> AppLog { get; init; }

    public required Action<string> Navigation { get; init; }

    public required Action<IReadOnlyDictionary<string, string>> Environment { get; init; }

    /// <summary>Takes the screen an action left for the attempt's trace; used when the plan is traced.</summary>
    public Action<Observation>? Screen { get; init; }

    /// <summary>The secret values the engine registers while it starts, with the ones a restored session learned.</summary>
    public required List<(string Name, string Value)> Ledger { get; init; }
}

/// <summary>
/// What <see cref="EngineSessions.LaunchSessionAsync"/> opens. <see cref="Target"/> is upstream's <c>TargetSession</c>; <see cref="Starter"/> and
/// <see cref="Engine"/> are .NET-only (#2341): the handle whose <c>StartAttempt</c>, <c>SettleAttempt</c> and <c>EndAttempt</c> own the attempt (the
/// target's handle is bound to the started session, which declares its own pointer actions and keyboard dismissal), and the engine session the
/// port's harness still drives beside the target.
/// </summary>
internal sealed record LaunchedSession(
    EngineHandle Starter,
    ITargetSession Target,
    IEngineSession? Engine,
    EngineHandle Handle,
    SessionRecordings Recordings,
    ExecuteVideo? Video
);

/// <summary>
/// The engine side of one worker: the engine's init and dispose, and each attempt's session from launch to close. Upstream's <c>EngineSessions</c>
/// (<c>run/engine-sessions.ts</c>). The harness's runner and the <c>launch()</c> host drive it directly. The engine's <c>init</c> and <c>dispose</c> belong
/// to <see cref="IEngine"/> in the port (<c>PreparedEngines</c>, <c>WebEngine</c>), so <c>initEngineOnce</c> and <c>dispose</c> have no body here yet
/// (#2341).
/// </summary>
internal sealed class EngineSessions
{
    private readonly EngineSessionsOptions _options;

    public EngineSessions(EngineSessionsOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options;
    }

    /// <summary>The target's name. Upstream's <c>target.name</c>.</summary>
    public string TargetName => _options.TargetName;

    /// <summary>
    /// Starts one attempt on the engine, restores the planned session, and starts the planned video. A launch that fails ends what it opened;
    /// <paramref name="onCleanupFailure"/> hears when that fails too, and the launch's own error is still the one thrown. Upstream's
    /// <c>launchSession</c>.
    /// </summary>
    public async Task<LaunchedSession> LaunchSessionAsync(
        SessionPlan plan,
        string attemptId,
        string artifactsDir,
        EngineAttemptSinks sinks,
        CancellationToken signal,
        Action<Exception>? onCleanupFailure = null
    )
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(sinks);
        var engine = _options.Engine;
        var handle = _options.Handle;
        if ((engine is null) == (handle is null))
        {
            throw new ArgumentException("Set exactly one of Engine and Handle.", nameof(_options));
        }

        // Session restore rides the engine's neutral state capability. Checked before any per-attempt isolation opens, so a misconfigured
        // session never orphans a started attempt.
        var restoring = plan.State is not null || plan.Session is not null;
        var engineName = engine?.Name ?? handle!.Name;
        if (
            restoring
            && ((engine?.Capabilities ?? EngineHandleCapabilities.Of(handle!)) & EngineCapabilities.State) == 0
        )
        {
            throw new ConfigurationException(
                "UNSUPPORTED_CAPABILITY",
                $"target \"{TargetName}\" has no engine state capability for session restore"
            );
        }

        // The engine booted once per worker; the adapter is per attempt, so refs never cross attempts.
        var starter = handle
            ?? EngineHandleAdapter.ToHandle(
                engine!,
                _options.Start,
                raw =>
                    EngineSession.Create(
                        raw,
                        _options.RunId,
                        attemptId,
                        engine!.Name,
                        engine.FullPageScreenshots ? null : EngineSession.FullPageRefusal(TargetName, engine.Name)
                    ),
                plan.Traced ? sinks.Screen : null
            );
        ITargetSession? target = null;
        try
        {
            if (starter.StartAttempt is { } startAttempt)
            {
                await LaunchStep("starting an attempt on engine " + engineName, signal, launchSignal => startAttempt(
                            new EngineAttemptContext
                            {
                                AttemptId = attemptId,
                                ArtifactsDir = artifactsDir,
                                Signal = launchSignal,
                                ResolveSecret = (secret, options) =>
                                    ResolveEngineSecretAsync(secret, options, sinks.Ledger, launchSignal),
                                AppLog = sinks.AppLog,
                                Navigation = sinks.Navigation,
                                Environment = sinks.Environment,
                                // A handle's screens go to the target's route, which exists once the attempt has started; an in-tree engine's go through its own sink.
                                Screen =
                                    plan.Traced && handle is not null
                                        ? snapshot => target?.Screens.Push(snapshot)
                                        : null,
                            }
                        ))
                    .ConfigureAwait(false);
            }

            // A handle starts its own attempt and is the target's engine as it is; an in-tree engine's started session is bound to its handle.
            var started = handle is null
                ? EngineHandleAdapter.StartedSession(starter)
                    ?? throw new EngineException("ENGINE_FAILURE", "the engine declared no session for the attempt.")
                : null;
            var bound = started is null ? starter : EngineHandleAdapter.ToHandle(engine!, started);
            target = EngineSessionFactory.CreateEngineSession(
                new EngineSessionOptions
                {
                    Engine = bound,
                    TargetName = TargetName,
                    Traced = plan.Traced,
                }
            );
            if (restoring)
            {
                var saved = plan.State
                    ?? await Launch("loading the session", signal, launchSignal =>
                            plan.Store!.LoadAsync(plan.Session!, plan.Identity!, launchSignal)
                        )
                        .ConfigureAwait(false);

                // The values the saving session learned come back with its state, so a stored value the app echoes is redacted here too.
                sinks.Ledger.AddRange(saved.Secrets.Where(secret => !sinks.Ledger.Contains(secret)));
                await LaunchStep("restoring the session", signal, launchSignal =>
                        target.RestoreState!(saved.State, Operation(attemptId, launchSignal))
                    )
                    .ConfigureAwait(false);
            }

            // A video the attempt asks for starts here, when the engine has it: an engine without it was either refused before the run
            // or skipped. A required video's failure fails the launch; a default one's is swallowed.
            var recordings = Recordings.SessionRecordings(target, TargetName);
            var video = await ExecuteVideo
                .StartAsync(plan.Video, recordings, artifactsDir, _options.LaunchTimeout, signal)
                .ConfigureAwait(false);
            return new LaunchedSession(starter, target, started, bound, recordings, video);
        }
        catch
        {
            // The attempt's isolation is open, or a timed-out start may still open it: end it within the cleanup budget, or the retry opens a
            // second one.
            try
            {
                await EndAttemptAsync(starter, target, attemptId).ConfigureAwait(false);
            }
#pragma warning disable CA1031 // Reported to the host, which retires itself; the launch's own error is the one thrown.
            catch (Exception cleanupFailure)
#pragma warning restore CA1031
            {
                onCleanupFailure?.Invoke(CleanupError(cleanupFailure));
            }

            throw;
        }
    }

    /// <summary>
    /// Collects a failure the engine holds from a path no step awaited, within the cleanup budget. The error is the test's, thrown as it was so
    /// its code is kept. Upstream's <c>settleAttempt</c>.
    /// </summary>
    public async Task SettleAttemptAsync(LaunchedSession launched, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(launched);
        if (launched.Starter.SettleAttempt is not { } settle)
        {
            return;
        }

        var settling = settle(new EngineCleanupContext(cancellationToken, CleanupBudget()));
        try
        {
            await (
                Bounded(_options.CleanupTimeout)
                    ? settling.WaitAsync(_options.CleanupTimeout, cancellationToken)
                    : settling
            ).ConfigureAwait(false);
        }
        catch (TimeoutException ex) when (!settling.IsCompleted)
        {
            // Only the wait timing out: a TimeoutException a handler threw (a Playwright timeout) is the engine-to-session adapter's ENGINE_FAILURE, not this.
            throw new EngineException("CLEANUP_TIMEOUT", "settling the attempt timed out", ex);
        }
    }

    /// <summary>
    /// Ends one attempt's isolation within the cleanup budget; the session's secrets are its own again from here. A close that outlives the
    /// budget fails with <c>ENVIRONMENT_UNAVAILABLE</c>. Upstream's <c>endAttempt</c>.
    /// </summary>
    public Task EndAttemptAsync(LaunchedSession launched, string attemptId)
    {
        ArgumentNullException.ThrowIfNull(launched);
        return EndAttemptAsync(launched.Starter, launched.Target, attemptId);
    }

    private async Task EndAttemptAsync(EngineHandle starter, ITargetSession? session, string attemptId)
    {
        // The engine's end runs whatever the target's close did, so one throw never leaves the engine running.
        Exception? failure = null;
        try
        {
            if (session is not null)
            {
                await session
                    .CloseAsync(Operation(attemptId, CancellationToken.None, _options.CleanupTimeout))
                    .ConfigureAwait(false);
            }
        }
#pragma warning disable CA1031 // Rethrown once the engine has ended.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            failure = ex;
        }

        try
        {
            if (starter.EndAttempt is { } end)
            {
                await end(new EngineCleanupContext(CancellationToken.None, CleanupBudget())).ConfigureAwait(false);
            }
        }
#pragma warning disable CA1031 // The target's own failure, when there is one, is the first to report.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            failure ??= ex;
        }

        if (failure is null)
        {
            return;
        }

        // The engine's own failure is thrown as it was; a close that outlives the budget is the one the port names.
        if (failure is TimeoutException or EngineException { Code: "CLEANUP_TIMEOUT" })
        {
            throw new EngineException(
                "ENVIRONMENT_UNAVAILABLE",
                "The engine did not shut down within the cleanup timeout ("
                    + Milliseconds(_options.CleanupTimeout)
                    + " ms).",
                failure
            );
        }

        System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(failure);
    }

    /// <summary>
    /// Finalizes the video, then ends the attempt with a fresh cleanup budget. The caller has classified the attempt by now:
    /// <see cref="ClosingRecord.Status"/> decides whether an <c>on-failure</c> recording is kept. A recording the test left running is stopped
    /// and kept first, and a failure in any step is a cleanup failure pushed to <paramref name="secondaryErrors"/>. The video's own failure is
    /// returned. <paramref name="beforeEnd"/> is .NET-only: it settles what the test opened beside its own attempt (upstream does so in
    /// <c>guest-steps</c>), before the engine goes. Upstream's <c>closeSession</c>.
    /// </summary>
    public async Task<Exception?> CloseSessionAsync(
        LaunchedSession launched,
        SessionClose close,
        ClosingRecord record,
        IArtifactSink? artifactSink,
        List<Exception> secondaryErrors,
        Func<Task>? beforeEnd = null
    )
    {
        ArgumentNullException.ThrowIfNull(launched);
        ArgumentNullException.ThrowIfNull(close);
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(secondaryErrors);
        Exception? videoFailure = null;
        await StopRunningRecordingAsync(launched.Recordings, close.AttemptId, record, artifactSink, secondaryErrors)
            .ConfigureAwait(false);
        if (close.Video is { } video)
        {
            try
            {
                await video.StopAsync(record.Status, _options.CleanupTimeout, artifactSink).ConfigureAwait(false);
            }
#pragma warning disable CA1031 // The engine is released first, then this is rethrown.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                videoFailure = ex;
                record.CleanupFailed = true;
                secondaryErrors.Add(
                    ErrorSerializer.TranslateProvisioningError(ex, " while stopping the video", CancellationToken.None)
                );
            }
        }

        if (beforeEnd is not null)
        {
            await beforeEnd().ConfigureAwait(false);
        }

        try
        {
            await EndAttemptAsync(launched, close.AttemptId).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Recorded for the report, then rethrown.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            record.CleanupFailed = true;
            secondaryErrors.Add(CleanupError(ex));
            throw;
        }

        return videoFailure;
    }

    /// <summary>
    /// Stops a recording the test started with <c>app.StartRecordingAsync</c> and left running, within the cleanup budget, and keeps it as the
    /// attempt's artifact. One that cannot be finalized is a cleanup failure. Upstream's <c>stopRunningRecording</c>.
    /// </summary>
    private async Task StopRunningRecordingAsync(
        SessionRecordings recordings,
        string attemptId,
        ClosingRecord record,
        IArtifactSink? artifactSink,
        List<Exception> secondaryErrors
    )
    {
        if (!recordings.SpanRunning || artifactSink is null)
        {
            return;
        }

        try
        {
            using var cleanup = new CancellationTokenSource();
            if (Bounded(_options.CleanupTimeout))
            {
                cleanup.CancelAfter(_options.CleanupTimeout);
            }

            // Like the attempt's video, the recording belongs to the attempt: no step links it.
            await recordings
                .StopSpanAsync(
                    artifactSink,
                    Operation(
                        attemptId,
                        cleanup.Token,
                        Bounded(_options.CleanupTimeout) ? _options.CleanupTimeout : null
                    ),
                    cleanup.Token
                )
                .ConfigureAwait(false);
        }
#pragma warning disable CA1031 // A recording that cannot be finalized is a cleanup failure, and the rest of the teardown goes on.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            record.CleanupFailed = true;
            secondaryErrors.Add(
                ErrorSerializer.TranslateProvisioningError(ex, " while stopping the recording", CancellationToken.None)
            );
        }
    }

    /// <summary>
    /// The plaintext of a secret the target's engine declared, for an option it hands the app (basic-auth credentials). Registered for the
    /// session's redaction with every value the engine derives from it under the same name. Upstream's <c>resolveEngineSecret</c>.
    /// </summary>
    private async Task<string> ResolveEngineSecretAsync(
        Secret? secret,
        ResolveSecretOptions? options,
        List<(string Name, string Value)> ledger,
        CancellationToken cancellationToken
    )
    {
        var engine = _options.Engine;
        var engineName = engine?.Name ?? _options.Handle!.Name;
        IReadOnlyList<Secret> declaredSecrets = engine?.Secrets ?? _options.Handle!.Secrets ?? [];
        if (
            secret is null
            || !declaredSecrets.Any(declared => string.Equals(declared.Name, secret.Name, StringComparison.Ordinal))
        )
        {
            var asked = secret is null ? "a value that is not a Secrets.Get handle" : "\"" + secret.Name + "\"";
            throw new ConfigurationException(
                "SECRET_UNAVAILABLE",
                "engine " + engineName + " asked for secret " + asked + ", which it did not declare in its secrets"
            );
        }

        var plaintext = await Secrecy.ResolveSecretValueAsync(secret, ledger, cancellationToken).ConfigureAwait(false);
        Secrecy.RegisterDerivedSecrets(
            secret.Name,
            await Secrecy.DeriveAsync(options, plaintext).ConfigureAwait(false),
            ledger
        );
        return plaintext;
    }

    /// <summary>
    /// Runs one launch call within the launch budget. The signal handed to <paramref name="run"/> follows <paramref name="parent"/>. A budget that
    /// runs out fails with <c>ENVIRONMENT_UNAVAILABLE</c>, a caller's cancel stays a cancel, and whatever the engine threw outside its contract is
    /// an infrastructure <c>ENGINE_FAILURE</c>. Upstream's <c>lifecycle</c> (<c>LAUNCH_TIMEOUT</c>).
    /// </summary>
    private async Task<T> Launch<T>(string label, CancellationToken parent, Func<CancellationToken, Task<T>> run)
    {
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(parent);
        if (Bounded(_options.LaunchTimeout))
        {
            budget.CancelAfter(_options.LaunchTimeout);
        }

        try
        {
            return await run(budget.Token).ConfigureAwait(false);
        }
        catch (Exception ex)
            when ((ex is OperationCanceledException || ex is EngineException { Code: EngineErrorCodes.Cancelled })
                && budget.IsCancellationRequested
                && !parent.IsCancellationRequested
            )
        {
            throw new EngineException(
                "ENVIRONMENT_UNAVAILABLE",
                "The engine did not finish "
                    + label
                    + " within the launch timeout ("
                    + Milliseconds(_options.LaunchTimeout)
                    + " ms).",
                ex
            );
        }
        catch (Exception cause) when (cause is not (E2EException or OperationCanceledException))
        {
            // Whatever the engine threw outside its contract is an infrastructure ENGINE_FAILURE (upstream's lifecycle, translateEngineError).
            throw ErrorSerializer.TranslateEngineError(cause);
        }
    }

    private Task LaunchStep(string label, CancellationToken parent, Func<CancellationToken, Task> run) =>
        Launch<bool>(label, parent, async token =>
        {
            await run(token).ConfigureAwait(false);
            return true;
        });

    /// <summary>Builds one engine operation context. Upstream's <c>op</c>.</summary>
    private OperationContext Operation(string attemptId, CancellationToken signal, TimeSpan? timeout = null) =>
        OperationContext.Test with
        {
            RunId = _options.RunId,
            AttemptId = attemptId,
            Signal = signal,
            Timeout = timeout is { } bounded && Bounded(bounded) ? bounded : null,
        };

    /// <summary>What a failed <see cref="EndAttemptAsync(LaunchedSession, string)"/> is reported as: the port's own error stays, anything else is an engine failure "while ending the attempt".</summary>
    internal static Exception CleanupError(Exception cause) =>
        cause is EngineException { Code: "ENVIRONMENT_UNAVAILABLE" }
            ? cause
            : ErrorSerializer.TranslateProvisioningError(cause, " while ending the attempt", CancellationToken.None);

    private TimeSpan CleanupBudget() => Bounded(_options.CleanupTimeout) ? _options.CleanupTimeout : Time.Unbounded;

    private static bool Bounded(TimeSpan timeout) => timeout > TimeSpan.Zero && timeout != Timeout.InfiniteTimeSpan;

    private static string Milliseconds(TimeSpan timeout) =>
        timeout.TotalMilliseconds.ToString(CultureInfo.InvariantCulture);
}
