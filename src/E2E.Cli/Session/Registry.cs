// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using E2E.Cli.SessionTools;

namespace E2E.Cli.Session;

/// <summary>What the registry reads of a live session.</summary>
internal interface INamedSession
{
    string Id { get; }

    string TargetName { get; }
}

/// <summary>
/// The bookkeeping behind <c>e2e mcp</c>'s sessions: which exist and in what phase, the limit, and the errors a
/// call that names a session gets. A session is one entry from the moment it is admitted until its attempt has
/// closed, so the limit and the config claim cover a session still booting or still tearing down, while a name
/// resolves only to a session that is live. The lifecycle itself, opening an attempt and closing it, belongs to
/// the host; this class only orders it.
/// </summary>
internal sealed class SessionRegistry<TSession>(int limit, SessionGateway gateway = SessionGateway.Mcp)
    where TSession : class, INamedSession
{
    /// <summary>How many ended sessions keep the reason they ended, for the error a call naming one gets.</summary>
    private const int EndedKept = 32;

    private readonly SessionHints _hints = SessionHints.For(gateway);
    private readonly object _gate = new();
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);

    /// <summary>Why recent sessions ended, oldest first.</summary>
    private readonly List<(string Id, string Reason)> _ended = [];

    /// <summary>Set once the server shuts down: nothing new is admitted, ever.</summary>
    private bool _draining;

    /// <summary>Whether any session is live.</summary>
    public bool HasLive => LiveCount > 0;

    /// <summary>Whether any session is admitted (opening, live, or closing).</summary>
    public bool HasAny
    {
        get
        {
            lock (_gate)
            {
                return _entries.Count > 0;
            }
        }
    }

    /// <summary>Every currently live session, in admission order.</summary>
    public IReadOnlyList<TSession> List()
    {
        lock (_gate)
        {
            return Live();
        }
    }

    /// <summary>How many sessions are live.</summary>
    public int LiveCount
    {
        get
        {
            lock (_gate)
            {
                return Live().Count;
            }
        }
    }

    /// <summary>
    /// Admits a session and runs <paramref name="open"/> for it under a fresh id. A session whose open fails
    /// leaves once <paramref name="open"/> has settled, after the host tore down what it opened, so its claims
    /// hold until then.
    /// </summary>
    public Task<T> AdmitAsync<T>(Func<string, Task<T>> open)
    {
        string id;
        var settled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_gate)
        {
            if (_draining)
            {
                return Task.FromException<T>(
                    new ConfigurationException("SESSION_OPEN", "the server is shutting down; no session can open")
                );
            }

            if (_entries.Count >= limit)
            {
                return Task.FromException<T>(LimitReached());
            }

            id = Guid.CreateVersion7().ToString();
            // Set before the open runs, not from the task it returns as upstream does: the open runs synchronously up to its first await, and
            // here a shutdown on another thread can read the entry meanwhile.
            _entries[id] = new Entry { Opened = settled.Task };
        }

        return OpenAsync(id, open, settled);
    }

    /// <summary>Claims the config for an opening session before it loads, or refuses a config other than the one open sessions share.</summary>
    public void ClaimConfig(string id, string configPath)
    {
        lock (_gate)
        {
            var holder = _entries.FirstOrDefault(pair =>
                pair.Key != id && pair.Value.ConfigPath is not null && pair.Value.ConfigPath != configPath
            );
            if (holder.Value is not null)
            {
                throw new ConfigurationException(
                    "CONFIG_IN_USE",
                    "session "
                        + holder.Key
                        + " is open on "
                        + holder.Value.ConfigPath
                        + "; sessions open at once share one config, because credentials and secrets resolve process-wide; open this one the same way, or close every session on it first"
                );
            }

            Require(id).ConfigPath = configPath;
        }
    }

    /// <summary>
    /// Claims the device a pinned-app engine drives for an opening session, or refuses one another session is driving. .NET-only: upstream's
    /// <c>claimEngine</c> refuses two sessions on one engine instance, and the port builds an engine per session, so the shared thing is the device.
    /// </summary>
    public void ClaimEngine(string id, string targetName)
    {
        lock (_gate)
        {
            var holder = _entries.FirstOrDefault(pair => pair.Key != id && pair.Value.DeviceTarget == targetName);
            if (holder.Value is not null)
            {
                throw new ConfigurationException(
                    "ENGINE_IN_USE",
                    "target \""
                        + targetName
                        + "\" drives a device that runs one app, so every session on it shares it, and session "
                        + holder.Key
                        + " is driving it; "
                        + _hints.CloseSessionFirst(holder.Key)
                );
            }

            Require(id).DeviceTarget = targetName;
        }
    }

    /// <summary>Makes an opened session live: from now on calls resolve to it.</summary>
    public void Activate(TSession session)
    {
        lock (_gate)
        {
            Require(session.Id).Phase = new LivePhase(session);
        }
    }

    /// <summary>Whether <paramref name="id"/> names a live session.</summary>
    public bool IsLive(string id)
    {
        lock (_gate)
        {
            return _entries.TryGetValue(id, out var entry) && entry.Phase is LivePhase;
        }
    }

    /// <summary>The session a call names, or the only live one when it names none.</summary>
    public TSession Resolve(string? id)
    {
        lock (_gate)
        {
            return ResolveLocked(id);
        }
    }

    /// <summary>
    /// Closes the session a call names, or the only live one, with <paramref name="teardown"/>; the session
    /// leaves, and its claims go, once <paramref name="teardown"/> settles. Closing a session already closing
    /// returns the same close.
    /// </summary>
    public Task<string> CloseAsync(string? id, string reason, Func<TSession, Task<string>> teardown)
    {
        lock (_gate)
        {
            if (id is not null && _entries.TryGetValue(id, out var existing) && existing.Phase is ClosingPhase closing)
            {
                return closing.Closed;
            }

            var session = ResolveLocked(id);
            var entry = Require(session.Id);
            var closed = TeardownAsync(session, reason, teardown);
            entry.Phase = new ClosingPhase(session, reason, closed);
            return closed;
        }
    }

    /// <summary>
    /// Closes every session, the live ones at once and those of the opens still running once they have settled, and
    /// admits nothing from then on, so no session starts a browser while the server goes away. Returns what each
    /// close reported, or throws the first close that failed once every close has settled.
    /// </summary>
    public async Task<IReadOnlyList<string>> CloseAllAsync(string reason, Func<TSession, Task<string>> teardown)
    {
        List<KeyValuePair<string, Entry>> snapshot;
        List<Task<string>> closes = [];
        lock (_gate)
        {
            _draining = true;
            snapshot = [.. _entries];
            foreach (var (id, entry) in snapshot)
            {
                if (entry.Phase is ClosingPhase closing)
                {
                    closes.Add(closing.Closed);
                }
                else if (entry.Phase is LivePhase)
                {
                    closes.Add(CloseAsync(id, reason, teardown));
                }
            }
        }

        await Task.WhenAll(snapshot.Select(pair => Settled(pair.Value.Opened))).ConfigureAwait(false);
        lock (_gate)
        {
            foreach (var (id, _) in snapshot)
            {
                if (_entries.TryGetValue(id, out var current) && current.Phase is LivePhase)
                {
                    closes.Add(CloseAsync(id, reason, teardown));
                }
            }
        }

        await Task.WhenAll(closes.Select(Settled)).ConfigureAwait(false);

        // A session that started closing on its own after the snapshot is waited for too: Node keeps running it after upstream's closeAll
        // returns, but this process would exit and cut its teardown off.
        List<Task<string>> late;
        lock (_gate)
        {
            late =
            [
                .. _entries.Values.Select(entry => entry.Phase).OfType<ClosingPhase>().Select(phase => phase.Closed),
            ];
        }

        await Task.WhenAll(late.Select(Settled)).ConfigureAwait(false);

        // Every close has settled; the first that failed is reported, so none stops the others from closing.
        var failed = closes.FirstOrDefault(close => close.IsFaulted || close.IsCanceled);
        if (failed is not null)
        {
            await failed.ConfigureAwait(false);
        }

        return [.. closes.Select(close => close.Result)];
    }

    [SlopwatchSuppress("SW003", "Only settlement matters; the task caller observes its outcome")]
    private static async Task Settled(Task task)
    {
        try
        {
            await task.ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Only that it settled matters here; the caller of the task sees its outcome.
        catch (Exception)
#pragma warning restore CA1031
        { }
    }

    private static string Describe(IEnumerable<INamedSession> sessions) =>
        string.Join(", ", sessions.Select(session => session.Id + " on \"" + session.TargetName + "\""));

    private async Task<T> OpenAsync<T>(string id, Func<string, Task<T>> open, TaskCompletionSource settled)
    {
        try
        {
            return await open(id).ConfigureAwait(false);
        }
        catch
        {
            lock (_gate)
            {
                _entries.Remove(id);
            }

            throw;
        }
        finally
        {
            settled.SetResult();
        }
    }

    private async Task<string> TeardownAsync(TSession session, string reason, Func<TSession, Task<string>> teardown)
    {
        try
        {
            return await teardown(session).ConfigureAwait(false);
        }
        finally
        {
            lock (_gate)
            {
                _entries.Remove(session.Id);
                _ended.Add((session.Id, reason));
                if (_ended.Count > EndedKept)
                {
                    _ended.RemoveAt(0);
                }
            }
        }
    }

    private TSession ResolveLocked(string? id)
    {
        if (id is not null)
        {
            if (_entries.TryGetValue(id, out var entry))
            {
                if (entry.Phase is LivePhase named)
                {
                    return named.Session;
                }

                if (entry.Phase is ClosingPhase closing)
                {
                    throw new ConfigurationException(
                        "NO_SESSION",
                        "session \"" + id + "\" is closing (" + closing.Reason + ")"
                    );
                }
            }

            var ended = _ended.FirstOrDefault(item => item.Id == id);
            if (ended.Id is not null)
            {
                throw new ConfigurationException(
                    "NO_SESSION",
                    "session \"" + id + "\" ended: " + ended.Reason + "; call " + _hints.OpenName + " for a new one"
                );
            }

            var others = Live();
            throw new ConfigurationException(
                "NO_SESSION",
                "session \""
                    + id
                    + "\" is not open; "
                    + (others.Count == 0 ? "no session is open" : "open: " + Describe(others))
            );
        }

        var live = Live();
        if (live.Count == 0)
        {
            var previous = _ended.Count == 0 ? null : _ended[^1].Reason;
            throw new ConfigurationException(
                "NO_SESSION",
                "no session is open; call "
                    + _hints.OpenName
                    + " first"
                    + (previous is null ? "" : " (the previous session ended: " + previous + ")")
            );
        }

        if (live.Count > 1)
        {
            throw new ConfigurationException(
                "SESSION_REQUIRED",
                live.Count.ToString(CultureInfo.InvariantCulture)
                    + " sessions are open; "
                    + _hints.PassSessionPrompt
                    + ": "
                    + Describe(live)
            );
        }

        return live[0];
    }

    /// <summary>The live sessions, in the order they were admitted.</summary>
    private List<TSession> Live() =>
        [.. _entries.Values.Select(entry => entry.Phase).OfType<LivePhase>().Select(phase => phase.Session)];

    private Entry Require(string id) =>
        _entries.TryGetValue(id, out var entry)
            ? entry
            : throw new InvalidOperationException("session " + id + " is not admitted");

    private ConfigurationException LimitReached()
    {
        var slots = _entries.Values.Select(entry =>
            entry.Phase switch
            {
                LivePhase live => Describe([live.Session]),
                ClosingPhase closing => Describe([closing.Session]) + " (closing)",
                _ => "one opening",
            }
        );
        return new ConfigurationException(
            "SESSION_OPEN",
            "no session slot is free ("
                + _hints.MaxSessionsFlag(limit)
                + "): "
                + string.Join(", ", slots)
                + "; "
                + _hints.CloseOneFirst
        );
    }

    private abstract record Phase;

    private sealed record OpeningPhase : Phase;

    private sealed record LivePhase(TSession Session) : Phase;

    private sealed record ClosingPhase(TSession Session, string Reason, Task<string> Closed) : Phase;

    private sealed class Entry
    {
        public Phase Phase { get; set; } = new OpeningPhase();

        /// <summary>The config the session loads: secrets resolve through one process-wide registry, so every session shares one config.</summary>
        public string? ConfigPath { get; set; }

        /// <summary>The target whose device the session drives, when its engine pins an app.</summary>
        public string? DeviceTarget { get; set; }

        /// <summary>Settles when the open does, whatever its outcome.</summary>
        public Task Opened { get; set; } = Task.CompletedTask;
    }
}
