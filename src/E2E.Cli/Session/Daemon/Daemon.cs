// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using E2E.Cli.SessionTools;
using E2E.Internal;
using ModelContextProtocol.Protocol;

namespace E2E.Cli.Session.Daemon;

/// <summary>What the detached background daemon serves (upstream's <c>ServeSessionOptions</c>).</summary>
internal sealed class ServeSessionOptions
{
    public required string Cwd { get; init; }

    public required string Scope { get; init; }

    public string? ConfigPath { get; init; }

    public IReadOnlyDictionary<string, string?>? Env { get; init; }

    public required string Version { get; init; }

    public string? LogPath { get; init; }

    public TimeSpan? Idle { get; init; }

    public TimeSpan? Ttl { get; init; }

    public TimeSpan? StartupGrace { get; init; }

    public CancellationToken Signal { get; init; }

    /// <summary>Test hook: runs once the daemon is listening and metadata has been written.</summary>
    public Action<DaemonMeta>? OnReady { get; init; }

    /// <summary>Test hook (.NET-only): builds the host the daemon serves, so a test can stand in its open and close.</summary>
    public Func<SessionHostOptions, SessionHost>? CreateHost { get; init; }

    /// <summary>Test hook (.NET-only): extra secrets the daemon redacts.</summary>
    public IReadOnlyList<Secret>? Secrets { get; init; }
}

/// <summary>
/// Detached background daemon behind <c>e2e session</c>. Hosts one <see cref="SessionHost"/> for a scope (config file or working
/// directory), serves one command per authenticated local-socket connection, redacts user-facing output and reply text, and exits
/// automatically once all sessions close. Upstream's <c>session/daemon/daemon.ts</c>.
/// </summary>
internal static class SessionDaemon
{
    private const string DaemonStopping =
        "the session daemon is shutting down; run e2e session open to start a new one";

    private static readonly TimeSpan DefaultStartupGrace = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan ShutdownFlush = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(5);

    private sealed class Connection(Stream stream)
    {
        public Stream Stream { get; } = stream;

        public SemaphoreSlim WriteGate { get; } = new(1, 1);

        public CancellationTokenSource? Active { get; set; }

        public Task? RequestTask { get; set; }

        public bool Closed { get; set; }

        [SlopwatchSuppress(
            "SW003",
            "A client that went away cannot receive its reply; closing the connection is handled separately"
        )]
        public async Task WriteReplyAsync(DaemonReply reply)
        {
            await WriteGate.WaitAsync().ConfigureAwait(false);
            try
            {
                if (Closed)
                {
                    return;
                }

                var bytes = Encoding.UTF8.GetBytes(Wire.EncodeReply(reply) + "\n");
                await Stream.WriteAsync(bytes).ConfigureAwait(false);
                await Stream.FlushAsync().ConfigureAwait(false);
            }
            catch (Exception cause) when (cause is IOException or ObjectDisposedException or SocketException)
            {
                // The client went away.
            }
            finally
            {
                WriteGate.Release();
            }
        }

        [SlopwatchSuppress("SW003", "Best-effort stream disposal; the socket may already be closed")]
        public void Close()
        {
            if (Closed)
            {
                return;
            }

            Closed = true;
            try
            {
                Stream.Dispose();
            }
            catch (Exception cause) when (cause is IOException or ObjectDisposedException)
            {
                // Already closed.
            }
        }
    }

    private sealed class ClaimedOutput : IDisposable
    {
        private readonly FileStream _stream;
        private readonly TextWriter _stdout;
        private readonly TextWriter _stderr;
        private readonly object _gate = new();

        public ClaimedOutput(string logPath, SecretLedger ledger)
        {
            var options = new FileStreamOptions
            {
                Mode = FileMode.Append,
                Access = FileAccess.Write,
                Share = FileShare.ReadWrite,
            };
            if (!OperatingSystem.IsWindows())
            {
                options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            }

            _stream = new FileStream(logPath, options);
            Output = new SessionOutput(WriteLog, ledger, "e2e session");
            _stdout = Console.Out;
            _stderr = Console.Error;
            Console.SetOut(new SessionOutputWriter(Output, OutputStream.Stdout));
            Console.SetError(new SessionOutputWriter(Output, OutputStream.Stderr));
        }

        public SessionOutput Output { get; }

        [SlopwatchSuppress("SW003", "The log descriptor may close during shutdown while a writer flushes a final line")]
        private void WriteLog(string text)
        {
            lock (_gate)
            {
                try
                {
                    var bytes = Encoding.UTF8.GetBytes(text);
                    _stream.Write(bytes);
                    _stream.Flush();
                }
                catch (Exception cause) when (cause is IOException or ObjectDisposedException)
                {
                    // Descriptor closed during exit.
                }
            }
        }

        [SlopwatchSuppress("SW003", "Best-effort log stream disposal; the descriptor may already be closed")]
        public void Close()
        {
            Output.End();
            Console.SetOut(_stdout);
            Console.SetError(_stderr);
            try
            {
                _stream.Dispose();
            }
            catch (IOException)
            {
                // Already closed.
            }
        }

        public void Dispose() => Close();
    }

    /// <summary>Runs the CLI session daemon until all sessions close or a signal arrives; returns the exit code.</summary>
    [SlopwatchSuppress(
        "SW003",
        "Shutdown cleanup cancels calls and closes connections best-effort after the client or daemon is gone"
    )]
    public static async Task<int> ServeSessionDaemonAsync(ServeSessionOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var address = DaemonSocket.SessionAddressFor(options.Scope, options.Env);
        var logPath = options.LogPath ?? address.Log;
        var ledger = new SecretLedger();
        var providerSecrets = Secrecy
            .ProviderKeys()
            .Where(key => Secret.Problem(key.Value) is null)
            .Select(key => Secret.Create(key.Name, key.Value, "provider-key"))
            .ToList();
        ledger.Add(providerSecrets);
        ledger.Add(options.Secrets ?? []);
        using var claimedOutput = new ClaimedOutput(logPath, ledger);
        var output = claimedOutput.Output;
        string DaemonRedact(string text) => ledger.Redact(Secrecy.RedactError(text));
        string? RedactOutputDir(string? outputDir) =>
            outputDir is not null && DaemonRedact(outputDir) == outputDir ? outputDir : null;

        var token = DaemonSocket.GenerateDaemonToken();
        var socketPath = DaemonSocket.DaemonSocketPath(address);
        var startedAt = SessionInfoBuilder.Iso(DateTimeOffset.UtcNow);
        var gate = new object();
        var connections = new HashSet<Connection>();
        var activeCalls = new HashSet<CancellationTokenSource>();
        var openWaiters = new HashSet<Connection>();
        var socketClaimed = false;
        var stopping = false;
        var everOpened = 0;
        var inFlight = 0;

        var stopped = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        void ResolveStop(string reason) => stopped.TrySetResult(reason);
        void RequestStop(string reason)
        {
            lock (gate)
            {
                if (stopping)
                {
                    return;
                }

                stopping = true;
                foreach (var call in activeCalls.ToArray())
                {
                    try
                    {
                        call.Cancel();
                    }
                    catch (ObjectDisposedException)
                    {
                        // The call already finished.
                    }
                }
            }

            ResolveStop(reason);
        }

        using var guard = new SessionProcessGuard(output, "e2e session", RequestStop);
        using var signalRegistration = options.Signal.Register(() => RequestStop("signal received"));

        void Log(string level, string message)
        {
            var clean = DaemonRedact(message);
            output.Log($"e2e session: [{level}] {clean}");
            Connection[] waiters;
            lock (gate)
            {
                waiters = [.. openWaiters];
            }

            foreach (var waiter in waiters)
            {
                _ = waiter.WriteReplyAsync(new NoticeReply(level, clean));
            }
        }

        SessionHost host = null!;
        host = SessionProcess.CreateProjectSessionHost(
            new ProjectSessionHostOptions
            {
                Cwd = options.Cwd,
                Version = options.Version,
                Gateway = SessionGateway.Cli,
                ConfigPath = options.ConfigPath,
                Headed = false,
                Idle = options.Idle,
                Ttl = options.Ttl,
                Output = output,
                Secrets = ledger,
                Log = Log,
                OnEmpty = () => CheckAutoExit(),
                CreateHost = options.CreateHost,
            }
        );

        var startupTimer = new CancellationTokenSource();
        _ = Task.Delay(options.StartupGrace ?? DefaultStartupGrace, startupTimer.Token)
            .ContinueWith(
                task =>
                {
                    if (task.IsCanceled)
                    {
                        return;
                    }

                    bool expire;
                    lock (gate)
                    {
                        expire = Volatile.Read(ref everOpened) == 0 && !host.HasAny && Volatile.Read(ref inFlight) == 0;
                    }

                    if (expire)
                    {
                        RequestStop("startup grace elapsed with no session");
                    }
                },
                TaskScheduler.Default
            );

        var meta = new DaemonMeta
        {
            Id = address.Id,
            Pid = Environment.ProcessId,
            Version = options.Version,
            Socket = socketPath,
            Token = token,
            Cwd = options.Cwd,
            Scope = options.Scope,
            Log = logPath,
            StartedAt = startedAt,
        };

        void ReleaseOwnedMeta()
        {
            lock (gate)
            {
                if (!socketClaimed)
                {
                    return;
                }

                socketClaimed = false;
            }

            if (DaemonSocket.ReadDaemonMeta(address.Meta)?.Token == token)
            {
                LocalSocket.TryDelete(address.Meta);
            }
        }

        void CheckAutoExit()
        {
            bool exit;
            lock (gate)
            {
                exit =
                    !stopping
                    && Volatile.Read(ref everOpened) != 0
                    && !host.HasAny
                    && Volatile.Read(ref inFlight) == 0
                    && connections.Count == 0;
            }

            if (exit)
            {
                RequestStop("all sessions closed");
            }
        }

        (string Category, string Code, string Message) Classify(Exception cause) =>
            cause is SessionErrorException sessionError
                ? (sessionError.Category, sessionError.Code, sessionError.Message)
            : ErrorSerializer.Classify(cause) is var classified
                ? (classified.Category, classified.Code, classified.Message)
            : ("test", "ERROR", cause.Message);

        ErrorReply ErrorReplyOf(Exception cause)
        {
            var (category, code, message) = Classify(cause);
            return new ErrorReply(category, code, DaemonRedact(message));
        }

        SessionInfo RedactSessionInfo(SessionInfo info) =>
            info with
            {
                Target = DaemonRedact(info.Target),
                Platform = info.Platform is null ? null : DaemonRedact(info.Platform),
                Engine = info.Engine is null
                    ? null
                    : new EngineInfo(DaemonRedact(info.Engine.Name), DaemonRedact(info.Engine.Version)),
                OutputDir = RedactOutputDir(info.OutputDir),
            };

        static WireSessionInfo ToWire(SessionInfo info) =>
            new(
                info.Id,
                info.Kind,
                info.Target,
                info.Platform,
                info.Engine is null ? null : new WireEngine(info.Engine.Name, info.Engine.Version),
                info.Headed,
                info.Actions,
                info.OpenedAt,
                info.LastActivityAt,
                info.OutputDir
            );

        async Task<DaemonReply> DispatchAsync(DaemonRequest request, CancellationToken cancel)
        {
            switch (request)
            {
                case OpenRequest open:
                {
                    var opened = await host.OpenAsync(open.Options, cancel).ConfigureAwait(false);
                    return new OpenedReply(
                        opened.Id,
                        DaemonRedact(opened.Target),
                        opened.Platform is null ? null : DaemonRedact(opened.Platform),
                        opened.Engine is null
                            ? null
                            : new WireEngine(DaemonRedact(opened.Engine.Name), DaemonRedact(opened.Engine.Version)),
                        opened.Headed,
                        RedactOutputDir(opened.OutputDir),
                        DaemonRedact(opened.Text)
                    );
                }
                case ListRequest:
                    return new SessionsReply(
                        DaemonRedact(options.Scope),
                        [.. host.List().Select(RedactSessionInfo).Select(ToWire)]
                    );
                case ToolsRequest tools:
                {
                    var catalog = host.Catalog(tools.Session, tools.Tool);
                    CatalogInfo redacted = catalog switch
                    {
                        CatalogInfo.List list => new CatalogInfo.List(
                            list.SessionId,
                            DaemonRedact(list.Target),
                            DaemonRedact(list.Text),
                            list.Tools
                        ),
                        CatalogInfo.Detail detail => new CatalogInfo.Detail(
                            detail.SessionId,
                            DaemonRedact(detail.Target),
                            DaemonRedact(detail.Text),
                            detail.Tool
                        ),
                        _ => catalog,
                    };
                    return new CatalogReply(redacted);
                }
                case CallRequest call:
                {
                    var identity = host.SessionIdentity(call.Session);
                    CallResultWithMeta called;
                    try
                    {
                        called = await host.CallAsync(
                                identity.Id,
                                call.Tool,
                                JsonSerializer.SerializeToElement(call.Args),
                                cancel
                            )
                            .ConfigureAwait(false);
                    }
                    catch (Exception cause)
                    {
                        var (category, code, _) = Classify(cause);
                        called = new CallResultWithMeta(
                            identity.Id,
                            null,
                            Tools.RedactResult(Tools.ErrorResult(cause), DaemonRedact),
                            code,
                            category
                        );
                    }

                    var content = new List<WireContentPart>();
                    foreach (var block in called.Result.Content)
                    {
                        switch (block)
                        {
                            case TextContentBlock text:
                                content.Add(new WireContentPart("text", text.Text, null, null));
                                break;
                            case ImageContentBlock image:
                                content.Add(
                                    new WireContentPart(
                                        "image",
                                        null,
                                        Encoding.UTF8.GetString(image.Data.Span),
                                        image.MimeType
                                    )
                                );
                                break;
                        }
                    }

                    return new CalledReply(
                        called.SessionId,
                        RedactOutputDir(called.OutputDir),
                        called.ErrorCode,
                        called.ErrorCategory,
                        content,
                        called.Result.IsError
                    );
                }
                case CloseRequest close:
                {
                    if (close.All)
                    {
                        // `close --all` is terminal: stop accepting new sessions, close everything, reply, and exit.
                        lock (gate)
                        {
                            stopping = true;
                        }

                        var summary = await host.CloseAllAsync("closed by the user").ConfigureAwait(false);
                        return new ClosedReply(summary is not null, DaemonRedact(summary ?? "No session is open."));
                    }

                    var result = await host.CloseAsync("closed by the user", close.Session).ConfigureAwait(false);
                    return new ClosedReply(result.Closed, DaemonRedact(result.Text));
                }
                default:
                    throw new InvalidOperationException("unknown daemon request " + request.GetType().Name);
            }
        }

        async Task HandleConnectionAsync(Connection conn)
        {
            using var handshake = new CancellationTokenSource();
            _ = Task.Delay(RequestTimeout)
                .ContinueWith(
                    task =>
                    {
                        if (!task.IsCanceled && !handshake.IsCancellationRequested)
                        {
                            conn.Close();
                        }
                    },
                    TaskScheduler.Default
                );
            var requestStarted = false;
            try
            {
                await LocalSocket
                    .ReadSocketLinesAsync(
                        conn.Stream,
                        line =>
                        {
                            if (line.Length == 0)
                            {
                                return true;
                            }

                            handshake.Cancel();
                            var envelope = Wire.ParseEnvelope(line);
                            if (envelope is null)
                            {
                                conn.Close();
                                return false;
                            }

                            if (!TokensMatch(token, envelope.Token))
                            {
                                var denied = new ConfigurationException(
                                    "POLICY_DENIED",
                                    "session daemon rejected an invalid client token"
                                );
                                _ = conn.WriteReplyAsync(ErrorReplyOf(denied))
                                    .ContinueWith(
                                        _ => conn.Close(),
                                        CancellationToken.None,
                                        TaskContinuationOptions.ExecuteSynchronously,
                                        TaskScheduler.Default
                                    );
                                return false;
                            }

                            if (envelope.Protocol != SessionProtocol.Version)
                            {
                                var mismatch = new ConfigurationException(
                                    "SESSION_DAEMON_MISMATCH",
                                    $"running session daemon speaks protocol {SessionProtocol.Version}, while this CLI speaks {envelope.Protocol}; stop pid {Environment.ProcessId} and retry"
                                );
                                _ = conn.WriteReplyAsync(ErrorReplyOf(mismatch))
                                    .ContinueWith(
                                        _ => conn.Close(),
                                        CancellationToken.None,
                                        TaskContinuationOptions.ExecuteSynchronously,
                                        TaskScheduler.Default
                                    );
                                return false;
                            }

                            bool isStopping;
                            lock (gate)
                            {
                                isStopping = stopping;
                            }

                            if (isStopping)
                            {
                                var refused = new ConfigurationException("SESSION_OPEN", DaemonStopping);
                                _ = conn.WriteReplyAsync(
                                        new ErrorReply(
                                            "configuration",
                                            refused.Code,
                                            DaemonRedact(refused.Message),
                                            Stopping: true
                                        )
                                    )
                                    .ContinueWith(
                                        _ => conn.Close(),
                                        CancellationToken.None,
                                        TaskContinuationOptions.ExecuteSynchronously,
                                        TaskScheduler.Default
                                    );
                                return false;
                            }

                            if (requestStarted)
                            {
                                return true;
                            }

                            requestStarted = true;
                            var request = envelope.Request;
                            var cancel = new CancellationTokenSource();
                            lock (gate)
                            {
                                activeCalls.Add(cancel);
                                inFlight++;
                                conn.Active = cancel;
                                if (request is OpenRequest)
                                {
                                    Volatile.Write(ref everOpened, 1);
                                    startupTimer.Cancel();
                                    openWaiters.Add(conn);
                                }
                            }

                            var requestToken = cancel.Token;
                            conn.RequestTask = Task.Run(async () =>
                            {
                                try
                                {
                                    await conn.WriteReplyAsync(new AcceptedReply()).ConfigureAwait(false);
                                    var reply = await output
                                        .DuringCallAsync(() => DispatchAsync(request, requestToken))
                                        .ConfigureAwait(false);
                                    if (
                                        request is OpenRequest
                                        && reply is OpenedReply opened
                                        && requestToken.IsCancellationRequested
                                    )
                                    {
                                        try
                                        {
                                            await host.CloseAsync("cancelled by the user", opened.SessionId)
                                                .ConfigureAwait(false);
                                        }
#pragma warning disable CA1031 // The session is already gone; the daemon is exiting.
                                        catch (Exception)
#pragma warning restore CA1031
                                        { }

                                        return;
                                    }

                                    await conn.WriteReplyAsync(reply).ConfigureAwait(false);
                                }
#pragma warning disable CA1031 // Any failure becomes an error reply the client reads.
                                catch (Exception cause)
#pragma warning restore CA1031
                                {
                                    await conn.WriteReplyAsync(ErrorReplyOf(cause)).ConfigureAwait(false);
                                }
                                finally
                                {
                                    lock (gate)
                                    {
                                        activeCalls.Remove(cancel);
                                        openWaiters.Remove(conn);
                                        inFlight--;
                                        conn.Active = null;
                                    }

                                    conn.Close();
                                    if (request is CloseRequest { All: true })
                                    {
                                        ResolveStop("closed by the user");
                                    }
                                    else
                                    {
                                        CheckAutoExit();
                                    }
                                }
                            });

                            return true;
                        },
                        cancellationToken: CancellationToken.None
                    )
                    .ConfigureAwait(false);
            }
            catch (Exception cause) when (cause is IOException or ObjectDisposedException or SocketException)
            {
                // The connection closed.
            }
            finally
            {
                handshake.Cancel();
                CancellationTokenSource? active;
                lock (gate)
                {
                    connections.Remove(conn);
                    openWaiters.Remove(conn);
                    active = conn.Active;
                }

                if (active is not null)
                {
                    try
                    {
                        active.Cancel();
                    }
                    catch (ObjectDisposedException)
                    {
                        // Already finished.
                    }
                }

                conn.Close();
                CheckAutoExit();
            }
        }

        var listener = LocalSocket.CreateListener(socketPath);
        var stopAccepting = new CancellationTokenSource();
        Task acceptLoop = Task.CompletedTask;
        try
        {
            await LocalSocket
                .ClaimSocketAsync(
                    listener,
                    socketPath,
                    address.Lock,
                    $"a session daemon is already running for {options.Scope}; use e2e session list or e2e session close --all",
                    lockPath =>
                        $"{lockPath} was left by a session daemon killed while starting; remove it and run again",
                    occupied: async () =>
                    {
                        var current = DaemonSocket.ReadDaemonMeta(address.Meta);
                        return current is not null
                            && current.Pid != Environment.ProcessId
                            && await LocalSocket.IsSocketListeningAsync(current.Socket).ConfigureAwait(false);
                    },
                    claimed: () =>
                    {
                        socketClaimed = true;
                        DaemonSocket.WriteDaemonMeta(address.Meta, meta, options.Env);
                    }
                )
                .ConfigureAwait(false);
            DaemonSocket.PruneScopeLogs(address.Dir, address.Id, logPath);
            output.Log($"e2e session: [info] daemon {options.Version} listening for {options.Scope}");
            options.OnReady?.Invoke(meta);

            acceptLoop = Task.Run(async () =>
            {
                while (!stopAccepting.IsCancellationRequested)
                {
                    Stream stream;
                    try
                    {
                        stream = await listener.AcceptAsync(stopAccepting.Token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                    catch (Exception cause) when (cause is IOException or SocketException or ObjectDisposedException)
                    {
                        break;
                    }

                    var conn = new Connection(stream);
                    lock (gate)
                    {
                        connections.Add(conn);
                    }

                    _ = HandleConnectionAsync(conn);
                }
            });

            var reason = await stopped.Task.ConfigureAwait(false);
            startupTimer.Cancel();
            output.Log($"e2e session: [info] shutting down ({reason})");

            string? summary = null;
            try
            {
                summary = await host.CloseAllAsync(reason).ConfigureAwait(false);
            }
#pragma warning disable CA1031 // The daemon reports the failed teardown and still exits.
            catch (Exception cause)
#pragma warning restore CA1031
            {
                output.Log($"e2e session: [error] teardown failed: {DaemonRedact(Tools.CodedMessage(cause))}");
            }

            if (summary is not null)
            {
                output.Log("e2e session: [info] " + DaemonRedact(summary));
            }

            ReleaseOwnedMeta();
            stopAccepting.Cancel();
            await listener.DisposeAsync().ConfigureAwait(false);
            Connection[] connectionsSnapshot;
            lock (gate)
            {
                connectionsSnapshot = [.. connections];
            }

            var pending = connectionsSnapshot.Select(conn => conn.RequestTask).OfType<Task>().ToArray();
            if (pending.Length > 0)
            {
                await Task.WhenAny(Task.WhenAll(pending), Task.Delay(ShutdownFlush)).ConfigureAwait(false);
            }

            foreach (var conn in connectionsSnapshot)
            {
                conn.Close();
            }

            await Task.WhenAny(acceptLoop, Task.Delay(ShutdownFlush)).ConfigureAwait(false);
            return guard.Crashed ? 1 : 0;
        }
#pragma warning disable CA1031 // The daemon logs the startup failure and exits with its category's code.
        catch (Exception cause)
#pragma warning restore CA1031
        {
            startupTimer.Cancel();
            var (category, code, message) = Classify(cause);
            output.Log($"e2e session: {code}: {DaemonRedact(message)}");
            if (socketClaimed)
            {
                ReleaseOwnedMeta();
                stopAccepting.Cancel();
                await listener.DisposeAsync().ConfigureAwait(false);
            }

            return ErrorSerializer.ExitCodeForCategory(category);
        }
        finally
        {
            startupTimer.Cancel();
            stopAccepting.Cancel();
            // The log outlives a crash so its last lines can be read; a clean exit removes it, leaving no files in the session dir.
            claimedOutput.Close();
            if (!guard.Crashed)
            {
                LocalSocket.TryDelete(logPath);
            }
        }
    }

    private static bool TokensMatch(string expected, string actual)
    {
        var a = Encoding.UTF8.GetBytes(expected);
        var b = Encoding.UTF8.GetBytes(actual);
        return a.Length == b.Length && CryptographicOperations.FixedTimeEquals(a, b);
    }
}
