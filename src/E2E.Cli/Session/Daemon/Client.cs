// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using E2E.Internal;

namespace E2E.Cli.Session.Daemon;

/// <summary>A classified daemon error frame; keeps the category the wire carries (upstream's <c>E2EError</c> rebuilt from a reply).</summary>
internal sealed class SessionErrorException(string category, string code, string message, bool stopping = false)
    : E2EException(code, message)
{
    public string Category { get; } = category;

    public bool Stopping { get; } = stopping;
}

/// <summary>Options for booting or finding the scope's daemon (upstream's <c>EnsureDaemonOptions</c>).</summary>
internal class EnsureDaemonOptions
{
    public required string Version { get; init; }

    public required string Cwd { get; init; }

    public required string Scope { get; init; }

    public string? ConfigPath { get; init; }

    public IReadOnlyDictionary<string, string?>? Env { get; init; }

    /// <summary>Test seam: an executable or script spawned instead of the CLI with the serve arguments.</summary>
    public string? CliEntry { get; init; }

    public CancellationToken Signal { get; init; }
}

/// <summary>Options for a daemon request (upstream's <c>RequestOptions</c>).</summary>
internal sealed class RequestOptions
{
    public Action<string, string>? OnNotice { get; init; }

    public CancellationToken Signal { get; init; }

    /// <summary>Optional reply deadline after acceptance, distinct from caller cancellation (used for <c>close --all</c> and <c>list --all</c>).</summary>
    public long? ReplyTimeoutMs { get; init; }
}

/// <summary>Options for opening a session on the scope's daemon (upstream's <c>OpenOnDaemonOptions</c>).</summary>
internal sealed class OpenOnDaemonOptions : EnsureDaemonOptions
{
    /// <summary>Told when the open goes to a daemon that was already running.</summary>
    public Action<DaemonMeta>? OnReused { get; init; }

    public Action<string, string>? OnNotice { get; init; }
}

/// <summary>Listed session entry with its owning daemon's scope: the config file, or the working directory without one.</summary>
internal sealed record ListedSession(WireSessionInfo Info, string Scope)
{
    public string Id => Info.Id;

    public string Kind => Info.Kind;

    public string Target => Info.Target;

    public string? Platform => Info.Platform;

    public WireEngine? Engine => Info.Engine;

    public bool Headed => Info.Headed;

    public int Actions => Info.Actions;

    public string OpenedAt => Info.OpenedAt;

    public string LastActivityAt => Info.LastActivityAt;

    public string? OutputDir => Info.OutputDir;
}

/// <summary>A live daemon that could not be queried during <c>list --all</c> (upstream's <c>SkippedDaemon</c>).</summary>
internal sealed record SkippedDaemon(string Version, string Scope, string Reason);

/// <summary>
/// Local IPC client for <c>e2e session</c>: locates or spawns the detached session daemon for a scope, sends one authenticated
/// request per socket, streams progress notices, and cancels on its signal by closing the socket. Upstream's
/// <c>session/daemon/client.ts</c>.
/// </summary>
internal static class DaemonClient
{
    private static readonly TimeSpan ConnectPoll = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan BootTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan AcceptTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ListRequestTimeout = TimeSpan.FromSeconds(5);

    /// <summary>Failures from a daemon that went away before it accepted the request, so asking another daemon cannot run anything twice.</summary>
    private static readonly ConditionalWeakTable<Exception, object> Unreached = [];

    private static T UnreachedDaemon<T>(T error)
        where T : Exception
    {
        Unreached.AddOrUpdate(error, new object());
        return error;
    }

    private static bool WasUnreached(Exception error) => Unreached.TryGetValue(error, out _);

    private static SessionErrorException CancelledError() => new("infrastructure", "CANCELLED", "operation cancelled");

    private static SessionErrorException InfrastructureFailure(string message, Exception? inner = null) =>
        new("infrastructure", "SESSION_DAEMON_FAILED", message, false);

    private static string MessageOf(Exception cause) => cause.Message;

    /// <summary>
    /// Returns the live daemon for <paramref name="options"/>'s scope, spawning one if none is running. Safe under concurrent
    /// <c>e2e session open</c> calls: if a racing starter wins the lock, this client waits for the winning daemon to finish listening
    /// and reuses it.
    /// </summary>
    [SlopwatchSuppress(
        "SW003",
        "Best-effort daemon process cleanup and exit observation; the spawn loop handles the missing process and log"
    )]
    private static async Task<(DaemonMeta Meta, bool Reused)> EnsureDaemonAsync(
        EnsureDaemonOptions options,
        SessionAddress address,
        DateTimeOffset deadline
    )
    {
        var existing = DaemonSocket.ReadDaemonMeta(address.Meta);
        if (existing is not null)
        {
            return (existing, true);
        }

        DaemonSocket.DaemonSocketPath(address);

        // Verify the log path is writable upfront, then spawn with redirected stdio so raw child descriptors never bypass SessionOutput redaction.
        try
        {
            var logOptions = new FileStreamOptions
            {
                Mode = FileMode.Append,
                Access = FileAccess.Write,
                Share = FileShare.ReadWrite,
            };
            if (!OperatingSystem.IsWindows())
            {
                logOptions.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            }

            using var stream = new FileStream(address.Log, logOptions);
        }
        catch (Exception cause) when (cause is IOException or UnauthorizedAccessException)
        {
            throw InfrastructureFailure($"could not open session daemon log {address.Log}: {MessageOf(cause)}", cause);
        }

        var start = new ProcessStartInfo
        {
            WorkingDirectory = options.Cwd,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        if (options.CliEntry is { Length: > 0 } entry)
        {
            start.FileName = entry;
        }
        else
        {
            var process = Environment.ProcessPath
                ?? throw InfrastructureFailure("could not locate the e2e CLI executable");
            start.FileName = process;
            var name = Path.GetFileNameWithoutExtension(process);
            if (string.Equals(name, "dotnet", StringComparison.OrdinalIgnoreCase))
            {
                var assembly = Assembly.GetEntryAssembly()?.Location;
                if (!string.IsNullOrEmpty(assembly))
                {
                    start.ArgumentList.Add(assembly);
                }
            }
        }

        start.ArgumentList.Add("session");
        start.ArgumentList.Add("__serve");
        start.ArgumentList.Add("--scope");
        start.ArgumentList.Add(options.Scope);
        start.ArgumentList.Add("--log");
        start.ArgumentList.Add(address.Log);
        if (options.ConfigPath is not null)
        {
            start.ArgumentList.Add("--config");
            start.ArgumentList.Add(options.ConfigPath);
        }

        if (options.Env is not null)
        {
            start.Environment.Clear();
            foreach (var (key, value) in options.Env)
            {
                if (value is not null)
                {
                    start.Environment[key] = value;
                }
            }
        }

        Process? child = null;
        Exception? spawnError = null;
        Task exited = Task.CompletedTask;
        try
        {
            child = new Process { StartInfo = start };
            child.Start();
            _ = child.StandardOutput.ReadToEndAsync();
            _ = child.StandardError.ReadToEndAsync();
            child.StandardInput.Close();
            var started = child;
            exited = Task.Run(async () =>
            {
                try
                {
                    await started.WaitForExitAsync().ConfigureAwait(false);
                }
#pragma warning disable CA1031 // Only that it exited matters; the loop reads the exit code or the log.
                catch (Exception)
#pragma warning restore CA1031
                { }
            });
        }
        catch (Exception cause) when (cause is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            spawnError = cause;
        }

        while (true)
        {
            if (options.Signal.IsCancellationRequested)
            {
                if (DaemonSocket.ReadDaemonMeta(address.Meta) is null)
                {
                    try
                    {
                        child?.Kill();
                    }
                    catch (Exception cause)
                        when (cause is InvalidOperationException or System.ComponentModel.Win32Exception)
                    {
                        // Process already exited.
                    }

                    if (child is not null)
                    {
                        await Task.WhenAny(exited, Task.Delay(200)).ConfigureAwait(false);
                    }

                    if (DaemonSocket.ReadDaemonMeta(address.Meta) is null)
                    {
                        LocalSocket.TryDelete(address.Log);
                    }
                }

                throw CancelledError();
            }

            var meta = DaemonSocket.ReadDaemonMeta(address.Meta);
            if (meta is not null)
            {
                if (child is not null && meta.Pid != child.Id)
                {
                    var log = address.Log;
                    _ = exited.ContinueWith(
                        _ => LocalSocket.TryDelete(log),
                        CancellationToken.None,
                        TaskContinuationOptions.None,
                        TaskScheduler.Default
                    );
                    return (meta, true);
                }

                return (meta, false);
            }

            int? exitCode =
                spawnError is not null ? 2
                : child is { HasExited: true } ? child.ExitCode
                : null;
            if (exitCode is not null)
            {
                var peerBooting = spawnError is null && LocalSocket.IsLockFresh(address.Lock);
                if (!peerBooting)
                {
                    var logText = ReadAndRemoveLog(address.Log).Trim();
                    if (spawnError is null && logText.Contains("RUNNER_BUSY", StringComparison.Ordinal))
                    {
                        var busy = new ConfigurationException("RUNNER_BUSY", logText);
                        throw File.Exists(address.Lock) ? busy : UnreachedDaemon<ConfigurationException>(busy);
                    }

                    var detail = spawnError is not null ? spawnError.Message : logText;
                    if (detail.Length == 0)
                    {
                        var quit = InfrastructureFailure(
                            $"session daemon exited with code {exitCode.Value} before listening"
                        );
                        throw exitCode.Value == 0 ? UnreachedDaemon<SessionErrorException>(quit) : quit;
                    }

                    throw InfrastructureFailure("session daemon failed to start:\n" + detail);
                }
            }

            if (DateTimeOffset.UtcNow >= deadline)
            {
                try
                {
                    child?.Kill();
                }
                catch (Exception cause)
                    when (cause is InvalidOperationException or System.ComponentModel.Win32Exception)
                {
                    // Ignore.
                }

                var logText = ReadAndRemoveLog(address.Log).Trim();
                throw InfrastructureFailure(
                    logText.Length == 0
                        ? "session daemon did not start in time"
                        : "session daemon did not start in time:\n" + logText
                );
            }

            if (exitCode is null)
            {
                await Task.WhenAny(exited, Task.Delay(ConnectPoll)).ConfigureAwait(false);
            }
            else
            {
                await Task.Delay(ConnectPoll).ConfigureAwait(false);
            }
        }
    }

    private static string ReadAndRemoveLog(string logPath)
    {
        try
        {
            return File.ReadAllText(logPath);
        }
        catch (Exception cause) when (cause is IOException or UnauthorizedAccessException)
        {
            return "";
        }
        finally
        {
            LocalSocket.TryDelete(logPath);
        }
    }

    /// <summary>Finds the live daemon hosting <paramref name="session"/> by querying live daemons in the session directory.</summary>
    private static async Task<DaemonMeta?> FindDaemonHostingSessionAsync(
        string session,
        string version,
        IReadOnlyDictionary<string, string?>? env,
        CancellationToken signal
    )
    {
        foreach (var entry in DaemonSocket.ListDaemonMetas(DaemonSocket.EnsureSessionDir(env)))
        {
            if (signal.IsCancellationRequested)
            {
                throw CancelledError();
            }

            var probe = await LocalSocket.ProbeSocketAsync(entry.Meta.Socket, null, signal).ConfigureAwait(false);
            if (probe == SocketProbe.Absent)
            {
                DaemonSocket.PruneStaleMeta(entry.Path, entry.Lock, entry.Meta);
                continue;
            }

            try
            {
                var reply = await SendDaemonRequestAsync(
                        entry.Meta,
                        version,
                        new ListRequest(),
                        new RequestOptions
                        {
                            Signal = signal,
                            ReplyTimeoutMs = (long)ListRequestTimeout.TotalMilliseconds,
                        }
                    )
                    .ConfigureAwait(false);
                if (reply is SessionsReply sessions && sessions.Sessions.Any(item => item.Id == session))
                {
                    return entry.Meta;
                }
            }
            catch (Exception)
            {
                if (signal.IsCancellationRequested)
                {
                    throw CancelledError();
                }
            }
        }

        return null;
    }

    /// <summary>
    /// Finds the live daemon for a command (<c>tools</c>, <c>call</c>, <c>close</c>, <c>list</c>). Explicit <c>--config</c> is
    /// authoritative. Without <c>--config</c>, checks the current scope first and falls back to querying live daemons when
    /// <c>--session</c> is given.
    /// </summary>
    public static async Task<DaemonMeta?> ResolveLiveDaemonAsync(
        string cwd,
        string version,
        string? configPath,
        string? session,
        IReadOnlyDictionary<string, string?>? env,
        CancellationToken signal
    )
    {
        var address = DaemonSocket.SessionAddressFor(DaemonSocket.ResolveSessionScope(cwd, configPath).Scope, env);
        var meta = DaemonSocket.ReadDaemonMeta(address.Meta);
        if (meta is not null)
        {
            var probe = await LocalSocket.ProbeSocketAsync(meta.Socket, null, signal).ConfigureAwait(false);
            if (probe != SocketProbe.Absent)
            {
                if (configPath is not null || session is null)
                {
                    return meta;
                }

                try
                {
                    var listed = await SendDaemonRequestAsync(
                            meta,
                            version,
                            new ListRequest(),
                            new RequestOptions
                            {
                                Signal = signal,
                                ReplyTimeoutMs = (long)ListRequestTimeout.TotalMilliseconds,
                            }
                        )
                        .ConfigureAwait(false);
                    if (listed is SessionsReply sessions && sessions.Sessions.Any(item => item.Id == session))
                    {
                        return meta;
                    }
                }
                catch (Exception)
                {
                    if (signal.IsCancellationRequested)
                    {
                        throw CancelledError();
                    }
                }

                return await FindDaemonHostingSessionAsync(session, version, env, signal).ConfigureAwait(false) ?? meta;
            }

            DaemonSocket.PruneStaleMeta(address.Meta, address.Lock, meta);
        }

        if (session is not null && configPath is null)
        {
            return await FindDaemonHostingSessionAsync(session, version, env, signal).ConfigureAwait(false);
        }

        return null;
    }

    /// <summary>Requires a running daemon for the options, throwing <c>NO_SESSION</c> when none is open.</summary>
    public static async Task<DaemonMeta> RequireLiveDaemonAsync(
        string cwd,
        string version,
        string? configPath,
        string? session,
        IReadOnlyDictionary<string, string?>? env,
        CancellationToken signal
    )
    {
        var meta = await ResolveLiveDaemonAsync(cwd, version, configPath, session, env, signal).ConfigureAwait(false);
        return meta
            ?? throw new ConfigurationException(
                "NO_SESSION",
                session is null
                    ? "no session is open; run e2e session open first"
                    : "session \"" + session + "\" is not open; no matching session daemon is running"
            );
    }

    /// <summary>Sends one authenticated request to <paramref name="meta"/>, streams notices, and returns its validated reply.</summary>
    [SlopwatchSuppress(
        "SW003",
        "Best-effort socket disposal and a closed connection; the request task reports the failure"
    )]
    public static async Task<DaemonReply> SendDaemonRequestAsync(
        DaemonMeta meta,
        string version,
        DaemonRequest request,
        RequestOptions? options = null
    )
    {
        ArgumentNullException.ThrowIfNull(meta);
        ArgumentNullException.ThrowIfNull(request);
        options ??= new RequestOptions();
        var signal = options.Signal;
        if (signal.IsCancellationRequested)
        {
            throw CancelledError();
        }

        // Allow `list` and `close` across CLI upgrades on the same protocol so users are never locked out.
        if (meta.Version != version && request.Type is not ("list" or "close"))
        {
            throw new SessionErrorException(
                "configuration",
                "SESSION_DAEMON_MISMATCH",
                $"running session daemon is e2e {meta.Version}, while this CLI is {version}; run e2e session close --all before opening or driving sessions"
            );
        }

        var tcs = new TaskCompletionSource<DaemonReply>(TaskCreationOptions.RunContinuationsAsynchronously);
        var accepted = 0;
        Stream? stream = null;
        using var acceptTimer = new CancellationTokenSource();
        using var replyTimer = new CancellationTokenSource();
        using var signalRegistration = signal.Register(() =>
            Fail(new SessionErrorException("infrastructure", "CANCELLED", "operation cancelled"))
        );

        void Fail(Exception error, bool unreached = false)
        {
            if (unreached)
            {
                UnreachedDaemon(error);
            }

            if (tcs.TrySetException(error))
            {
                try
                {
                    stream?.Dispose();
                }
                catch (Exception cause) when (cause is IOException or ObjectDisposedException)
                {
                    // Already closed.
                }
            }
        }

        try
        {
            using (var connectCts = CancellationTokenSource.CreateLinkedTokenSource(signal))
            {
                connectCts.CancelAfter(AcceptTimeout);
                try
                {
                    stream = await LocalSocket
                        .ConnectLocalSocketAsync(meta.Socket, connectCts.Token)
                        .ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (signal.IsCancellationRequested)
                {
                    throw CancelledError();
                }
                catch (OperationCanceledException)
                {
                    throw UnreachedDaemon(
                        InfrastructureFailure(
                            $"session daemon (pid {meta.Pid}) did not accept \"{request.Type}\" in time; stop pid {meta.Pid} and retry"
                        )
                    );
                }
                catch (Exception cause)
                {
                    var absent = LocalSocket.IsAbsent(cause);
                    Exception error = absent
                        ? new ConfigurationException(
                            "NO_SESSION",
                            "no session daemon is running; run e2e session open first",
                            cause
                        )
                        : InfrastructureFailure($"session daemon connection failed: {MessageOf(cause)}", cause);
                    throw UnreachedDaemon(error);
                }
            }

            var envelope = new ClientEnvelope(SessionProtocol.Version, version, meta.Token, request);
            var bytes = Encoding.UTF8.GetBytes(Wire.Encode(envelope) + "\n");
            await stream.WriteAsync(bytes).ConfigureAwait(false);
            await stream.FlushAsync().ConfigureAwait(false);

            _ = Task.Delay(AcceptTimeout, acceptTimer.Token)
                .ContinueWith(
                    task =>
                    {
                        if (!task.IsCanceled && Volatile.Read(ref accepted) == 0)
                        {
                            Fail(
                                UnreachedDaemon(
                                    InfrastructureFailure(
                                        $"session daemon (pid {meta.Pid}) did not accept \"{request.Type}\" in time; stop pid {meta.Pid} and retry"
                                    )
                                )
                            );
                        }
                    },
                    TaskScheduler.Default
                );

            var connection = stream;
            _ = Task.Run(async () =>
            {
                try
                {
                    await LocalSocket
                        .ReadSocketLinesAsync(
                            connection,
                            line =>
                            {
                                if (line.Length == 0)
                                {
                                    return true;
                                }

                                var reply = Wire.ParseReply(line);
                                if (reply is null)
                                {
                                    Fail(InfrastructureFailure("received an invalid reply from the session daemon"));
                                    return false;
                                }

                                switch (reply)
                                {
                                    case AcceptedReply:
                                        if (Interlocked.Exchange(ref accepted, 1) == 1)
                                        {
                                            Fail(
                                                InfrastructureFailure(
                                                    "received an invalid reply from the session daemon"
                                                )
                                            );
                                            return false;
                                        }

                                        acceptTimer.Cancel();
                                        if (options.ReplyTimeoutMs is { } timeout)
                                        {
                                            _ = Task.Delay(TimeSpan.FromMilliseconds(timeout), replyTimer.Token)
                                                .ContinueWith(
                                                    task =>
                                                    {
                                                        if (!task.IsCanceled)
                                                        {
                                                            Fail(
                                                                InfrastructureFailure(
                                                                    $"session daemon (pid {meta.Pid}) did not finish \"{request.Type}\" within {timeout} ms; stop pid {meta.Pid} and retry"
                                                                )
                                                            );
                                                        }
                                                    },
                                                    TaskScheduler.Default
                                                );
                                        }

                                        return true;
                                    case NoticeReply notice:
                                        options.OnNotice?.Invoke(notice.Level, notice.Message);
                                        return true;
                                    case ErrorReply error:
                                        Fail(
                                            new SessionErrorException(
                                                error.Category,
                                                error.Code,
                                                error.Message,
                                                error.Stopping
                                            ),
                                            unreached: error.Stopping
                                        );
                                        return false;
                                }

                                if (Volatile.Read(ref accepted) == 0)
                                {
                                    Fail(
                                        InfrastructureFailure("expected acceptance reply from the session daemon"),
                                        unreached: true
                                    );
                                    return false;
                                }

                                var expected = request.Type switch
                                {
                                    "open" => reply is OpenedReply,
                                    "list" => reply is SessionsReply,
                                    "tools" => reply is CatalogReply,
                                    "call" => reply is CalledReply,
                                    "close" => reply is ClosedReply,
                                    _ => false,
                                };
                                if (!expected)
                                {
                                    Fail(
                                        InfrastructureFailure(
                                            $"unexpected \"{reply.GetType().Name}\" reply for \"{request.Type}\" request"
                                        )
                                    );
                                    return false;
                                }

                                if (tcs.TrySetResult(reply))
                                {
                                    replyTimer.Cancel();
                                }

                                return false;
                            },
                            cancellationToken: CancellationToken.None
                        )
                        .ConfigureAwait(false);
                }
                catch (Exception cause) when (cause is IOException or ObjectDisposedException or SocketException)
                {
                    // The connection closed; the finally below reports it when nothing else did.
                }
                finally
                {
                    if (!tcs.Task.IsCompleted)
                    {
                        if (signal.IsCancellationRequested)
                        {
                            Fail(CancelledError());
                        }
                        else
                        {
                            var wasAccepted = Volatile.Read(ref accepted) == 1;
                            Fail(
                                InfrastructureFailure("session daemon closed the connection before answering"),
                                unreached: !wasAccepted
                            );
                        }
                    }
                }
            });

            return await tcs.Task.ConfigureAwait(false);
        }
        catch (Exception cause) when (cause is IOException or ObjectDisposedException)
        {
            throw InfrastructureFailure($"session daemon connection failed: {MessageOf(cause)}", cause);
        }
        finally
        {
            acceptTimer.Cancel();
            replyTimer.Cancel();
            try
            {
                stream?.Dispose();
            }
            catch (Exception cause) when (cause is IOException or ObjectDisposedException)
            {
                // Already closed.
            }
        }
    }

    /// <summary>
    /// Boots or reuses the scope's daemon and opens a session on it. Retries when a daemon stopped before accepting the open
    /// (e.g. a peer's failed open emptied it).
    /// </summary>
    public static async Task<OpenedReply> OpenOnDaemonAsync(OpenOnDaemonOptions daemon, OpenSessionOptions openOptions)
    {
        ArgumentNullException.ThrowIfNull(daemon);
        ArgumentNullException.ThrowIfNull(openOptions);
        var deadline = DateTimeOffset.UtcNow + BootTimeout;
        var address = DaemonSocket.SessionAddressFor(daemon.Scope, daemon.Env);
        while (true)
        {
            if (daemon.Signal.IsCancellationRequested)
            {
                throw CancelledError();
            }

            DaemonMeta? meta = null;
            try
            {
                var ensured = await EnsureDaemonAsync(daemon, address, deadline).ConfigureAwait(false);
                meta = ensured.Meta;
                if (ensured.Reused)
                {
                    daemon.OnReused?.Invoke(meta);
                }

                var reply = await SendDaemonRequestAsync(
                        meta,
                        daemon.Version,
                        new OpenRequest(openOptions),
                        new RequestOptions { Signal = daemon.Signal, OnNotice = daemon.OnNotice }
                    )
                    .ConfigureAwait(false);
                return reply as OpenedReply
                    ?? throw InfrastructureFailure("expected an opened reply from the session daemon");
            }
            catch (Exception cause)
            {
                if (
                    meta is not null
                    && await LocalSocket.ProbeSocketAsync(meta.Socket, null, daemon.Signal).ConfigureAwait(false)
                        == SocketProbe.Absent
                )
                {
                    DaemonSocket.PruneStaleMeta(address.Meta, address.Lock, meta);
                }

                var retry = cause is Exception && WasUnreached(cause) && DateTimeOffset.UtcNow < deadline;
                if (!retry)
                {
                    throw;
                }

                await Task.Delay(ConnectPoll, daemon.Signal).ConfigureAwait(false);
            }
        }
    }

    /// <summary>Queries one live daemon for its open sessions.</summary>
    public static async Task<IReadOnlyList<ListedSession>> ListDaemonSessionsAsync(
        DaemonMeta meta,
        string version,
        CancellationToken signal = default
    )
    {
        var reply = await SendDaemonRequestAsync(
                meta,
                version,
                new ListRequest(),
                new RequestOptions { Signal = signal, ReplyTimeoutMs = (long)ListRequestTimeout.TotalMilliseconds }
            )
            .ConfigureAwait(false);
        var sessions = reply as SessionsReply ?? throw InfrastructureFailure("expected a sessions reply");
        return [.. sessions.Sessions.Select(session => new ListedSession(session, sessions.Scope))];
    }

    /// <summary>Queries every live daemon in the session directory (pruning dead ones) and returns all live sessions plus any skipped daemons.</summary>
    public static async Task<(
        IReadOnlyList<ListedSession> Sessions,
        IReadOnlyList<SkippedDaemon> Skipped
    )> ListAllSessionsAsync(
        string version,
        IReadOnlyDictionary<string, string?>? env,
        CancellationToken signal = default
    )
    {
        var dir = DaemonSocket.EnsureSessionDir(env);
        var sessions = new List<ListedSession>();
        var skipped = new List<SkippedDaemon>();
        foreach (var entry in DaemonSocket.ListDaemonMetas(dir))
        {
            if (signal.IsCancellationRequested)
            {
                throw CancelledError();
            }

            var probe = await LocalSocket.ProbeSocketAsync(entry.Meta.Socket, null, signal).ConfigureAwait(false);
            if (probe == SocketProbe.Absent)
            {
                DaemonSocket.PruneStaleMeta(entry.Path, entry.Lock, entry.Meta);
                continue;
            }

            try
            {
                sessions.AddRange(await ListDaemonSessionsAsync(entry.Meta, version, signal).ConfigureAwait(false));
            }
            catch (Exception cause)
            {
                if (signal.IsCancellationRequested)
                {
                    throw CancelledError();
                }

                skipped.Add(new SkippedDaemon(entry.Meta.Version, entry.Meta.Scope, MessageOf(cause)));
            }
        }

        return (sessions, skipped);
    }
}
