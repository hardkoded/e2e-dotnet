// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E;

/// <summary>
/// What a host committed to <see cref="HostReservations"/>: the resource ids its engine reserved and the target's runtime limit. Upstream's
/// <c>HostAllocation</c> (<c>run/reservations.ts</c>).
/// </summary>
/// <param name="ReservedResources">The resource ids the host's prepare reserved.</param>
/// <param name="Limit">The most runtimes the target runs at once, from its prepare result; null when it set none.</param>
internal sealed record HostAllocation(IReadOnlyList<string> ReservedResources, int? Limit = null);

/// <summary>
/// What a run already holds for a target before any host of it opens: the resource ids its engine reserved, the runtime slots the run
/// scheduled for the target, and its limit. Upstream's fixed callback result of <see cref="HostReservations"/> (<c>run/reservations.ts</c>).
/// </summary>
/// <param name="ReservedResources">The resource ids reserved by the run's prepares of the engine.</param>
/// <param name="Count">The runtime slots the run scheduled for the target.</param>
/// <param name="Limit">The most runtimes the target runs at once, from its prepare result; null when it set none.</param>
internal sealed record HostFixedAllocation(IReadOnlyList<string> ReservedResources, int Count, int? Limit = null);

/// <summary>
/// What a waiting host is told about its engine: the ids already reserved by the run or its live hosts, the slots the run scheduled and the
/// hosts hold, and the target's limit. Upstream's availability of <c>HostReservations</c> (<c>run/reservations.ts</c>), with
/// <see cref="Blocked"/> for its <c>'blocked'</c> state.
/// </summary>
/// <param name="ReservedResources">The resource ids reserved by the run and its live hosts.</param>
/// <param name="Fixed">The runtime slots the run scheduled for the target.</param>
/// <param name="Occupied">The slots the run scheduled plus the live hosts of the same target.</param>
/// <param name="Limit">The smallest limit of the run and the live hosts of the same target; null when none set one.</param>
internal sealed record HostAvailability(IReadOnlyList<string> ReservedResources, int Fixed, int Occupied, int? Limit)
{
    /// <summary>The engine cannot take a host until the reservation of a cancelled host ends. Upstream's <c>'blocked'</c>.</summary>
    public static HostAvailability Blocked { get; } = new([], 0, 0, null) { IsBlocked = true };

    /// <summary>Whether the engine is still releasing a cancelled reservation.</summary>
    public bool IsBlocked { get; init; }
}

/// <summary>The reservation one host holds on an engine while it is open. Upstream's <c>HostReservation</c> (<c>run/reservations.ts</c>).</summary>
internal sealed class HostReservation
{
    private readonly HostReservations _owner;
    private readonly string _engine;
    private readonly string _target;
    private readonly Task _previous;
    private readonly TaskCompletionSource _turn = new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal HostReservation(HostReservations owner, string engine, string target, Task previous)
    {
        _owner = owner;
        _engine = engine;
        _target = target;
        _previous = previous;
    }

    /// <summary>Completes with what is reserved when the reservation's turn comes: after the engine's earlier host committed or released.</summary>
    public Task<HostAvailability> Ready { get; private set; } = null!;

    internal Task Turn => _turn.Task;

    internal bool Released { get; set; }

    internal void Start() => Ready = ReadyAsync();

    internal void CompleteTurn() => _turn.TrySetResult();

    /// <summary>Keeps <paramref name="allocation"/> for the engine's later hosts until this reservation is released.</summary>
    public void Commit(HostAllocation allocation) => _owner.Commit(this, _engine, _target, allocation);

    /// <summary>
    /// Marks the engine blocked until this reservation is released, so a host that asks meanwhile gets a retryable <c>ENGINE_FAILURE</c>.
    /// Upstream's <c>commit('abandoned')</c>.
    /// </summary>
    public void CommitAbandoned() => _owner.CommitAbandoned(this, _engine);

    /// <summary>Lets the engine's next host in and gives up what <see cref="Commit"/> kept; safe to call twice.</summary>
    public void Release()
    {
        _owner.Release(this, _engine);
        CompleteTurn();
    }

    private async Task<HostAvailability> ReadyAsync()
    {
        await _previous.ConfigureAwait(false);
        return _owner.AvailabilityOf(_engine, _target);
    }
}

/// <summary>Reserves a host on an engine, as <c>run/standalone.ts</c>'s <c>reserveHost</c> does. Upstream's <c>ReserveHost</c>.</summary>
/// <param name="engine">The engine's name.</param>
/// <param name="target">The target the host prepares.</param>
internal delegate HostReservation ReserveHost(string engine, string target);

/// <summary>
/// The hosts open on each engine: the resource ids one host's prepare reserved, the runtime slots the run scheduled, and the target's limit
/// reach the next host's prepare and its capacity check, until that host closes. Upstream's <c>HostReservations</c> (<c>run/reservations.ts</c>).
/// </summary>
internal sealed class HostReservations
{
    private readonly Lock _gate = new();
    private readonly Dictionary<string, HostReservation> _blocked = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Task> _pending = new(StringComparer.Ordinal);
    private readonly Dictionary<HostReservation, (string Engine, string Target, HostAllocation Allocation)> _hosts =
        new(ReferenceEqualityComparer.Instance);
    private readonly Func<string, string, HostFixedAllocation>? _fixed;

    /// <summary>
    /// <paramref name="fixedAllocation"/> names what the run already reserved and scheduled for a target, as upstream's fixed callback does.
    /// Null when the process has no run.
    /// </summary>
    public HostReservations(Func<string, string, HostFixedAllocation>? fixedAllocation = null) =>
        _fixed = fixedAllocation;

    /// <summary>Upstream's <c>resourceBusy</c> (<c>run/reservations.ts</c>): a retryable infrastructure <c>ENGINE_FAILURE</c>.</summary>
    internal static EngineException ResourceBusy(string message) =>
        new(EngineErrorCodes.EngineFailure, message) { Mapped = true, Retryable = true };

    /// <summary>
    /// Queues a host of <paramref name="engine"/> for <paramref name="target"/>: its <see cref="HostReservation.Ready"/> waits for the engine's
    /// earlier host to commit or release, so each host sees what the host before it reserved.
    /// </summary>
    public HostReservation Reserve(string engine, string target)
    {
        ArgumentException.ThrowIfNullOrEmpty(engine);
        ArgumentException.ThrowIfNullOrEmpty(target);
        Task previous;
        HostReservation reservation;
        lock (_gate)
        {
            previous = _pending.TryGetValue(engine, out var tail) ? tail : Task.CompletedTask;
            reservation = new HostReservation(this, engine, target, previous);
            // Upstream's `previous.then(() => turn)`: the next queued host waits for this reservation's own turn too.
            var next = WaitForTurnAsync(previous, reservation.Turn);
            _pending[engine] = next;
            _ = next.ContinueWith(
                _ =>
                {
                    lock (_gate)
                    {
                        if (_pending.TryGetValue(engine, out var current) && ReferenceEquals(current, next))
                        {
                            _pending.Remove(engine);
                        }
                    }
                },
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default
            );
        }

        reservation.Start();
        return reservation;
    }

    internal void Commit(HostReservation reservation, string engine, string target, HostAllocation allocation)
    {
        lock (_gate)
        {
            if (reservation.Released)
            {
                return;
            }

            _hosts[reservation] = (engine, target, allocation);
        }

        reservation.CompleteTurn();
    }

    internal void CommitAbandoned(HostReservation reservation, string engine)
    {
        lock (_gate)
        {
            if (reservation.Released)
            {
                return;
            }

            _blocked[engine] = reservation;
        }

        reservation.CompleteTurn();
    }

    internal void Release(HostReservation reservation, string engine)
    {
        lock (_gate)
        {
            reservation.Released = true;
            if (_blocked.TryGetValue(engine, out var blocked) && ReferenceEquals(blocked, reservation))
            {
                _blocked.Remove(engine);
            }

            _hosts.Remove(reservation);
        }

        reservation.CompleteTurn();
    }

    /// <summary>
    /// What is reserved for <paramref name="engine"/> when <paramref name="target"/>'s host asks: the run's fixed ids, count and limit, and every
    /// live host's of the engine, with the hosts of the same target counting towards its occupancy and lowering its limit.
    /// </summary>
    internal HostAvailability AvailabilityOf(string engine, string target)
    {
        lock (_gate)
        {
            if (_blocked.ContainsKey(engine))
            {
                return HostAvailability.Blocked;
            }

            var reserved = new List<string>();
            var fixedAllocation = _fixed?.Invoke(engine, target);
            if (fixedAllocation is not null)
            {
                reserved.AddRange(fixedAllocation.ReservedResources);
            }

            var fixedCount = fixedAllocation?.Count ?? 0;
            var occupied = fixedCount;
            var limit = fixedAllocation?.Limit;
            foreach (var host in _hosts.Values)
            {
                if (!string.Equals(host.Engine, engine, StringComparison.Ordinal))
                {
                    continue;
                }

                reserved.AddRange(host.Allocation.ReservedResources);
                if (!string.Equals(host.Target, target, StringComparison.Ordinal))
                {
                    continue;
                }

                occupied++;
                if (host.Allocation.Limit is { } hostLimit)
                {
                    limit = Math.Min(limit ?? hostLimit, hostLimit);
                }
            }

            return new HostAvailability(reserved, fixedCount, occupied, limit);
        }
    }

    /// <summary>Waits for <paramref name="reservation"/>'s turn; a cancelled caller gets <c>CANCELLED</c> and a blocked engine a busy failure.</summary>
    internal static async Task<HostAvailability> AvailabilityAsync(
        HostReservation reservation,
        string engine,
        CancellationToken cancellationToken
    )
    {
        HostAvailability held;
        try
        {
            held = await reservation.Ready.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw new EngineException(EngineErrorCodes.Cancelled, "operation cancelled");
        }

        if (held.IsBlocked)
        {
            throw ResourceBusy($"engine {engine} is still releasing a cancelled reservation");
        }

        return held;
    }

    private static async Task WaitForTurnAsync(Task previous, Task turn)
    {
        await previous.ConfigureAwait(false);
        await turn.ConfigureAwait(false);
    }
}
