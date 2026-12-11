// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace E2E.Bidi.Protocol;

/// <summary>A text transport carrying BiDi messages. Port of upstream's <c>BidiTransport</c> in <c>protocol/connection.ts</c>.</summary>
public interface IBidiTransport
{
    /// <summary>Sends one message.</summary>
    void Send(string message);

    /// <summary>Calls <paramref name="handler"/> with each message received.</summary>
    void OnMessage(Action<string> handler);

    /// <summary>Calls <paramref name="handler"/> once the transport is gone, with why when the transport knows.</summary>
    void OnClose(Action<string?> handler);

    /// <summary>Closes the transport.</summary>
    void Close();
}

/// <summary>
/// A BiDi error response: <see cref="Error"/> is the protocol's error code (<c>no such node</c>, <c>no such frame</c>,
/// <c>invalid argument</c>), the message the remote end's own words. Port of upstream's <c>BidiError</c>.
/// </summary>
public sealed class BidiError : Exception
{
    /// <summary>Creates the failure of <paramref name="method"/>.</summary>
    public BidiError(string method, string error, string message)
        : base($"{method}: {error}{(message.Length == 0 ? "" : $": {message}")}")
    {
        Error = error;
        Method = method;
    }

    /// <summary>The protocol's error code.</summary>
    public string Error { get; }

    /// <summary>The method that failed.</summary>
    public string Method { get; }
}

/// <summary>The connection closed with commands in flight, or before one was sent. Port of upstream's <c>BidiClosedError</c>.</summary>
public sealed class BidiClosedError : Exception
{
    /// <summary>Creates the failure, with why the connection closed when it is known.</summary>
    public BidiClosedError(string? reason)
        : base($"the browser connection closed{(string.IsNullOrEmpty(reason) ? "" : $": {reason}")}") { }
}

/// <summary>
/// A thin WebDriver BiDi client: commands and events over one text transport (a WebSocket to Firefox, the chromium-bidi mapper's
/// stdio for Chromium). Commands are matched to their responses by id; every pending command is rejected once the transport closes.
/// Port of upstream's <c>BidiConnection</c>. Commands and events are untyped JSON, since there is no <c>webdriver-bidi-protocol</c>
/// typing package.
/// </summary>
public sealed class BidiConnection
{
    private readonly IBidiTransport _transport;
    private readonly ConcurrentDictionary<long, Pending> _pending = new();
    private readonly Dictionary<string, List<Action<JsonElement>>> _listeners = [];
    private readonly List<Action<string?>> _closeHandlers = [];
    private readonly object _gate = new();
    private long _nextId;
    private string? _closedReason;
    private bool _closed;

    /// <summary>Starts a session over <paramref name="transport"/>.</summary>
    public BidiConnection(IBidiTransport transport)
    {
        _transport = transport;
        transport.OnMessage(Receive);
        transport.OnClose(ShutDown);
    }

    /// <summary>Whether the transport is gone.</summary>
    public bool Closed
    {
        get
        {
            lock (_gate)
            {
                return _closed;
            }
        }
    }

    /// <summary>
    /// Sends one command and returns its result, or throws the <see cref="BidiError"/> the remote end answered. Upstream's <c>send</c>.
    /// </summary>
    public Task<JsonElement> SendAsync(
        string method,
        object? parameters = null,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var id = Interlocked.Increment(ref _nextId);
        var source = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_gate)
        {
            // Registered under the lock that marks the connection closed, so a shut down cannot miss this command.
            if (_closed)
            {
                return Task.FromException<JsonElement>(new BidiClosedError(_closedReason));
            }

            _pending[id] = new Pending(method, source);
        }

        CancellationTokenRegistration registration = default;
        if (cancellationToken.CanBeCanceled)
        {
            registration = cancellationToken.Register(() =>
            {
                if (_pending.TryRemove(id, out _))
                {
                    source.TrySetCanceled(cancellationToken);
                }
            });
        }

        try
        {
            var message = new JsonObject
            {
                ["id"] = id,
                ["method"] = method,
                ["params"] = parameters is null ? new JsonObject() : JsonSerializer.SerializeToNode(parameters),
            };
            _transport.Send(message.ToJsonString());
        }
        catch (Exception cause)
        {
            _pending.TryRemove(id, out _);
            registration.Dispose();
            return Task.FromException<JsonElement>(cause);
        }

        return Await(source.Task, registration);
    }

    /// <summary>Calls <paramref name="handler"/> for each event named <paramref name="eventName"/> until the returned action is called. Upstream's <c>on</c>.</summary>
    public Action On(string eventName, Action<JsonElement> handler)
    {
        // A wrapper of its own, so registering one handler twice yields two independent subscriptions.
        Action<JsonElement> registered = e => handler(e);
        lock (_gate)
        {
            if (!_listeners.TryGetValue(eventName, out var list))
            {
                list = [];
                _listeners[eventName] = list;
            }

            list.Add(registered);
        }

        return () =>
        {
            lock (_gate)
            {
                if (_listeners.TryGetValue(eventName, out var list))
                {
                    list.Remove(registered);
                }
            }
        };
    }

    /// <summary>Calls <paramref name="handler"/> once, when the transport closes. Upstream's <c>onClose</c>.</summary>
    public Action OnClose(Action<string?> handler)
    {
        string? reason;
        Action<string?> registered = r => handler(r);
        lock (_gate)
        {
            if (!_closed)
            {
                _closeHandlers.Add(registered);
                return () =>
                {
                    lock (_gate)
                    {
                        _closeHandlers.Remove(registered);
                    }
                };
            }

            reason = _closedReason;
        }

        handler(reason);
        return () => { };
    }

    /// <summary>Closes the transport; pending commands fail. Upstream's <c>close</c>.</summary>
    public void Close()
    {
        lock (_gate)
        {
            if (_closed)
            {
                return;
            }
        }

        // The reason is recorded first: a transport that reports its own close while closing would otherwise win with its text.
        ShutDown("closed by the engine");
        _transport.Close();
    }

    private static async Task<JsonElement> Await(Task<JsonElement> task, CancellationTokenRegistration registration)
    {
        try
        {
            return await task.ConfigureAwait(false);
        }
        finally
        {
            await registration.DisposeAsync().ConfigureAwait(false);
        }
    }

    private void Receive(string text)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(text);
        }
        catch (JsonException)
        {
            return;
        }

        using (document)
        {
            var root = document.RootElement;
            // A line that is no message, such as `null` on the mapper's stdout, is dropped like one that is no JSON.
            if (root.ValueKind != JsonValueKind.Object)
            {
                return;
            }

            var type =
                root.TryGetProperty("type", out var typeElement) && typeElement.ValueKind == JsonValueKind.String
                    ? typeElement.GetString()
                    : null;
            if (
                root.TryGetProperty("id", out var idElement)
                && idElement.ValueKind == JsonValueKind.Number
                && idElement.TryGetInt64(out var id)
            )
            {
                if (!_pending.TryRemove(id, out var pending))
                {
                    return;
                }

                if (type == "error")
                {
                    var code =
                        root.TryGetProperty("error", out var errorElement)
                        && errorElement.ValueKind != JsonValueKind.Null
                            ? errorElement.ToString()
                            : "unknown error";
                    var message =
                        root.TryGetProperty("message", out var messageElement)
                        && messageElement.ValueKind == JsonValueKind.String
                            ? messageElement.GetString()!
                            : "";
                    pending.Source.TrySetException(new BidiError(pending.Method, code, message));
                }
                else
                {
                    pending.Source.TrySetResult(
                        root.TryGetProperty("result", out var result) ? result.Clone() : default
                    );
                }

                return;
            }

            if (
                type == "event"
                && root.TryGetProperty("method", out var methodElement)
                && methodElement.ValueKind == JsonValueKind.String
            )
            {
                Action<JsonElement>[] snapshot;
                lock (_gate)
                {
                    if (!_listeners.TryGetValue(methodElement.GetString()!, out var list))
                    {
                        return;
                    }

                    snapshot = [.. list];
                }

                var parameters = root.TryGetProperty("params", out var p) ? p.Clone() : default;
                foreach (var listener in snapshot)
                {
                    try
                    {
                        listener(parameters);
                    }
                    catch (Exception error)
                    {
                        // A listener's fault is its own; the connection keeps serving the others.
                        System.Diagnostics.Trace.TraceWarning($"a BiDi event listener failed: {error.Message}");
                    }
                }
            }
        }
    }

    private void ShutDown(string? reason)
    {
        Action<string?>[] handlers;
        lock (_gate)
        {
            if (_closed)
            {
                return;
            }

            _closed = true;
            _closedReason = reason;
            handlers = [.. _closeHandlers];
            _closeHandlers.Clear();
        }

        var error = new BidiClosedError(reason);
        foreach (var key in _pending.Keys)
        {
            if (_pending.TryRemove(key, out var pending))
            {
                pending.Source.TrySetException(error);
            }
        }

        foreach (var handler in handlers)
        {
            try
            {
                handler(reason);
            }
            catch (Exception failure)
            {
                // Nothing to report to.
                System.Diagnostics.Trace.TraceWarning($"a BiDi close handler failed: {failure.Message}");
            }
        }
    }

    private sealed record Pending(string Method, TaskCompletionSource<JsonElement> Source);
}
