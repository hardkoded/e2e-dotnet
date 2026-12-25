// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections;

namespace E2E;

/// <summary>Context passed to a service's <see cref="Service.Start"/> function (upstream's <c>ServiceStartContext</c>, <c>types/services.ts</c>).</summary>
/// <param name="Signal">
/// Cancelled when: startup is cancelled, another service fails while this one is still starting, or the service does not yield within
/// <see cref="Service.StartupTimeout"/> (60 seconds by default); the code after <c>yield</c> does not finish within
/// <see cref="Service.ShutdownTimeout"/> (10 seconds by default); or Ctrl+C is pressed a second time in <c>e2e run</c> or
/// <c>e2e explore</c>, during the tests or while services are stopping. Upstream's <c>signal</c>, an <c>AbortSignal</c>.
/// </param>
/// <param name="Services">
/// The values of the services in <see cref="Service.Needs"/>, keyed by name (upstream's <c>services</c>). A service the start function does not
/// list has no entry.
/// </param>
public sealed record ServiceStartContext(CancellationToken Signal, ServiceValues Services)
{
    // Completes once the services started together with this one ran their first code (.NET-only: upstream's event loop runs all of it
    // before any I/O of one of them completes).
    internal Task Launched { get; init; } = Task.CompletedTask;

    private static readonly Action<string> s_noNotice = static _ => { };
    private static readonly Action<Exception> s_noFail = static _ => { };
    private IReadOnlyDictionary<string, string?>? _env;

    /// <summary>The absolute project root directory (upstream's <c>projectRoot</c>). Resolve relative paths against it. Unset, the current directory.</summary>
    public string ProjectRoot { get; init; } = Directory.GetCurrentDirectory();

    /// <summary>
    /// The environment variables of the runner (upstream's <c>env</c>): the environment the run resolves against, such as
    /// <c>E2EFixture.RunEnvironment</c> when a fixture overrides it; this process's when the run sets none.
    /// </summary>
    public IReadOnlyDictionary<string, string?> Env
    {
        get => _env ??= ManagedProcess.ProcessEnvironment();
        init => _env = value;
    }

    /// <summary>Emits a one-line progress or diagnostic notice for this service (upstream's <c>notice</c>). Keep secrets out of it.</summary>
    public Action<string> Notice { get; init; } = s_noNotice;

    /// <summary>
    /// Reports a failure the service cannot recover from after it yielded, such as its process exiting (upstream's <c>fail</c>). Ignored before
    /// the yield, after the first report, and once the service stops. <c>e2e mcp</c> then starts the service again for the next open. A test run
    /// does not: the targets that depend on the service run no more tests, and their tests fail with <c>APP_UNREACHABLE</c>.
    /// </summary>
    public Action<Exception> Fail { get; init; } = s_noFail;

    // A notice with its level, for `server()`, which alone says which of its lines are warnings (upstream's `ServerStartContext`, internal
    // there too). Null on a context the runner did not make, which hears every line through Notice.
    // `For` is the Notice it goes with: a service that wraps `server()` and replaces Notice hears every line through its own.
    internal (Action<string> For, Action<string, Reports.NoticeLevel> Say)? LeveledNotice { get; init; }

    // Counts the service as live before its yield, for one whose failure can arrive before the runner sees the yield (.NET-only: upstream's event
    // loop cannot run a report in between).
    internal Action Publishing { get; init; } = static () => { };

    // The service's process ended, before its output is read and Fail says why (upstream's pool hears of the exit at once).
    internal Action Exiting { get; init; } = static () => { };

    // Whether the run is in CI, as the config resolved it; null reads it from Env.
    internal bool? Ci { get; init; }

    /// <summary>A context for a service that needs no other service.</summary>
    public ServiceStartContext(CancellationToken signal)
        : this(signal, ServiceValues.Empty) { }
}

/// <summary>
/// A dependency of the app under test (like an email API, an OAuth provider, or a database) started before the tests and stopped at the
/// end of the run (upstream's <c>Service</c>, <c>types/services.ts</c>). One instance is shared across the run. Build one with
/// <see cref="Define.DefineService{TValue}"/>.
/// </summary>
public sealed class Service
{
    internal Service(
        Func<ServiceStartContext, IAsyncEnumerable<object>> start,
        TimeSpan? startupTimeout,
        TimeSpan? shutdownTimeout,
        bool? autoStart = null,
        IReadOnlyDictionary<string, Service>? needs = null
    )
    {
        Needs = needs ?? s_noNeeds;
        Start = start;
        StartupTimeout = startupTimeout;
        ShutdownTimeout = shutdownTimeout;
        AutoStart = autoStart;
    }

    private static readonly IReadOnlyDictionary<string, Service> s_noNeeds = new Dictionary<string, Service>();

    /// <summary>
    /// The services this service uses (upstream's <c>needs</c>), keyed by the names they have in the config's <c>services</c>. Each value is the
    /// same object the config has under that name. They start before this service, even with <c>autoStart: false</c>, and stop after it;
    /// <see cref="Start"/> gets their values in <see cref="ServiceStartContext.Services"/>.
    /// </summary>
    public IReadOnlyDictionary<string, Service> Needs { get; }

    /// <summary>Whether the service starts on its own (upstream's <c>autoStart</c>): <c>null</c> means it does (default <c>true</c>). When <c>false</c>, the service starts only for the targets that list its name in <c>needs</c>, and its value is only visible to those targets.</summary>
    public bool? AutoStart { get; }

    /// <summary>Whether the service starts on its own (<see cref="AutoStart"/> is not <c>false</c>).</summary>
    public bool StartsOnItsOwn => AutoStart != false;

    /// <summary>
    /// How long <see cref="Start"/> gets to yield after the services in <see cref="Needs"/> are ready (default 60 seconds). If it times
    /// out, the signal is cancelled and startup fails with <c>SERVICE_START_FAILED</c>.
    /// </summary>
    public TimeSpan? StartupTimeout { get; }

    /// <summary>
    /// How long the code after <c>yield</c> gets to finish (default 10 seconds). When the timeout passes, the signal is cancelled and the
    /// runner stops waiting.
    /// </summary>
    public TimeSpan? ShutdownTimeout { get; }

    /// <summary>
    /// Starts the dependency and stops it when it is no longer needed: an async iterator that yields the service value once. The config and the
    /// tests receive it. Upstream's <c>start</c>, an async generator.
    /// </summary>
    public Func<ServiceStartContext, IAsyncEnumerable<object>> Start { get; }
}

/// <summary>
/// The values the configured services yielded, keyed by name (upstream's <c>ServiceValues</c>, <c>types/services.ts</c>): what the
/// <c>services</c> fixture holds and what a <c>server()</c> function receives. A service the config sets to nothing has no entry.
/// </summary>
public sealed class ServiceValues : IReadOnlyDictionary<string, object>
{
    /// <summary>No services.</summary>
    public static ServiceValues Empty { get; } = new(new Dictionary<string, object>());

    private readonly Dictionary<string, object> _values;
    private readonly Action<string>? _onRead;
    private readonly Action? _onReadAll;

    internal ServiceValues(Dictionary<string, object> values) => _values = values;

    private ServiceValues(Dictionary<string, object> values, Action<string>? onRead, Action? onReadAll)
    {
        _values = values;
        _onRead = onRead;
        _onReadAll = onReadAll;
    }

    /// <summary>
    /// The same values, reporting each key read and each listing (upstream's recording <c>Proxy</c> over the service values): an app
    /// command's <c>env</c> function reads through it so the command holds the services it read.
    /// </summary>
    internal static ServiceValues Recording(ServiceValues values, Action<string> onRead, Action onReadAll)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(onRead);
        ArgumentNullException.ThrowIfNull(onReadAll);
        return new ServiceValues(values._values, onRead, onReadAll);
    }

    /// <inheritdoc />
    public int Count
    {
        get
        {
            _onReadAll?.Invoke();
            return _values.Count;
        }
    }

    /// <inheritdoc />
    public IEnumerable<string> Keys
    {
        get
        {
            _onReadAll?.Invoke();
            return _values.Keys;
        }
    }

    /// <inheritdoc />
    public IEnumerable<object> Values
    {
        get
        {
            _onReadAll?.Invoke();
            return _values.Values;
        }
    }

    /// <inheritdoc />
    public object this[string key]
    {
        get
        {
            _onRead?.Invoke(key);
            return _values[key];
        }
    }

    /// <summary>The value service <paramref name="name"/> yielded, as the type its <c>DefineService</c> yields.</summary>
    /// <exception cref="KeyNotFoundException">No service has that name.</exception>
    public TValue Get<TValue>(string name)
        where TValue : class
    {
        _onRead?.Invoke(name);
        return _values.TryGetValue(name, out var value)
            ? (TValue)value
            : throw new KeyNotFoundException(
                "no service named \""
                    + name
                    + "\"; services: "
                    + (_values.Count == 0 ? "none" : string.Join(", ", _values.Keys))
            );
    }

    /// <inheritdoc />
    public bool ContainsKey(string key)
    {
        _onRead?.Invoke(key);
        return _values.ContainsKey(key);
    }

    /// <inheritdoc />
    public bool TryGetValue(string key, out object value)
    {
        _onRead?.Invoke(key);
        return _values.TryGetValue(key, out value!);
    }

    /// <inheritdoc />
    public IEnumerator<KeyValuePair<string, object>> GetEnumerator()
    {
        _onReadAll?.Invoke();
        return _values.GetEnumerator();
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>Config file helpers (upstream's <c>config/define.ts</c>).</summary>
public static partial class Define
{
    /// <summary>
    /// Defines a service (upstream's <c>defineService</c>). <paramref name="start"/> is an async iterator: the code before its
    /// <c>yield return</c> starts the dependency, the yielded object is the service value the config and the tests receive, and the code after
    /// it (a <c>finally</c> block) stops it. Yield exactly once.
    /// </summary>
    /// <param name="start">The async iterator.</param>
    /// <param name="startupTimeout">How long it gets to yield (default 60 seconds).</param>
    /// <param name="shutdownTimeout">How long the code after the yield gets to finish (default 10 seconds).</param>
    /// <param name="autoStart">Whether the service starts on its own (default <c>true</c>); <c>false</c> means the service starts only for the targets that list its name in <c>needs</c>, or when a service that starts needs it.</param>
    /// <param name="needs">
    /// The services this service uses, keyed by the names they have in the config's <c>services</c>; each value must be the same object the config has under that name. They start first and stop last, and <c>start</c> receives their values.
    /// </param>
    public static Service DefineService<TValue>(
        Func<ServiceStartContext, IAsyncEnumerable<TValue>> start,
        TimeSpan? startupTimeout = null,
        TimeSpan? shutdownTimeout = null,
        bool? autoStart = null,
        IReadOnlyDictionary<string, Service>? needs = null
    )
        where TValue : class
    {
        ArgumentNullException.ThrowIfNull(start);
        return new Service(context => Widen(start(context)), startupTimeout, shutdownTimeout, autoStart, needs);
    }

    private static async IAsyncEnumerable<object> Widen<TValue>(IAsyncEnumerable<TValue> source)
        where TValue : class
    {
        await foreach (var value in source.ConfigureAwait(false))
        {
            yield return value;
        }
    }
}
