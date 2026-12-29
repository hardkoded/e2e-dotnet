// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace E2E.Engine;

/// <summary>
/// How long a lease lives. <see cref="Worker"/> (the default) is one browser per worker slot, acquired in prepare and
/// released in finish. <see cref="Attempt"/> is a fresh browser per attempt, acquired when the attempt starts and
/// released when it ends, reconnected through the lease's <see cref="BrowserLease.ReconnectEndpoint"/> after a
/// transport drop.
/// </summary>
public enum BrowserProviderScope
{
    Worker = 0,
    Attempt = 1,
}

/// <summary>
/// The protocol a leased browser's endpoint speaks. .NET-only: upstream's lease always carries a CDP endpoint.
/// </summary>
public enum BrowserProtocol
{
    /// <summary>The Chrome DevTools Protocol, dialed with Playwright's <c>connectOverCDP</c>. A browser the engine finds with a default context.</summary>
    Cdp = 0,

    /// <summary>
    /// Playwright's own protocol, dialed with Playwright's <c>connect</c>: a Playwright server or a grid that hosts one.
    /// The browser has no context yet, so the engine opens its own, and a dropped connection cannot be reattached.
    /// </summary>
    Playwright = 1,
}

/// <summary>What the engine asks a provider for: one browser for one worker slot, or for one attempt, of a run.</summary>
public sealed record BrowserRequest
{
    /// <summary>The run id, for naming the session at the provider.</summary>
    public required string RunId { get; init; }

    /// <summary>The target the browser serves.</summary>
    public required string TargetName { get; init; }

    /// <summary>Worker slot the browser serves, <c>0</c> to <c>Slots - 1</c>. In <see cref="BrowserProviderScope.Worker"/> scope <see cref="Slots"/> leases are acquired at once.</summary>
    public required int Slot { get; init; }

    /// <summary>Worker slots the run uses for this target, in all.</summary>
    public required int Slots { get; init; }

    /// <summary>Present only for a per-attempt lease.</summary>
    public string? AttemptId { get; init; }

    /// <summary>The run's environment: where a provider reads its token from, never the process environment.</summary>
    public required IReadOnlyDictionary<string, string?> Env { get; init; }

    /// <summary>Reports one line of progress to the run's reporter (a session URL to watch), from the runner and from a worker alike.</summary>
    public required Action<string> Log { get; init; }
}

/// <summary>
/// What <c>Prepare</c> of the web engine hands one worker when a browser provider leases for it: the run, the target, the worker's slot,
/// and the lease the slot attaches to. Upstream's <c>WebResource</c> (<c>provider.ts</c>), the worker data of
/// <see cref="Engine{TWorkerData}"/> <c>Engine&lt;WebResource&gt;</c>.
/// </summary>
/// <param name="RunId">The run the leases belong to.</param>
/// <param name="TargetName">The target being run.</param>
/// <param name="Slot">The worker's slot, <c>0</c> to <paramref name="Slots"/> minus one.</param>
/// <param name="Slots">Worker slots the run uses for the target, in all.</param>
public sealed record WebResource(string RunId, string TargetName, int Slot, int Slots)
{
    /// <summary>
    /// The browser the worker attaches to, in <see cref="BrowserProviderScope.Worker"/> scope: the lease's declared fields only
    /// (<see cref="BrowserLease.Id"/>, <see cref="BrowserLease.CdpEndpoint"/>, <see cref="BrowserLease.ReconnectEndpoint"/>, and the
    /// .NET-only <see cref="BrowserLease.Protocol"/>). Null in <see cref="BrowserProviderScope.Attempt"/> scope, whose leases are
    /// acquired for each attempt, and when no provider leases browsers. Upstream's <c>WebResource.lease</c>.
    /// </summary>
    public BrowserLease? Lease { get; init; }

    /// <summary>.NET-only: names the prepare the leases came from, so two hosts of one target never read each other's.</summary>
    internal string HostId { get; init; } = "";

    /// <summary>.NET-only: the worker is one attempt's own (<see cref="EnginePrepareOptions.LeasesPerAttempt"/>), so no slot was leased for it.</summary>
    internal bool LeasesPerAttempt { get; init; }

    /// <summary>.NET-only: the run environment the worker's browser provider reads, as upstream's <c>process.env</c>.</summary>
    internal IReadOnlyDictionary<string, string?> Env { get; init; } = new Dictionary<string, string?>();

    /// <summary>
    /// .NET-only: resource ids the run's prepare reserved, which the attempt's own prepare receives as
    /// <see cref="EnginePrepareInfo.ReservedResources"/>.
    /// </summary>
    internal IReadOnlyList<string> ReservedResources { get; init; } = [];
}

/// <summary>
/// One leased browser, as <see cref="IBrowserProvider.AcquireAsync"/> returns it and
/// <see cref="IBrowserProvider.ReleaseAsync"/> gets it back. A provider may derive from it and keep further fields:
/// release gets that same object, while only the declared fields travel from the runner to the worker that attaches to it.
/// </summary>
public class BrowserLease
{
    /// <summary>The provider's handle on the lease (a session id), named in progress lines and handed back to release.</summary>
    public string Id { get; init; } = "";

    /// <summary><c>ws://</c>, <c>wss://</c>, or <c>http://</c> endpoint to attach to, over CDP unless <see cref="Protocol"/> says otherwise.</summary>
    public string CdpEndpoint { get; init; } = "";

    /// <summary>
    /// What <see cref="CdpEndpoint"/> speaks. A <see cref="BrowserProtocol.Playwright"/> lease needs <see cref="BrowserProviderScope.Worker"/>
    /// scope and no <see cref="ReconnectEndpoint"/>: its connection cannot be reattached. .NET-only.
    /// </summary>
    public BrowserProtocol Protocol { get; init; }

    /// <summary>
    /// Endpoint to reattach to the same browser after a transport drop, when it differs from <see cref="CdpEndpoint"/>;
    /// only meaningful for a per-attempt lease.
    /// </summary>
    public string? ReconnectEndpoint { get; init; }
}

/// <summary>Handed to release, once per lease.</summary>
public sealed record BrowserReleaseContext
{
    public required string RunId { get; init; }

    public required string TargetName { get; init; }

    /// <summary>The run's environment, the same acquire saw.</summary>
    public required IReadOnlyDictionary<string, string?> Env { get; init; }

    public required Action<string> Log { get; init; }
}

/// <summary>Handed to <see cref="BrowserProviderDownloads.ReadAsync"/>, once per file.</summary>
public sealed record BrowserDownloadContext
{
    public required string RunId { get; init; }

    public required string TargetName { get; init; }

    /// <summary>The run's environment, the same acquire saw.</summary>
    public required IReadOnlyDictionary<string, string?> Env { get; init; }

    /// <summary>The name the server or the link gave the download.</summary>
    public required string SuggestedFilename { get; init; }
}

/// <summary>
/// How a download reaches the runner from a browser on another machine. The browser saves every file to its own disk,
/// where the runner cannot open it, so the engine points the browser's downloads at <see cref="Dir"/> there and reads
/// each finished file back through <see cref="ReadAsync"/>.
/// </summary>
public sealed record BrowserProviderDownloads
{
    /// <summary>Absolute directory on the browser's machine the browser saves downloads to; created by the browser if missing.</summary>
    public required string Dir { get; init; }

    /// <summary>The bytes of one finished download, <c>file</c> an absolute path under <see cref="Dir"/>, read off the leased browser's disk.</summary>
    public required Func<
        BrowserLease,
        string,
        BrowserDownloadContext,
        CancellationToken,
        Task<byte[]>
    > ReadAsync { get; init; }
}

/// <summary>
/// A source of hosted browsers: the seam a hosted browser service plugs into (upstream <c>BrowserProvider</c>). In
/// <see cref="BrowserProviderScope.Worker"/> scope <see cref="AcquireAsync"/> is called once per worker slot, for every
/// slot at once, in the runner; a worker whose browser drops calls it again, from its own process, for a replacement.
/// In <see cref="BrowserProviderScope.Attempt"/> scope every attempt start calls it from the worker. <see cref="ReleaseAsync"/>
/// is called exactly once per lease, by the process that acquired it, also after an acquire of another slot failed, for a lease
/// that arrived after its request was cancelled, and for one with an id the engine refuses; a worker that dies first never
/// calls it, and <see cref="SweepAsync"/> releases what it left. A provider must not rely on runner-process state to serve a
/// request from a worker. Nothing here knows any vendor. The token <see cref="AcquireAsync"/> takes cancels on interrupt,
/// when the worker or handle that needs the browser is cancelled or exceeds its budget, and when another worker slot of
/// the same run fails to lease.
/// </summary>
public interface IBrowserProvider
{
    /// <summary>Label in progress lines and error messages.</summary>
    string Name { get; }

    /// <summary>How long a lease lives; <see cref="BrowserProviderScope.Worker"/> by default.</summary>
    BrowserProviderScope Scope => BrowserProviderScope.Worker;

    /// <summary>
    /// Serves <c>browser.waitForDownload</c> for a browser that runs on another machine. Without it a download on such
    /// a browser fails, since the file lands on the browser's disk; a provider whose browsers run on the runner's own
    /// machine leaves it out.
    /// </summary>
    BrowserProviderDownloads? Downloads => null;

    Task<BrowserLease> AcquireAsync(BrowserRequest request, CancellationToken cancellationToken);

    Task ReleaseAsync(BrowserLease lease, BrowserReleaseContext context, CancellationToken cancellationToken);

    /// <summary>
    /// Resolves CDP handshake headers in the worker from its own environment; never serialized with the lease. Null,
    /// the default, sends none.
    /// </summary>
    Task<IReadOnlyDictionary<string, string>?> CdpHeadersAsync(
        BrowserLease lease,
        BrowserRequest context,
        CancellationToken cancellationToken
    ) => Task.FromResult<IReadOnlyDictionary<string, string>?>(null);

    /// <summary>
    /// Records the leased browser for an attempt that records video, in place of the engine's screencast of the page: the
    /// service's own recording of the browser, called from the worker when the attempt starts its video. A provider that
    /// cannot record its browsers (a headless session the service cannot replay) returns null, and the engine records the
    /// screencast.
    /// </summary>
    Task<ProviderRecording?> RecordAsync(
        BrowserLease lease,
        ProviderRecordContext context,
        CancellationToken cancellationToken
    ) => Task.FromResult<ProviderRecording?>(null);

    /// <summary>
    /// Releases every lease of the run and target the provider still holds open, and resolves to their ids. Called once
    /// per target from finish, in the runner, after every worker exited and the leases prepare made were released:
    /// whatever it finds is a lease a worker acquired (a per-attempt browser, a replacement) and never gave back,
    /// because the worker died before it could. Find them by service tags or a shared journal scoped to the run id and
    /// target.
    /// </summary>
    Task<IReadOnlyList<string>> SweepAsync(BrowserReleaseContext context, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<string>>([]);
}

/// <summary>The downloads of the browser an attempt rides, read through its provider.</summary>
internal sealed record LeaseDownloads
{
    /// <summary>The provider as error messages name it: <c>browser provider "kernel"</c>.</summary>
    public required string Provider { get; init; }

    public required string Dir { get; init; }

    public required Func<string, string, CancellationToken, Task<byte[]>> ReadAsync { get; init; }
}

/// <summary>A provider recording the attempt started, with who made it and which lease it covers, for stopping it.</summary>
internal sealed record LeaseRecording
{
    public required ProviderRecording Recording { get; init; }

    /// <summary>The provider as error messages name it: <c>browser provider "kernel"</c>.</summary>
    public required string Provider { get; init; }

    public required string LeaseId { get; init; }
}

/// <summary>
/// Browsers a provider leases for one target, on both sides of the worker boundary. In the runner, prepare leases one
/// per slot, all at once (hosted browsers start in parallel and are billed from the moment they do), each handed to its
/// worker through the environment; a slot that fails to lease, or an abort, fails the run without waiting for the other
/// slots: their requests are cancelled, the leases already granted are released at once, and one granted meanwhile as it
/// arrives. In a worker, init reads the slot's lease from the environment; a browser that drops is replaced by a lease
/// the worker acquires itself, and per-attempt leases come and go with the attempt. Each lease is released exactly once,
/// by the side that acquired it.
/// </summary>
internal sealed partial class LeasedBrowsers(IBrowserProvider provider)
{
    /// <summary>
    /// The most the serialized hand-off of one target may occupy in a worker's environment: a lease comes from
    /// third-party code, and an oversized environment fails the worker spawn with an opaque error.
    /// </summary>
    private const int MaxHandoffEnvBytes = 16 * 1024;

    /// <summary>How the hand-off names <see cref="BrowserProtocol.Playwright"/>; a CDP lease leaves the field out.</summary>
    private const string PlaywrightProtocol = "playwright";

    private static readonly JsonSerializerOptions HandoffJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>Leases granted so far, per target, filled as each acquire settles.</summary>
    private readonly Dictionary<string, List<BrowserLease>> _held = [];

    /// <summary>The declared lease of each slot prepare leased, per target, in slot order.</summary>
    private readonly Dictionary<string, IReadOnlyList<BrowserLease>> _declared = [];

    /// <summary>Targets whose prepare succeeded, so workers ran and may have left leases open.</summary>
    private readonly HashSet<string> _workersRan = [];

    private WorkerRun? _run;

    /// <summary>The lease the worker's shared browser attaches to.</summary>
    private WorkerLease? _current;

    /// <summary>Whether the connection to <see cref="_current"/> was found dropped, so the next endpoint is a replacement.</summary>
    private bool _dropped;

    /// <summary>This worker's tenure, replaced by init and dispose; a lease that arrives for an earlier one is released, not committed.</summary>
    private object _tenure = new();

    public BrowserProviderScope Scope { get; } = provider.Scope;

    /// <summary>The provider's name, for messages.</summary>
    public string Name { get; } = provider.Name;

    /// <summary>Whether <see cref="Init(EngineInitInfo)"/> ran: the worker half has a run to serve.</summary>
    public bool IsInitialized => _run is not null;

    // --- runner side ---

    /// <summary>
    /// Leases one browser per worker slot the run will use, in <see cref="BrowserProviderScope.Worker"/> scope, and hands
    /// the leases to the workers through the environment; <see cref="BrowserProviderScope.Attempt"/> scope leases per
    /// attempt instead and hands over the slot count alone. A target nothing runs on leases nothing.
    /// </summary>
    public async Task<EnginePrepareResult> PrepareAsync(
        EnginePrepareInfo info,
        CancellationToken cancellationToken,
        bool handOff = true
    )
    {
        if (info.Slots == 0)
        {
            return new EnginePrepareResult();
        }

        var variable = HandoffVariable(info.TargetName);
        var held = new List<BrowserLease>();
        lock (_held)
        {
            _held[info.TargetName] = held;
            _declared.Remove(info.TargetName);
        }

        if (Scope == BrowserProviderScope.Attempt)
        {
            lock (_held)
            {
                _workersRan.Add(info.TargetName);
            }

            return handOff
                ? new EnginePrepareResult
                {
                    Env = new Dictionary<string, string> { [variable] = EncodeHandoff(info.Slots, []) },
                }
                : new EnginePrepareResult();
        }

        info.Log($"leasing {info.Slots} browser(s) from {Name}");
        // Set by the first failure. A grant that arrives after it belongs to the rollback.
        var gate = new object();
        var stopped = false;
        Action<BrowserLease>? lateHandler = null;
        var lateLeases = new List<BrowserLease>();
        var unanswered = 0;
        Task<BrowserLease>[] requests = [];
        var leasing = $"browser lease from \"{Name}\"";
        // Cancels every slot's request with the caller, or with the first slot to fail, so a provider still waiting on a
        // browser it started deletes it within the rollback's budget. cancellationToken stays the caller's cancellation alone.
        var failedSlots = new CancellationTokenSource();
        var requestToken = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, failedSlots.Token);
        async Task<BrowserLease> RequestAsync(int slot)
        {
            Interlocked.Increment(ref unanswered);
            try
            {
                var lease = await AcquireLeaseAsync(
                        new BrowserRequest
                        {
                            RunId = info.RunId,
                            TargetName = info.TargetName,
                            Slot = slot,
                            Slots = info.Slots,
                            Env = info.Env,
                            Log = line => info.Log($"{Name} ({slot + 1} of {info.Slots}): {line}"),
                        },
                        requestToken.Token
                    )
                    .ConfigureAwait(false);
                Action<BrowserLease>? handOff = null;
                var handedOver = false;
                lock (gate)
                {
                    if (!stopped)
                    {
                        // Held from here on whatever its fields: the provider bills for what it granted, and release is owed this same object.
                        held.Add(lease);
                    }
                    else
                    {
                        handedOver = true;
                        handOff = lateHandler;
                        if (handOff is null)
                        {
                            lateLeases.Add(lease);
                        }
                    }
                }

                if (handOff is not null)
                {
                    handOff(lease);
                }

                if (handedOver)
                {
                    return lease;
                }

                // A provider that ignored the abort still granted a browser: failing the slot sends it back through the rollback below.
                if (cancellationToken.IsCancellationRequested)
                {
                    throw Timing.CallAborted(cancellationToken, default, leasing);
                }

                if (!IsBrowserLease(lease))
                {
                    throw RefusedLease();
                }

                info.Log($"{Name}: leased {lease.Id}");
                return lease;
            }
            finally
            {
                Interlocked.Decrement(ref unanswered);
            }
        }

        BrowserReleaseContext MakeReleaseContext() =>
            new()
            {
                RunId = info.RunId,
                TargetName = info.TargetName,
                Env = info.Env,
                Log = line => info.Log($"{Name}: {line}"),
            };
        List<BrowserLease> leases;
        try
        {
            // Ends with the first slot that fails or with the abort: a request that never answers must not keep the granted leases billed.
            leases = await Timing
                .RaceAbortAsync(
                    async () =>
                    {
                        requests = new Task<BrowserLease>[info.Slots];
                        for (var slot = 0; slot < info.Slots; slot++)
                        {
                            requests[slot] = RequestAsync(slot);
                        }

                        return await AllAsync(requests).ConfigureAwait(false);
                    },
                    cancellationToken,
                    leasing
                )
                .ConfigureAwait(false);
        }
        catch (Exception cause)
        {
            failedSlots.Cancel();
            lock (gate)
            {
                stopped = true;
            }

            var cleanupNotice = (string detail) => info.Log($"cleanup after failed prepare: {detail}");
            throw await RollbackAsync(
                    cause,
                    async token =>
                    {
                        var failures = new List<string>();
                        var releases = new List<Task>();
                        async Task GiveBack(IReadOnlyList<BrowserLease> granted)
                        {
                            try
                            {
                                await ReleaseAllAsync(granted, MakeReleaseContext(), PartialReleaseTimeout, token)
                                    .ConfigureAwait(false);
                            }
                            catch (Exception failure)
                            {
                                lock (releases)
                                {
                                    failures.Add(failure.Message);
                                }
                            }
                        }

                        void ArriveLate(BrowserLease lease)
                        {
                            if (token.IsCancellationRequested)
                            {
                                // Past the budget the failure is already thrown, so this release gets a budget of its own and can only report a line.
                                _ = RollbackAsync(
                                        cause,
                                        own =>
                                            ReleaseAllAsync([lease], MakeReleaseContext(), PartialReleaseTimeout, own),
                                        cleanupNotice
                                    )
                                    .ContinueWith(
                                        static task => _ = task.Exception,
                                        CancellationToken.None,
                                        TaskContinuationOptions.OnlyOnFaulted,
                                        TaskScheduler.Default
                                    );
                                return;
                            }

                            var giving = GiveBack([lease]);
                            lock (releases)
                            {
                                releases.Add(giving);
                            }
                        }

                        BrowserLease[] granted;
                        BrowserLease[] queued;
                        lock (gate)
                        {
                            granted = [.. held];
                            held.Clear();
                            queued = [.. lateLeases];
                            lateLeases.Clear();
                            lateHandler = ArriveLate;
                        }

                        var first = GiveBack(granted);
                        lock (releases)
                        {
                            releases.Add(first);
                        }

                        foreach (var lease in queued)
                        {
                            ArriveLate(lease);
                        }

                        // The run exits soon after the failure is thrown, so a grant still on its way is waited for here, no longer than the budget.
                        await WithoutFailure(Timing.RaceAbortAsync(() => Task.WhenAll(requests), token, leasing))
                            .ConfigureAwait(false);

                        Task[] waiting;
                        lock (releases)
                        {
                            waiting = [.. releases];
                        }

                        await Task.WhenAll(waiting).ConfigureAwait(false);
                        var left = Volatile.Read(ref unanswered);
                        if (left > 0)
                        {
                            lock (releases)
                            {
                                failures.Add(
                                    $"browser provider \"{Name}\" did not answer {left} browser request(s) within {(long)PartialReleaseTimeout.TotalMilliseconds}ms"
                                );
                            }
                        }

                        if (failures.Count > 0)
                        {
                            throw new Exception(string.Join('\n', failures));
                        }
                    },
                    cleanupNotice
                )
                .ConfigureAwait(false);
        }

        var prepared = new EnginePrepareResult { Workers = leases.Count };
        if (handOff)
        {
            prepared = prepared with
            {
                Env = new Dictionary<string, string> { [variable] = EncodeHandoff(leases.Count, leases) },
            };
        }

        var declared = leases.Select(DeclaredLease).ToList();
        lock (_held)
        {
            _declared[info.TargetName] = declared;
            _workersRan.Add(info.TargetName);
        }

        return prepared;
    }

    /// <summary>The declared lease of each slot prepare leased for <paramref name="targetName"/>, in slot order; empty in attempt scope or before a prepare.</summary>
    public IReadOnlyList<BrowserLease> DeclaredLeases(string targetName)
    {
        lock (_held)
        {
            return _declared.TryGetValue(targetName, out var leases) ? leases : [];
        }
    }

    /// <summary>
    /// .NET-only: marks <paramref name="targetName"/> as having workers that lease for themselves, so <see cref="FinishAsync"/> sweeps the leases
    /// a release could not give back, with nothing held from prepare. A per-attempt fixture worker uses it: its lease is the attempt's own and
    /// the run's finish is the one that sweeps it.
    /// </summary>
    public void TrackPerAttemptLeases(string targetName)
    {
        lock (_held)
        {
            _held[targetName] = [];
            _declared.Remove(targetName);
            _workersRan.Add(targetName);
        }
    }

    /// <summary>
    /// Releases what prepare leased for the target, every lease before the first failure is reported, then has the
    /// provider sweep up the leases a worker that died left open, in either scope, once workers ran: the sweep runs
    /// whatever the releases did, and is skipped when prepare failed and no worker started. <paramref name="sweep"/> false releases only:
    /// a per-attempt worker leaves the sweep to the run's finish.
    /// </summary>
    public async Task FinishAsync(EngineFinishInfo info, CancellationToken cancellationToken, bool sweep = true)
    {
        List<BrowserLease>? leases;
        bool swept;
        lock (_held)
        {
            _held.Remove(info.TargetName, out leases);
            _declared.Remove(info.TargetName);
            swept = _workersRan.Remove(info.TargetName);
        }

        if (leases is null)
        {
            return;
        }

        var context = new BrowserReleaseContext
        {
            RunId = info.RunId,
            TargetName = info.TargetName,
            Env = info.Env,
            Log = line => info.Log($"{Name}: {line}"),
        };
        try
        {
            if (leases.Count == 0)
            {
                return;
            }

            await ReleaseAllAsync(leases, context, info.CleanupTimeout, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            // Past its deadline there is no budget left for the sweep: it is only a backstop.
            if (sweep && swept && !cancellationToken.IsCancellationRequested)
            {
                await SweepAsync(context, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>How long a rollback gets to give back the leases nothing will use: no dispose follows to give it a budget.</summary>
    private static readonly TimeSpan PartialReleaseTimeout = TimeSpan.FromSeconds(30);

    /// <summary>The clock the 30 second rollback deadline reads; tests replace it.</summary>
    internal TimeProvider Clock { get; set; } = TimeProvider.System;

    /// <summary>
    /// Releases every lease at once. Throws once every release settled or <paramref name="cancellationToken"/> was canceled, naming each lease that
    /// rejected and each still pending; a provider's configuration error keeps its class when every release failed with one. Upstream's
    /// <c>releaseAll</c> (<c>packages/web/src/provider.ts</c>).
    /// </summary>
    private async Task ReleaseAllAsync(
        IReadOnlyList<BrowserLease> leases,
        BrowserReleaseContext context,
        TimeSpan? timeout,
        CancellationToken cancellationToken
    )
    {
        if (leases.Count == 0)
        {
            return;
        }

        // By position, so a provider that returns one lease object twice has each tracked on its own.
        var gate = new object();
        var pending = new SortedDictionary<int, BrowserLease>();
        for (var index = 0; index < leases.Count; index++)
        {
            pending[index] = leases[index];
        }

        // Kept as each release settles, so one that stalls past the token never hides a sibling's failure.
        var rejected = new List<(BrowserLease Lease, Exception Cause)>();
        var releases = Task.WhenAll(
            leases.Select(
                async (lease, index) =>
                {
                    try
                    {
                        await provider.ReleaseAsync(lease, context, cancellationToken).ConfigureAwait(false);
                    }
                    catch (Exception cause)
                    {
                        lock (gate)
                        {
                            rejected.Add((lease, cause));
                        }
                    }
                    finally
                    {
                        lock (gate)
                        {
                            pending.Remove(index);
                        }
                    }
                }
            )
        );
        try
        {
            await Timing
                .RaceAbortAsync(() => releases, cancellationToken, $"releasing browsers of \"{Name}\"")
                .ConfigureAwait(false);
        }
        catch (EngineException abandoned)
        {
            // A budget that ended first is reported below, with what each lease did before it.
            context.Log($"stopped waiting: {abandoned.Message}");
        }

        List<(BrowserLease Lease, Exception Cause)> failed;
        List<BrowserLease> stalled;
        lock (gate)
        {
            failed = [.. rejected];
            stalled = [.. pending.Values];
        }

        if (stalled.Count == 0 && failed.Count == 0)
        {
            context.Log($"released {leases.Count} browser(s)");
            return;
        }

        var within =
            timeout is { } budget && budget != Timeout.InfiniteTimeSpan
                ? $"within {(long)budget.TotalMilliseconds}ms"
                : "before cleanup was cancelled";
        List<string> details =
        [
            .. failed.Select(item => $"could not release browser {item.Lease.Id}: {item.Cause.Message}"),
        ];
        if (stalled.Count > 0)
        {
            details.Add(
                $"did not release {string.Join(", ", stalled.Select(lease => $"browser {lease.Id}"))} {within}"
            );
        }

        var text = $"browser provider \"{Name}\" {string.Join("; ", details)}";
        var first = failed.Count == 0 ? null : failed[0].Cause;
        if (
            stalled.Count == 0
            && first is ConfigurationException configuration
            && failed.TrueForAll(item => item.Cause is ConfigurationException)
        )
        {
            throw new ConfigurationException(configuration.Code, text, configuration);
        }

        throw new EngineException(EngineErrorCodes.EngineFailure, text, retryable: false, first);
    }

    /// <summary>
    /// Releases the leases nothing will use (what a prepare that failed part-way was granted, or one a worker cannot attach
    /// to) within 30 seconds of its own, never under the token that asked for them: that one has often cancelled already,
    /// and a provider that hands it to its API would stop the release before it started. Returns the error to throw:
    /// <paramref name="cause"/> itself when every lease went back, else a new error of its kind naming what did not, which
    /// <paramref name="notice"/> gets too. Upstream's <c>rollback</c> (<c>packages/web/src/provider.ts</c>).
    /// </summary>
    private async Task<Exception> RollbackAsync(
        Exception cause,
        Func<CancellationToken, Task> release,
        Action<string> notice
    )
    {
        using var deadline = new CancellationTokenSource(PartialReleaseTimeout, Clock);
        try
        {
            await release(deadline.Token).ConfigureAwait(false);
            return cause;
        }
        catch (Exception failure)
        {
            var detail = failure.Message;
            notice(detail);
            var text = $"{cause.Message}\n{detail}";
            return cause switch
            {
                ConfigurationException configuration => new ConfigurationException(
                    configuration.Code,
                    text,
                    configuration
                ),
                EngineException engine => new EngineException(engine.Code, text, engine.Retryable, engine),
                _ => new EngineException(EngineErrorCodes.EngineFailure, text, retryable: false, cause),
            };
        }
    }

    /// <summary>
    /// The provider's sweep of the leases workers left open, bounded by the cleanup budget. A backstop, so a sweep that
    /// fails is reported as a line, never as the run's failure: the service still ends an idle browser.
    /// </summary>
    private async Task SweepAsync(BrowserReleaseContext context, CancellationToken cancellationToken)
    {
        IReadOnlyList<string>? released;
        try
        {
            released = await Timing
                .RaceAbortAsync(
                    () => provider.SweepAsync(context, cancellationToken),
                    cancellationToken,
                    $"sweeping browsers of \"{Name}\""
                )
                .ConfigureAwait(false);
        }
        catch (Exception cause)
        {
            context.Log($"could not release the browsers a worker left open: {cause.Message}");
            return;
        }

        var ids = (released ?? []).Where(id => !string.IsNullOrWhiteSpace(id)).ToList();
        if (ids.Count > 0)
        {
            context.Log($"released {ids.Count} browser(s) a worker left open: {string.Join(", ", ids)}");
        }
    }

    // --- worker side ---

    /// <summary>
    /// Records the run this worker serves and, in <see cref="BrowserProviderScope.Worker"/> scope, the lease its slot was
    /// handed in the environment. A missing hand-off is a broken invariant: the runner prepares every target before it starts a worker, and
    /// caps the slots at the workers prepare reported.
    /// </summary>
    public void Init(EngineInitInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        _current = null;
        _dropped = false;
        _tenure = new object();
        var handoff = DecodeHandoff(info.Env.GetValueOrDefault(HandoffVariable(info.TargetName)))
            ?? throw new EngineException(
                EngineErrorCodes.EngineFailure,
                $"browser provider \"{Name}\" prepared nothing for target \"{info.TargetName}\"; the runner must prepare the target before a worker starts",
                retryable: false
            );
        _run = new WorkerRun(info.RunId, info.TargetName, info.Env, info.WorkerSlot, handoff.Slots, info.Log);
        if (Scope == BrowserProviderScope.Attempt)
        {
            return;
        }

        if (info.WorkerSlot < 0 || info.WorkerSlot >= handoff.Leases.Count)
        {
            throw new EngineException(
                EngineErrorCodes.EngineFailure,
                $"worker slot {info.WorkerSlot} is outside the {handoff.Leases.Count} browser(s) \"{Name}\" leased; the runner must cap the target at the engine's reported workers",
                retryable: false
            );
        }

        _current = new WorkerLease(handoff.Leases[info.WorkerSlot], Owned: false);
    }

    /// <summary>
    /// Records the run this worker serves from the <see cref="WebResource"/> its prepare handed it and, in
    /// <see cref="BrowserProviderScope.Worker"/> scope, the declared lease that resource carries. Upstream's <c>WorkerLeases</c>
    /// constructor reading <c>resource.lease</c>.
    /// </summary>
    internal void Init(EngineInitInfo info, WebResource resource)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(resource);
        _current = null;
        _dropped = false;
        _tenure = new object();
        if (
            string.IsNullOrWhiteSpace(resource.RunId)
            || resource.TargetName is null
            || resource.Slot < 0
            || resource.Slots < 1
            || resource.Slot >= resource.Slots
            || (resource.Lease is { } declared && !IsBrowserLease(declared))
        )
        {
            throw PreparedNothingForWorker();
        }

        _run = new WorkerRun(resource.RunId, resource.TargetName, info.Env, resource.Slot, resource.Slots, info.Log);
        if (Scope == BrowserProviderScope.Attempt)
        {
            return;
        }

        if (resource.Lease is not { } lease)
        {
            throw new EngineException(
                EngineErrorCodes.EngineFailure,
                $"worker slot {resource.Slot} has no browser \"{Name}\" leased; the runner must hand each worker the lease prepare made for it",
                retryable: false
            );
        }

        _current = new WorkerLease(lease, Owned: false);
    }

    /// <summary>
    /// The lease the worker's shared browser attaches to, in <see cref="BrowserProviderScope.Worker"/> scope: the
    /// slot's lease while its browser holds, and a replacement the worker leases itself once <see cref="ConnectionEnded"/>
    /// found the browser dropped. A dead lease is released by the side that acquired it: the worker here, best effort, or
    /// the runner in finish. A replacement that arrives once the attempt was cancelled or the worker disposed, or that
    /// names no endpoint, is given straight back and never committed.
    /// </summary>
    public async Task<BrowserLease> EndpointAsync(CancellationToken cancellationToken)
    {
        var run = RequireRun();
        var previous = _current;
        if (previous is not null && !_dropped)
        {
            return previous.Lease;
        }

        var tenure = _tenure;
        var lease = await AcquireLeaseAsync(NewRequest(run, attemptId: null), cancellationToken).ConfigureAwait(false);
        var unusable = Unusable(
            lease,
            cancellationToken.IsCancellationRequested || !ReferenceEquals(_tenure, tenure),
            "the worker gave up"
        );
        if (unusable is not null)
        {
            throw await GiveBackAsync(lease, unusable, run).ConfigureAwait(false);
        }

        _current = new WorkerLease(lease, Owned: true);
        _dropped = false;
        if (previous is { Owned: true })
        {
            await ReleaseQuietlyAsync(previous.Lease, run).ConfigureAwait(false);
        }

        return lease;
    }

    /// <summary>Resolves connection credentials inside the worker, separately from the lease handoff (upstream <c>cdpTarget</c>).</summary>
    public async Task<CdpTarget> CdpTargetAsync(
        BrowserLease lease,
        CancellationToken cancellationToken,
        string? endpoint = null,
        Action<string>? log = null,
        string? attemptId = null
    )
    {
        var run = RequireRun(log);
        var headers = await provider
            .CdpHeadersAsync(lease, NewRequest(run, attemptId), cancellationToken)
            .ConfigureAwait(false);
        return new CdpTarget { Endpoint = endpoint ?? lease.CdpEndpoint, Headers = headers };
    }

    /// <summary>
    /// Tells the worker the connection to its browser ended, and whether the browser had dropped by then. A dropped
    /// browser is replaced by the next <see cref="EndpointAsync"/>; a connected one is kept for the worker's next attempt.
    /// </summary>
    public void ConnectionEnded(bool connected)
    {
        if (!connected)
        {
            _dropped = true;
        }
    }

    /// <summary>
    /// Leases a fresh browser for one handle, in <see cref="BrowserProviderScope.Attempt"/> scope; the handle holds it and
    /// gives it back to <see cref="ReleaseLeaseAsync"/>, so handles open beside each other have a browser each. A lease that
    /// arrives once the open was cancelled or the worker disposed (a provider that ignored the abort), or that names no
    /// endpoint, is given straight back and never committed. Lines about it go to <paramref name="log"/>, the worker's by
    /// default. Upstream's <c>leaseFor</c>.
    /// </summary>
    public async Task<BrowserLease> LeaseForAsync(
        string attemptId,
        CancellationToken cancellationToken,
        Action<string>? log = null
    )
    {
        var run = RequireRun(log);
        if (cancellationToken.IsCancellationRequested)
        {
            throw new EngineException(
                EngineErrorCodes.Cancelled,
                $"browser lease from \"{Name}\" cancelled",
                retryable: false
            );
        }

        var tenure = _tenure;
        var lease = await AcquireLeaseAsync(NewRequest(run, attemptId), cancellationToken).ConfigureAwait(false);
        var unusable = Unusable(
            lease,
            cancellationToken.IsCancellationRequested || !ReferenceEquals(_tenure, tenure),
            "the attempt ended"
        );
        if (unusable is not null)
        {
            throw await GiveBackAsync(lease, unusable, run).ConfigureAwait(false);
        }

        return lease;
    }

    /// <summary>Releases the replacement lease the worker acquired for itself; what prepare leased is the runner's to release.</summary>
    public async Task DisposeAsync(CancellationToken cleanup)
    {
        var current = _current;
        _current = null;
        _dropped = false;
        _tenure = new object();
        if (current is not { Owned: true })
        {
            return;
        }

        await ReleaseLeaseAsync(current.Lease, cleanup).ConfigureAwait(false);
    }

    /// <summary>
    /// How the attempt records its browser when the provider records: starts the provider's recording of the browser
    /// <paramref name="lease"/> answers, the one the handle rides. Null when the provider does not record this browser. A
    /// start that fails is named after the provider, or is the cancellation when the attempt gave up first;
    /// <see cref="ProviderRecordings.StopProviderRecordingAsync"/> checks the stop.
    /// </summary>
    public Func<CancellationToken, Task<LeaseRecording?>> Recorder(string attemptId, Func<BrowserLease?> lease)
    {
        var label = $"browser provider \"{Name}\"";
        return async cancellationToken =>
        {
            var run = RequireRun();
            var leased = lease();
            if (leased is null)
            {
                throw new EngineException(
                    EngineErrorCodes.InvalidState,
                    $"{label} was asked to record before the attempt had a browser"
                );
            }

            ProviderRecording? recording;
            try
            {
                recording = await provider
                    .RecordAsync(
                        leased,
                        new ProviderRecordContext
                        {
                            RunId = run.RunId,
                            TargetName = run.TargetName,
                            AttemptId = attemptId,
                            Env = run.Env,
                        },
                        cancellationToken
                    )
                    .ConfigureAwait(false);
            }
            catch (Exception cause)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    throw ConnectionAbort($"recording from \"{Name}\"");
                }

                throw new EngineException(
                    EngineErrorCodes.EngineFailure,
                    $"{label} could not start recording browser {leased.Id}: {cause.Message}",
                    retryable: false,
                    cause
                );
            }

            return recording is null
                ? null
                : new LeaseRecording
                {
                    Recording = recording,
                    Provider = label,
                    LeaseId = leased.Id,
                };
        };
    }

    /// <summary>
    /// The downloads of the browser <paramref name="lease"/> answers, the one the handle rides, when the provider serves them. A read that fails is named after the provider, or is the cancellation when the caller gave up first.
    /// </summary>
    public LeaseDownloads? Downloads(Func<BrowserLease?> lease)
    {
        if (provider.Downloads is not { } served)
        {
            return null;
        }

        var label = $"browser provider \"{Name}\"";
        return new LeaseDownloads
        {
            Provider = label,
            Dir = served.Dir,
            ReadAsync = async (file, suggestedFilename, cancellationToken) =>
            {
                var run = RequireRun();
                var leased = lease();
                if (leased is null)
                {
                    throw new EngineException(
                        EngineErrorCodes.InvalidState,
                        $"{label} was asked for a download before the attempt had a browser"
                    );
                }

                try
                {
                    return await served
                        .ReadAsync(
                            leased,
                            file,
                            new BrowserDownloadContext
                            {
                                RunId = run.RunId,
                                TargetName = run.TargetName,
                                Env = run.Env,
                                SuggestedFilename = suggestedFilename,
                            },
                            cancellationToken
                        )
                        .ConfigureAwait(false);
                }
                catch (Exception cause)
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        throw ConnectionAbort($"download from \"{Name}\"");
                    }

                    throw new EngineException(
                        EngineErrorCodes.EngineFailure,
                        $"{label} could not read download {file} from browser {leased.Id}: {cause.Message}",
                        retryable: false,
                        cause
                    );
                }
            },
        };
    }

    /// <summary>The worker's current lease in <see cref="BrowserProviderScope.Worker"/> scope, which its handles share. Upstream's <c>sharedLease</c>.</summary>
    public BrowserLease? SharedLease() => Scope == BrowserProviderScope.Worker ? _current?.Lease : null;

    private static EngineException ConnectionAbort(string label) =>
        new(EngineErrorCodes.Cancelled, label + " cancelled", retryable: false);

    private WorkerRun RequireRun(Action<string>? log = null)
    {
        var run = _run
            ?? throw new EngineException(
                EngineErrorCodes.EngineFailure,
                $"browser provider \"{Name}\" was asked for a browser before init",
                retryable: false
            );
        return log is null ? run : run with { Log = log };
    }

    private BrowserRequest NewRequest(WorkerRun run, string? attemptId) =>
        new()
        {
            RunId = run.RunId,
            TargetName = run.TargetName,
            Slot = run.Slot,
            Slots = run.Slots,
            AttemptId = attemptId,
            Env = run.Env,
            Log = line => run.Log($"{Name}: {line}"),
        };

    /// <summary>
    /// One acquire; a failure is named after the provider, and a configuration error (a missing key, an unknown region)
    /// stays one, so the run exits with its code. Anything else is <c>ENGINE_FAILURE</c>, an <c>EngineException</c>
    /// included: the runner would report its code differently for a slot's lease than for a worker's, and replace an
    /// <c>OPERATION_TIMEOUT</c>'s text, which here is the provider's diagnosis. What it returns has an id and nothing
    /// else checked: the caller holds it for release first, then refuses one <see cref="IsBrowserLease"/> does not pass.
    /// </summary>
    private async Task<BrowserLease> AcquireLeaseAsync(BrowserRequest request, CancellationToken cancellationToken)
    {
        BrowserLease? lease;
        try
        {
            lease = await provider.AcquireAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception cause)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                throw new EngineException(
                    EngineErrorCodes.Cancelled,
                    $"browser lease from \"{Name}\" cancelled",
                    retryable: false,
                    cause
                );
            }

            var text = $"browser provider \"{Name}\" could not lease a browser: {cause.Message}";
            if (cause is ConfigurationException configuration)
            {
                throw new ConfigurationException(configuration.Code, text, cause);
            }

            throw new EngineException(EngineErrorCodes.EngineFailure, text, retryable: false, cause);
        }

        return IsGrantedLease(lease) ? lease! : throw RefusedLease();
    }

    /// <summary>The failure for a lease without the fields a worker attaches by.</summary>
    private EngineException RefusedLease() =>
        new(
            EngineErrorCodes.EngineFailure,
            $"browser provider \"{Name}\" returned a lease without an id and a cdpEndpoint",
            retryable: false
        );

    /// <summary>The failure for worker data a worker cannot read: upstream's <c>isWebResource</c> refusal.</summary>
    public EngineException PreparedNothingForWorker() =>
        new(
            EngineErrorCodes.EngineFailure,
            $"browser provider \"{Name}\" prepared nothing for this worker; the runner must prepare the target before a worker starts",
            retryable: false
        );

    /// <summary>An object with a lease id: something the provider granted and release is owed, whatever the field check makes of it.</summary>
    private static bool IsGrantedLease(BrowserLease? lease) => lease is not null && !string.IsNullOrEmpty(lease.Id);

    /// <summary>Why a lease just granted is not committed: whoever asked for it gave up (<paramref name="ended"/> says who), or it lacks the fields a worker attaches by.</summary>
    private EngineException? Unusable(BrowserLease lease, bool gaveUp, string ended) =>
        gaveUp
            ? new EngineException(
                EngineErrorCodes.Cancelled,
                $"browser lease from \"{Name}\" arrived after {ended}",
                retryable: false
            )
        : IsBrowserLease(lease) ? null
        : RefusedLease();

    /// <summary>
    /// One release from the worker, of the lease a handle held or the worker's own, bounded by the cleanup budget; a failure
    /// is a cleanup error named after the provider. Upstream's <c>releaseLease</c>.
    /// </summary>
    public async Task ReleaseLeaseAsync(BrowserLease lease, CancellationToken cleanup, Action<string>? log = null)
    {
        var run = RequireRun(log);
        try
        {
            await Timing
                .RaceAbortAsync(
                    () => provider.ReleaseAsync(lease, ReleaseContext(run), cleanup),
                    cleanup,
                    $"releasing browser {lease.Id}"
                )
                .ConfigureAwait(false);
        }
        catch (Exception cause) when (cause is not EngineException)
        {
            throw new EngineException(
                EngineErrorCodes.EngineFailure,
                $"browser provider \"{Name}\" could not release browser {lease.Id}: {cause.Message}",
                retryable: false,
                cause
            );
        }
    }

    /// <summary>
    /// Gives back a lease the worker will not use, and returns the error to throw: <paramref name="cause"/>, or one of
    /// its kind naming a release that failed, which the worker log gets too since a cancelled caller may never read the error.
    /// </summary>
    private async Task<Exception> GiveBackAsync(BrowserLease lease, EngineException cause, WorkerRun run)
    {
        return await RollbackAsync(
                cause,
                token => ReleaseAllAsync([lease], ReleaseContext(run), PartialReleaseTimeout, token),
                run.Log
            )
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Gives back a lease that arrived too late, best effort. It gets its own cleanup budget: the token the lease was
    /// asked under is the one that gave up, and a release under it would be cancelled before it began.
    /// </summary>
    private async Task ReleaseQuietlyAsync(BrowserLease lease, WorkerRun run)
    {
        using var budget = new CancellationTokenSource(E2EDefaults.CleanupTimeout);
        await WithoutFailure(InvokeAsync(() => provider.ReleaseAsync(lease, ReleaseContext(run), budget.Token)))
            .ConfigureAwait(false);
    }

    /// <summary>Calls a provider method as a task, so a throw before its first await is a failed task like any other.</summary>
    private static async Task InvokeAsync(Func<Task> call) => await call().ConfigureAwait(false);

    /// <summary>Waits for <paramref name="task"/> to finish, absorbing a failure as upstream's <c>.catch(discard)</c>.</summary>
    private static Task WithoutFailure(Task task) =>
        task.ContinueWith(
            static finished => _ = finished.Exception,
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default
        );

    private BrowserReleaseContext ReleaseContext(WorkerRun run) =>
        new()
        {
            RunId = run.RunId,
            TargetName = run.TargetName,
            Env = run.Env,
            Log = line => run.Log($"{Name}: {line}"),
        };

    /// <summary>Runs every task at once; completes when all succeed, and faults as soon as any fails (upstream's <c>Promise.all</c>).</summary>
    private static async Task<List<T>> AllAsync<T>(IReadOnlyList<Task<T>> running)
    {
        var positions = new Dictionary<Task<T>, int>();
        for (var index = 0; index < running.Count; index++)
        {
            positions[running[index]] = index;
            // A failed sibling that loses the race must still have its failure observed.
            _ = running[index]
                .ContinueWith(
                    static failed => _ = failed.Exception,
                    CancellationToken.None,
                    TaskContinuationOptions.OnlyOnFaulted,
                    TaskScheduler.Default
                );
        }

        var results = new T[running.Count];
        var pending = new HashSet<Task<T>>(running);
        while (pending.Count > 0)
        {
            var finished = await Task.WhenAny(pending).ConfigureAwait(false);
            pending.Remove(finished);
            await finished.ConfigureAwait(false);
            results[positions[finished]] = finished.Result;
        }

        return [.. results];
    }

    /// <summary>A lease as a provider returned it or as JSON parsed it back, checked field by field: the engine trusts nothing it did not write.</summary>
    private static bool IsBrowserLease(BrowserLease? lease) =>
        lease is not null
        && !string.IsNullOrWhiteSpace(lease.Id)
        && !string.IsNullOrWhiteSpace(lease.CdpEndpoint)
        && (lease.ReconnectEndpoint is null || !string.IsNullOrWhiteSpace(lease.ReconnectEndpoint))
        && Enum.IsDefined(lease.Protocol)
        && (lease.Protocol == BrowserProtocol.Cdp || lease.ReconnectEndpoint is null);

    /// <summary>A lease as a worker reads it: the declared fields only, never a provider's own bookkeeping. Upstream's <c>declaredLease</c>.</summary>
    private static BrowserLease DeclaredLease(BrowserLease lease) =>
        new()
        {
            Id = lease.Id,
            CdpEndpoint = lease.CdpEndpoint,
            ReconnectEndpoint = lease.ReconnectEndpoint,
            Protocol = lease.Protocol,
        };

    /// <summary>
    /// The environment variable a target's hand-off travels to the workers in: the name made environment-safe for
    /// reading, plus a digest of the exact name so <c>web-a</c> and <c>web.a</c> never share a key.
    /// </summary>
    internal static string HandoffVariable(string targetName)
    {
        var readable = NotAlphanumeric().Replace(targetName, "_").ToUpperInvariant();
        var digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(targetName)))[..8];
        return $"E2E_WEB_BROWSERS_{readable}_{digest}";
    }

    /// <summary>Serializes the hand-off for the environment: declared lease fields only, bounded.</summary>
    private static string EncodeHandoff(int slots, IReadOnlyList<BrowserLease> leases)
    {
        var encoded = JsonSerializer.Serialize(
            new HandoffWire(
                slots,
                [
                    .. leases.Select(lease => new LeaseWire(
                        lease.Id,
                        lease.CdpEndpoint,
                        lease.ReconnectEndpoint,
                        lease.Protocol == BrowserProtocol.Playwright ? PlaywrightProtocol : null
                    )),
                ]
            ),
            HandoffJson
        );
        var bytes = Encoding.UTF8.GetByteCount(encoded);
        return bytes > MaxHandoffEnvBytes
            ? throw new EngineException(
                EngineErrorCodes.EngineFailure,
                $"the browser leases take {bytes} bytes; the worker environment carries at most {MaxHandoffEnvBytes}",
                retryable: false
            )
            : encoded;
    }

    /// <summary>The hand-off a prepare left in the environment, or null when there is none it can read.</summary>
    private static Handoff? DecodeHandoff(string? raw)
    {
        if (raw is null)
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(raw);
            var root = document.RootElement;
            if (
                root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("slots", out var slots)
                || slots.ValueKind != JsonValueKind.Number
                || !slots.TryGetInt32(out var count)
                || count < 0
                || !root.TryGetProperty("leases", out var leases)
                || leases.ValueKind != JsonValueKind.Array
            )
            {
                return null;
            }

            List<BrowserLease> decoded = [];
            foreach (var entry in leases.EnumerateArray())
            {
                var lease =
                    entry.ValueKind == JsonValueKind.Object
                        ? new BrowserLease
                        {
                            Id = ReadString(entry, "id") ?? "",
                            CdpEndpoint = ReadString(entry, "cdpEndpoint") ?? "",
                            ReconnectEndpoint = ReadString(entry, "reconnectEndpoint"),
                            Protocol =
                                ReadString(entry, "protocol") == PlaywrightProtocol
                                    ? BrowserProtocol.Playwright
                                    : BrowserProtocol.Cdp,
                        }
                        : null;
                if (
                    !IsBrowserLease(lease)
                    || HasNonString(entry, "reconnectEndpoint")
                    || HasNonString(entry, "protocol")
                    || ReadString(entry, "protocol") is not (null or PlaywrightProtocol)
                )
                {
                    return null;
                }

                decoded.Add(lease!);
            }

            return new Handoff(count, decoded);
        }
        catch (JsonException)
        {
            // Not ours to read.
            return null;
        }
    }

    private static string? ReadString(JsonElement entry, string name) =>
        entry.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    /// <summary>Whether a field that must be a string, when present, is something else.</summary>
    private static bool HasNonString(JsonElement entry, string name) =>
        entry.TryGetProperty(name, out var value)
        && value.ValueKind is not (JsonValueKind.String or JsonValueKind.Null);

    [GeneratedRegex("[^A-Za-z0-9]")]
    private static partial Regex NotAlphanumeric();

    /// <summary>What prepare hands the workers of one target: the slots the run uses, and in worker scope the lease each slot attaches to.</summary>
    private sealed record Handoff(int Slots, IReadOnlyList<BrowserLease> Leases);

    private sealed record HandoffWire(int Slots, IReadOnlyList<LeaseWire> Leases);

    private sealed record LeaseWire(string Id, string CdpEndpoint, string? ReconnectEndpoint, string? Protocol);

    /// <summary>The run a worker serves, as init reported it: what every request and release from the worker names.</summary>
    private sealed record WorkerRun(
        string RunId,
        string TargetName,
        IReadOnlyDictionary<string, string?> Env,
        int Slot,
        int Slots,
        Action<string> Log
    );

    /// <summary>A lease a worker attaches to, and whether the worker (not the runner's prepare) acquired it.</summary>
    private sealed record WorkerLease(BrowserLease Lease, bool Owned);
}
