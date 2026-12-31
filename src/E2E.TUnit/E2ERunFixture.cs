// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Reflection;
using TUnit.Core;
using ReflectionAssembly = System.Reflection.Assembly;

namespace E2E.TUnit;

/// <summary>
/// A .NET-only run-level hook (upstream's runner stops its processes and calls the reporters when the run ends; TUnit has no such owner). Derive a
/// public, non-abstract class with a public parameterless constructor from it in the test project, and the services the tests started stop
/// when the last test of the run is done, not when the test process exits, and the reporters run (see <c>E2E.Reports.Reporter</c>):
/// <code>
/// public sealed class AppCommands : E2ERunFixture;
/// </code>
/// A project that declares no such class runs none of this: TUnit runs a hook of a library for every project that references it, so the hook
/// looks for the classes derived from this one in the test assembly, and does nothing when there are none. A run with several of them runs each.
/// </summary>
public abstract class E2ERunFixture
{
    private static readonly Lock Gate = new();
    private static List<E2ERunFixture> _registered = [];

    /// <summary>
    /// The test filters, in order. They run only when <see cref="ChangedSince"/> or <c>E2E_CHANGED_SINCE</c> names a base ref; each judges
    /// the tests and the files changed since that ref, and a test it leaves out is skipped with its reason. Empty by default.
    /// </summary>
    protected virtual IReadOnlyList<ITestFilter> Filters => [];

    /// <summary>The base ref to measure the change from (upstream's <c>--changed-since</c>). Unset, the <c>E2E_CHANGED_SINCE</c> environment variable; with neither, no filter runs.</summary>
    protected virtual string? ChangedSince => null;

    /// <summary>
    /// Whether to run only the tests the previous run did not pass (upstream's <c>--last-failed</c>). Unset, the <c>E2E_LAST_FAILED</c> environment variable
    /// (<c>1</c> or <c>true</c>). The previous run's <c>report.json</c> is read from the output directory before this run replaces it; none there is
    /// <c>NO_LAST_RUN</c>. The tests it passed skip themselves with the reason <c>did not fail in the last run</c>, the filters do not run, and
    /// <see cref="E2E.Reports.FinishedRun.LastRun"/> hands the previous report to the reporters.
    /// </summary>
    protected virtual bool LastFailed => false;

    /// <summary>
    /// Whether to leave out every test that has passed against the working tree as it is (upstream's <c>--since-last-run</c>). Unset, the <c>E2E_SINCE_LAST_RUN</c>
    /// environment variable (<c>1</c> or <c>true</c>). The run records the working tree as a git tree object and keeps <c>&lt;output&gt;/since-last-run.json</c>; a project
    /// outside a git repository is <c>SINCE_LAST_RUN_UNAVAILABLE</c>. No configured filter is called, and naming a <see cref="ChangedSince"/> beside it is <c>INVALID_CONFIG</c>.
    /// A run without it still takes the tests it saw fail out of an existing record.
    /// </summary>
    protected virtual bool SinceLastRun => false;

    /// <summary>The config the filters read: the discovered <c>e2e.config.json</c>, or the defaults when there is none.</summary>
    protected virtual E2EConfig Config => E2EConfig.Discover();

    private HostRun? _run;

    /// <summary>
    /// Creates the run fixtures the test assembly declares and starts each, once TUnit has built the tests, so placement reads the instances it
    /// builds of each class, and before the first test is registered: TUnit reads a test's execution priority when it plans the run, so the
    /// likeliest tests start first only when the filters have scored them by then (see <c>RunSelection.RankRegistered</c>).
    /// </summary>
    [After(HookType.TestDiscovery)]
    public static async Task SelectTestsAsync(CancellationToken cancellationToken)
    {
        // A listing of the tests (`--list-tests`, an IDE refreshing its tree) runs no test, so it selects nothing and starts nothing.
        if (Environment.GetCommandLineArgs().Contains("--list-tests", StringComparer.Ordinal))
        {
            return;
        }

        var fixtures = DeclaredIn(ReflectionAssembly.GetEntryAssembly());
        lock (Gate)
        {
            _registered = fixtures;
        }

        List<FixtureConstruction> built =
        [
            .. (TestDiscoveryContext.Current?.AllTests ?? []).Select(test => new FixtureConstruction(
                test.Metadata.TestDetails.ClassType,
                test.Metadata.TestDetails.TestClassArguments
            )),
        ];
        foreach (var fixture in fixtures)
        {
            await fixture
                .InitializeAsync(ReflectionAssembly.GetEntryAssembly()!, cancellationToken, built)
                .ConfigureAwait(false);
        }
    }

    /// <summary>Finishes each run fixture of the run, after the last test.</summary>
    [After(HookType.TestSession)]
    public static async Task StopAppCommandsAsync()
    {
        List<E2ERunFixture> fixtures;
        lock (Gate)
        {
            fixtures = _registered;
            _registered = [];
        }

        // Every fixture finishes, so one that throws does not leave the next one's services running.
        List<Exception>? failures = null;
        foreach (var fixture in fixtures)
        {
            try
            {
                await fixture.DisposeAsync().ConfigureAwait(false);
            }
#pragma warning disable CA1031 // Reported after every fixture has finished.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                (failures ??= []).Add(ex);
            }
        }

        if (failures is not null)
        {
            throw failures.Count == 1 ? failures[0] : new AggregateException(failures);
        }
    }

    /// <summary>The run fixtures <paramref name="assembly"/> declares: its public, concrete classes derived from this one, with a public parameterless constructor.</summary>
    internal static List<E2ERunFixture> DeclaredIn(ReflectionAssembly? assembly)
    {
        if (assembly is null)
        {
            return [];
        }

        Type[] types;
        try
        {
            types = assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            types = [.. ex.Types.OfType<Type>()];
        }

        return
        [
            .. types
                .Where(type =>
                    type is { IsAbstract: false, IsClass: true, IsVisible: true }
                    && typeof(E2ERunFixture).IsAssignableFrom(type)
                    && type.GetConstructor(Type.EmptyTypes) is not null
                )
                .OrderBy(type => type.FullName, StringComparer.Ordinal)
                .Select(type => (E2ERunFixture)Activator.CreateInstance(type)!),
        ];
    }

    /// <summary>
    /// Builds the reporters of <see cref="Config"/> and starts the run's events, then finds the tests of <paramref name="testAssembly"/> by reflection and runs the filters over them
    /// once, before the first test. The tests the filters left out skip themselves at their start. A run with no base ref runs every test.
    /// </summary>
    internal async Task InitializeAsync(
        ReflectionAssembly testAssembly,
        CancellationToken token,
        IReadOnlyList<FixtureConstruction>? built = null
    )
    {
        _run = HostRun.Begin(() => Config);

        // A session the host opens on a named test is never filtered out (upstream's open-session path applies no changedSince), and is no run.
        if (SessionHandover.IsActive)
        {
            return;
        }

        E2EConfig config;
        try
        {
            config = Config;
        }
        catch (Exception)
            when (HostTestFilters.ResolveChangedSince(ChangedSince) is null
                && !HostTestFilters.ResolveLastFailed(LastFailed)
                && !HostTestFilters.ResolveSinceLastRun(SinceLastRun)
            )
        {
            // A config that does not load is said once, by the run's start; the tests report it themselves. Only a changed-since or last-failed selection needs it here.
            return;
        }

        try
        {
            await HostRun.StartedAsync(config).ConfigureAwait(false);
            var discovered = await E2EFixture
                .PlaceAsync(HostRun.Collect(() => RunSelection.Discover(testAssembly, built)), config)
                .ConfigureAwait(false);
            IReadOnlyDictionary<string, string> excluded = new Dictionary<string, string>(StringComparer.Ordinal);
            HostSelection? selection = null;
            var changedSince = HostTestFilters.ResolveChangedSince(ChangedSince);
            var lastFailed = HostTestFilters.ResolveLastFailed(LastFailed);
            var sinceLastRun = HostTestFilters.ResolveSinceLastRun(SinceLastRun);
            if (
                changedSince is not null
                || lastFailed
                || sinceLastRun
                || HostTestFilters.HasSinceLastRunRecord(config)
                || discovered.Any(test => test.Only)
                || discovered.Any(test => test.Fixme)
            )
            {
                selection = await HostTestFilters
                    .ExcludeAsync(
                        config,
                        Filters,
                        changedSince,
                        discovered,
                        Console.Error.WriteLine,
                        token,
                        lastFailed,
                        ordered: true,
                        sinceLastRun: sinceLastRun
                    )
                    .ConfigureAwait(false);
                _run?.Selected(config, selection);
                RunSelection.Add(selection.Excluded);
                RunSelection.SetRelevance(selection.Relevance ?? new Dictionary<string, double>());
                HostRun.RerunDir = selection.RerunDir;
                excluded = selection.Excluded;
                await HostTestFilters.WriteReportAsync(config, selection, token).ConfigureAwait(false);
            }

            HostRun.RunNotices(config, discovered, excluded);
            HostRun.Planned(
                HostTestFilters.DefaultTarget(config).Name,
                discovered,
                excluded,
                config.ProjectRoot,
                selection,
                config.AllSecrets
            );
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            HostRun.Failed(config, ex);
            throw;
        }
    }

    /// <summary>
    /// Finishes the engines the run prepared, ends the run's events and runs the reporters that <see cref="Config"/> lists in <c>reporters</c> once <c>report.json</c> is final, then
    /// stops the services that the tests of this process started, and deletes the sessions that setup tests saved (see <c>E2ESetupAttribute</c>).
    /// </summary>
    internal async Task DisposeAsync()
    {
        try
        {
            await HostRun.FinishPreparedAsync().ConfigureAwait(false);
            if (_run is { } run)
            {
                await run.FinishAsync().ConfigureAwait(false);
            }
        }
        finally
        {
            // A dispose that throws, such as a writer that fails on held output, must not leave services running.
            try
            {
                _run?.Dispose();
            }
            finally
            {
                try
                {
                    await RunApps.StopAllAsync().ConfigureAwait(false);
                }
                finally
                {
                    // The run's saved sessions go with the run.
                    SessionRun.Cleanup();
                }
            }
        }
    }
}
