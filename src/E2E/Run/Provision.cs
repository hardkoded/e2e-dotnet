// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;

namespace E2E;

/// <summary>
/// What a run does before the first engine session (upstream's <c>run/provision.ts</c>): start the app commands the targets declare. The port has
/// no engine <c>prepare</c> hooks to run beside it.
/// </summary>
internal static class Provision
{
    /// <summary>
    /// Starts every distinct app command the targets declare, in target order, deduplicated across targets (two browsers on one dev server
    /// share one process; upstream's <c>startDeclaredProcesses</c>). <paramref name="pool"/> decides whether each is started for this call or
    /// shared with others that declare it (<see cref="ProcessPools.Unshared"/> when it is null). Nothing more is acquired once
    /// <paramref name="cancellationToken"/> is cancelled; what was acquired is returned for release either way. A start that failed stops the
    /// ones already acquired and throws its own failure.
    /// </summary>
    public static async Task<IAppProcesses> StartDeclaredProcessesAsync(
        IEnumerable<(string Name, ResolvedApp App)> targets,
        string projectRoot,
        Func<ManagedProcessHooks> hooks,
        DebugTrace debug,
        CancellationToken cancellationToken,
        IProcessPool? pool = null
    )
    {
        ArgumentNullException.ThrowIfNull(targets);
        ArgumentNullException.ThrowIfNull(hooks);
        pool ??= ProcessPools.Unshared;
        var processes = new HeldProcesses();

        // A cleanup failure after a failed start is a notice at most: the startup failure is the one reported.
        void OnCleanupFailure(Exception failure) =>
            hooks().Notice?.Invoke("cleanup after a failed start: " + failure.Message);
        try
        {
            foreach (var (label, command, readyUrl, key, targetNames) in DeclaredProcesses.DeclaredCommands(targets))
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    return processes;
                }

                async Task<IAppProcesses> Start(CancellationToken scope, Action exited)
                {
                    var declared = hooks();
                    var reports = new FailureReports(label);
                    var process = new ManagedProcess(
                        label,
                        command,
                        projectRoot,
                        new Readiness(readyUrl),
                        new ManagedProcessHooks
                        {
                            Ci = declared.Ci,
                            Env = declared.Env,
                            Notice = declared.Notice,
                            Starting = declared.Starting,
                            Ready = declared.Ready,
                            // The pool lets go first, so an attempt opened on hearing of the exit starts the command afresh.
                            Exited = exited,
                            UnexpectedExit = cause =>
                            {
                                declared.CommandExited?.Invoke(targetNames, cause);
                                reports.Report(cause);
                            },
                        }
                    );
                    var started = new StartedProcess(process, reports);
                    try
                    {
                        await debug
                            .Time("app.start(" + label + ")", () => process.StartAsync(scope))
                            .ConfigureAwait(false);
                    }
                    catch
                    {
                        await started.StopAsync(OnCleanupFailure).ConfigureAwait(false);
                        throw;
                    }

                    return started;
                }

                processes.Add(
                    await pool.AcquireAsync(projectRoot + "\0command:" + key, Start, cancellationToken)
                        .ConfigureAwait(false)
                );
            }

            return processes;
        }
        catch
        {
            // A process that failed to start must not leave the earlier ones running.
            await processes.StopAsync(OnCleanupFailure).ConfigureAwait(false);
            throw;
        }
    }

    // Everything one call started, released in reverse.
    private sealed class HeldProcesses : IReportingProcesses
    {
        private readonly List<IAppProcesses> _held = [];

        public bool Running => _held.TrueForAll(unit => unit.Running);

        public Task Pending => Task.WhenAll(_held.OfType<IReportingProcesses>().Select(unit => unit.Pending));

        public void Add(IAppProcesses unit) => _held.Add(unit);

        public IDisposable? Observe(Action<E2EException> observer)
        {
            foreach (var unit in _held.OfType<IReportingProcesses>())
            {
                _ = unit.Observe(observer);
            }

            return null;
        }

        public async Task StopAsync(Action<Exception> onFailure, CancellationToken force = default)
        {
            var units = _held.ToArray();
            _held.Clear();
            for (var index = units.Length - 1; index >= 0; index--)
            {
                await units[index].StopAsync(onFailure, force).ConfigureAwait(false);
            }
        }
    }

    private sealed class StartedProcess(ManagedProcess process, FailureReports reports) : IReportingProcesses
    {
        public bool Running => process.Running;

        // The report of an exit is made by the process's watch, which can still be running after the process is gone.
        public Task Pending => process.Running ? Task.CompletedTask : process.ExitReport;

        public IDisposable? Observe(Action<E2EException> observer) => reports.Observe(observer);

        public async Task StopAsync(Action<Exception> onFailure, CancellationToken force = default)
        {
            try
            {
                await process.StopAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                onFailure(ex);
            }
        }
    }
}
