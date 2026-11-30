// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using E2E.Internal;

namespace E2E.Cli;

/// <summary>Why telemetry is off (upstream's <c>TelemetryDisabledBy</c>).</summary>
internal enum TelemetryDisabledBy
{
    E2ETelemetryDisabled,
    DoNotTrack,
    Checkout,
    Preference,
    Store,
}

/// <summary>What a <see cref="Telemetry"/> reads (upstream's <c>TelemetryOptions</c>).</summary>
internal sealed record TelemetryOptions
{
    /// <summary>The e2e version, sent with every event.</summary>
    public required string Version { get; init; }

    public Func<string, string?> Env { get; init; } = Environment.GetEnvironmentVariable;

    /// <summary>Whether the CLI runs from a source checkout of the repository, where nothing is sent.</summary>
    public bool Checkout { get; init; }

    /// <summary>The project directory the command runs in; hashed into the project id, never sent.</summary>
    public string? Cwd { get; init; }

    /// <summary>Where the preferences file lives; the platform default when null.</summary>
    public string? ConfigDir { get; init; }

    /// <summary>Carries the request (upstream's <c>fetch</c>); the default client when null.</summary>
    public HttpMessageHandler? Handler { get; init; }

    /// <summary>Where the notice and the debug output go; stderr when null.</summary>
    public Action<string>? Write { get; init; }

    /// <summary>Resolves the anonymous project id; the hashed root commit when null.</summary>
    public Func<string, Task<string?>>? ProjectId { get; init; }
}

/// <summary>
/// Anonymous usage telemetry for the CLI (upstream's <c>telemetry/telemetry.ts</c>).
/// One instance lives for one CLI invocation. Commands hand it events; at the end of the invocation <see cref="FlushAsync"/> sends them in a
/// single bounded request, so a command never waits on telemetry for more than the flush budget and never fails because of it. A long-lived
/// command (<c>e2e mcp</c>) sends what it has queued as it goes with <see cref="SendQueuedAsync"/>.
/// Off means off at every step. <c>E2E_TELEMETRY_DISABLED</c>, <c>DO_NOT_TRACK</c>, a source checkout of the repository, an
/// <c>e2e telemetry disable</c>, or a preferences directory that cannot be written each stop events from being queued, and the flush reads
/// the preferences file again before sending, so a choice saved from another terminal while the command ran wins too.
/// <c>E2E_TELEMETRY_DEBUG</c> prints every event to stderr instead of sending it.
/// Identity is deliberately weak: a random per-machine id from the preferences file, a random per-invocation session id, and a hashed
/// project id. In CI there is no preferences file and every run is attributed to the CI vendor; a platform that runs e2e for its users names
/// itself the same way with <c>E2E_TELEMETRY_FLEET</c>.
/// </summary>
internal sealed class Telemetry
{
    /// <summary>Bumped when what is collected changes enough that the notice must show again (upstream's <c>NOTICE_VERSION</c>).</summary>
    public const int NoticeVersion = 3;

    /// <summary>The longest a flush may hold the process; the project lookup and the request share it.</summary>
    private static readonly TimeSpan DefaultFlush = TimeSpan.FromSeconds(2);

    private readonly string _version;
    private readonly Func<string, string?> _env;
    private readonly string _cwd;
    private readonly string _configDir;
    private readonly HttpMessageHandler? _handler;
    private readonly Action<string> _write;
    private readonly Func<string, Task<string?>> _projectId;
    private readonly bool _checkout;
    private readonly string? _statedId;
    private readonly List<TelemetryEvent> _queue = [];
    private readonly Stopwatch _startedAt = Stopwatch.StartNew();
    private readonly HashSet<Task> _sending = [];
    private readonly Lock _gate = new();
    private (TelemetryStore? Store, bool Opened) _opened;
    private Task<string?>? _project;
    private (string Name, IReadOnlyList<string> Flags)? _command;
    private string? _failure;
    private int? _exitCode;

    public Telemetry(TelemetryOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _version = options.Version;
        _env = options.Env;
        _cwd = options.Cwd ?? Directory.GetCurrentDirectory();
        _configDir = options.ConfigDir ?? TelemetryStore.ConfigDir(_env);
        _handler = options.Handler;
        _write = options.Write ?? (text => Console.Error.Write(text));
        _projectId = options.ProjectId ?? (root => Project.AnonymousProjectIdAsync(root));
        _checkout = options.Checkout;
        _statedId = TelemetryEnvironment.StatedIdentity(_env);
    }

    /// <summary>Random per-invocation id, so one invocation's events can be grouped.</summary>
    public string SessionId { get; } = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));

    /// <summary>Why telemetry is off, or null when it is on.</summary>
    public TelemetryDisabledBy? DisabledBy
    {
        get
        {
            if (Env.Flag(_env, "E2E_TELEMETRY_DISABLED"))
            {
                return TelemetryDisabledBy.E2ETelemetryDisabled;
            }

            if (Env.Flag(_env, "DO_NOT_TRACK"))
            {
                return TelemetryDisabledBy.DoNotTrack;
            }

            if (_checkout)
            {
                return TelemetryDisabledBy.Checkout;
            }

            if (_statedId is not null)
            {
                return null;
            }

            var store = Store();
            if (store is null)
            {
                return TelemetryDisabledBy.Store;
            }

            return store.Enabled ? null : TelemetryDisabledBy.Preference;
        }
    }

    public bool Enabled => DisabledBy is null;

    /// <summary>The id events are attributed to: the fleet or CI vendor, else this machine's; null when off.</summary>
    public string? DistinctId => !Enabled ? null : _statedId ?? Store()?.AnonymousId;

    /// <summary><c>E2E_TELEMETRY_DEBUG</c>: print every event, send nothing.</summary>
    public bool Debug => Env.Flag(_env, "E2E_TELEMETRY_DEBUG");

    /// <summary>The preferences file, whether or not it exists yet.</summary>
    public string PreferencesPath => TelemetryStore.PreferencesPath(_configDir);

    /// <summary>
    /// Saves the user's choice. Returns the file it was saved to, or null when the file could not be written, in which case telemetry is off
    /// anyway because there is no store to attribute events with.
    /// </summary>
    public string? SetEnabled(bool value)
    {
        var store = Store();
        if (store is null)
        {
            return null;
        }

        return store.SaveEnabled(value) ? store.Path : null;
    }

    /// <summary>
    /// Prints the notice the first time this machine runs a version of it, and records that it did. Nothing in CI or a fleet, where the
    /// output is a log nobody is reading and there is no file to remember it in; nothing when off.
    /// </summary>
    public void Notice()
    {
        if (_statedId is not null || !Enabled)
        {
            return;
        }

        var store = Store();
        if (store is null || store.WasNotified(NoticeVersion))
        {
            return;
        }

        store.MarkNotified(NoticeVersion, Ids.Timestamp());
        _write(NoticeText());
    }

    /// <summary>
    /// Names the command this invocation runs. The CLI calls it as soon as it knows the subcommand, so a rejected flag still leaves a session
    /// of that command, and again with the flags once the action runs. A no-op when off.
    /// </summary>
    public void Session(string command, IReadOnlyList<string>? flags = null)
    {
        if (!Enabled)
        {
            return;
        }

        _command = (command, flags ?? []);
        LookUpProject();
    }

    /// <summary><c>--help</c> and <c>--version</c> print and exit before the command runs, so they are no session of it.</summary>
    public void DiscardSession() => _command = null;

    /// <summary>The runner code of the failure that ended the command before it could run; the first is the one that did.</summary>
    public void FailSession(string code) => _failure ??= code;

    /// <summary>The exit code the process leaves with; the entry point knows it last.</summary>
    public void EndSession(int exitCode) => _exitCode = exitCode;

    /// <summary>Queues one event for the flush; a no-op when off.</summary>
    public void Record(TelemetryEvent telemetryEvent)
    {
        ArgumentNullException.ThrowIfNull(telemetryEvent);
        if (!Enabled)
        {
            return;
        }

        lock (_gate)
        {
            _queue.Add(telemetryEvent);
        }

        LookUpProject();
    }

    /// <summary>
    /// Sends everything queued in one request, or prints it under debug, and waits for the sends <see cref="SendQueuedAsync"/> started. One
    /// deadline covers the project lookup still running and the request; a lost batch is the accepted cost of a command that never waits on
    /// telemetry.
    /// </summary>
    public async Task FlushAsync(TimeSpan? maxWait = null)
    {
        List<TelemetryEvent> events = [.. SessionEvent()];
        lock (_gate)
        {
            events.AddRange(_queue);
            _queue.Clear();
        }

        _command = null;
        Task[] pending;
        lock (_gate)
        {
            pending = [.. _sending];
        }

        await Task.WhenAll([SendAsync(events, maxWait ?? DefaultFlush), .. pending]).ConfigureAwait(false);
    }

    /// <summary>
    /// Sends what is queued now, without the session event, which only the flush at the end can complete. For a command that runs until its
    /// client goes away; the caller need not wait, the flush does.
    /// </summary>
    public Task SendQueuedAsync(TimeSpan? maxWait = null)
    {
        List<TelemetryEvent> events;
        lock (_gate)
        {
            events = [.. _queue];
            _queue.Clear();
        }

        var sending = SendAsync(events, maxWait ?? DefaultFlush);
        lock (_gate)
        {
            _sending.Add(sending);
        }

        return sending.ContinueWith(
            _ =>
            {
                lock (_gate)
                {
                    _sending.Remove(sending);
                }
            },
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default
        );
    }

    /// <summary>The one-time notice: what is collected, and the two ways out.</summary>
    private static string NoticeText() =>
        string.Join(
            "\n",
            "e2e collects anonymous usage telemetry to improve the framework: the command, the versions, the OS, and summaries of runs and MCP sessions. Never test names, app data, or credentials.",
            "Opt out with e2e telemetry disable or E2E_TELEMETRY_DISABLED=1. What is sent: "
                + DocsUrl.Root
                + "/docs/telemetry",
            "",
            ""
        );

    /// <summary>Opened on first use, so <c>--version</c> and <c>--help</c> never touch the disk; null when the file cannot exist.</summary>
    private TelemetryStore? Store()
    {
        if (!_opened.Opened)
        {
            _opened = (TelemetryStore.Open(_configDir), true);
        }

        return _opened.Store;
    }

    /// <summary>Git is asked for the project id now, while the command runs, so the flush at the end waits on the network alone.</summary>
    private void LookUpProject() => _project ??= Task.Run(() => _projectId(_cwd));

    /// <summary>The session event, first in the batch; absent for an invocation that never reached a command.</summary>
    private IEnumerable<TelemetryEvent> SessionEvent()
    {
        if (_command is not { } command)
        {
            return [];
        }

        SessionEnd? ended = _exitCode is { } code
            ? new SessionEnd(code, _failure, _startedAt.Elapsed.TotalMilliseconds)
            : null;
        return [Events.CliSessionEvent(command.Name, command.Flags, ended)];
    }

    /// <summary>Sends <paramref name="events"/> in one bounded request, or prints them under debug; nothing when off.</summary>
    private async Task SendAsync(IReadOnlyList<TelemetryEvent> events, TimeSpan maxWait)
    {
        if (events.Count == 0)
        {
            return;
        }

        // A choice saved from another process while this command ran wins over the snapshot taken at its start.
        var store = _statedId is null ? Store() : null;
        store?.Reload();

        // Null when off; nothing is sent that cannot be attributed.
        var distinctId = DistinctId;
        if (distinctId is null)
        {
            return;
        }

        using var deadline = new CancellationTokenSource(maxWait);
        var project = await RaceAsync(_project, deadline.Token).ConfigureAwait(false);
        var environment = TelemetryEnvironment.Collect(_env, _version);

        // The debug output and the request body are the same objects, so what E2E_TELEMETRY_DEBUG shows is what would have been sent.
        var items = events
            .Select(item =>
            {
                var properties = new JsonObject();
                foreach (var (name, value) in environment)
                {
                    properties[name] = value?.DeepClone();
                }

                // Null for a fleet or CI, where no machine persists.
                properties["first_run"] = store?.Fresh;
                properties["days_since_first_run"] = store?.AgeDays();
                foreach (var (name, value) in item.Properties)
                {
                    properties[name] = value?.DeepClone();
                }

                properties["distinct_id"] = distinctId;
                properties["project_id"] = project;
                properties["session_id"] = SessionId;
                properties["$lib"] = "e2e";
                properties["$lib_version"] = _version;

                // Anonymous events: PostHog keeps no person profile for the id, and derives no location from the request address.
                properties["$process_person_profile"] = false;
                properties["$geoip_disable"] = true;
                return new PostHogEvent(item.Name, item.At ?? Ids.Timestamp(), properties);
            })
            .ToList();
        if (Debug)
        {
            foreach (var item in items)
            {
                _write("[telemetry] " + item.ToJson().ToJsonString() + "\n");
            }

            return;
        }

        using var client = _handler is null ? new HttpClient() : new HttpClient(_handler, disposeHandler: false);
        await PostHog.PostBatchAsync(items, client, deadline.Token).ConfigureAwait(false);
    }

    /// <summary>The project id, or null when the lookup outlives the deadline; whatever loses the race is abandoned.</summary>
    private static async Task<string?> RaceAsync(Task<string?>? lookup, CancellationToken deadline)
    {
        if (lookup is null)
        {
            return null;
        }

        var expired = new TaskCompletionSource();
        await using var registration = deadline.Register(() => expired.TrySetResult());
        var winner = await Task.WhenAny(lookup, expired.Task).ConfigureAwait(false);
        if (winner != lookup)
        {
            return null;
        }

        try
        {
            return await lookup.ConfigureAwait(false);
        }
        catch (Exception cause) when (cause is not OperationCanceledException)
        {
            return null;
        }
    }
}
