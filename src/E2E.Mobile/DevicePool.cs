// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using E2E.Engine;

namespace E2E.Mobile;

/// <summary>What <see cref="MobileEngineAdapter.PrepareAsync"/> is given, once per run and target, before any worker exists.</summary>
public sealed record MobilePrepareInfo
{
    public required string RunId { get; init; }

    public required string TargetName { get; init; }

    /// <summary>The <c>launch()</c> host preparing the target; see <see cref="IEngineHostIdentity.HostId"/>.</summary>
    public string? HostId { get; init; }

    public required string ProjectRoot { get; init; }

    /// <summary>Worker slots the run will use for this target.</summary>
    public required int Slots { get; init; }

    public required IReadOnlyDictionary<string, string?> Env { get; init; }

    public required MobileApp App { get; init; }

    public required Action<string> Log { get; init; }
}

/// <summary>What prepare reports back: the workers the target can use, and the environment its workers read.</summary>
public sealed record MobilePrepareResult
{
    /// <summary>The worker cap of the target, one per bound device. Null when prepare bound nothing.</summary>
    public int? Workers { get; init; }

    public IReadOnlyDictionary<string, string> Env { get; init; } = new Dictionary<string, string>();
}

/// <summary>What <see cref="MobileEngineAdapter.FinishAsync"/> is given, once per run and target, after the last worker ended.</summary>
public sealed record MobileFinishInfo
{
    public required string RunId { get; init; }

    public required string TargetName { get; init; }

    /// <summary>The <c>launch()</c> host finishing the target; see <see cref="IEngineHostIdentity.HostId"/>.</summary>
    public string? HostId { get; init; }

    public required IReadOnlyDictionary<string, string?> Env { get; init; }

    public required Action<string> Log { get; init; }

    /// <summary>How long finish may take before it gives up on a close, which it does without failing.</summary>
    public TimeSpan CleanupTimeout { get; init; } = E2EDefaults.CleanupTimeout;
}

/// <summary>A session warm opened, under the name finish reports it by. Upstream's <c>WarmedSession</c> (<c>pool.ts</c>).</summary>
internal sealed record WarmedSession(string Session, IDeviceClient Client);

/// <summary>
/// Where a pool's devices come from. <see cref="BindAsync"/> runs once per run and target in prepare;
/// <see cref="FinishAsync"/> releases what bind acquired, when anything was.
/// </summary>
internal interface IDeviceSource
{
    /// <summary>Workers served per target, one per device, when known before prepare.</summary>
    int? Size { get; }

    /// <summary>What a worker drives when its run had no prepare. Null leaves the choice to the local daemon.</summary>
    IReadOnlyList<SlotBinding>? Fallback { get; }

    /// <summary>One binding per worker slot the run will use, at most <see cref="MobilePrepareInfo.Slots"/> and never none.</summary>
    Task<IReadOnlyList<SlotBinding>> BindAsync(MobilePrepareInfo info, CancellationToken cancellationToken);

    Task FinishAsync(MobileFinishInfo info, CancellationToken cancellationToken) => Task.CompletedTask;
}

/// <summary>A local source that can list every device it may drive, for a moved slot. Upstream's <c>LocalSource</c> (<c>pool.ts</c>).</summary>
internal interface ILocalSource : IDeviceSource
{
    /// <summary>Every device the source may drive, in preference order, but those <paramref name="taken"/> names.</summary>
    Task<IReadOnlyList<SlotBinding>> CandidatesAsync(
        SessionOwner owner,
        IReadOnlySet<string> taken,
        CancellationToken cancellationToken
    );
}

/// <summary>
/// A device another live agent-device session claimed between the inventory and the warm-up: another run's, a nested
/// <c>launch()</c>'s, or a sibling handle's. <c>prepare</c> moves that slot to the next free device, or drops it when none is free
/// and other slots remain. Upstream's <c>TakenDevice</c> (<c>pool.ts</c>).
/// </summary>
internal sealed class TakenDevice(string deviceId, string holder, Exception refusal, bool passing)
    : Exception($"device {deviceId} is held by {holder}", refusal)
{
    public string DeviceId { get; } = deviceId;

    public string Holder { get; } = holder;

    public Exception Refusal { get; } = refusal;

    /// <summary>Refused at the runner start or the open by a short-lived command: the slot may keep its device when none is free.</summary>
    public bool Passing { get; } = passing;

    /// <summary>Set when a slot that keeps its device when none other is free (<see cref="Passing"/>) holds its warmed session meanwhile.</summary>
    public bool Kept { get; set; }
}

/// <summary>How <see cref="DevicePool.AcquireAsync"/> picks: for the worker's own device (<see cref="Primary"/>), and through <see cref="Reserve"/> beside other acquires. Upstream's <c>AcquireOptions</c>.</summary>
internal sealed record AcquireOptions
{
    public bool Primary { get; init; }

    public Func<string, bool>? Reserve { get; init; }
}

/// <summary>What names a slot's session: the target, and the <c>launch()</c> host holding it, if one does. Upstream's <c>SessionOwner</c> (<c>pool.ts</c>).</summary>
public readonly record struct SessionOwner(string TargetName, string? HostId = null, string? RunId = null);

/// <summary>The fields agent-device commands select a device by: the platform, then one of a name, a simulator UDID, or an Android serial.</summary>
public sealed record DeviceSelection(
    MobilePlatform Platform,
    string? Device = null,
    string? Udid = null,
    string? Serial = null
)
{
    /// <summary>The selection as command options, with any further options beside it.</summary>
    public JsonObject ToArgs(params (string Key, JsonNode? Value)[] more) =>
        DeviceArgs.Of([
            ("platform", JsonValue.Create(Platform.WireName())),
            ("device", Device is null ? null : JsonValue.Create(Device)),
            ("udid", Udid is null ? null : JsonValue.Create(Udid)),
            ("serial", Serial is null ? null : JsonValue.Create(Serial)),
            .. more,
        ]);
}

/// <summary>
/// The devices one target drives: one simulator or emulator per worker slot, each under its own agent-device
/// session. A named device is a pool of one and a list a pool of many. With no device the pool is every booted
/// device of the platform no other agent-device session holds, discovered in prepare. A <see cref="IDeviceProvider"/> leases one hosted device per slot
/// instead. Prepare binds one <see cref="SlotBinding"/> per slot, warms each once per run before any worker exists,
/// and hands the bindings to the workers through the run's environment.
/// </summary>
public sealed partial class DevicePool
{
    private readonly MobileOptions _options;
    private readonly IDeviceSource _source;
    private readonly DeviceInventory _inventory;

    /// <summary>What this process's prepare bound, per target and host: a pool may serve several targets, runs, and hosts sharing one engine. Upstream keeps it on each prepare's result (<c>PreparedRun</c>).</summary>
    private readonly Dictionary<(string Target, string? Host), IReadOnlyList<SlotBinding>> _bound = [];

    /// <summary>How many finishes ran per target, so a prepare that a finish overtook does not bind devices that were already given back.</summary>
    private readonly Dictionary<(string Target, string? Host), int> _finishes = [];

    /// <summary>The clients warm opened sessions with, per target, held for finish to close whatever warm got to.</summary>
    private readonly Dictionary<(string Target, string? Host), List<WarmedSession>> _warmed = [];

    /// <summary>The closes of the sessions a slot gave up, per target, whose outcome the rollback and finish still report: a close that was refused or is still running names its session there.</summary>
    private readonly Dictionary<(string Target, string? Host), ConcurrentDictionary<string, string?>> _abandoned = [];

    private readonly DeviceClientFactory _createClient;

    /// <summary>The run id of a worker started without prepare: its own, so its sessions never read as another run's.</summary>
    private readonly string _unpreparedRunId = Guid.NewGuid().ToString();

    internal DevicePool(MobileOptions options, DeviceClientFactory createClient)
    {
        _options = options;
        _createClient = createClient;
        _inventory = DeviceInventoryFor(
            options.Platform,
            createClient,
            options.Session ?? "e2e-inventory",
            ReclaimDeadSessionsAsync
        );
        _source = SourceFor(options, _inventory);
    }

    /// <summary>The environment variable <c>e2e run --device</c> sets: the one local device a run drives. Upstream's <c>DEVICE_VARIABLE</c>.</summary>
    public const string DeviceVariable = "E2E_DEVICE";

    /// <summary>
    /// Workers the engine serves per target, one per device: known up front for a configured pool, and null for a
    /// discovered or leased one until prepare reports it.
    /// </summary>
    public int? Size => _source.Size;

    /// <summary>
    /// Whether <c>e2e run --device</c> can name the device: a local pool can bind any device by name or id, and a provider's leases have none
    /// to name. Upstream's <c>selectsDevice</c>.
    /// </summary>
    public bool SelectsDevice => _source is not LeasedDevices;

    /// <summary>The provider that leased the target's devices, whose service may record them. Null for a device the pool did not lease.</summary>
    internal IDeviceProvider? Recorder => _source is LeasedDevices leased ? leased.Recorder : null;

    /// <summary>
    /// The agent-device session worker slot <paramref name="slot"/> of run <paramref name="runId"/> drives on target
    /// <paramref name="targetName"/>: <c>&lt;prefix&gt;-h&lt;host&gt;-p&lt;pid&gt;-&lt;runId&gt;-t&lt;target hash&gt;-&lt;slot&gt;</c>, where
    /// <c>&lt;prefix&gt;</c> is <c>session</c> or <c>e2e</c>. Every run and nested <c>launch()</c> has a run id of its own (even with the
    /// <c>session</c> option set), two mobile targets of one run differ by the hash of their names, and the owner machine and pid let a
    /// later run on that machine close sessions a killed process left behind. Upstream's <c>sessionFor</c>.
    /// </summary>
    public string SessionFor(string runId, int slot, string targetName) =>
        $"{Prefix}-{SessionNames.Owner}{SessionNames.OwnedTail(runId, slot, targetName)}";

    /// <summary>
    /// The session of <paramref name="owner"/>'s worker slot: <see cref="SessionFor"/> under the owner's run id, or the pool's own when the
    /// owner names none (a worker started without a run).
    /// </summary>
    public string Session(SessionOwner owner, int slot) =>
        SessionFor(string.IsNullOrEmpty(owner.RunId) ? _unpreparedRunId : owner.RunId, slot, owner.TargetName);

    /// <summary>
    /// The session a context opened beside worker session <paramref name="session"/> drives: the worker's name with a <c>-ctx-&lt;id&gt;</c>
    /// suffix, owned by this process, so a worker that dies while the run's process lives (<c>--watch</c>, <c>e2e mcp</c>) leaves a session
    /// the next run reclaims. Upstream's <c>contextSessionFor</c>.
    /// </summary>
    internal string ContextSessionFor(string session)
    {
        var owned = SessionNames.OwnedSession(session, Prefix);
        var context = $"-ctx-{Guid.NewGuid().ToString("N")[..8]}";
        return owned is null ? $"{session}{context}" : $"{Prefix}-{SessionNames.Owner}{owned.Tail}{context}";
    }

    private string Prefix => _options.Session ?? "e2e";

    /// <summary>
    /// What a worker slot drives, for a worker's start: what this process's prepare bound for the target, else what
    /// prepare left in the environment, else the source's fallback for a run without prepare. With none, the choice
    /// stays with the local daemon. A slot beyond the pool is a broken invariant.
    /// </summary>
    public SlotBinding? Binding(SessionOwner owner, int slot, IReadOnlyDictionary<string, string?> env)
    {
        var bindings = BindingsOf(owner, env);
        if (bindings is null)
        {
            return null;
        }

        if (slot >= bindings.Count)
        {
            throw new EngineException(
                EngineErrorCodes.EngineFailure,
                $"worker slot {slot} is outside a device pool of {bindings.Count}; the runner must cap the target at the engine's declared workers",
                retryable: false
            );
        }

        return bindings[slot];
    }

    /// <summary>
    /// The local device ids bound to this run's slots, so a context opened beside a worker's never takes a recycling slot's device.
    /// Upstream's <c>MobileWorkerData.reservedDevices</c>, which <c>placeAll</c> hands every worker; the port's workers read the run's
    /// bindings from its environment, so the list is read from the same place. Empty for a run that bound no local device.
    /// </summary>
    internal IReadOnlyList<string> ReservedDevices(SessionOwner owner, IReadOnlyDictionary<string, string?> env)
    {
        // Only what a prepare bound: a worker started without one reserves nothing, and the source's fallback is no reservation.
        IReadOnlyList<SlotBinding>? bindings;
        lock (_bound)
        {
            bindings = _bound.GetValueOrDefault((owner.TargetName, owner.HostId));
        }

        bindings ??= DeviceBindings.Decode(
            env.GetValueOrDefault(DeviceBindings.Variable(owner.TargetName, owner.HostId))
        );
        return [.. (bindings ?? []).Select(DeviceBindings.DeviceKey).OfType<string>()];
    }

    /// <summary>Whether a <c>prepare</c> bound this target's devices, in this process or another. A worker without one is upstream's worker without <c>worker</c> data.</summary>
    internal bool IsPrepared(SessionOwner owner, IReadOnlyDictionary<string, string?> env)
    {
        lock (_bound)
        {
            if (_bound.ContainsKey((owner.TargetName, owner.HostId)))
            {
                return true;
            }
        }

        return DeviceBindings.Decode(env.GetValueOrDefault(DeviceBindings.Variable(owner.TargetName, owner.HostId)))
            is not null;
    }

    /// <summary>What this process's prepare bound for the target, else what prepare left in the environment, else the source's fallback.</summary>
    private IReadOnlyList<SlotBinding>? BindingsOf(SessionOwner owner, IReadOnlyDictionary<string, string?> env)
    {
        var (targetName, hostId, _) = owner;
        IReadOnlyList<SlotBinding>? bindings;
        lock (_bound)
        {
            bindings = _bound.GetValueOrDefault((targetName, hostId));
        }

        return bindings
            ?? DeviceBindings.Decode(env.GetValueOrDefault(DeviceBindings.Variable(targetName, hostId)))
            ?? RunSource(env).Fallback;
    }

    /// <summary>
    /// Another free local device to drive under <paramref name="session"/>: the first the pool may drive that is not in
    /// <paramref name="skip"/> (the devices the worker drives already, and those that refused it) and no other session holds. Null for a
    /// leased pool, or when none is free. A worker started without prepare acquires its own device
    /// (<see cref="AcquireOptions.Primary"/>), and only it follows <c>E2E_DEVICE</c>. <see cref="AcquireOptions.Reserve"/> claims a
    /// device for the caller, by its configured name before it resolves and by its id after, and refuses one an acquire beside it holds:
    /// two at once never boot the same device. What it reserved is the caller's to release. Upstream's <c>acquire</c>, which
    /// resolves a candidate named but not listed by <see cref="IdentifyAsync"/>.
    /// </summary>
    internal async Task<SlotBinding?> AcquireAsync(
        SessionOwner owner,
        IReadOnlyDictionary<string, string?> env,
        string session,
        IReadOnlySet<string> skip,
        AcquireOptions? options,
        Action<string> log,
        CancellationToken cancellationToken
    )
    {
        var source = options?.Primary == true ? RunSource(env) : _source;
        if (source is not ILocalSource local)
        {
            return null;
        }

        var held = await HeldDevicesAsync(
                owner,
                new HashSet<string>([session], StringComparer.Ordinal),
                cancellationToken
            )
            .ConfigureAwait(false);
        bool Reserved(string? device) => device is null || options?.Reserve is null || options.Reserve(device);
        foreach (var candidate in await local.CandidatesAsync(owner, skip, cancellationToken).ConfigureAwait(false))
        {
            if (IsHeld(candidate, held))
            {
                continue;
            }

            var named = DeviceBindings.DeviceKey(candidate);
            if (!Reserved(named))
            {
                continue;
            }

            var binding = candidate.DeviceId is null
                ? await IdentifyAsync(candidate, owner, log, cancellationToken).ConfigureAwait(false)
                : candidate;

            // A name resolves to its id only here, and may be a device the worker drives already or another session holds.
            var id = DeviceBindings.DeviceKey(binding);
            if (skip.Contains(id ?? "") || IsHeld(binding, held))
            {
                continue;
            }

            if (id != named && !Reserved(id))
            {
                continue;
            }

            return binding;
        }

        return null;
    }

    /// <summary>
    /// Binds a device to every worker slot the run will use and warms each, once per run and outside every launch
    /// budget, so a worker's start finds a booted device. The bindings are reported back as the target's worker cap
    /// and left in the environment for the workers. A target nothing runs on binds nothing: a hosted session is
    /// billed from the moment it starts.
    /// </summary>
    public async Task<MobilePrepareResult> PrepareAsync(MobilePrepareInfo info, CancellationToken cancellationToken)
    {
        if (info.Slots == 0)
        {
            return new MobilePrepareResult();
        }

        int finishes;
        lock (_bound)
        {
            finishes = _finishes.GetValueOrDefault((info.TargetName, info.HostId));
        }

        // Closes an earlier run of this target left unreported belong to that run.
        lock (_warmed)
        {
            _abandoned.Remove((info.TargetName, info.HostId));
        }

        IReadOnlyList<SlotBinding> bindings;
        try
        {
            bindings = await PlaceAllAsync(RunSource(info.Env), info, cancellationToken).ConfigureAwait(false);
        }
        catch when (Overtaken((info.TargetName, info.HostId), finishes))
        {
            // A finish ran while this prepare was still binding or warming: what warm opened after it is closed here, and the failure stays the one reported.
            await CloseWarmedAsync((info.TargetName, info.HostId)).ConfigureAwait(false);
            throw;
        }
        catch (Exception cause)
        {
            // What was bound and warmed goes back before the failure surfaces, within 30 seconds: no finish follows to give it a budget.
            throw await RollbackAsync(cause, info).ConfigureAwait(false);
        }

        bool overtaken;
        lock (_bound)
        {
            overtaken = _finishes.GetValueOrDefault((info.TargetName, info.HostId)) != finishes;
            if (!overtaken)
            {
                _bound[(info.TargetName, info.HostId)] = bindings;
            }
        }

        if (overtaken)
        {
            // The finish gave the devices back, so none are bound.
            await CloseWarmedAsync((info.TargetName, info.HostId)).ConfigureAwait(false);
            throw new OperationCanceledException("the run ended before its devices were bound");
        }

        return new MobilePrepareResult
        {
            Workers = bindings.Count,
            Env = new Dictionary<string, string>
            {
                [DeviceBindings.Variable(info.TargetName, info.HostId)] = DeviceBindings.Encode(bindings),
            },
        };
    }

    /// <summary>
    /// Closes every session warm opened for the target and releases what the source acquired. A worker closes its
    /// own session when it ends, but a run that failed in prepare never had one, and an agent-device session outlives
    /// the process: left open, the next run resumes it by name with the runner state that failed this one. The closes
    /// are best-effort under the hook's budget and run beside the release, so a close that hangs or fails never keeps
    /// a leased device billed.
    /// </summary>
    public async Task FinishAsync(MobileFinishInfo info, CancellationToken cancellationToken)
    {
        var (unclosed, failure) = await ReleaseRunAsync(info, cancellationToken).ConfigureAwait(false);

        // A close that failed is logged, as upstream's `closeWarmed` does: every run names its sessions after its own run id, so none is
        // left for a later run to resume.
        foreach (var close in unclosed)
        {
            info.Log($"a warmed session did not close: {close.Reason ?? PendingClose}");
        }

        if (failure is not null)
        {
            // A refused close is expected once the provider released its daemon, so only a failed release fails the finish, and it names what did not close.
            throw unclosed.Count == 0 ? failure : WithDetail(failure, UnclosedSessions(unclosed)!);
        }
    }

    /// <summary>The reason a close that had not finished when the budget ended is named by.</summary>
    private const string PendingClose = "the close did not finish in time";

    /// <summary>How long a prepare that failed part-way gets to undo what it did: no finish follows to give it a budget. Upstream's <c>ROLLBACK_TIMEOUT_MS</c>.</summary>
    private static readonly TimeSpan RollbackTimeout = TimeSpan.FromSeconds(30);

    /// <summary>The clock the rollback deadline and the close reserve read; tests replace it where upstream uses fake timers.</summary>
    internal TimeProvider Clock { get; set; } = TimeProvider.System;

    /// <summary>One warmed session whose close did not go through: <see cref="Reason"/> is null while the close was still running at the deadline.</summary>
    internal sealed record UnclosedSession(string Session, string? Reason);

    /// <summary>
    /// Closes every session warm opened for the target and releases what the source acquired, at once, so a close that hangs never delays a
    /// release. Returns the sessions that did not close, in name order, and the release failure, if any. Upstream's <c>closeAndRelease</c> (<c>leased.ts</c>).
    /// </summary>
    private async Task<(IReadOnlyList<UnclosedSession> Unclosed, Exception? Failure)> ReleaseRunAsync(
        MobileFinishInfo info,
        CancellationToken cancellationToken
    )
    {
        lock (_bound)
        {
            _finishes[(info.TargetName, info.HostId)] = _finishes.GetValueOrDefault((info.TargetName, info.HostId)) + 1;
            _bound.Remove((info.TargetName, info.HostId));
        }

        List<WarmedSession> sessions;
        lock (_warmed)
        {
            _warmed.Remove((info.TargetName, info.HostId), out var held);
            sessions = held ?? [];
        }

        // A session whose close does not finish in time stays on the list, with that as its reason. A slot that gave up its session already
        // closed it, and that outcome is carried over.
        ConcurrentDictionary<string, string?>? carried;
        lock (_warmed)
        {
            _abandoned.Remove((info.TargetName, info.HostId), out carried);
        }

        var open = carried ?? new ConcurrentDictionary<string, string?>(StringComparer.Ordinal);
        foreach (var warmed in sessions)
        {
            open[warmed.Session] = null;
        }

        // Leave time to report unconfirmed closes before the caller's own deadline.
        var closeBudget = info.CleanupTimeout;
        if (closeBudget > TimeSpan.FromMilliseconds(1) && closeBudget != Timeout.InfiniteTimeSpan)
        {
            closeBudget -= TimeSpan.FromTicks(
                Math.Min(TimeSpan.FromMilliseconds(250).Ticks, (closeBudget.Ticks + 3) / 4)
            );
        }

        Exception? failure = null;
        var releasing = ReleaseAsync();
        async Task ReleaseAsync()
        {
            try
            {
                await _source.FinishAsync(info, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception cause)
            {
                failure = cause;
            }
        }

        var closing = CleanupBudget.WithinAsync(
            token => Task.WhenAll(sessions.Select(warmed => CloseTrackedAsync(warmed, open, token))),
            closeBudget,
            cancellationToken,
            Clock
        );
        await Task.WhenAll(closing, releasing).ConfigureAwait(false);
        return (
            [
                .. open.OrderBy(pair => pair.Key, StringComparer.Ordinal)
                    .Select(pair => new UnclosedSession(pair.Key, pair.Value)),
            ],
            failure
        );
    }

    /// <summary>
    /// Undoes what a prepare that failed part-way did, within 30 seconds, and returns the error to throw: <paramref name="cause"/> itself when
    /// everything went back, else a new error of its kind naming what did not. A refused close is named only when the release failed too
    /// (leased devices: the provider's daemon is gone by then), or when the sessions hold their devices from the next run (a local pool);
    /// a close still running at the deadline always is. Upstream's <c>rollback</c> (<c>warm.ts</c>) with the <c>undo</c> of <c>leased.ts</c> and
    /// <c>closeWarmed</c> of <c>pool.ts</c>.
    /// </summary>
    private async Task<Exception> RollbackAsync(Exception cause, MobilePrepareInfo info)
    {
        using var deadline = new CancellationTokenSource(RollbackTimeout, Clock);
        var leased = _source is LeasedDevices;
        try
        {
            return await RollbackCoreAsync(cause, info, leased, deadline.Token).ConfigureAwait(false);
        }
        catch (Exception cleanup)
        {
            // The prepare's own failure is the one the caller needs; the cleanup's is its detail.
            info.Log($"cleanup after failed prepare: {cleanup.Message}");
            return WithDetail(cause, cleanup.Message);
        }
        finally
        {
            await deadline.CancelAsync().ConfigureAwait(false);
        }
    }

    private async Task<Exception> RollbackCoreAsync(
        Exception cause,
        MobilePrepareInfo info,
        bool leased,
        CancellationToken token
    )
    {
        {
            var (unclosed, failure) = await ReleaseRunAsync(
                    new MobileFinishInfo
                    {
                        RunId = info.RunId,
                        TargetName = info.TargetName,
                        HostId = info.HostId,
                        Env = info.Env,
                        Log = info.Log,
                        CleanupTimeout = RollbackTimeout,
                    },
                    token
                )
                .ConfigureAwait(false);
            List<string> problems = [];
            if (leased)
            {
                var reported = failure is null ? unclosed.Where(close => close.Reason is null).ToList() : [.. unclosed];
                if (UnclosedSessions(reported) is { } text)
                {
                    problems.Add(text);
                }

                if (failure is not null)
                {
                    problems.Add(DeviceErrors.Message(failure));
                }
            }
            else if (UnclosedSessions(unclosed) is { } text)
            {
                // Under the default prefix a session left open holds its device from the next run, so the recovery is named.
                problems.Add(
                    _options.Session is null
                        ? $"{text}. Release each held device with `npx agent-device close --session <name>`"
                        : text
                );
            }

            if (problems.Count == 0)
            {
                return cause;
            }

            var detail = string.Join('\n', problems);
            info.Log($"cleanup after failed prepare: {detail}");
            return WithDetail(cause, detail);
        }
    }

    /// <summary><c>agent-device could not close session "&lt;name&gt;" (&lt;reason&gt;), ...</c>, or null when every close went through. Upstream's <c>unclosedSessions</c> (<c>warm.ts</c>).</summary>
    private static string? UnclosedSessions(IEnumerable<UnclosedSession> closes)
    {
        var open = string.Join(", ", closes.Select(close => $"\"{close.Session}\" ({close.Reason ?? PendingClose})"));
        return open.Length == 0 ? null : $"agent-device could not close session {open}";
    }

    /// <summary>A new error of <paramref name="cause"/>'s kind and code, <paramref name="cause"/> its cause, with <paramref name="detail"/> on a line after its message. Upstream's <c>withDetail</c> (<c>warm.ts</c>).</summary>
    private static Exception WithDetail(Exception cause, string detail)
    {
        var text = $"{cause.Message}\n{detail}";
        return cause switch
        {
            ConfigurationException configuration => new ConfigurationException(configuration.Code, text, configuration),
            EngineException engine => new EngineException(engine.Code, text, engine.Retryable, engine),
            OperationCanceledException => new EngineException(
                EngineErrorCodes.Cancelled,
                text,
                retryable: false,
                cause
            ),
            _ => new EngineException(EngineErrorCodes.EngineFailure, text, retryable: false, cause),
        };
    }

    private static async Task CloseTrackedAsync(
        WarmedSession warmed,
        ConcurrentDictionary<string, string?> open,
        CancellationToken cancellationToken
    )
    {
        try
        {
            await warmed.Client.CallAsync(DeviceMethods.SessionsClose, null, cancellationToken).ConfigureAwait(false);
            open.TryRemove(warmed.Session, out _);
        }
        catch (Exception cause)
            when (cause is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // A session that is gone was closed by its worker first.
            if (DeviceErrors.IsNoSession(cause))
            {
                open.TryRemove(warmed.Session, out _);
            }
            else
            {
                open[warmed.Session] = DeviceErrors.Message(cause);
            }
        }
    }

    private bool Overtaken((string Target, string? Host) key, int finishes)
    {
        lock (_bound)
        {
            return _finishes.GetValueOrDefault(key) != finishes;
        }
    }

    /// <summary>Closes the sessions warm opened for the target, within the cleanup budget; a close that fails leaves nothing more to do.</summary>
    private async Task CloseWarmedAsync((string Target, string? Host) key)
    {
        List<WarmedSession> sessions;
        lock (_warmed)
        {
            _warmed.Remove(key, out var held);
            sessions = held ?? [];
        }

        await CleanupBudget
            .WithinAsync(
                token => Task.WhenAll(sessions.Select(warmed => CloseQuietlyAsync(warmed.Client, token))),
                E2EDefaults.CleanupTimeout,
                CancellationToken.None
            )
            .ConfigureAwait(false);
    }

    private static async Task CloseQuietlyAsync(IDeviceClient client, CancellationToken cancellationToken)
    {
        try
        {
            await client.CallAsync(DeviceMethods.SessionsClose, null, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // Best effort: a close that fails leaves nothing more to do.
        }
    }

    /// <summary>The source the device option names: a configured pool, the booted devices, or a provider's leases.</summary>
    private IDeviceSource SourceFor(MobileOptions options, DeviceInventory inventory)
    {
        if (options.Provider is { } provider)
        {
            return new LeasedDevices(provider, options.Platform);
        }

        if (options.Devices is { } devices)
        {
            return devices.Count == 0
                ? throw new ConfigurationException(
                    "INVALID_CONFIG",
                    "mobile: `device` is an empty pool; name at least one simulator or emulator, or omit it to use every booted one"
                )
                : new ConfiguredDevices([.. devices.Select(NamedDevice)], options.Platform, inventory);
        }

        return options.Device is { } device
            ? new ConfiguredDevices([NamedDevice(device)], options.Platform, inventory)
            : new BootedDevices(options.Platform, inventory, Session);
    }

    /// <summary>
    /// The source this run binds from: the one device <c>E2E_DEVICE</c> names when it is set in the run's environment and the pool is local (a
    /// provider's leases have no device to name), else the configured one. Upstream's <c>runSource</c>; read from the run's environment, which
    /// a host may hand in instead of the process's.
    /// </summary>
    private IDeviceSource RunSource(IReadOnlyDictionary<string, string?> env)
    {
        var named = env.GetValueOrDefault(DeviceVariable);
        return string.IsNullOrWhiteSpace(named) || _source is LeasedDevices
            ? _source
            : new ConfiguredDevices([named], _options.Platform, _inventory);
    }

    /// <summary>A device name from the options (upstream's <c>namedDevice</c>); a blank one would select no device, and the daemon would refuse several booted ones as ambiguous.</summary>
    private static string NamedDevice(string? device) =>
        string.IsNullOrWhiteSpace(device)
            ? throw new ConfigurationException(
                "INVALID_CONFIG",
                "mobile: `device` names a simulator, emulator, or phone by name, UDID, or serial, and must not be blank; omit it to use every booted one"
            )
            : device;

    /// <summary>Places and warms every slot in order, moving a slot whose device another session holds. Upstream's <c>placeAll</c>.</summary>
    private async Task<IReadOnlyList<SlotBinding>> PlaceAllAsync(
        IDeviceSource source,
        MobilePrepareInfo info,
        CancellationToken cancellationToken
    )
    {
        var bindings = new List<SlotBinding>(await source.BindAsync(info, cancellationToken).ConfigureAwait(false));

        // Only a local pool has another device to move to; a provider's lease is the provider's to place.
        var local = source as ILocalSource;
        var owner = new SessionOwner(info.TargetName, info.HostId, info.RunId);
        var own = Enumerable
            .Range(0, info.Slots)
            .Select(slot => Session(owner, slot))
            .ToHashSet(StringComparer.Ordinal);
        var taken = new HashSet<string>(StringComparer.Ordinal);
        var slot = 0;

        // Each refusal adds a device `candidates` never returns, so a slot runs out of devices rather than looping.
        while (slot < bindings.Count)
        {
            // A configured name resolves to its id only in `place`; both mark the refused device.
            var configured = DeviceBindings.DeviceKey(bindings[slot]);
            try
            {
                await PlaceAsync(slot, bindings, info, local is not null, cancellationToken).ConfigureAwait(false);
                slot++;
            }
            catch (TakenDevice cause) when (local is not null)
            {
                taken.Add(cause.DeviceId);
                if (configured is not null)
                {
                    taken.Add(configured);
                }

                info.Log($"{cause.DeviceId} is held by {cause.Holder}; trying the next free device");
                var driven = bindings
                    .Where((_, other) => other != slot)
                    .Select(binding => DeviceBindings.DeviceKey(binding) ?? "")
                    .ToHashSet(StringComparer.Ordinal);
                var held = await HeldDevicesAsync(owner, own, cancellationToken).ConfigureAwait(false);
                var next = (
                    await local.CandidatesAsync(owner, taken, cancellationToken).ConfigureAwait(false)
                ).FirstOrDefault(binding =>
                    !driven.Contains(DeviceBindings.DeviceKey(binding) ?? "") && !IsHeld(binding, held)
                );
                if (next is not null)
                {
                    // A short-lived refusal kept the slot's session in case the slot stayed; it moves, so that session goes.
                    if (cause.Kept)
                    {
                        await AbandonAsync((info.TargetName, info.HostId), Session(owner, slot), cancellationToken)
                            .ConfigureAwait(false);
                    }

                    info.Log($"slot {slot} drives {DeviceBindings.DeviceLabel(next)} instead");
                    bindings[slot] = next;
                }
                else if (cause.Passing && cause.Kept)
                {
                    info.Log(
                        $"slot {slot} keeps {cause.DeviceId}: no other device is free, and the claim ends with its command, so the worker's start tries it again"
                    );
                    slot++;
                }
                else if (bindings.Count > 1)
                {
                    bindings.RemoveAt(slot);
                    info.Log(
                        $"no other device is free for slot {slot}; the run goes on with {bindings.Count} worker(s)"
                    );
                }
                else
                {
                    throw new EngineException(
                        EngineErrorCodes.EngineFailure,
                        $"{cause.Refusal.Message.TrimEnd('.')}; no other {_options.Platform.WireName()} device in the pool is free for worker slot {slot}: boot another one, or name a free device",
                        retryable: false,
                        cause.Refusal
                    );
                }
            }
        }

        return bindings;
    }

    /// <summary>
    /// One slot: its session named after the run and the slot, then the device warmed. A local device another agent-device
    /// session refuses is a <see cref="TakenDevice"/>. Upstream's <c>place</c>.
    /// </summary>
    private async Task PlaceAsync(
        int slot,
        List<SlotBinding> bindings,
        MobilePrepareInfo info,
        bool local,
        CancellationToken cancellationToken
    )
    {
        var binding = bindings[slot];
        if (local && IsLocal(binding) && binding.DeviceId is null)
        {
            bindings[slot] = await IdentifyAsync(
                    binding,
                    new SessionOwner(info.TargetName, info.HostId, info.RunId),
                    info.Log,
                    cancellationToken
                )
                .ConfigureAwait(false);
        }

        var session = Session(new SessionOwner(info.TargetName, info.HostId, info.RunId), slot);
        try
        {
            await WarmAsync(slot, bindings.Count, bindings[slot], session, info, local, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (TakenDevice cause) when (cause.Passing)
        {
            cause.Kept = true;
            throw;
        }
        catch (TakenDevice)
        {
            // Any other failure ends the run, and finish closes the session with the rest.
            await AbandonAsync((info.TargetName, info.HostId), session, cancellationToken).ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Whether a binding drives a device on this machine's own daemon, rather than a provider's lease. Upstream's <c>isLocal</c>.</summary>
    private static bool IsLocal(SlotBinding binding) =>
        binding.Daemon is null && binding.Client is null && binding.LeaseId is null;

    /// <summary>
    /// The device a local binding without an id drives, by id: the one booted device of that name when the inventory lists
    /// exactly one, else the one agent-device boots for the selection (a shut-down simulator, an AVD by name, or the newest
    /// when nothing is named) under a session of its own, closed right after, so the device's own session can be named after
    /// it. Upstream's <c>identify</c>.
    /// </summary>
    private async Task<SlotBinding> IdentifyAsync(
        SlotBinding binding,
        SessionOwner owner,
        Action<string> log,
        CancellationToken cancellationToken
    )
    {
        if (binding.Device is { } named)
        {
            if (ReadsAsDeviceId(named))
            {
                return binding with { Device = null, DeviceId = named };
            }

            var booted = (await _inventory(owner, cancellationToken).ConfigureAwait(false))
                .Where(device => device.Booted && string.Equals(device.Name, named, StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (booted.Count == 1)
            {
                return binding with { Device = null, DeviceId = booted[0].Id };
            }
        }

        // Owned by this process, so a run after one killed mid-boot reclaims the device it claimed.
        var session = $"{Prefix}-{SessionNames.Owner}-boot-{Guid.NewGuid().ToString("N")[..8]}";
        var client = _createClient(session, binding);
        var label = DeviceBindings.DeviceLabel(binding) ?? $"a {_options.Platform.WireName()} device";
        log($"booting {label} to learn its id");
        Task<JsonNode?>? boot = null;
        try
        {
            var result = await DeviceErrors
                .RunCommandAsync(
                    "boot",
                    token =>
                        boot = client.CallAsync(
                            DeviceMethods.DevicesBoot,
                            BootRequest(DeviceSelectionFor(_options.Platform, binding)),
                            token
                        ),
                    cancellationToken
                )
                .ConfigureAwait(false);
            // A daemon that names no id leaves the device as configured.
            return result?["id"] is JsonValue { } id && id.TryGetValue<string>(out var bootedId) && bootedId != ""
                ? binding with
                {
                    Device = null,
                    DeviceId = bootedId,
                }
                : binding;
        }
        finally
        {
            await CloseQuietlyAsync(client, CancellationToken.None).ConfigureAwait(false);

            // A boot cancelled before it landed opens its session when it does; that session is closed then.
            if (cancellationToken.IsCancellationRequested && boot is not null)
            {
                _ = boot.ContinueWith(_ => CloseQuietlyAsync(client, CancellationToken.None), TaskScheduler.Default);
            }
        }
    }

    /// <summary>Whether a binding selects, by id, a device another session holds. Upstream's <c>isHeld</c>.</summary>
    private static bool IsHeld(SlotBinding binding, IReadOnlySet<string> held) =>
        binding.DeviceId is not null && held.Contains(binding.DeviceId);

    /// <summary>
    /// The ids of the devices a session outside <paramref name="own"/> holds, by agent-device's inventory: such a device would
    /// only refuse the session that tries it. Upstream's <c>heldDevices</c>.
    /// </summary>
    private async Task<IReadOnlySet<string>> HeldDevicesAsync(
        SessionOwner owner,
        IReadOnlySet<string> own,
        CancellationToken cancellationToken
    ) =>
        (await _inventory(owner, cancellationToken).ConfigureAwait(false))
            .Where(device => device.ClaimedBy is not null && !own.Contains(device.ClaimedBy))
            .Select(device => device.Id)
            .ToHashSet(StringComparer.Ordinal);

    /// <summary>Gives up a slot's device: closes the session warm opened on it, so its device is free for another session. Upstream's <c>PreparedRun.abandon</c>.</summary>
    private async Task AbandonAsync(
        (string Target, string? Host) key,
        string session,
        CancellationToken cancellationToken
    )
    {
        List<WarmedSession> gone;
        lock (_warmed)
        {
            gone = _warmed.TryGetValue(key, out var held) ? [.. held.Where(warmed => warmed.Session == session)] : [];
            held?.RemoveAll(warmed => warmed.Session == session);
        }

        ConcurrentDictionary<string, string?> open;
        lock (_warmed)
        {
            if (!_abandoned.TryGetValue(key, out open!))
            {
                _abandoned[key] = open = new ConcurrentDictionary<string, string?>(StringComparer.Ordinal);
            }
        }

        foreach (var warmed in gone)
        {
            open[warmed.Session] = null;
        }

        // As upstream's `untilAborted(closing, signal)`: wait for the closes, or for the caller to cancel.
        await Task.WhenAll(gone.Select(warmed => CloseTrackedAsync(warmed, open, cancellationToken)))
            .WaitAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Boots one slot's device and starts the iOS automation runner on it. The app is left to the first test's
    /// <c>app.open()</c>, which launches it with the target's launch arguments and permissions: an open here would only
    /// be relaunched by it. One slot after another, on purpose: workers booting at once contend for the host and the
    /// daemon, and one cold boot pushes the others past the launch timeout. A device that cannot boot ends the run here,
    /// unless another session refused a local device, which prepare then swaps for the next free one. With none free, it
    /// keeps the device when the refusal was a short-lived command's, else drops the slot while other slots remain. An
    /// automation runner that is busy or wedged ends the run here too: the first attempt could only meet the same runner
    /// and fail its first observation with the app blamed. Each slot logs one line of how long its boot and runner start
    /// took, a failed step included.
    /// </summary>
    private async Task WarmAsync(
        int slot,
        int slots,
        SlotBinding binding,
        string session,
        MobilePrepareInfo info,
        bool local,
        CancellationToken cancellationToken
    )
    {
        // A refusal moves only a local device known by its id; any other is left to the first attempt.
        var movable = local && binding.DeviceId is not null;
        var label = DeviceBindings.DeviceLabel(binding) ?? $"a booted {_options.Platform.WireName()} device";
        var where = DeviceSelectionFor(_options.Platform, binding);
        var at = $"session {session} on {label}";
        var client = _createClient(session, binding);
        Retain((info.TargetName, info.HostId), new WarmedSession(session, client));
        info.Log($"booting {label} ({slot + 1} of {slots})");
        var took = new List<string>();
        var booted = false;
        try
        {
            await TimedAsync(took, "boot", () =>
                    DeviceErrors.RunCommandAsync(
                        "boot",
                        token => client.CallAsync(DeviceMethods.DevicesBoot, BootRequest(where), token),
                        cancellationToken,
                        at
                    )
                )
                .ConfigureAwait(false);
            booted = true;
            if (_options.Platform == MobilePlatform.Ios)
            {
                await TimedAsync(took, "iOS runner", () =>
                        PrepareRunnerAsync(client, where, info, at, movable, cancellationToken)
                    )
                    .ConfigureAwait(false);
            }
        }
        catch (Exception cause)
            when (movable && binding.DeviceId is { } deviceId && DeviceErrors.DeviceHolder(cause) is { } holder)
        {
            // A short-lived command's claim after the boot ends with that command, so the worker's start may try the device again.
            throw new TakenDevice(
                deviceId,
                $"agent-device session \"{holder}\"",
                cause,
                booted && DeviceErrors.IsShortLivedClaim(cause)
            );
        }
        finally
        {
            info.Log($"{label}: {string.Join(", ", took)}");
        }
    }

    /// <summary>A <see cref="TimedAsync{T}"/> for a step with no result.</summary>
    private static async Task TimedAsync(List<string> took, string name, Func<Task> step)
    {
        await TimedAsync(took, name, async () =>
            {
                await step().ConfigureAwait(false);
                return true;
            })
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Runs one warm-up step and appends <c>&lt;name&gt; &lt;seconds&gt;s</c> to <paramref name="took"/>, also when the
    /// step throws, so the line warm logs for the slot says where a slow or failed prepare spent its time.
    /// </summary>
    private static async Task<T> TimedAsync<T>(List<string> took, string name, Func<Task<T>> step)
    {
        var start = Stopwatch.GetTimestamp();
        try
        {
            return await step().ConfigureAwait(false);
        }
        finally
        {
            took.Add(
                $"{name} {Stopwatch.GetElapsedTime(start).TotalSeconds.ToString("F1", CultureInfo.InvariantCulture)}s"
            );
        }
    }

    /// <summary>
    /// Starts the slot's iOS automation runner under <c>prepare ios-runner</c>, whose startup budget covers a cold
    /// simulator. Left to the first open, the start runs inside that request's 90 s envelope, which a cold runner on a
    /// loaded CI Mac outlasts. A runner that is busy or wedged ends the run
    /// here. Any other failure is logged and left to the first attempt.
    /// </summary>
    private static async Task PrepareRunnerAsync(
        IDeviceClient client,
        DeviceSelection where,
        MobilePrepareInfo info,
        string at,
        bool movable,
        CancellationToken cancellationToken
    )
    {
        try
        {
            await DeviceErrors
                .RunCommandAsync(
                    "prepare ios-runner",
                    token =>
                        client.CallAsync(
                            DeviceMethods.CommandPrepare,
                            where.ToArgs(("action", JsonValue.Create("ios-runner"))),
                            token
                        ),
                    cancellationToken,
                    at
                )
                .ConfigureAwait(false);
        }
        catch (Exception cause)
            when (!cancellationToken.IsCancellationRequested
                && !DeviceErrors.IsRunnerFailure(cause)
                && !(movable && DeviceErrors.DeviceHolder(cause) is not null)
            )
        {
            info.Log(
                $"{at}: automation runner not prepared ({DeviceErrors.Message(cause)}); the first attempt starts it"
            );
        }
    }

    /// <summary>Holds a warm-up client for finish, before its first command: a boot that fails still opened the session.</summary>
    private void Retain((string Target, string? Host) key, WarmedSession warmed)
    {
        lock (_warmed)
        {
            if (!_warmed.TryGetValue(key, out var clients))
            {
                _warmed[key] = clients = [];
            }

            clients.Add(warmed);
        }
    }

    /// <summary>
    /// The request <c>boot</c> takes for a selection. One that names no device asks agent-device to pick among several
    /// shut-down matches (on iOS an iPhone over an iPad over an Apple TV, on Android a phone or tablet over a TV, then the newest OS, then name order) instead of failing with <c>AMBIGUOUS_MATCH</c>;
    /// several booted matches still fail.
    /// </summary>
    public static JsonObject BootRequest(DeviceSelection selection) =>
        (selection.Device ?? selection.Udid ?? selection.Serial) is null
            ? selection.ToArgs(("pick", JsonValue.Create("newest")))
            : selection.ToArgs();

    /// <summary>
    /// The selection agent-device commands take for a binding: an id the pool discovered goes under the platform's
    /// id field (<c>udid</c> for a simulator, <c>serial</c> for an Android device), a configured string too when it
    /// reads as a UDID or an emulator serial, and any other string is a device name.
    /// </summary>
    public static DeviceSelection DeviceSelectionFor(MobilePlatform platform, SlotBinding? binding)
    {
        var device = binding?.Device;
        var id = binding?.DeviceId ?? (device is not null && ReadsAsDeviceId(device) ? device : null);
        if (id is null)
        {
            return new DeviceSelection(platform, device);
        }

        return platform == MobilePlatform.Android
            ? new DeviceSelection(platform, Serial: id)
            : new DeviceSelection(platform, Udid: id);
    }

    /// <summary>Whether a configured device string already reads as an id agent-device selects by: a simulator UDID or an emulator serial.</summary>
    internal static bool ReadsAsDeviceId(string device) => Udid().IsMatch(device) || EmulatorSerial().IsMatch(device);

    /// <summary>
    /// The inventory of one platform, read through the slot 0 session of the owner. A device's <c>Id</c> is a simulator UDID,
    /// a physical device's hardware UDID, or an adb serial while it is booted; agent-device lists a shut-down Android AVD under
    /// its AVD name, which is no serial.
    /// </summary>
    internal static DeviceInventory DeviceInventoryFor(
        MobilePlatform platform,
        DeviceClientFactory createClient,
        string session,
        Func<IReadOnlyList<ListedDevice>, CancellationToken, Task<IReadOnlyList<ListedDevice>>> reclaim
    ) =>
        async (_, cancellationToken) =>
            await reclaim(
                    await ListDevicesAsync(createClient(session, null), platform, cancellationToken)
                        .ConfigureAwait(false),
                    cancellationToken
                )
                .ConfigureAwait(false);

    /// <summary>
    /// Closes orphaned sessions <see cref="SessionFor"/> named for a process of this machine that is gone, so their devices return to the
    /// pool. Only on the daemon of this machine, and only a session this machine's host tag names: a runner elsewhere that shares this
    /// daemon, or a leased or remote daemon, names a process this one cannot see. Upstream's <c>reclaimDeadSessions</c>.
    /// </summary>
    private async Task<IReadOnlyList<ListedDevice>> ReclaimDeadSessionsAsync(
        IReadOnlyList<ListedDevice> devices,
        CancellationToken cancellationToken
    )
    {
        if (_source is not ILocalSource || !SessionNames.AmbientDaemonIsLocal())
        {
            return devices;
        }

        var stale = devices
            .Select(device => device.ClaimedBy)
            .OfType<string>()
            .Where(claimed => SessionNames.IsDeadOwnedSession(claimed, Prefix))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (stale.Count == 0)
        {
            return devices;
        }

        var freed = new ConcurrentBag<string>();
        await Task.WhenAll(
                stale.Select(async session =>
                {
                    try
                    {
                        await _createClient(session, null)
                            .CallAsync(DeviceMethods.SessionsClose, null, cancellationToken)
                            .ConfigureAwait(false);
                        freed.Add(session);
                    }
                    catch (Exception cause) when (cause is not OperationCanceledException)
                    {
                        // Leave as claimed if closing failed: the next inventory reads it again.
                        System.Diagnostics.Trace.TraceWarning(
                            $"agent-device session {session} of a gone process did not close: {DeviceErrors.Message(cause)}"
                        );
                    }
                })
            )
            .ConfigureAwait(false);
        if (freed.IsEmpty)
        {
            return devices;
        }

        return
        [
            .. devices.Select(device =>
                device.ClaimedBy is not null && freed.Contains(device.ClaimedBy)
                    ? new ListedDevice(device.Id, device.Name, device.Booted)
                    : device
            ),
        ];
    }

    /// <summary>The devices of <paramref name="platform"/> agent-device's inventory lists through <paramref name="client"/>, in its order.</summary>
    internal static async Task<IReadOnlyList<ListedDevice>> ListDevicesAsync(
        IDeviceClient client,
        MobilePlatform platform,
        CancellationToken cancellationToken
    )
    {
        var inventory = await DeviceErrors
            .RunCommandAsync(
                "devices",
                token =>
                    client.CallAsync(
                        DeviceMethods.DevicesList,
                        DeviceArgs.Of(("platform", JsonValue.Create(platform.WireName()))),
                        token
                    ),
                cancellationToken
            )
            .ConfigureAwait(false);
        if (inventory is not JsonArray devices)
        {
            return [];
        }

        var result = new List<ListedDevice>();
        foreach (var node in devices)
        {
            if (
                node is JsonObject device
                && Text(device["id"]) is { } id
                && Text(device["platform"]) == platform.WireName()
            )
            {
                result.Add(
                    new ListedDevice(
                        id,
                        Text(device["name"]) ?? id,
                        device["booted"] is JsonValue { } booted
                            && booted.TryGetValue<bool>(out var isBooted)
                            && isBooted,
                        device["claimedBy"] is JsonObject claim ? Text(claim["session"]) : null
                    )
                );
            }
        }

        return result;
    }

    /// <summary>
    /// The bindings for device strings from the config, in order. agent-device matches a <c>device</c> name against device
    /// names only, so an entry equal to a listed device's id (case aside) binds as that id: a physical iPhone's hardware UDID
    /// or an Android phone's adb serial, which tells apart two phones of the same model and name. Every other entry stays a
    /// name. A shut-down Android AVD is listed under its AVD name, so its id is no serial and it stays a name that agent-device
    /// boots. Entries that already read as a simulator UDID or an emulator serial need no listing, so <paramref name="list"/>
    /// is not called for them.
    /// </summary>
    internal static async Task<IReadOnlyList<SlotBinding>> BindConfiguredDevicesAsync(
        IReadOnlyList<string> devices,
        MobilePlatform platform,
        Func<Task<IReadOnlyList<ListedDevice>>> list
    )
    {
        if (devices.All(ReadsAsDeviceId))
        {
            return [.. devices.Select(device => new SlotBinding { Device = device })];
        }

        var ids = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var device in await list().ConfigureAwait(false))
        {
            if (device.Booted || platform != MobilePlatform.Android)
            {
                ids[device.Id] = device.Id;
            }
        }

        return
        [
            .. devices.Select(device =>
                ids.TryGetValue(device, out var id)
                    ? new SlotBinding { DeviceId = id }
                    : new SlotBinding { Device = device }
            ),
        ];
    }

    private static string? Text(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    /// <summary>An Apple simulator UDID.</summary>
    [GeneratedRegex(@"^[0-9A-F]{8}-[0-9A-F]{4}-[0-9A-F]{4}-[0-9A-F]{4}-[0-9A-F]{12}\z", RegexOptions.IgnoreCase)]
    private static partial Regex Udid();

    /// <summary>An Android emulator's adb serial.</summary>
    [GeneratedRegex(@"^emulator-\d+\z")]
    private static partial Regex EmulatorSerial();
}

/// <summary>A device as agent-device's inventory lists it, with the agent-device session that holds it, when one does.</summary>
internal sealed record ListedDevice(string Id, string Name, bool Booted, string? ClaimedBy = null);

/// <summary>Lists the platform's devices, booted or not, in agent-device's inventory order.</summary>
internal delegate Task<IReadOnlyList<ListedDevice>> DeviceInventory(
    SessionOwner owner,
    CancellationToken cancellationToken
);

/// <summary>
/// The devices named in the config, bound in order, as many as the run has slots, each a name or the id
/// <see cref="DevicePool.BindConfiguredDevicesAsync"/> resolves it to. A failed listing fails <c>prepare</c>, as discovery does.
/// </summary>
internal sealed class ConfiguredDevices : ILocalSource
{
    private readonly IReadOnlyList<string> _devices;
    private readonly MobilePlatform _platform;
    private readonly DeviceInventory _inventory;

    public ConfiguredDevices(IReadOnlyList<string> devices, MobilePlatform platform, DeviceInventory inventory)
    {
        _devices = devices;
        _platform = platform;
        _inventory = inventory;
        Size = devices.Count;
        Fallback = [.. devices.Select(device => new SlotBinding { Device = device })];
    }

    public int? Size { get; }

    public IReadOnlyList<SlotBinding>? Fallback { get; }

    public Task<IReadOnlyList<SlotBinding>> BindAsync(MobilePrepareInfo info, CancellationToken cancellationToken) =>
        DevicePool.BindConfiguredDevicesAsync([.. _devices.Take(Math.Min(info.Slots, _devices.Count))], _platform, () =>
            _inventory(new SessionOwner(info.TargetName, info.HostId, info.RunId), cancellationToken)
        );

    public async Task<IReadOnlyList<SlotBinding>> CandidatesAsync(
        SessionOwner owner,
        IReadOnlySet<string> taken,
        CancellationToken cancellationToken
    ) =>
        [
            .. (
                await DevicePool
                    .BindConfiguredDevicesAsync(_devices, _platform, () => _inventory(owner, cancellationToken))
                    .ConfigureAwait(false)
            ).Where(binding => !taken.Contains(DeviceBindings.DeviceKey(binding) ?? "")),
        ];
}

/// <summary>
/// Every booted device of the platform no other agent-device session holds, as many as the run has slots. With none
/// booted, one slot that boots a shut-down simulator or emulator agent-device picks. A device held by one of this target's own slot sessions stays in the pool.
/// </summary>
internal sealed class BootedDevices(
    MobilePlatform platform,
    DeviceInventory inventory,
    Func<SessionOwner, int, string> session
) : ILocalSource
{
    public int? Size => null;

    public IReadOnlyList<SlotBinding>? Fallback => null;

    public async Task<IReadOnlyList<SlotBinding>> BindAsync(MobilePrepareInfo info, CancellationToken cancellationToken)
    {
        var booted = await BootedAsync(new SessionOwner(info.TargetName, info.HostId, info.RunId), cancellationToken)
            .ConfigureAwait(false);
        var own = Enumerable
            .Range(0, info.Slots)
            .Select(slot => session(new SessionOwner(info.TargetName, info.HostId, info.RunId), slot))
            .ToHashSet();
        var held = booted.Where(device => device.ClaimedBy is not null && !own.Contains(device.ClaimedBy)).ToList();
        var chosen = booted.Where(device => !held.Contains(device)).Take(info.Slots).ToList();
        var heldBy = string.Join(", ", held.Select(device => $"{device.Name} by session \"{device.ClaimedBy}\""));
        if (chosen.Count == 0 && held.Count > 0)
        {
            throw new EngineException(
                EngineErrorCodes.EngineFailure,
                $"every booted {platform.WireName()} device is held by another agent-device session ({heldBy}); boot another one, close a holding session, or name the device in the target's `device` option",
                retryable: false
            );
        }

        if (chosen.Count == 0)
        {
            info.Log(
                $"no booted {platform.WireName()} device; agent-device boots a shut-down one (iPhone over iPad over Apple TV on iOS, phone or tablet over TV on Android, then newest OS, then name)"
            );
            return [new SlotBinding()];
        }

        var skipped = held.Count == 0 ? "" : $", skipping {held.Count} held by another agent-device session ({heldBy})";
        info.Log(
            $"{booted.Count} booted {platform.WireName()} device(s){skipped}; driving {chosen.Count}: {string.Join(", ", chosen.Select(device => device.Name))}"
        );
        return [.. chosen.Select(device => new SlotBinding { DeviceId = device.Id })];
    }

    public async Task<IReadOnlyList<SlotBinding>> CandidatesAsync(
        SessionOwner owner,
        IReadOnlySet<string> taken,
        CancellationToken cancellationToken
    )
    {
        var booted = await BootedAsync(owner, cancellationToken).ConfigureAwait(false);

        // With none booted, one device agent-device boots, as `bind` takes; the caller boots it to learn its id.
        if (booted.Count == 0)
        {
            return taken.Count == 0 ? [new SlotBinding()] : [];
        }

        return
        [
            .. booted
                .Where(device => !taken.Contains(device.Id))
                .Select(device => new SlotBinding { DeviceId = device.Id }),
        ];
    }

    /// <summary>Every booted device of the platform, in agent-device's inventory order.</summary>
    private async Task<List<ListedDevice>> BootedAsync(SessionOwner owner, CancellationToken cancellationToken) =>
        [.. (await inventory(owner, cancellationToken).ConfigureAwait(false)).Where(device => device.Booted)];
}
