// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Mobile.Lease;

namespace E2E.Mobile.Tests.Lease;

/// <summary>What one allocation was asked for.</summary>
internal sealed record StartRequest(string StateDirectory, JsonObject Allocate);

/// <summary>A stand-in for the daemon, its heartbeat, and the lease directory. Stands for the mocks of <c>daemon.ts</c> and <c>heartbeat.ts</c> in upstream's <c>lease.test.ts</c>.</summary>
internal sealed class FakeLeaseHost : ILeaseHost, IDisposable
{
    private int _leases;

    /// <summary>The daemons asked to start.</summary>
    public List<(string StateDirectory, IReadOnlyDictionary<string, string?> Env)> Ensures { get; } = [];

    /// <summary>The allocations asked for, with the environment of their daemon.</summary>
    public List<(StartRequest Request, IReadOnlyDictionary<string, string?> Env, string Label)> Starts { get; } = [];

    /// <summary>The daemons stopped on their own, after a start that failed.</summary>
    public List<(
        string StateDirectory,
        IReadOnlyDictionary<string, string?> Env,
        CancellationToken Token
    )> DaemonStops { get; } = [];

    /// <summary>Answers the next daemon start with this instead, once.</summary>
    public Queue<Func<string, Task>> NextEnsures { get; } = [];

    /// <summary>Answers the next daemon stop with this shutdown report, once.</summary>
    public Queue<Func<Task<string>>> NextDaemonStops { get; } = [];

    public List<(
        string StateDirectory,
        IReadOnlyDictionary<string, string?> Env,
        string? LeaseId,
        string Label,
        CancellationToken Token,
        StopLeaseDaemonOptions? Options
    )> Stops { get; } = [];

    public List<(string StateDirectory, JsonObject Scope, CancellationToken Token)> Releases { get; } = [];

    /// <summary>Answers the next lease release with this instead, once. Unset, it confirms the release.</summary>
    public Queue<Func<CancellationToken, Task<bool>>> NextReleases { get; } = [];

    /// <summary>Answers every lease release with this when <see cref="NextReleases"/> is empty.</summary>
    public Func<CancellationToken, Task<bool>>? Release { get; set; }

    /// <summary>Records the order of the calls: <c>release</c> or <c>stop</c>.</summary>
    public List<string> Calls { get; } = [];

    public List<(JsonObject Scope, Action<string> Log)> Heartbeats { get; } = [];

    public int HeartbeatsStopped { get; private set; }

    public int Deletes { get; private set; }

    /// <summary>Answers the next start with this instead, once.</summary>
    public Queue<Func<StartRequest, Task<LeaseGrant>>> NextStarts { get; } = [];

    public Queue<Func<string?, int, Task>> NextStops { get; } = [];

    public Func<string?, int, Task>? Stop { get; set; }

    public Queue<Exception> NextDeleteFailures { get; } = [];

    public Task EnsureDaemonAsync(string stateDirectory, IReadOnlyDictionary<string, string?> environment)
    {
        Ensures.Add((stateDirectory, environment));
        return NextEnsures.TryDequeue(out var next) ? next(stateDirectory) : Task.CompletedTask;
    }

    public Task<LeaseGrant> AllocateLeaseAsync(string stateDirectory, JsonObject allocate, string label)
    {
        var request = new StartRequest(stateDirectory, allocate);
        Starts.Add((request, Ensures.Last(ensure => ensure.StateDirectory == stateDirectory).Env, label));
        if (NextStarts.TryDequeue(out var next))
        {
            return next(request);
        }

        return Task.FromResult(
            new LeaseGrant(
                $"lease-{++_leases}",
                allocate["tenant"]!.GetValue<string>(),
                allocate["runId"]!.GetValue<string>(),
                true
            )
        );
    }

    public Task<string> StopDaemonAsync(
        string stateDirectory,
        IReadOnlyDictionary<string, string?> environment,
        CancellationToken cancellationToken
    )
    {
        DaemonStops.Add((stateDirectory, environment, cancellationToken));
        return NextDaemonStops.TryDequeue(out var next) ? next() : Task.FromResult("{}");
    }

    public Task<bool> ReleaseLeaseAsync(string stateDirectory, JsonObject scope, CancellationToken cancellationToken)
    {
        Releases.Add((stateDirectory, scope, cancellationToken));
        Calls.Add("release");
        if (NextReleases.TryDequeue(out var next))
        {
            return next(cancellationToken);
        }

        return Release?.Invoke(cancellationToken) ?? Task.FromResult(true);
    }

    public Task StopLeaseDaemonAsync(
        string stateDirectory,
        IReadOnlyDictionary<string, string?> environment,
        string? leaseId,
        string label,
        CancellationToken cancellationToken,
        StopLeaseDaemonOptions? options = null
    )
    {
        Stops.Add((stateDirectory, environment, leaseId, label, cancellationToken, options));
        Calls.Add("stop");
        if (NextStops.TryDequeue(out var next))
        {
            return next(leaseId, Stops.Count);
        }

        return Stop?.Invoke(leaseId, Stops.Count) ?? Task.CompletedTask;
    }

    public Task<Func<Task>> StartHeartbeatAsync(
        JsonObject scope,
        Action<string> log,
        CancellationToken cancellationToken
    )
    {
        Heartbeats.Add((scope, log));
        return Task.FromResult<Func<Task>>(() =>
        {
            HeartbeatsStopped++;
            return Task.CompletedTask;
        });
    }

    public void DeleteDirectory(string directory)
    {
        Deletes++;
        if (NextDeleteFailures.TryDequeue(out var failure))
        {
            throw failure;
        }

        Directory.Delete(directory, recursive: true);
    }

    /// <summary>The lease directory of the daemon start at <paramref name="index"/>: the parent of its state directory.</summary>
    public string DirectoryOf(int index = 0) => Path.GetDirectoryName(Ensures[index].StateDirectory)!;

    public void Dispose()
    {
        foreach (var (stateDirectory, _) in Ensures)
        {
            var directory = Path.GetDirectoryName(stateDirectory)!;
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }
}
