// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Reports;

namespace E2E.Engine.Protocol;

/// <summary>
/// The server half of the engine protocol: <see cref="ServeEngineAsync(EngineHandle, MessageStreams?)"/> answers the protocol with an engine
/// built by <see cref="E2E.Engine.EngineManifest.DefineEngine"/>, so any engine written in .NET can run in a process of its own. An engine in another
/// language implements the same messages; this file is their reference implementation. Upstream's <c>engine/protocol/server.ts</c>.
/// </summary>
/// <remarks>.NET-only holder name: C# has no free functions.</remarks>
public static class ProtocolServer
{
    /// <summary>
    /// Serves <paramref name="engine"/> over one connection until the client sends <c>exit</c> or the streams close. Completes once the
    /// connection is closed; a server process then exits. Defaults to the process's stdin and stdout, the transport a client's
    /// <see cref="SpawnTransport"/> opens: keep the engine's own logging on stderr. Upstream's <c>serveEngine</c>.
    /// </summary>
    public static Task ServeEngineAsync(EngineHandle engine, MessageStreams? streams = null)
    {
        ArgumentNullException.ThrowIfNull(engine);
        return new EngineServer(engine, null, streams ?? ProcessStreams()).Closed;
    }

    /// <summary>
    /// <see cref="ServeEngineAsync(EngineHandle, MessageStreams?)"/> with a factory that builds the engine from the client's
    /// <c>initializationOptions</c>.
    /// </summary>
    public static Task ServeEngineAsync(Func<JsonNode?, Task<EngineHandle>> factory, MessageStreams? streams = null)
    {
        ArgumentNullException.ThrowIfNull(factory);
        return new EngineServer(null, factory, streams ?? ProcessStreams()).Closed;
    }

    private static MessageStreams ProcessStreams() => new(Console.OpenStandardInput(), Console.OpenStandardOutput());

    /// <summary>The attempt a worker connection runs, between <c>startAttempt</c> and <c>endAttempt</c>.</summary>
    private sealed record ServedAttempt(string AttemptId)
    {
        /// <summary>Ids of the signals first seen during the attempt, forgotten when it ends.</summary>
        public HashSet<int> Signals { get; } = [];
    }

    private sealed class EngineServer
    {
        /// <summary>The most early <c>$/abort</c>s kept for ids no request carried yet.</summary>
        private const int MaxEarlyAborts = 1024;

        /// <summary>The longest a closing connection waits for the engine's cancellation callbacks.</summary>
        private static readonly TimeSpan CloseWait = TimeSpan.FromSeconds(5);

        private readonly EngineHandle? _source;
        private readonly Func<JsonNode?, Task<EngineHandle>>? _factory;
        private readonly Connection _connection;
        private readonly ManualResetEventSlim _ready = new();
        private readonly SemaphoreSlim _initializing = new(1, 1);
        private readonly object _gate = new();
        private readonly Dictionary<int, CancellationTokenSource> _signals = [];

        /// <summary>Ids whose <c>$/abort</c> arrived before any request carried them. The client encodes a signal before it queues the request, so a token canceled in between sends its abort first.</summary>
        private readonly HashSet<int> _earlyAborts = [];
        private readonly Queue<int> _earlyAbortOrder = [];

        /// <summary>The <c>derived</c> option of each <c>resolveSecret</c> in flight, by the id the client asks back with.</summary>
        private readonly Dictionary<int, ResolveSecretOptions> _derivations = [];

        private readonly TaskCompletionSource _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly List<Task> _aborts = [];
        private int _nextDerivation = 1;
        private EngineHandle? _engine;
        private ServedAttempt? _attempt;
        private volatile bool _shutdown;
        private bool _connectionClosed;

        public EngineServer(EngineHandle? engine, Func<JsonNode?, Task<EngineHandle>>? factory, MessageStreams streams)
        {
            _source = engine;
            _factory = factory;
            _connection = new Connection(
                streams,
                new ConnectionOptions
                {
                    EncodeError = cause => Protocol.EncodeError(cause),
                    OnClose = reason =>
                    {
                        // A client that vanished cannot abort what it started; one that shut down cleanly has nothing left running,
                        // and its signals stay as it left them.
                        lock (_gate)
                        {
                            if (!_shutdown)
                            {
                                foreach (var source in _signals.Values)
                                {
                                    Abort(source);
                                }
                            }

                            _signals.Clear();
                            _earlyAborts.Clear();
                            _earlyAbortOrder.Clear();
                            _connectionClosed = true;
                        }

                        _ = CloseAsync();
                    },
                    Requests = new Dictionary<string, Func<JsonNode?, Task<JsonNode?>>>
                    {
                        ["initialize"] = InitializeAsync,
                        ["attempt/deriveSecret"] = DeriveSecretAsync,
                        ["shutdown"] = _ =>
                        {
                            _shutdown = true;
                            return Task.FromResult<JsonNode?>(null);
                        },
                    },
                    Notifications = new Dictionary<string, Action<JsonNode?>>
                    {
                        ["initialized"] = _ => { },
                        ["exit"] = _ => Link.Close("the client sent exit"),
                        ["$/abort"] = parameters =>
                        {
                            var abort = WireCodec.Read<AbortParams>(parameters);
                            lock (_gate)
                            {
                                // A token carries no reason, so the client's reason does not cross: the engine sees a plain cancellation.
                                // The removal and the abort are one step, so a close never sees the source gone and its abort not yet tracked.
                                if (_signals.Remove(abort.Id, out var source))
                                {
                                    Abort(source);
                                }
                                else if (!_connectionClosed && _earlyAborts.Add(abort.Id))
                                {
                                    // Not referenced yet: keep the abort until the first request carrying the id arrives. An id no request
                                    // ever carries (its signal ended with its attempt) is dropped once the newest entries fill the cap.
                                    _earlyAbortOrder.Enqueue(abort.Id);
                                    // The order also holds ids a request already consumed, so only the pending count is bounded; a
                                    // dequeued id that is gone from the set evicts nothing.
                                    while (_earlyAborts.Count > MaxEarlyAborts)
                                    {
                                        _earlyAborts.Remove(_earlyAbortOrder.Dequeue());
                                    }

                                    if (_earlyAbortOrder.Count > 2 * MaxEarlyAborts)
                                    {
                                        var pending = _earlyAbortOrder.Where(_earlyAborts.Contains).ToArray();
                                        _earlyAbortOrder.Clear();
                                        foreach (var id in pending)
                                        {
                                            _earlyAbortOrder.Enqueue(id);
                                        }
                                    }
                                }
                            }
                        },
                    },
                }
            );
            _ready.Set();
        }

        /// <summary>Settles once the connection is closed.</summary>
        public Task Closed => _closed.Task;

        /// <summary>
        /// The connection, once the constructor stored it: its read loop starts inside its own constructor, so the first message can be
        /// handled before the assignment returns.
        /// </summary>
        private Connection Link
        {
            get
            {
                _ready.Wait();
                return _connection;
            }
        }

        /// <summary>
        /// Completes <see cref="Closed"/> once the cancellation callbacks every abort started ran, or <c>CloseWait</c> passed: a server process
        /// that exits on it must not do so before the engine's callbacks ran, and one that never returns must not keep the server from ending.
        /// </summary>
        private async Task CloseAsync()
        {
            try
            {
                await Task.WhenAny(Task.WhenAll(PendingAborts()), Task.Delay(CloseWait)).ConfigureAwait(false);
            }
            finally
            {
                _closed.TrySetResult();
            }
        }

        /// <summary>
        /// Cancels a source and tracks the callbacks. <c>CancelAsync</c> marks the token canceled before it returns and runs the callbacks off the
        /// read loop, so one that waits for a response only that loop can read cannot block it. Called with <c>_gate</c> held. Upstream's
        /// <c>controller.abort()</c>.
        /// </summary>
        private void Abort(CancellationTokenSource source)
        {
            // A connection that lives across many attempts must not keep the aborts that have finished.
            _aborts.RemoveAll(task => task.IsCompleted);
            _aborts.Add(ObserveAsync(source.CancelAsync()));
        }

        private Task[] PendingAborts()
        {
            lock (_gate)
            {
                _aborts.RemoveAll(task => task.IsCompleted);
                return [.. _aborts];
            }
        }

        private static async Task ObserveAsync(Task aborting)
        {
            try
            {
                await aborting.ConfigureAwait(false);
            }
            catch (Exception cause)
            {
                // A callback the engine registered threw: that is its failure, and it must not stop the server from closing. Stdout
                // carries the protocol, so it is reported on stderr.
                Console.Error.WriteLine($"an engine's cancellation callback threw: {cause.Message}");
            }
        }

        private static string Lower(string name) => char.ToLowerInvariant(name[0]) + name[1..];

        /// <summary>An operation's result as JSON: a snapshot's pixels as base64, a screenshot as the path the engine wrote.</summary>
        private static JsonNode? EncodeResult(OperationMethod spec, object? value) =>
            spec.Member switch
            {
                "observe" => WireCodec.Write(Protocol.EncodeSnapshot((EngineSnapshot)value!)),
                "state.capture" => WireCodec.EncodeState((EngineState)value!),
                "artifacts.screenshot" => new JsonObject { ["path"] = (string?)value },
                "artifacts.stopVideo" => WireCodec.EncodeVideoSegments((IReadOnlyList<VideoSegment>)value!),
                _ => value is null ? null : WireCodec.Write(value),
            };

        private static async Task<object?> InvokeAsync(Delegate member, object?[] arguments)
        {
            // Hooks run off the read loop, so one that blocks cannot keep it from reading `$/abort` or a response.
            await Task.Yield();
            Task task;
            try
            {
                task = (Task)member.DynamicInvoke(arguments)!;
            }
            catch (TargetInvocationException cause) when (cause.InnerException is not null)
            {
                ExceptionDispatchInfo.Capture(cause.InnerException).Throw();
                throw;
            }

            await task.ConfigureAwait(false);
            // The declared result decides: a hook declared to return a bare Task has no result, whatever Task it happened to return.
            var declared = member.GetType().GetGenericArguments()[^1];
            return declared.IsGenericType && declared.GetGenericTypeDefinition() == typeof(Task<>)
                ? task.GetType().GetProperty("Result")!.GetValue(task)
                : null;
        }

        private static IReadOnlyDictionary<string, string?> ReadEnv(JsonNode? env) =>
            env is JsonObject obj
                ? obj.ToDictionary(
                    entry => entry.Key,
                    entry => entry.Value is JsonValue value && value.TryGetValue<string>(out var text) ? text : null
                )
                : new Dictionary<string, string?>();

        private async Task<JsonNode?> InitializeAsync(JsonNode? parameters)
        {
            var version = parameters?["protocolVersion"];
            if (
                version is not JsonValue number
                || !number.TryGetValue<int>(out var asked)
                || asked != Protocol.EngineProtocolVersion
            )
            {
                throw new RpcException(
                    new RpcErrorObject(
                        RpcErrors.InvalidRequest,
                        $"this engine server speaks protocol {Protocol.EngineProtocolVersion}; the client asked for {version?.ToJsonString() ?? "none"}"
                    )
                );
            }

            await _initializing.WaitAsync().ConfigureAwait(false);
            try
            {
                await BuildEngineAsync(parameters).ConfigureAwait(false);
            }
            finally
            {
                _initializing.Release();
            }

            return new JsonObject
            {
                ["protocolVersion"] = Protocol.EngineProtocolVersion,
                ["manifest"] = WireCodec.Write(ProtocolManifest.DescribeEngine(_engine!)),
            };
        }

        private async Task BuildEngineAsync(JsonNode? parameters)
        {
            if (_engine is null)
            {
                var engine = _source
                    ?? await Task.Run(() => _factory!(parameters!["initializationOptions"])).ConfigureAwait(false)
                    ?? throw new InvalidOperationException(
                        "the engine factory must return an EngineManifest.DefineEngine handle"
                    );
                if (engine.SpiVersion != E2E.Engine.EngineManifest.SpiVersion)
                {
                    throw new InvalidOperationException($"engine \"{engine.Name}\" declares an unsupported spiVersion");
                }

                _engine = engine;
                Register(engine);
            }
        }

        private async Task<JsonNode?> DeriveSecretAsync(JsonNode? parameters)
        {
            var asked = WireCodec.Read<DeriveSecretParams>(parameters);
            ResolveSecretOptions? derive;
            lock (_gate)
            {
                _derivations.TryGetValue(asked.Derivation, out derive);
            }

            if (derive is null)
            {
                throw new InvalidOperationException(
                    $"no secret is being resolved as derivation {asked.Derivation.ToString(System.Globalization.CultureInfo.InvariantCulture)}"
                );
            }

            // Off the reader: a derivation that waits on a device must not keep the connection from reading `$/abort` or its end.
            var values = await Task.Run(() => Secrecy.DeriveAsync(derive, asked.Plaintext)).ConfigureAwait(false);
            return new JsonObject { ["values"] = WireCodec.Write(values) };
        }

        /// <summary>
        /// Registers one request handler per method <paramref name="engine"/> answers. The attempt hooks are always answered: the server
        /// tracks the attempt for its callbacks and signals whether or not the engine has hooks of its own.
        /// </summary>
        private void Register(EngineHandle engine)
        {
            foreach (var method in Protocol.EngineMethods)
            {
                var spec = Protocol.Methods[method];
                var member = Protocol.EngineMember(
                    engine,
                    spec switch
                    {
                        OperationMethod operation => operation.Member,
                        LifecycleMethod lifecycle => lifecycle.Member,
                        _ => string.Empty,
                    }
                );
                if (member is null && !Protocol.ServedMethods.Contains(method))
                {
                    continue;
                }

                Link.OnRequest(
                    method,
                    spec switch
                    {
                        OperationMethod operation => async parameters =>
                            EncodeResult(
                                operation,
                                await InvokeAsync(member!, OperationArgs(operation, parameters)).ConfigureAwait(false)
                            ),
                        LifecycleMethod lifecycle => parameters => LifecycleAsync(lifecycle.Member, member, parameters),
                        _ => throw new InvalidOperationException($"unknown method kind for {method}"),
                    }
                );
            }
        }

        /// <summary>The member's arguments, in order, read off its params by name.</summary>
        private object?[] OperationArgs(OperationMethod spec, JsonNode? parameters) =>
            [.. spec.Args.Select(name => OperationArg(spec, name, parameters?[name]))];

        /// <summary>The <c>options</c> of <c>artifacts/screenshot</c>: <c>{ fullPage: true, clip? }</c> as the engine's options; null when the call has none.</summary>
        private static EngineScreenshotOptions? ScreenshotOptions(JsonNode? value)
        {
            if (value is not JsonObject options)
            {
                return null;
            }

            return new EngineScreenshotOptions(
                options["clip"] is JsonObject clip
                    ? new BoundingBox(
                        (double)clip["x"]!,
                        (double)clip["y"]!,
                        (double)clip["width"]!,
                        (double)clip["height"]!
                    )
                    : null
            );
        }

        private object? OperationArg(OperationMethod spec, string name, JsonNode? value) =>
            name switch
            {
                "operation" => Operation(WireCodec.Read<WireOperation>(value)),
                "options" when spec.Member == "artifacts.screenshot" => ScreenshotOptions(value),
                "options" when spec.Member == "observe" => value is null ? null : WireCodec.Read<ObserveOptions>(value),
                "options" => value?["replace"] is { } replace && (bool)replace,
                "ref" => WireCodec.Read<NodeRef>(value),
                "properties" => WireCodec.Read<string[]>(value),
                "expression" => WireCodec.DecodeExpression(value),
                "action" when spec.Member == "perform" => WireCodec.DecodeLocatorAction(value),
                "action" => WireCodec.DecodePointerAction(value),
                "point" => WireCodec.Read<Point>(value),
                "state" => WireCodec.Read<EngineState>(value),
                "size" => WireCodec.Read<ViewportSize>(value),
                "index" => (int)value!,
                "label" => value is JsonValue text && text.TryGetValue<string>(out var label) ? label : null,
                _ => (string)value!,
            };

        private async Task<JsonNode?> LifecycleAsync(string member, Delegate? hook, JsonNode? parameters)
        {
            void Log(string line) => Link.Notify("engine/log", new JsonObject { ["line"] = line });

            switch (member)
            {
                case "prepare":
                    return WireCodec.Write(
                        (EnginePrepareResult?)
                            await InvokeAsync(hook!, [Prepare(parameters, Log, Signal(parameters))])
                                .ConfigureAwait(false)
                    );
                case "finish":
                    await InvokeAsync(hook!, [Finish(parameters, Log, Signal(parameters))]).ConfigureAwait(false);
                    return null;
                case "doctor":
                    var checks =
                        (IReadOnlyList<EngineDoctorCheck>)
                            (
                                await InvokeAsync(hook!, [Doctor(parameters, Log, Signal(parameters))])
                                    .ConfigureAwait(false)
                            )!;
                    return WireCodec.Write(checks);
                case "init":
                    await InvokeAsync(hook!, [Init(parameters, Log, Signal(parameters))]).ConfigureAwait(false);
                    return null;
                case "startAttempt":
                    var attemptId = WireText(parameters, "attemptId");
                    lock (_gate)
                    {
                        _attempt = new ServedAttempt(attemptId);
                    }

                    var context = AttemptContext(
                        attemptId,
                        WireText(parameters, "artifactsDir"),
                        Signal(parameters),
                        parameters?["screens"] is { } screens && (bool)screens
                    );
                    if (hook is not null)
                    {
                        await InvokeAsync(hook, [context]).ConfigureAwait(false);
                    }

                    return null;
                case "settleAttempt":
                    await InvokeAsync(hook!, [Cleanup(parameters)]).ConfigureAwait(false);
                    return null;
                case "endAttempt":
                    // A hook that outlived its budget settles after the next attempt started: it retires only the attempt it ended.
                    ServedAttempt? ending;
                    lock (_gate)
                    {
                        ending = _attempt;
                    }

                    try
                    {
                        if (hook is not null)
                        {
                            await InvokeAsync(hook, [Cleanup(parameters)]).ConfigureAwait(false);
                        }
                    }
                    finally
                    {
                        lock (_gate)
                        {
                            foreach (var id in ending?.Signals ?? [])
                            {
                                _signals.Remove(id);
                            }

                            if (ReferenceEquals(_attempt, ending))
                            {
                                _attempt = null;
                            }
                        }
                    }

                    return null;
                case "dispose":
                    var reuse = parameters?["reuseSignal"] is { } wire ? WireCodec.Read<WireSignal>(wire) : null;
                    await InvokeAsync(hook!, [Dispose(parameters, reuse)]).ConfigureAwait(false);
                    return null;
                default:
                    throw new InvalidOperationException($"unknown lifecycle member {member}");
            }
        }

        private static string WireText(JsonNode? parameters, string name) =>
            parameters?[name] is JsonValue value && value.TryGetValue<string>(out var text)
                ? text
                : throw new JsonException($"\"{name}\" must be a string");

        private static bool Headed(JsonNode? parameters) => parameters?["headed"] is { } headed && (bool)headed;

        private static string? HostId(JsonNode? parameters) =>
            parameters?["hostId"] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

        private static EngineAppInfo? ReadApp(JsonNode? parameters) =>
            parameters?["app"] is { } app ? WireCodec.Read<EngineAppInfo>(app) : null;

        private static EnginePrepareInfo Prepare(JsonNode? parameters, Action<string> log, CancellationToken signal) =>
            new()
            {
                HostId = HostId(parameters),
                RunId = WireText(parameters, "runId"),
                TargetName = WireText(parameters, "targetName"),
                Slots = (int)parameters!["slots"]!,
                App = ReadApp(parameters),
                Env = ReadEnv(parameters["env"]),
                ProjectRoot =
                    parameters["projectRoot"] is JsonValue root && root.TryGetValue<string>(out var path) ? path : null,
                Headed = Headed(parameters),
                Log = log,
                Signal = signal,
            };

        private static EngineFinishInfo Finish(JsonNode? parameters, Action<string> log, CancellationToken signal) =>
            new()
            {
                HostId = HostId(parameters),
                RunId = WireText(parameters, "runId"),
                TargetName = WireText(parameters, "targetName"),
                Env = ReadEnv(parameters!["env"]),
                Log = log,
                Signal = signal,
                CleanupTimeout = TimeSpan.FromMilliseconds((double)parameters["timeoutMs"]!),
            };

        private static EngineDoctorInfo Doctor(JsonNode? parameters, Action<string> log, CancellationToken signal) =>
            new()
            {
                TargetName = WireText(parameters, "targetName"),
                ProjectRoot = WireText(parameters, "projectRoot"),
                App = WireCodec.Read<EngineAppInfo>(parameters!["app"]),
                Env = ReadEnv(parameters["env"]),
                Headed = Headed(parameters),
                Log = log,
                Signal = signal,
            };

        private static EngineInitInfo Init(JsonNode? parameters, Action<string> log, CancellationToken signal) =>
            new()
            {
                HostId = HostId(parameters),
                RunId = WireText(parameters, "runId"),
                TargetName = WireText(parameters, "targetName"),
                WorkerSlot = (int)parameters!["workerSlot"]!,
                ProjectRoot =
                    parameters["projectRoot"] is JsonValue root && root.TryGetValue<string>(out var path) ? path : null,
                App = ReadApp(parameters),
                Env = ReadEnv(parameters["env"]),
                Headed = Headed(parameters),
                Log = log,
                Signal = signal,
            };

        /// <summary>The attempt context an engine's <c>startAttempt</c> receives, its callbacks routed to the client.</summary>
        private EngineAttemptContext AttemptContext(
            string attemptId,
            string artifactsDir,
            CancellationToken signal,
            bool screens
        )
        {
            void Send(string method, JsonObject parameters)
            {
                bool current;
                lock (_gate)
                {
                    current = _attempt?.AttemptId == attemptId;
                }

                if (current)
                {
                    parameters["attemptId"] = attemptId;
                    Link.Notify(method, parameters);
                }
            }

            return new EngineAttemptContext
            {
                AttemptId = attemptId,
                ArtifactsDir = artifactsDir,
                Signal = signal,
                ResolveSecret = async (secret, options) =>
                {
                    if (options is not { Derived: not null } and not { DerivedAsync: not null })
                    {
                        return await ResolveSecretAsync(attemptId, secret.Name, null).ConfigureAwait(false);
                    }

                    int derivation;
                    lock (_gate)
                    {
                        derivation = _nextDerivation++;
                        _derivations[derivation] = options;
                    }

                    try
                    {
                        return await ResolveSecretAsync(attemptId, secret.Name, derivation).ConfigureAwait(false);
                    }
                    finally
                    {
                        lock (_gate)
                        {
                            _derivations.Remove(derivation);
                        }
                    }
                },
                AppLog = entry =>
                    Send(
                        "attempt/appLog",
                        new JsonObject
                        {
                            ["entry"] = new JsonObject
                            {
                                ["source"] = Lower(entry.Source.ToString()),
                                ["level"] = Lower(entry.Level.ToString()),
                                ["text"] = entry.Text,
                            },
                        }
                    ),
                Navigation = line => Send("attempt/navigation", new JsonObject { ["line"] = line }),
                Environment = facts =>
                    Send("attempt/environment", new JsonObject { ["facts"] = WireCodec.Write(facts) }),
                Screen = screens
                    ? snapshot =>
                        Send(
                            "attempt/screen",
                            new JsonObject { ["snapshot"] = WireCodec.Write(Protocol.EncodeSnapshot(snapshot)) }
                        )
                    : null,
            };
        }

        /// <summary>
        /// Resolves a secret on the client. With a <paramref name="derivation"/>, the client asks back for the forms the engine derives from
        /// the value (<c>attempt/deriveSecret</c>) and redacts them before it answers, so the provider runs once.
        /// </summary>
        private async Task<string> ResolveSecretAsync(string attemptId, string name, int? derivation)
        {
            var parameters = new JsonObject { ["attemptId"] = attemptId, ["name"] = name };
            if (derivation is { } id)
            {
                parameters["derivation"] = id;
            }

            var result = await CallAsync("attempt/resolveSecret", parameters).ConfigureAwait(false);
            return WireText(result, "value");
        }

        /// <summary>Calls the client, rethrowing its failure as the error the harness raised.</summary>
        private async Task<JsonNode?> CallAsync(string method, JsonNode parameters)
        {
            try
            {
                return await Link.RequestAsync(method, parameters).ConfigureAwait(false);
            }
            catch (RpcException cause)
            {
                throw Protocol.DecodeError(new RpcErrorObject(cause.Code, cause.Message, cause.Data));
            }
        }

        private OperationContext Operation(WireOperation wire) =>
            new(wire.Origin == "agent" ? OperationOrigin.Agent : OperationOrigin.Test)
            {
                Signal = Signal(wire.Signal),
                Timeout = TimeSpan.FromMilliseconds(wire.TimeoutMs),
                RunId = wire.RunId,
                AttemptId = wire.AttemptId,
                Screen = wire.Screen,
            };

        private EngineDisposeContext Dispose(JsonNode? parameters, WireSignal? reuse)
        {
            var cleanup = Cleanup(parameters);
            return new EngineDisposeContext
            {
                CleanupTimeout = cleanup.Timeout,
                Signal = cleanup.Signal,
                ReuseSignal = reuse is null ? null : Signal(reuse),
            };
        }

        private EngineCleanupContext Cleanup(JsonNode? parameters)
        {
            var wire = WireCodec.Read<WireCleanup>(parameters);
            return new EngineCleanupContext(Signal(wire.Signal), TimeSpan.FromMilliseconds(wire.TimeoutMs));
        }

        private CancellationToken Signal(JsonNode? parameters) =>
            Signal(WireCodec.Read<WireSignal>(parameters?["signal"]));

        /// <summary>
        /// The local token for a wire signal: one per id, so an engine comparing tokens sees the client's identity. One first seen during an
        /// attempt is forgotten when the attempt ends; the rest live as long as the connection.
        /// </summary>
        private CancellationToken Signal(WireSignal wire)
        {
            if (wire.Aborted == true)
            {
                return new CancellationToken(true);
            }

            lock (_gate)
            {
                // A connection that closed already cannot abort a token minted now, so the hook gets a canceled one.
                if (_connectionClosed)
                {
                    return new CancellationToken(true);
                }

                if (!_signals.TryGetValue(wire.Id, out var source))
                {
                    source = new CancellationTokenSource();
                    if (_earlyAborts.Remove(wire.Id))
                    {
                        // The client aborted it before this first reference: every later hook carrying the id sees the same canceled token.
                        source.Cancel();
                    }

                    _signals[wire.Id] = source;
                    _attempt?.Signals.Add(wire.Id);
                }

                return source.Token;
            }
        }
    }
}
