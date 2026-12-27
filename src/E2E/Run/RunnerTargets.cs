// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Engine;
using E2E.Internal;
using E2E.Reports;

namespace E2E;

internal static partial class Runner
{
    /// <summary>
    /// Runs a configuration that declares several targets: each target runs on its own with the tests that target selects
    /// (upstream pairs every test with each target it runs on), and the results of all targets become one report.
    /// </summary>
    private static async Task<RunOutcome> RunMultipleTargetsAsync(
        RunOptions options,
        E2EConfig config,
        CancellationToken cancellationToken
    )
    {
        var outcomes = new List<(TargetConfig Target, InMemoryTargetEngine? Runtime, RunOutcome Outcome)>();
        var failed = options.FailuresBefore;
        // Upstream's `provisionEngines`: every target is prepared with one shared set of engine resources before the first target runs, so a guest
        // runtime on another target sees the ids that target's run-level prepare reserved.
        var prepared = new PreparedEngines();
        var reservations = ReservationsOf(prepared, ScheduledAllocations(options, config));
        var finishCodes = new List<int>();
        var services = new List<IAppProcesses>();
        // One record of failed targets for the whole run: a server two targets share fails both.
        var targetFailures = RunApps.FailuresOf(config);
        targetFailures.Targets = config.Targets;
        // What no target's run saw: a server that exited, or a service that failed, between two of them while a target was still to run.
        var betweenTargets = new System.Collections.Concurrent.ConcurrentQueue<E2EException>();
        var next = 0;
        DateTimeOffset? plannedAt = null;
        // What failed as the run started, and the cleanup failures of that (upstream's `recordFailure`).
        var startErrors = new System.Collections.Concurrent.ConcurrentQueue<(ReportError Error, int ExitCode)>();
        void RecordRunError(Exception failure, string? phase)
        {
            var configured = Redactor.For(config.AllSecrets);
            var error = ReportError.Of(
                ErrorSerializer.Serialize(failure, config.ProjectRoot, text =>
                    Secrecy.RedactError(configured.Redact(text))
                ),
                phase
            );
            RunEvents.Emit(new RunErrorEvent(EventWire.Error(error)));
            startErrors.Enqueue(
                (error, ErrorSerializer.ExitCodeForCategory(ErrorSerializer.Classify(failure).Category))
            );
        }

        using var failureObservation = targetFailures.Observe(failure =>
        {
            if (
                !options.InterruptSignal.IsCancellationRequested
                && config
                    .Targets.Skip(Volatile.Read(ref next))
                    .Any(target => failure.TargetNames.Contains(target.Name) && TargetIsPlanned(options, target))
            )
            {
                betweenTargets.Enqueue(failure.Error);
            }
        });
        try
        {
            // Before any service or prepare, as upstream's runner says them once the run is planned.
            EmitRunNotices(options, config, config.Targets);

            // Upstream's `startup` controller. It lives as long as the run: a prepared engine may keep watching its signal.
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(
                cancellationToken,
                options.InterruptSignal
            );
            using var startup = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
            var startupFailed = await StartRunAsync(
                    options,
                    config,
                    prepared,
                    reservations,
                    services,
                    targetFailures,
                    RecordRunError,
                    startup
                )
                .ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();

            plannedAt = DateTimeOffset.UtcNow;
            if (!options.InterruptSignal.IsCancellationRequested && !startupFailed)
            {
                EmitPlan(options, config.ProjectRoot, config.Targets);
            }

            for (var index = 0; index < config.Targets.Count; index++)
            {
                var target = config.Targets[index];
                var runtime = RuntimeForTarget(options, target);
                var narrowed = NarrowConfig(config.RawConfig, index, target);
                var env = options.Env is null
                    ? null
                    : new Dictionary<string, string?>(options.Env, StringComparer.Ordinal)
                    {
                        ["E2E_TARGET"] = target.Name,
                    };
                var perTarget = options with
                {
                    RawConfig = narrowed,
                    Env = env,
                    ServicesEnv = options.ServiceEnv,
                    Engine = runtime?.Engine ?? (options.TargetEngines is null ? options.Engine : null),
                    EngineHandle = runtime?.Handle ?? (options.TargetEngines is null ? options.EngineHandle : null),
                    EngineDefinition = runtime?.Definition
                        ?? (options.TargetEngines is null ? options.EngineDefinition : null),
                    EngineFixtures = runtime?.Fixtures
                        ?? (options.TargetEngines is null ? options.EngineFixtures : null),
                    AllTargets = config.Targets,
                    TargetScopedResults = true,
                    FailuresBefore = failed,
                    SharedPrepared = prepared,
                    StartupFailed = startupFailed,
                    SharedReservations = reservations,
                };
                Volatile.Write(ref next, index);
                var outcome = await RunAsync(perTarget, cancellationToken).ConfigureAwait(false);
                Volatile.Write(ref next, index + 1);
                failed = outcome.Failures;
                outcomes.Add((target, runtime, outcome));
            }
        }
        finally
        {
            // The services stop after the last target, whose apps have stopped (upstream's `services.stop` in `runner.ts`).
            foreach (var hold in services)
            {
                await hold.StopAsync(
                        failure =>
                        {
                            lock (finishCodes)
                            {
                                finishCodes.Add(
                                    ErrorSerializer.ExitCodeForCategory(ErrorSerializer.Classify(failure).Category)
                                );
                            }
                        },
                        options.ForceSignal
                    )
                    .ConfigureAwait(false);
            }

            RunApps.ForgetFailures(config);
            // The engines the run prepared are finished on every exit path, after the last target: a failure is a cleanup failure of the run.
            await prepared
                .FinishAsync(
                    new FinishScope
                    {
                        RunId = AttemptReport.RunId,
                        Env = options.Env ?? PreparedEngines.ProcessEnvironment(),
                        CleanupTimeout = E2EDefaults.CleanupTimeout,
                        Notice = (target, line) =>
                            E2E.OutputCapture.Error.WriteLine(
                                $"e2e: {target}: {Redactor.For(config.AllSecrets).Redact(line)}"
                            ),
                        OnFailure = failure =>
                        {
                            // The targets finish concurrently.
                            lock (finishCodes)
                            {
                                finishCodes.Add(
                                    ErrorSerializer.ExitCodeForCategory(ErrorSerializer.Classify(failure).Category)
                                );
                            }
                        },
                    }
                )
                .ConfigureAwait(false);
        }

        var models = outcomes.Select(entry => entry.Outcome.Model!).ToList();
        var interrupted = outcomes.Any(entry => entry.Outcome.Status == RunStatus.Interrupted);
        var results = outcomes.SelectMany(entry => entry.Outcome.Model!.Run.Results).ToList();
        var serialGroups = models.SelectMany(model => model.Run.SerialGroups).ToList();
        var runErrors = models.SelectMany(model => model.Run.Errors).ToList();
        var first = models[0];
        var resultsRoot = OutputLayout.Of(config.ResolveOutput(options.Output)).Results;
        foreach (var cause in betweenTargets)
        {
            var configured = Redactor.For(config.AllSecrets);
            var error = ReportError.Of(
                ErrorSerializer.Serialize(cause, config.ProjectRoot, text =>
                    Secrecy.RedactError(configured.Redact(text))
                )
            );
            if (!runErrors.Any(known => known.Code == error.Code && known.Message == error.Message))
            {
                runErrors.Add(error);
                finishCodes.Add(ErrorSerializer.ExitCodeForCategory(ErrorSerializer.Classify(cause).Category));
            }
        }

        foreach (var (error, code) in startErrors)
        {
            runErrors.Add(error);
            finishCodes.Add(code);
        }

        if (
            await ReportFile.WriteAiTraceAsync(resultsRoot, CancellationToken.None).ConfigureAwait(false) is
            { } traceFailure
        )
        {
            runErrors.Add(traceFailure);
            finishCodes.Add(ErrorSerializer.ExitCodeForCategory(traceFailure.Category));
        }

        var (reportPath, reportFailure) = ReportFile.Written(resultsRoot, Redactor.For(config.AllSecrets).Redact);
        if (reportFailure is not null)
        {
            RunEvents.Emit(new RunErrorEvent(EventWire.Error(reportFailure)));
            runErrors.Add(reportFailure);
            finishCodes.Add(ErrorSerializer.ExitCodeForCategory(reportFailure.Category));
        }

        var (reportStatus, exitCode) = ReportStatusOf(results, interrupted);
        var statuses = outcomes.Select(entry => entry.Outcome.Status).ToList();
        if (interrupted || statuses.Contains(RunStatus.Interrupted))
        {
            reportStatus = ReportRunStatus.Interrupted;
        }
        else if (statuses.Contains(RunStatus.Failed) && reportStatus == ReportRunStatus.Passed)
        {
            reportStatus = ReportRunStatus.Failed;
        }
        else if (statuses.Contains(RunStatus.Blocked) && reportStatus == ReportRunStatus.Passed)
        {
            reportStatus = ReportRunStatus.Blocked;
        }

        exitCode = ErrorSerializer.CombineExitCodes([
            .. outcomes.Select(entry => entry.Outcome.ExitCode),
            .. finishCodes,
            exitCode,
        ]);
        if (exitCode is not (0 or 1 or 130))
        {
            reportStatus = ReportRunStatus.Error;
        }

        var runStatus =
            interrupted ? RunStatus.Interrupted
            : outcomes.Any(entry => entry.Outcome.Status == RunStatus.Failed) || finishCodes.Any(code => code != 0)
                ? RunStatus.Failed
            : outcomes.Any(entry => entry.Outcome.Status == RunStatus.Blocked) ? RunStatus.Blocked
            : RunStatus.Passed;

        var engines = new Dictionary<string, ReportEngine>(StringComparer.Ordinal);
        var appIdentities = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var entry in outcomes)
        {
            var reported = entry
                .Outcome.Model!.Run.Targets.FirstOrDefault(target => target.Id == entry.Target.Name)
                ?.Engine;
            engines[entry.Target.Name] = reported ?? EngineDescription(entry.Target, entry.Runtime);
            if (entry.Outcome.Model!.Run.Targets.FirstOrDefault(target => target.Id == entry.Target.Name) is { } ran)
            {
                appIdentities[entry.Target.Name] = ran.AppIdentity;
            }
        }

        var resolved = HostTestFilters.Resolve(config, [], options.Agents, config.Targets[0]);
        var report = BuildReport.Build(
            new BuildReportOptions
            {
                RunId = first.Run.Id,
                ProjectRoot = config.ProjectRoot,
                StartedAt = plannedAt ?? models.Min(model => model.Run.StartedAt ?? DateTimeOffset.UtcNow),
                Config = resolved,
                Status = reportStatus,
                ExitCode = exitCode,
                Results = results,
                SerialGroups = serialGroups,
                Targets = config.Targets,
                Engines = engines,
                AppIdentities = appIdentities,
                RunErrors = runErrors,
                Limits = first.Run.Limits,
                Redact = Redactor.For(config.AllSecrets).Redact,
                Git = first.Run.Git,
                Ci = first.Run.Ci,
            }
        );
        var wire = ReportWire.Document(report, resultsRoot);
        return new RunOutcome(exitCode, runStatus, ReportSerializer.Read(wire))
        {
            Document = wire,
            Model = report,
            Failures = failed,
            ReportPath = reportPath,
        };
    }

    /// <summary>
    /// Starts the services of every target with tests while the engines are prepared, under one <c>startup</c> signal: the first failure of
    /// either cancels the other and is the run's (upstream's <c>runner.ts</c>). Returns whether one failed. The holds on the services join
    /// <paramref name="services"/>, the run's to stop.
    /// </summary>
    [SlopwatchSuppress(
        "SW003",
        "The other start failure or the interrupt cut this one short: neither is the run's error."
    )]
    private static async Task<bool> StartRunAsync(
        RunOptions options,
        E2EConfig config,
        PreparedEngines prepared,
        HostReservations reservations,
        List<IAppProcesses> services,
        TargetFailures targetFailures,
        Action<Exception, string?> recordFailure,
        CancellationTokenSource startup
    )
    {
        var gate = new Lock();
        var failed = false;
        // A failure after the signal fired is not the run's (upstream's `failed`).
        void Failed(Exception failure, string? phase)
        {
            lock (gate)
            {
                if (failed || startup.IsCancellationRequested)
                {
                    return;
                }

                failed = true;
                recordFailure(failure, phase);
            }

            startup.Cancel();
        }

        void CleanupFailed(Exception failure) => recordFailure(failure, "cleanup");

        var planned = config.Targets.Where(target => TargetIsPlanned(options, target)).ToList();
        ServiceValues? started = null;
        async Task StartRunServicesAsync()
        {
            if (planned.Count == 0 || startup.IsCancellationRequested)
            {
                return;
            }

            try
            {
                var (hold, values) = await RunApps
                    .HoldServicesAsync(
                        config,
                        planned,
                        startup.Token,
                        targetFailures.ServiceFailed,
                        options.ForceSignal,
                        options.ServiceEnv,
                        CleanupFailed,
                        failure => Failed(failure, null)
                    )
                    .ConfigureAwait(false);
                services.Add(hold);
                started = values;
            }
            catch (OperationCanceledException) when (startup.IsCancellationRequested)
            {
                // The other start's failure, or the interrupt, cut this one short.
            }
            catch (E2EException failure)
            {
                Failed(failure, null);
            }
        }

        async Task ProvisionRunEnginesAsync()
        {
            try
            {
                await ProvisionedAsync(options, config, prepared, reservations, startup.Token, CleanupFailed)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (startup.IsCancellationRequested)
            {
                // A run interrupted while an engine prepared goes on: each target's run ends as interrupted.
            }
#pragma warning disable CA1031 // Upstream's `recordFailure(cause, 'launch')` takes whatever a prepare throws.
            catch (Exception failure) when (failure is not OperationCanceledException)
#pragma warning restore CA1031
            {
                Failed(failure, "launch");
            }
        }

        var starting = StartRunServicesAsync();
        await Task.WhenAll(starting, ProvisionRunEnginesAsync()).ConfigureAwait(false);
        if (startup.IsCancellationRequested || started is null)
        {
            return failed;
        }

        // Once services and engines are up, the factories are called with each target's view, before any target runs (upstream's
        // `checkAgentTools` in `runner.ts`).
        try
        {
            var agents = config.Agents.ToDictionary(
                pair => pair.Key,
                pair => pair.Value.CreateOptions(),
                StringComparer.Ordinal
            );
            foreach (var pair in options.Agents ?? new Dictionary<string, AgentOptions>())
            {
                agents[pair.Key] = pair.Value;
            }

            foreach (var view in RunApps.ViewsOf(config, planned, started))
            {
                ResolvedAgent.CheckAgentTools(agents, view);
            }
        }
        catch (E2EException failure)
        {
            Failed(failure, null);
        }

        return failed;
    }

    /// <summary>
    /// <see cref="ProvisionEnginesAsync"/> under <paramref name="signal"/>, after the stops an earlier run left in flight (upstream's
    /// <c>provisioning</c> and <c>provisioned</c> in <c>runner.ts</c>). A prepare still running when the signal fires gets
    /// <see cref="E2EConfig.CleanupTimeout"/> to settle: one that does not is a <c>CLEANUP_TIMEOUT</c> for <paramref name="recordFailure"/>,
    /// and what it prepares late is released once it does.
    /// </summary>
    private static async Task ProvisionedAsync(
        RunOptions options,
        E2EConfig config,
        PreparedEngines prepared,
        HostReservations reservations,
        CancellationToken signal,
        Action<Exception> recordFailure
    )
    {
        await Time.WithinCleanupBudget(ManagedProcess.StopsSettled(), signal, config.CleanupTimeout)
            .ConfigureAwait(false);
        var provisioning = ProvisionEnginesAsync(options, config, prepared, reservations, signal);
        await provisioning.WaitAsync(signal).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        // Once the signal fired, how the prepare ends is not the run's failure (upstream's `failed`).
        if (!signal.IsCancellationRequested)
        {
            await provisioning.ConfigureAwait(false);
            return;
        }

        var settled = provisioning.ContinueWith(
            static task => _ = task.Exception,
            CancellationToken.None,
            TaskContinuationOptions.None,
            TaskScheduler.Default
        );
        try
        {
            await settled.WaitAsync(config.CleanupTimeout, CancellationToken.None).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            AbandonedWork.LeaveWorkBehind();
            prepared.AbandonPreparing();
            recordFailure(
                new InfrastructureException(
                    "CLEANUP_TIMEOUT",
                    "an engine was still preparing when the cleanup budget ended"
                )
            );
            var finish = new FinishScope
            {
                RunId = AttemptReport.RunId,
                Env = options.Env ?? PreparedEngines.ProcessEnvironment(),
                CleanupTimeout = config.CleanupTimeout,
                Notice = (target, line) =>
                    E2E.OutputCapture.Error.WriteLine($"e2e: {target}: {Redactor.For(config.AllSecrets).Redact(line)}"),
                OnFailure = recordFailure,
            };
            _ = settled.ContinueWith(
                _ => ManagedProcess.TrackStop(prepared.ReleaseLateAsync(finish)),
                CancellationToken.None,
                TaskContinuationOptions.None,
                TaskScheduler.Default
            );
        }

        signal.ThrowIfCancellationRequested();
    }

    /// <summary>
    /// Prepares the engine of every target before the first target runs, one after another, as upstream's <c>provisionEngines</c> does: what a
    /// target's prepare reserves is what a later target's guest host is told. An in-tree engine, an engine handle, and a declared engine
    /// definition are all prepared here, the hooks told the target's configured app. Partial: the guest metadata and overrides are not ported.
    /// A prepare that fails ends the run, as upstream's does.
    /// </summary>
    private static async Task ProvisionEnginesAsync(
        RunOptions options,
        E2EConfig config,
        PreparedEngines prepared,
        HostReservations reservations,
        CancellationToken signal
    )
    {
        foreach (var target in config.Targets)
        {
            signal.ThrowIfCancellationRequested();
            // The environment the target's worker is started with, so its prepare sees the same one.
            var targetEnv = options.Env is null
                ? PreparedEngines.ProcessEnvironment()
                : new Dictionary<string, string?>(options.Env, StringComparer.Ordinal) { ["E2E_TARGET"] = target.Name };
            var scope = new PrepareScope
            {
                RunId = AttemptReport.RunId,
                ProjectRoot = config.ProjectRoot,
                Env = targetEnv,
                Notice = (name, line, level) => HostRun.PrepareNotice(config.AllSecrets, name, line, level),
                WorkerNotice = (name, line) => HostRun.WorkerNotice(config.AllSecrets, name, line),
                FinishNotice = (name, line) =>
                    E2E.OutputCapture.Error.WriteLine($"e2e: {name}: {Redactor.For(config.AllSecrets).Redact(line)}"),
                ReserveHost = reservations.Reserve,
                Signal = signal,
            };
            // A target no test runs on is not provisioned.
            if (!TargetIsPlanned(options, target))
            {
                continue;
            }

            // The engine the target's fixture runs, chosen as the fixture chooses it: a declared definition, then a handle, then an in-tree engine.
            var runtime = RuntimeForTarget(options, target);
            var definition = target.Engine is { } declaredEngine
                ? EngineDefinitions.Of(declaredEngine)
                : runtime?.Definition;
            var handle = definition is null ? target.EngineHandle ?? runtime?.Handle : null;
            var engine = handle is null && definition is null ? runtime?.Engine : null;
            if (definition is null && handle is null && engine is not IPreparableEngine)
            {
                continue;
            }

            // What the hooks of a definition or handle are told about the app: the target's own, as upstream's `engineApp(target.app)`.
            var app = TargetApps.EngineAppInfoOf(
                TargetApps.ResolveTargetApp(target.Name, target.App, environment: target.Environment)
            );

            // A prepare that fails ends the run, as upstream's `recordFailure(cause, 'launch')` does; the run's finish still releases what it started.
            _ =
                definition is not null
                    ? await prepared
                        .PrepareAsync(definition, target.Name, 1, scope, app, CancellationToken.None, shared: true)
                        .ConfigureAwait(false)
                : handle is not null
                    ? await prepared
                        .PrepareAsync(handle, target.Name, 1, scope, app, CancellationToken.None, shared: true)
                        .ConfigureAwait(false)
                : await prepared
                    .PrepareAsync(engine!, target.Name, 1, scope, CancellationToken.None, shared: true)
                    .ConfigureAwait(false);
            Resources.RefuseNoCapacity(
                definition?.Name ?? handle?.Name ?? engine!.Name,
                target.Name,
                1,
                prepared.AllocationOf(target.Name)?.Limit
            );
        }
    }

    // A run that said it started says it ended, a throw included (upstream's `recordFailure`, then `run-finished`).
    private static async Task<RunOutcome> RunAnnouncedAsync(
        bool announced,
        E2EConfig config,
        Func<Task<RunOutcome>> run
    )
    {
        try
        {
            return Finished(announced, await run().ConfigureAwait(false));
        }
        catch (Exception ex) when (announced)
        {
            var cancelled = ex is OperationCanceledException;
            if (!cancelled)
            {
                RunEvents.Emit(
                    new RunErrorEvent(EventWire.Error(ex, config.ProjectRoot, Redactor.For(config.AllSecrets).Redact))
                );
            }

            RunEvents.Emit(
                new RunFinishedEvent
                {
                    Status = cancelled ? ReportRunStatus.Interrupted : ReportRunStatus.Error,
                    ExitCode = cancelled
                        ? 130
                        : ErrorSerializer.ExitCodeForCategory(ErrorSerializer.Classify(ex).Category),
                }
            );
            throw;
        }
    }

    // Upstream's `run-finished` fact, for a run that said it started.
    private static RunOutcome Finished(bool announced, RunOutcome outcome)
    {
        if (announced)
        {
            RunEvents.Emit(
                new RunFinishedEvent
                {
                    Status = outcome.Model!.Run.Status ?? ReportRunStatus.Error,
                    ExitCode = outcome.ExitCode,
                    ReportPath = outcome.ReportPath,
                }
            );
        }

        return outcome;
    }

    // Upstream's `plan` and `collected` facts, over its `plannedFiles` and `collectedTests`: every test on every target, one a test's
    // `targets` leaves out included, as filtered.
    private static void EmitPlan(RunOptions options, string projectRoot, IReadOnlyList<TargetConfig> targets)
    {
        if (!RunEvents.HasSubscribers)
        {
            return;
        }

        var registered = InMemoryRegistration.Build(options.Tests.Tests).Tests;
        var scheduled = ScheduleSetups(options.Tests.Tests);
        var repeatEach = options.RepeatEach ?? 1;
        var tests = targets
            .SelectMany(target =>
                scheduled.Select(index =>
                {
                    var test = options.Tests.Tests[index];
                    var file = test.File ?? options.Tests.File;
                    var declared = InMemoryRegistration.TargetsOptionOf(test);
                    var offTarget = declared?.Contains(target.Name, StringComparer.Ordinal) == false;
                    var serial = Registry.OutermostSerialGroup(registered[index].Group);
                    return new CollectedTestInfo
                    {
                        TestId = Ids.TestId(file, registered[index].TitlePath),
                        Target = target.Name,
                        File = file,
                        Kind = test.Saves is null ? TestKind.Test : TestKind.Setup,
                        Title = registered[index].Title,
                        TitlePath = registered[index].TitlePath,
                        Source = StepProgressWire.SourceOf(
                            BuildReport.ProjectSource(projectRoot, registered[index].Source, file)
                        ),
                        SerialId = serial is null ? null : "serial::" + Ids.TestId(file, Registry.GroupTitles(serial)),
                        Disposition = offTarget ? Disposition.Filtered : Disposition.Run,
                        Reason = offTarget ? Selector.OffTargetReason("targets", declared!) : null,
                    };
                })
            )
            .ToList();
        static int Repetitions(CollectedTestInfo test, int repeatEach) =>
            test.Disposition == Disposition.Run && test.Kind == TestKind.Test ? repeatEach : 1;
        var files = tests
            .Where(test => test.Disposition != Disposition.Filtered)
            .GroupBy(test => (test.File, test.Target))
            .Select(group =>
                (group.Key.File, group.Key.Target, Tests: group.Sum(test => Repetitions(test, repeatEach)))
            )
            .ToList();
        var total = tests.Sum(test => Repetitions(test, repeatEach));
        RunEvents.Emit(new PlanEvent(total, files));
        RunEvents.Emit(new CollectedEvent(total, files, repeatEach, tests));
    }

    // Upstream's `run` notices: a retry mode that will record nothing, then each target no test runs on.
    private static void EmitRunNotices(RunOptions options, E2EConfig config, IReadOnlyList<TargetConfig> targets)
    {
        var scheduled = ScheduleSetups(options.Tests.Tests).Select(index => options.Tests.Tests[index]).ToList();
        var perTarget = targets
            .Select(target =>
                (
                    Target: target,
                    Tests: scheduled
                        .Where(test =>
                            InMemoryRegistration.TargetsOptionOf(test) is not { } declared
                            || declared.Contains(target.Name, StringComparer.Ordinal)
                        )
                        .ToList()
                )
            )
            .ToList();
        var pairs = perTarget
            .SelectMany(entry =>
                entry.Tests.Select(test =>
                    (
                        test.Trace ?? entry.Target.Trace.Mode,
                        test.Video ?? entry.Target.Video.Mode,
                        // A serial group retries as one, by the config's retries.
                        test.Scopes.Any(scope => scope.Serial)
                            ? config.Retries
                            : test.Retries ?? config.Retries
                    )
                )
            )
            .ToList();
        foreach (
            var message in RecordingNotices
                .Of(pairs)
                .Concat(
                    NoTests.EmptyTargetNotices([
                        .. perTarget.Select(entry =>
                            (entry.Target.Name, entry.Tests.Count(test => test.Saves is null))
                        ),
                    ])
                )
        )
        {
            HostRun.Notice(config.AllSecrets, new RunNotice(new RunNoticeSource(), NoticeLevel.Warning, message));
        }
    }

    // Upstream plans work only for a target some test selects.
    private static bool TargetIsPlanned(RunOptions options, TargetConfig target) =>
        options.Tests.Tests.Any(test =>
            InMemoryRegistration.TargetsOptionOf(test) is not { } declared
            || declared.Contains(target.Name, StringComparer.Ordinal)
        );

    private static (ReportRunStatus Status, int ExitCode) ReportStatusOf(
        IReadOnlyList<ReportResult> results,
        bool interrupted
    )
    {
        var exitCode = ErrorSerializer.CombineExitCodes(
            interrupted ? [.. results.SelectMany(VerdictExitCodesOf), 130] : results.SelectMany(VerdictExitCodesOf)
        );
        return (
            exitCode switch
            {
                0 => ReportRunStatus.Passed,
                1 => ReportRunStatus.Failed,
                130 => ReportRunStatus.Interrupted,
                _ => ReportRunStatus.Error,
            },
            exitCode
        );
    }

    private static IEnumerable<int> VerdictExitCodesOf(ReportResult result)
    {
        switch (result.Status)
        {
            case ResultStatus.Failed or ResultStatus.TimedOut:
                yield return 1;
                foreach (var error in result.Attempts.Select(attempt => attempt.Error).OfType<ReportError>())
                {
                    yield return ErrorSerializer.ExitCodeForCategory(error.Category);
                }

                break;
        }

        foreach (var cleanup in ReportRecords.CleanupErrorsOf(result.Attempts))
        {
            yield return ErrorSerializer.ExitCodeForCategory(cleanup.Category);
        }
    }

    private static InMemoryTargetEngine? RuntimeForTarget(RunOptions options, TargetConfig target)
    {
        if (options.TargetEngines is { } engines && engines.TryGetValue(target.Name, out var found))
        {
            if (new object?[] { found.Engine, found.Handle, found.Definition }.Count(set => set is not null) > 1)
            {
                throw new ArgumentException($"Set only one of Engine, Handle and Definition for target {target.Name}.");
            }

            return found;
        }

        if (options.TargetEngines is not null)
        {
            // A target without a map entry runs on the engine its config declares, or on its platform's engine.
            return null;
        }

        return
            options.Engine is null
            && options.EngineHandle is null
            && options.EngineDefinition is null
            && options.EngineFixtures is null
            ? null
            : new InMemoryTargetEngine(
                options.Engine,
                options.EngineHandle,
                options.EngineFixtures,
                options.EngineDefinition is null ? null : EngineDefinitions.Of(options.EngineDefinition)
            );
    }

    private static string NarrowConfig(JsonElement rawConfig, int index, TargetConfig target)
    {
        var root =
            rawConfig.ValueKind == JsonValueKind.Object
                ? (JsonObject)JsonNode.Parse(rawConfig.GetRawText())!
                : new JsonObject();
        if (root["targets"] is not JsonArray targets || index >= targets.Count)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"the run cannot narrow the config to target \"{target.Name}\""
            );
        }

        var narrowed = (JsonObject)root.DeepClone();
        narrowed["targets"] = new JsonArray(targets[index]?.DeepClone());
        return narrowed.ToJsonString();
    }

    private static ReportEngine EngineDescription(TargetConfig target, InMemoryTargetEngine? runtime)
    {
        if (runtime?.Engine is { } engine)
        {
            return BuildReport.DescribeTarget(engine);
        }

        if (runtime?.Handle is { } handle)
        {
            return BuildReport.DescribeTarget(handle.Name, handle.Version);
        }

        if (runtime?.Definition is { } runtimeDefinition)
        {
            return BuildReport.DescribeTarget(runtimeDefinition.Name, runtimeDefinition.Version);
        }

        if (target.Engine is { } definition)
        {
            return BuildReport.DescribeTarget(definition.Name, definition.Version);
        }

        return target.EngineHandle is { } declared
            ? BuildReport.DescribeTarget(declared.Name, declared.Version)
            : BuildReport.DescribeTarget(null);
    }
}
