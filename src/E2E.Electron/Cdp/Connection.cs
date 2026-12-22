// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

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
/// The transports of <c>cdp/connection.ts</c> (<c>pipeTransport</c>, <c>webSocketTransport</c>). .NET-only holder name: C# has no
/// free functions. Commands and events are untyped JSON, since there is no <c>devtools-protocol</c> typing package.
/// </summary>
public static class Transports
{
    /// <summary>
    /// The pipe a browser started with <c>--remote-debugging-pipe</c> reads commands from (its fd 3) and writes to (its fd 4): JSON
    /// messages, each ended by a NUL byte. No port is opened, so no other process can connect. Upstream's <c>pipeTransport</c>.
    /// </summary>
    public static ITransport PipeTransport(Stream write, Stream read) => new PipeTransportImpl(write, read);

    /// <summary>
    /// A WebSocket endpoint, such as the one a Node inspector listens on; throws when it cannot be reached within
    /// <paramref name="timeout"/>. Upstream's <c>webSocketTransport</c>.
    /// </summary>
    public static async Task<ITransport> WebSocketTransportAsync(
        Uri url,
        TimeSpan timeout,
        CancellationToken cancellationToken = default
    )
    {
        var socket = new ClientWebSocket();
        try
        {
            using var timer = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timer.CancelAfter(timeout);
            try
            {
                await socket.ConnectAsync(url, timer.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new TimeoutException($"no answer from {url} within {(int)timeout.TotalMilliseconds}ms");
            }
            catch (WebSocketException error)
            {
                throw new InvalidOperationException($"cannot connect to {url}", error);
            }
        }
        catch
        {
            socket.Dispose();
            throw;
        }

        return new WebSocketTransportImpl(socket);
    }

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
                Closed();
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

    private sealed class WebSocketTransportImpl : ITransport
    {
        private readonly ClientWebSocket _socket;
        private readonly List<Action<string>> _messageHandlers = [];
        private readonly List<Action> _closeHandlers = [];
        private readonly SemaphoreSlim _sendLock = new(1, 1);
        private readonly CancellationTokenSource _lifetime = new();
        private int _started;
        private bool _closedRaised;

        public WebSocketTransportImpl(ClientWebSocket socket)
        {
            _socket = socket;
        }

        public void Send(string message)
        {
            var bytes = Encoding.UTF8.GetBytes(message);
            _ = SendAsync(bytes);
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
                _ = Task.Run(ReceiveLoopAsync);
            }
        }

        public void OnClose(Action handler)
        {
            var already = false;
            lock (_closeHandlers)
            {
                if (_closedRaised)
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
            try
            {
                _lifetime.Cancel();
                _socket.Abort();
            }
            finally
            {
                _socket.Dispose();
                RaiseClosed();
            }
        }

        private async Task SendAsync(byte[] bytes)
        {
            try
            {
                await _sendLock.WaitAsync(_lifetime.Token).ConfigureAwait(false);
                try
                {
                    await _socket
                        .SendAsync(bytes, WebSocketMessageType.Text, true, _lifetime.Token)
                        .ConfigureAwait(false);
                }
                finally
                {
                    _sendLock.Release();
                }
            }
            catch (Exception error)
                when (error is WebSocketException or OperationCanceledException or ObjectDisposedException)
            {
                // A command that cannot be written has no answer coming: the connection ends.
                System.Diagnostics.Trace.TraceWarning($"websocket send failed: {error.Message}");
                Close();
            }
        }

        private async Task ReceiveLoopAsync()
        {
            var buffer = new byte[16 * 1024];
            var message = new MemoryStream();
            try
            {
                while (true)
                {
                    var result = await _socket.ReceiveAsync(buffer.AsMemory(), _lifetime.Token).ConfigureAwait(false);
                    if (result.MessageType == WebSocketMessageType.Close)
                    {
                        // The peer closed first: answer its close frame, within a bound, so it does not wait on a socket we dropped.
                        using var reply = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                        try
                        {
                            await _socket
                                .CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, reply.Token)
                                .ConfigureAwait(false);
                        }
                        catch (Exception error)
                            when (error is WebSocketException or OperationCanceledException or ObjectDisposedException)
                        {
                            System.Diagnostics.Trace.TraceInformation($"websocket close reply failed: {error.Message}");
                        }

                        break;
                    }

                    message.Write(buffer, 0, result.Count);
                    if (!result.EndOfMessage)
                    {
                        continue;
                    }

                    var text = Encoding.UTF8.GetString(message.GetBuffer(), 0, (int)message.Length);
                    message.SetLength(0);
                    Action<string>[] handlers;
                    lock (_messageHandlers)
                    {
                        handlers = [.. _messageHandlers];
                    }

                    foreach (var handler in handlers)
                    {
                        handler(text);
                    }
                }
            }
            catch (Exception error)
                when (error is WebSocketException or OperationCanceledException or ObjectDisposedException)
            {
                System.Diagnostics.Trace.TraceInformation($"websocket receive ended: {error.Message}");
            }
            finally
            {
                Close();
            }
        }

        private void RaiseClosed()
        {
            Action[] closers;
            lock (_closeHandlers)
            {
                if (_closedRaised)
                {
                    return;
                }

                _closedRaised = true;
                closers = [.. _closeHandlers];
            }

            foreach (var closer in closers)
            {
                closer();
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
    private readonly ITransport _transport;
    private readonly Dictionary<long, Pending> _pending = [];
    private readonly Dictionary<string, Session> _sessions = [];
    private readonly List<CloseRegistration> _closeHandlers = [];
    private readonly object _gate = new();
    private long _nextId = 1;
    private bool _closed;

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
            var message = new JsonObject
            {
                ["id"] = id,
                ["method"] = method,
                ["params"] = parameters is null ? new JsonObject() : JsonSerializer.SerializeToNode(parameters),
            };
            if (sessionId.Length > 0)
            {
                message["sessionId"] = sessionId;
            }

            payload = message.ToJsonString();
            source = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
            _pending[id] = new Pending(source, method, sessionId);
        }

        try
        {
            _transport.Send(payload);
        }
        catch
        {
            lock (_gate)
            {
                _pending.Remove(id);
            }

            throw;
        }

        return source.Task;
    }

    /// <summary>Runs <paramref name="handler"/> when the connection closes, once. Upstream's <c>onClose</c>.</summary>
    /// <param name="handler">What to run on the close.</param>
    /// <returns>A remover: each registration has its own remover, which removes only that registration. A connection that already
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
                var registration = new CloseRegistration(_closeHandlers, handler, _gate);
                _closeHandlers.Add(registration);
                Action remover = registration.Remove;
                return remover;
            }
        }

        runNow?.Invoke();
        return () => { };
    }

    /// <summary>Closes the transport; every pending command fails.</summary>
    public void Close()
    {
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
        if (
            message.Method == "Target.detachedFromTarget"
            && parameters.TryGetProperty("sessionId", out var detached)
            && detached.ValueKind == JsonValueKind.String
        )
        {
            Forget(detached.GetString()!);
        }

        session?.Emit(message.Method, parameters);
    }

    private static readonly JsonElement s_emptyObject = JsonDocument.Parse("{}").RootElement;

    private static JsonElement EmptyObject() => s_emptyObject;

    /// <summary>Drops a detached session. The browser never answers its pending commands, so they fail here rather than hang.</summary>
    private void Forget(string sessionId)
    {
        Session? session;
        List<Pending> failed = [];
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
            Root.MarkDetached();
            foreach (var session in sessions)
            {
                session.MarkDetached();
            }
        }

        foreach (var pending in failed)
        {
            pending.Source.TrySetException(new ProtocolError(pending.Method, "connection closed"));
        }

        List<CloseRegistration> registrations;
        lock (_gate)
        {
            registrations = [.. _closeHandlers];
            _closeHandlers.Clear();
        }

        List<Exception>? handlerErrors = null;
        foreach (var registration in registrations)
        {
            try
            {
                registration.Handler();
            }
            catch (Exception error)
            {
                handlerErrors ??= [];
                handlerErrors.Add(error);
            }
        }

        if (handlerErrors is not null)
        {
            throw new AggregateException(handlerErrors);
        }
    }

    /// <summary>One <see cref="OnClose"/> registration: the handler to run on the close, and a remover that removes
    /// only this registration.</summary>
    private sealed class CloseRegistration
    {
        private readonly List<CloseRegistration> _registrations;
        private readonly Action _handler;
        private readonly object _gate;

        public CloseRegistration(List<CloseRegistration> registrations, Action handler, object gate)
        {
            _registrations = registrations;
            _handler = handler;
            _gate = gate;
        }

        public Action Handler => _handler;

        public void Remove()
        {
            lock (_gate)
            {
                _registrations.Remove(this);
            }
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
            _detached = true;
            _listeners.Clear();
        }
    }

    private sealed class Subscription(Action unsubscribe) : IDisposable
    {
        public void Dispose() => unsubscribe();
    }
}
