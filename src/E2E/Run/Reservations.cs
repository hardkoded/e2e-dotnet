// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E;

/// <summary>
/// What a host committed to <see cref="HostReservations"/>: the resource ids its engine reserved. Upstream's <c>HostAllocation</c>
/// (<c>run/reservations.ts</c>); partial: upstream also carries a capacity <c>limit</c>, not ported yet.
/// </summary>
internal sealed record HostAllocation(IReadOnlyList<string> ReservedResources);

/// <summary>
/// What a waiting host is told about its engine: the ids already reserved by the run or its live hosts. Upstream's availability of
/// <c>HostReservations</c> (<c>run/reservations.ts</c>); partial: upstream also reports the fixed count, occupied hosts, and limit, not
/// ported yet.
/// </summary>
internal sealed record HostAvailability(IReadOnlyList<string> ReservedResources);

/// <summary>
/// The reservation one host holds on an engine while it is open. Upstream's <c>HostReservation</c> (<c>run/reservations.ts</c>); partial:
/// upstream's <c>commit('abandoned')</c> and blocked state are not ported yet.
/// </summary>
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
/// The hosts open on each engine: the resource ids one host's prepare reserved reach the next host's prepare, until that host closes.
/// Upstream's <c>HostReservations</c> (<c>run/reservations.ts</c>); partial: the fixed host count and capacity limits are not ported yet.
/// </summary>
internal sealed class HostReservations
{
    private readonly Lock _gate = new();
    private readonly Dictionary<string, Task> _pending = new(StringComparer.Ordinal);
    private readonly Dictionary<HostReservation, (string Engine, string Target, HostAllocation Allocation)> _hosts =
        new(ReferenceEqualityComparer.Instance);
    private readonly Func<string, string, HostAllocation>? _fixedAllocation;

    /// <summary>
    /// <paramref name="fixedAllocation"/> names what the run already reserved for an engine, as upstream's fixed callback does: in the port
    /// it is the run's <see cref="PreparedEngines.ReservedResources"/>. Null when the process has no run.
    /// </summary>
    public HostReservations(Func<string, string, HostAllocation>? fixedAllocation = null) =>
        _fixedAllocation = fixedAllocation;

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

    internal void Release(HostReservation reservation, string engine)
    {
        lock (_gate)
        {
            reservation.Released = true;
            _hosts.Remove(reservation);
        }

        reservation.CompleteTurn();
    }

    /// <summary>What is reserved for <paramref name="engine"/> when <paramref name="target"/>'s host asks: the run's fixed ids and every live host's.</summary>
    internal HostAvailability AvailabilityOf(string engine, string target)
    {
        lock (_gate)
        {
            var reserved = new List<string>();
            if (_fixedAllocation is { } fixedAllocation)
            {
                reserved.AddRange(fixedAllocation(engine, target).ReservedResources);
            }

            foreach (var host in _hosts.Values)
            {
                if (string.Equals(host.Engine, engine, StringComparison.Ordinal))
                {
                    reserved.AddRange(host.Allocation.ReservedResources);
                }
            }

            return new HostAvailability(reserved);
        }
    }

    /// <summary>Waits for <paramref name="reservation"/>'s turn; a cancelled caller gets <c>CANCELLED</c>, as upstream's <c>availability</c>.</summary>
    internal static async Task<HostAvailability> AvailabilityAsync(
        HostReservation reservation,
        string engine,
        CancellationToken cancellationToken
    )
    {
        _ = engine;
        try
        {
            return await reservation.Ready.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw new EngineException(EngineErrorCodes.Cancelled, "operation cancelled");
        }
    }

    private static async Task WaitForTurnAsync(Task previous, Task turn)
    {
        await previous.ConfigureAwait(false);
        await turn.ConfigureAwait(false);
    }
}
