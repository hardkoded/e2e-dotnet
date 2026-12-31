// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Reflection;
using Xunit;

namespace E2E.XUnit.V3;

/// <summary>
/// A .NET-only run-level hook (upstream's runner stops its processes and calls the reporters when the run ends; xUnit has no such owner). Register it as an assembly
/// fixture, and the services the tests started stop when the last test of the assembly is done, not when the test process exits, and the reporters run (see <c>E2E.Reports.Reporter</c>):
/// <code>
/// [assembly: AssemblyFixture(typeof(E2E.XUnit.V3.E2ERunFixture))]
/// </code>
/// To give the run test filters, derive a fixture, override <see cref="Filters"/>, and register that type instead.
/// </summary>
public class E2ERunFixture : IAsyncLifetime
{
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
    /// Builds the reporters of <see cref="Config"/> and starts the run's events, then finds the tests of the assembly by reflection and runs the filters over them
    /// once, before the first test. The tests the filters left out skip themselves at their start. A run with no base ref runs every test.
    /// </summary>
    public async ValueTask InitializeAsync()
    {
        _run = HostRun.Begin(() => Config);

        // A session the host opens on a named test is never filtered out (upstream's open-session path applies no changedSince), and is no run.
        if (
            SessionHandover.IsActive
            || TestAssemblyOf(Xunit.TestContext.Current.TestAssembly?.AssemblyPath) is not { } testAssembly
        )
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

        var token = Xunit.TestContext.Current.CancellationToken;
        try
        {
            await HostRun.StartedAsync(config).ConfigureAwait(false);
            var discovered = await E2EFixture
                .PlaceAsync(HostRun.Collect(() => RunSelection.Discover(testAssembly)), config)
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
                        ordered: IsRanked(testAssembly),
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
    public async ValueTask DisposeAsync()
    {
        try
        {
            try
            {
                await E2ETest.CompleteAbandonedAsync().ConfigureAwait(false);
            }
#pragma warning disable CA1031 // The run's report must still be finalized.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                Console.Error.WriteLine("E2E: completing abandoned sessions failed: " + ex.Message);
            }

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

    // The tests start likeliest first only when the assembly registered the collection orderer, which the method orderer of E2ETest completes.
    private static bool IsRanked(Assembly assembly) =>
        assembly
            .GetCustomAttributesData()
            .Any(data =>
                data.AttributeType.Name == "TestCollectionOrdererAttribute"
                && data.ConstructorArguments.Any(argument =>
                    argument.Value as Type == typeof(RelevanceTestCollectionOrderer)
                )
            );

    // The assembly xUnit is running: already loaded in the usual case, so it is matched by path before anything is loaded.
    private static Assembly? TestAssemblyOf(string? path) =>
        path is null
            ? Assembly.GetEntryAssembly()
            : Array.Find(AppDomain.CurrentDomain.GetAssemblies(), assembly =>
                !assembly.IsDynamic && string.Equals(assembly.Location, path, StringComparison.OrdinalIgnoreCase)
            ) ?? Assembly.LoadFrom(path);
}
