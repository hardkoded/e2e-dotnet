// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Internal;

namespace E2E.Electron.Cdp;

/// <summary>
/// A protocol command's failure: the method that failed and the protocol's own error code. Port of upstream's <c>ProtocolError</c>
/// in <c>cdp/connection.ts</c>.
/// </summary>
public sealed class ProtocolError : Exception
{
    /// <summary>Creates the failure of <paramref name="method"/>.</summary>
    public ProtocolError(string method, string message, int? code = null)
        : base($"{method}: {message}")
    {
        Method = method;
        Code = code;
    }

    /// <summary>The method that failed.</summary>
    public string Method { get; }

    /// <summary>The protocol's own error code, when it gave one.</summary>
    public int? Code { get; }
}

/// <summary>Carries whole protocol messages in both directions. Upstream's <c>Transport</c>.</summary>
public interface ITransport
{
    /// <summary>Sends one message.</summary>
    void Send(string message);

    /// <summary>Calls <paramref name="handler"/> with each message received.</summary>
    void OnMessage(Action<string> handler);

    /// <summary>Calls <paramref name="handler"/> once the transport ends.</summary>
    void OnClose(Action handler);

    /// <summary>Closes the transport.</summary>
    void Close();
}

/// <summary>
/// The transports: <c>pipeTransport</c> of upstream's <c>dom/src/cdp/connection.ts</c> here, <c>webSocketTransport</c> of
/// <c>electron/src/cdp/websocket.ts</c> in <c>WebSocket.cs</c>. .NET-only holder name: C# has no free functions. Commands and events are untyped JSON, since there is no <c>devtools-protocol</c> typing package.
/// </summary>
public static partial class Transports
{
    /// <summary>
    /// The pipe a browser started with <c>--remote-debugging-pipe</c> reads commands from (its fd 3) and writes to (its fd 4): JSON
    /// messages, each ended by a NUL byte. No port is opened, so no other process can connect. Upstream's <c>pipeTransport</c>.
    /// </summary>
    public static ITransport PipeTransport(Stream write, Stream read) => new PipeTransportImpl(write, read);

    private sealed class PipeTransportImpl : ITransport
    {
        private readonly Stream _write;
        private readonly Stream _read;
        private readonly List<Action<string>> _messageHandlers = [];
        private readonly List<Action> _closeHandlers = [];
        private readonly object _writeLock = new();
        private int _closedOnce;
        private int _started;

        public PipeTransportImpl(Stream write, Stream read)
        {
            _write = write;
            _read = read;
        }

        public void Send(string message)
        {
            if (Volatile.Read(ref _closedOnce) == 1)
            {
                throw new InvalidOperationException("connection closed");
            }

            try
            {
                var bytes = Encoding.UTF8.GetBytes(message + "\0");
                lock (_writeLock)
                {
                    _write.Write(bytes, 0, bytes.Length);
                    _write.Flush();
                }
            }
            catch (Exception error) when (error is IOException or ObjectDisposedException)
            {
                // Either half failing ends the connection: a command the browser can no longer read has no answer coming.
                System.Diagnostics.Trace.TraceWarning($"pipe write failed: {error.Message}");
                Close();
            }
        }

        public void OnMessage(Action<string> handler)
        {
            lock (_messageHandlers)
            {
                _messageHandlers.Add(handler);
            }

            // Reading starts with the first listener, so no message or close is lost before one is there to hear it.
            if (Interlocked.Exchange(ref _started, 1) == 0)
            {
                _ = Task.Run(ReadLoopAsync);
            }
        }

        public void OnClose(Action handler)
        {
            var already = false;
            lock (_closeHandlers)
            {
                if (_closedOnce == 1)
                {
                    already = true;
                }
                else
                {
                    _closeHandlers.Add(handler);
                }
            }

            if (already)
            {
                handler();
            }
        }

        public void Close()
        {
            DisposeQuietly(_write);
            DisposeQuietly(_read);
            Closed();
        }

        private static void DisposeQuietly(Stream stream)
        {
            try
            {
                stream.Dispose();
            }
            catch (Exception error) when (error is IOException or ObjectDisposedException)
            {
                System.Diagnostics.Trace.TraceInformation($"pipe already gone: {error.Message}");
            }
        }

        private async Task ReadLoopAsync()
        {
            var buffered = new MemoryStream();
            var chunk = new byte[16 * 1024];
            try
            {
                while (true)
                {
                    var count = await _read.ReadAsync(chunk.AsMemory()).ConfigureAwait(false);
                    if (count == 0)
                    {
                        break;
                    }

                    var start = 0;
                    var end = Array.IndexOf(chunk, (byte)0, start, count - start);
                    while (end != -1)
                    {
                        // Upstream skips Buffer.concat for a one-chunk message: nothing buffered, so decode the chunk as it is.
                        string message;
                        if (buffered.Length == 0)
                        {
                            message = Encoding.UTF8.GetString(chunk, start, end - start);
                        }
                        else
                        {
                            buffered.Write(chunk, start, end - start);
                            message = Encoding.UTF8.GetString(buffered.GetBuffer(), 0, (int)buffered.Length);
                            buffered.SetLength(0);
                        }

                        Action<string>[] handlers;
                        lock (_messageHandlers)
                        {
                            handlers = [.. _messageHandlers];
                        }

                        foreach (var handler in handlers)
                        {
                            handler(message);
                        }

                        start = end + 1;
                        end = start < count ? Array.IndexOf(chunk, (byte)0, start, count - start) : -1;
                    }

                    if (start < count)
                    {
                        buffered.Write(chunk, start, count - start);
                    }
                }
            }
            catch (Exception error) when (error is IOException or ObjectDisposedException)
            {
                System.Diagnostics.Trace.TraceInformation($"pipe read ended: {error.Message}");
            }
            finally
            {
                // The end of the input closes both halves, as upstream's `end`, `close` and `error` listeners do.
                Close();
            }
        }

        private void Closed()
        {
            Action[] handlers;
            lock (_closeHandlers)
            {
                if (Interlocked.Exchange(ref _closedOnce, 1) == 1)
                {
                    return;
                }

                handlers = [.. _closeHandlers];
            }

            foreach (var handler in handlers)
            {
                handler();
            }
        }
    }
}

/// <summary>
/// One connection. Sessions are flat (<c>Target.attachToTarget</c> with <c>flatten: true</c>): every target's traffic shares the
/// transport and is routed by its session id. Upstream's <c>Connection</c>.
/// </summary>
public sealed class Connection
{
    // An evaluate argument may hold a lone surrogate, as a string or as an earlier result.
    private static readonly JsonSerializerOptions s_parameterOptions = new()
    {
        Encoder = LoneSurrogateJavaScriptEncoder.Escaping,
        Converters = { new LoneSurrogateJsonElementConverter(), new LoneSurrogateJsonNodeConverter() },
    };

    private readonly ITransport _transport;
    private readonly Dictionary<long, Pending> _pending = [];
    private readonly Dictionary<string, Session> _sessions = [];
    private readonly Dictionary<string, string> _parents = [];
    private readonly List<Action> _closeHandlers = [];
    private readonly object _gate = new();
    private long _nextId = 1;
    private volatile bool _closed;

    /// <summary>Creates a connection over <paramref name="transport"/>.</summary>
    public Connection(ITransport transport)
    {
        _transport = transport;
        Root = new Session(this, "");
        transport.OnMessage(raw =>
        {
            Message? message;
            try
            {
                message = ReadMessage(raw);
            }
            catch (JsonException)
            {
                // A frame that is not JSON means the stream is out of step, and no later answer can be trusted.
                Close();
                return;
            }

            if (message is not null)
            {
                Dispatch(message);
            }
        });
        transport.OnClose(HandleClose);
    }

    /// <summary>The session of the endpoint itself: the browser, or a Node process.</summary>
    public Session Root { get; }

    /// <summary>The session of an attached target, by the id <c>Target.attachToTarget</c> answered with.</summary>
    public Session Session(string sessionId)
    {
        if (sessionId.Length == 0)
        {
            return Root;
        }

        lock (_gate)
        {
            if (!_sessions.TryGetValue(sessionId, out var session))
            {
                session = new Session(this, sessionId);
                _sessions[sessionId] = session;
            }

            return session;
        }
    }

    /// <summary>Sends a command over <paramref name="session"/> (the endpoint itself has an empty id).</summary>
    public Task<JsonElement> SendAsync(string method, object? parameters, Session session)
    {
        var sessionId = session.Id;
        TaskCompletionSource<JsonElement> source;
        string payload;
        long id;
        lock (_gate)
        {
            if (_closed)
            {
                return Task.FromException<JsonElement>(new ProtocolError(method, "connection closed"));
            }

            if (session.IsDetached)
            {
                return Task.FromException<JsonElement>(new ProtocolError(method, "session detached"));
            }

            id = _nextId++;
            // Written in one pass, not through a JsonNode, which reads each string again and fails on a lone surrogate.
            var message = new Dictionary<string, object>
            {
                ["id"] = id,
                ["method"] = method,
                ["params"] = parameters ?? new JsonObject(),
            };
            if (sessionId.Length > 0)
            {
                message["sessionId"] = sessionId;
            }

            payload = JsonSerializer.Serialize(message, s_parameterOptions);
            source = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
            _pending[id] = new Pending(source, method, sessionId);
        }

        try
        {
            _transport.Send(payload);
        }
        catch (Exception cause)
        {
            lock (_gate)
            {
                _pending.Remove(id);
            }

            // .NET-only: the pipe can end on its reading thread before the close handler has run; the caller gets the same failure.
            source.TrySetException(
                cause is InvalidOperationException ? new ProtocolError(method, "connection closed") : cause
            );
        }

        return source.Task;
    }

    /// <summary>Whether the connection has closed. Upstream's <c>isClosed</c>.</summary>
    internal bool IsClosed => _closed;

    /// <summary>Runs <paramref name="handler"/> when the connection closes, once. Upstream's <c>onClose</c>.</summary>
    /// <param name="handler">What to run on the close.</param>
    /// <returns>A remover: it removes the handler from the close handlers (upstream's <c>Set</c> semantics). A connection that already
    /// closed runs the handler now and returns a no-op remover.</returns>
    public Action OnClose(Action handler)
    {
        Action? runNow = null;
        lock (_gate)
        {
            if (_closed)
            {
                // The close already ran; run the handler now, once.
                runNow = handler;
            }
            else
            {
                _closeHandlers.Add(handler);
                Action remover = () =>
                {
                    lock (_gate)
                    {
                        _closeHandlers.Remove(handler);
                    }
                };
                return remover;
            }
        }

        runNow?.Invoke();
        return () => { };
    }

    /// <summary>Closes the transport; every pending command fails.</summary>
    public void Close()
    {
        if (_closed)
        {
            return;
        }

        try
        {
            _transport.Close();
        }
        finally
        {
            HandleClose();
        }
    }

    private static Message? ReadMessage(string raw)
    {
        using var document = JsonDocument.Parse(raw);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        long? id = null;
        string? method = null;
        string? sessionId = null;
        JsonElement? parameters = null;
        JsonElement? result = null;
        ErrorBody? error = null;
        foreach (var property in root.EnumerateObject())
        {
            switch (property.Name)
            {
                case "id"
                    when property.Value.ValueKind == JsonValueKind.Number && property.Value.TryGetInt64(out var value):
                    id = value;
                    break;
                case "method" when property.Value.ValueKind == JsonValueKind.String:
                    method = property.Value.GetString();
                    break;
                case "sessionId" when property.Value.ValueKind == JsonValueKind.String:
                    sessionId = property.Value.GetString();
                    break;
                case "params":
                    parameters = property.Value.Clone();
                    break;
                case "result":
                    result = property.Value.Clone();
                    break;
                case "error" when property.Value.ValueKind == JsonValueKind.Object:
                    // Upstream's `String(message)` throws on an object with its own `toString`, which closes the connection.
                    if (
                        property.Value.TryGetProperty("message", out var shadowing)
                        && shadowing.ValueKind == JsonValueKind.Object
                        && shadowing.TryGetProperty("toString", out _)
                    )
                    {
                        throw new JsonException("the error's message cannot become a string");
                    }

                    var text = property.Value.TryGetProperty("message", out var m) ? m.ToString() : "undefined";
                    int? code =
                        property.Value.TryGetProperty("code", out var c)
                        && c.ValueKind == JsonValueKind.Number
                        && c.TryGetInt32(out var number)
                            ? number
                            : null;
                    error = new ErrorBody(code, text);
                    break;
            }
        }

        return new Message(id, method, parameters, result, error, sessionId);
    }

    private void Dispatch(Message message)
    {
        if (_closed)
        {
            return;
        }

        if (message.Id is { } id)
        {
            Pending? pending;
            lock (_gate)
            {
                if (!_pending.Remove(id, out pending))
                {
                    return;
                }
            }

            if (message.Error is { } error)
            {
                pending.Source.TrySetException(new ProtocolError(pending.Method, error.Message, error.Code));
            }
            else
            {
                pending.Source.TrySetResult(message.Result ?? EmptyObject());
            }

            return;
        }

        if (message.Method is null)
        {
            return;
        }

        Session? session;
        lock (_gate)
        {
            session = message.SessionId is null ? Root : _sessions.GetValueOrDefault(message.SessionId);
        }

        var parameters = message.Params ?? EmptyObject();
        var target =
            parameters.ValueKind == JsonValueKind.Object
            && parameters.TryGetProperty("sessionId", out var named)
            && named.ValueKind == JsonValueKind.String
                ? named.GetString()
                : null;
        if (message.Method == "Target.attachedToTarget" && message.SessionId is { } parent && target is not null)
        {
            lock (_gate)
            {
                _parents[target] = parent;
            }
        }

        if (message.Method == "Target.detachedFromTarget" && target is not null)
        {
            DetachSession(target);
        }

        session?.Emit(message.Method, parameters);
    }

    private static readonly JsonElement s_emptyObject = JsonDocument.Parse("{}").RootElement;

    private static JsonElement EmptyObject() => s_emptyObject;

    /// <summary>
    /// Drops a detached session, and every session attached through it. The browser never answers their pending commands, so they fail
    /// here rather than hang. Upstream's <c>detachSession</c>.
    /// </summary>
    private void DetachSession(string sessionId)
    {
        if (sessionId.Length == 0)
        {
            return;
        }

        Session? session;
        List<string> children;
        List<Pending> failed = [];
        lock (_gate)
        {
            _parents.Remove(sessionId);
            children = [.. _parents.Where(entry => entry.Value == sessionId).Select(entry => entry.Key)];
        }

        foreach (var child in children)
        {
            DetachSession(child);
        }

        lock (_gate)
        {
            _sessions.Remove(sessionId, out session);
            foreach (var (id, pending) in _pending.ToArray())
            {
                if (pending.SessionId != sessionId)
                {
                    continue;
                }

                _pending.Remove(id);
                failed.Add(pending);
            }

            // Marked under the lock that registers commands, so none is registered for this session after the cleanup above.
            session?.MarkDetached();
        }

        foreach (var pending in failed)
        {
            pending.Source.TrySetException(new ProtocolError(pending.Method, "session detached"));
        }
    }

    private void HandleClose()
    {
        List<Pending> failed;
        List<Session> sessions;
        lock (_gate)
        {
            if (_closed)
            {
                return;
            }

            _closed = true;
            failed = [.. _pending.Values];
            _pending.Clear();
            sessions = [.. _sessions.Values];
            _sessions.Clear();
            _parents.Clear();
            foreach (var session in sessions)
            {
                session.MarkDetached();
            }

            Root.MarkDetached();
        }

        foreach (var pending in failed)
        {
            pending.Source.TrySetException(new ProtocolError(pending.Method, "connection closed"));
        }

        List<Action> registrations;
        lock (_gate)
        {
            registrations = [.. _closeHandlers];
            _closeHandlers.Clear();
        }

        foreach (var handler in registrations)
        {
            handler();
        }
    }

    private sealed record ErrorBody(int? Code, string Message);

    private sealed record Message(
        long? Id,
        string? Method,
        JsonElement? Params,
        JsonElement? Result,
        ErrorBody? Error,
        string? SessionId
    );

    private sealed record Pending(TaskCompletionSource<JsonElement> Source, string Method, string SessionId);
}

/// <summary>One flat protocol session: the endpoint itself (an empty id) or an attached target. Upstream's <c>Session</c>.</summary>
public sealed class Session
{
    private readonly Connection _connection;
    private readonly Dictionary<string, List<Action<JsonElement>>> _listeners = [];
    private readonly HashSet<Action<ProtocolError>> _waiters = [];
    private readonly object _gate = new();
    private volatile bool _detached;

    internal Session(Connection connection, string id)
    {
        _connection = connection;
        Id = id;
    }

    internal bool IsDetached => _detached;

    /// <summary>Runs <paramref name="handler"/> when the connection closes, once. Upstream's <c>onConnectionClose</c>.</summary>
    /// <param name="handler">What to run on the close.</param>
    /// <returns>A disposable: dispose it to remove the handler.</returns>
    internal IDisposable OnConnectionClose(Action handler)
    {
        Action remover = _connection.OnClose(handler);
        return new Subscription(remover);
    }

    /// <summary>
    /// How many listeners are subscribed to <paramref name="eventName"/>. .NET-only: lets a test assert that a listener was removed, where
    /// upstream's test double counts its own <c>on</c> calls.
    /// </summary>
    internal int ListenerCount(string eventName)
    {
        lock (_gate)
        {
            return _listeners.TryGetValue(eventName, out var handlers) ? handlers.Count : 0;
        }
    }

    /// <summary>The session id (empty for the endpoint itself).</summary>
    public string Id { get; }

    /// <summary>Sends a protocol command; the task fails with a <see cref="ProtocolError"/> when it fails.</summary>
    public Task<JsonElement> SendAsync(string method, object? parameters = null)
    {
        // The connection checks again under its own lock, where the command is registered.
        return _connection.SendAsync(method, parameters, this);
    }

    /// <summary>Listens for a protocol event of this session; dispose the result to unsubscribe.</summary>
    public IDisposable On(string eventName, Action<JsonElement> handler)
    {
        lock (_gate)
        {
            if (_detached || _connection.IsClosed)
            {
                return new Subscription(static () => { });
            }

            if (!_listeners.TryGetValue(eventName, out var handlers))
            {
                handlers = [];
                _listeners[eventName] = handlers;
            }

            handlers.Add(handler);
        }

        var done = 0;
        return new Subscription(() =>
        {
            if (Interlocked.Exchange(ref done, 1) == 1)
            {
                return;
            }

            lock (_gate)
            {
                if (_listeners.TryGetValue(eventName, out var handlers))
                {
                    handlers.Remove(handler);
                }
            }
        });
    }

    /// <summary>
    /// The next <paramref name="eventName"/> of this session that <paramref name="predicate"/> accepts. Fails with a
    /// <see cref="ProtocolError"/> when the session detaches or the connection closes first. Upstream's <c>once</c>.
    /// </summary>
    internal Task<JsonElement> OnceAsync(
        string eventName,
        Func<JsonElement, bool>? predicate = null,
        CancellationToken cancellationToken = default
    )
    {
        var source = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        IDisposable? subscription = null;
        CancellationTokenRegistration registration = default;

        void Fail(ProtocolError error) => source.TrySetException(error);

        lock (_gate)
        {
            if (_detached || _connection.IsClosed)
            {
                var reason = _connection.IsClosed ? "connection closed" : "session detached";
                return Task.FromException<JsonElement>(new ProtocolError(eventName, reason));
            }

            _waiters.Add(Fail);
            subscription = On(eventName, parameters =>
            {
                try
                {
                    if (predicate is null || predicate(parameters))
                    {
                        source.TrySetResult(parameters);
                    }
                }
                catch (Exception error)
                {
                    source.TrySetException(error);
                }
            });
        }

        registration = cancellationToken.Register(() => source.TrySetCanceled(cancellationToken));
        _ = source.Task.ContinueWith(
            _ =>
            {
                registration.Unregister();
                subscription.Dispose();
                lock (_gate)
                {
                    _waiters.Remove(Fail);
                }
            },
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default
        );
        return source.Task;
    }

    internal void Emit(string eventName, JsonElement parameters)
    {
        Action<JsonElement>[] handlers;
        lock (_gate)
        {
            handlers = _listeners.TryGetValue(eventName, out var list) ? [.. list] : [];
        }

        foreach (var handler in handlers)
        {
            try
            {
                handler(parameters);
            }
            catch (Exception error)
            {
                // One listener's failure must not stop the shared reader and fail every other command.
                System.Diagnostics.Trace.TraceError($"a listener of {eventName} threw: {error}");
            }
        }
    }

    internal void MarkDetached()
    {
        lock (_gate)
        {
            foreach (var reject in _waiters)
            {
                reject(new ProtocolError("event", _connection.IsClosed ? "connection closed" : "session detached"));
            }

            _waiters.Clear();
            _detached = true;
            _listeners.Clear();
        }
    }

    private sealed class Subscription(Action unsubscribe) : IDisposable
    {
        public void Dispose() => unsubscribe();
    }
}
