// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E;

/// <summary>
/// Where the engine's downloads go (upstream's <c>DownloadRoute</c> of <c>TargetSession</c>, built by <c>createDownloadRoute</c> in
/// <c>engine/session-routes.ts</c>). A download reported before a sink is routed waits, at most <see cref="MaxWaitingDownloads"/>, and
/// is written in arrival order once one is. The sink's writes run one at a time, so downloads keep their order on disk. A write
/// that failed after the route took it, because it waited, is handed to <c>onFailure</c> and the session reports it when it settles
/// (.NET-only: a download reported once the sink is routed is awaited by the engine's callback, so its failure fails that call).
/// </summary>
internal sealed class DownloadRoute(Action<Exception> onFailure)
{
    /// <summary>Downloads held while no sink takes them.</summary>
    internal const int MaxWaitingDownloads = 50;

    private readonly Lock _gate = new();
    private readonly List<EngineDownload> _waiting = [];
    private Func<EngineDownload, Task>? _sink;
    private Task _writes = Task.CompletedTask;

    /// <summary>
    /// Takes one download from the engine. With a sink routed it is written after the writes before it, and the returned task is that
    /// write; without one it waits and the task is complete.
    /// </summary>
    public Task Push(EngineDownload download)
    {
        lock (_gate)
        {
            if (_sink is { } sink)
            {
                return Hand(sink, download);
            }

            if (_waiting.Count < MaxWaitingDownloads)
            {
                _waiting.Add(download);
            }

            return Task.CompletedTask;
        }
    }

    /// <summary>Sends every download to <paramref name="next"/>, those that waited first, in the order they arrived. Null stops sending.</summary>
    public void Route(Func<EngineDownload, Task>? next)
    {
        lock (_gate)
        {
            _sink = next;
            if (next is null)
            {
                return;
            }

            foreach (var download in _waiting)
            {
                _ = Hand(next, download, reportFailure: true);
            }

            _waiting.Clear();
        }
    }

    /// <summary>Completes once every download handed to the sink is written, or failed.</summary>
    public async Task SettledAsync()
    {
        while (true)
        {
            Task current;
            lock (_gate)
            {
                current = _writes;
            }

            await current.ConfigureAwait(false);
            lock (_gate)
            {
                if (ReferenceEquals(current, _writes))
                {
                    return;
                }
            }
        }
    }

    // Called under the gate.
    private Task Hand(Func<EngineDownload, Task> to, EngineDownload download, bool reportFailure = false)
    {
        var previous = _writes;
        var write = WriteAfterAsync(previous, to, download);
        _writes = reportFailure ? ReportAsync(write) : Swallow(write);
        return write;
    }

    private static async Task WriteAfterAsync(Task previous, Func<EngineDownload, Task> to, EngineDownload download)
    {
        await previous.ConfigureAwait(false);
        await to(download).ConfigureAwait(false);
    }

    private async Task ReportAsync(Task write)
    {
        try
        {
            await write.ConfigureAwait(false);
        }
#pragma warning disable CA1031 // A write that failed is the session's to report when it settles.
        catch (Exception cause)
#pragma warning restore CA1031
        {
            onFailure(cause);
        }
    }

    // A write the caller awaits reports its own failure to the caller; the chain only waits for it to end.
    private static async Task Swallow(Task write)
    {
        try
        {
            await write.ConfigureAwait(false);
        }
#pragma warning disable CA1031 // The caller of the download's own write sees its failure.
        catch (Exception)
#pragma warning restore CA1031
        {
        }
    }
}
