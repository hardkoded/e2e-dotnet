// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Net.WebSockets;
using System.Text;

namespace E2E.Bidi.Protocol;

/// <summary>
/// The WebSocket the engine reaches a browser over: Firefox's BiDi endpoint, and Chromium's CDP endpoint from the mapper's process.
/// Port of upstream's <c>protocol/socket.ts</c>. .NET-only holder name: C# has no free functions. <see cref="ClientWebSocket"/> offers
/// no compression unless asked, which upstream's <c>ws</c> setup (<c>perMessageDeflate: false</c>) has to turn off.
/// </summary>
public static class Sockets
{
    /// <summary>The largest message taken from a browser: a full-page screenshot comes whole in one message. Upstream's <c>MAX_MESSAGE</c>.</summary>
    public const int MaxMessage = 256 * 1024 * 1024;

    /// <summary>
    /// Opens a WebSocket to the browser at <paramref name="url"/>, offering no compression. Completes once it is open; a cancelled
    /// token surfaces as cancellation. Upstream's <c>openSocket</c>.
    /// </summary>
    public static async Task<ClientWebSocket> OpenSocketAsync(Uri url, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var socket = new ClientWebSocket();
        try
        {
            await socket.ConnectAsync(url, cancellationToken).ConfigureAwait(false);
            return socket;
        }
        catch (WebSocketException cause)
        {
            socket.Dispose();
            throw new InvalidOperationException(
                $"the browser's WebSocket at {url} failed to open: {cause.Message}",
                cause
            );
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    /// <summary>BiDi over an open WebSocket. Upstream's <c>socketTransport</c>.</summary>
    public static IBidiTransport SocketTransport(ClientWebSocket socket) => new SocketTransportImpl(socket);

    private sealed class SocketTransportImpl : IBidiTransport
    {
        private readonly ClientWebSocket _socket;
        private readonly List<Action<string>> _messageHandlers = [];
        private readonly List<Action<string?>> _closeHandlers = [];
        private readonly SemaphoreSlim _sendLock = new(1, 1);
        private readonly CancellationTokenSource _lifetime = new();
        private int _started;
        private bool _closedRaised;
        private string? _closedReason;

        public SocketTransportImpl(ClientWebSocket socket)
        {
            _socket = socket;
        }

        public void Send(string message)
        {
            if (_lifetime.IsCancellationRequested)
            {
                throw new ObjectDisposedException(nameof(SocketTransportImpl));
            }

            _ = SendAsync(Encoding.UTF8.GetBytes(message));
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

        public void OnClose(Action<string?> handler)
        {
            string? reason = null;
            var already = false;
            lock (_closeHandlers)
            {
                if (_closedRaised)
                {
                    already = true;
                    reason = _closedReason;
                }
                else
                {
                    _closeHandlers.Add(handler);
                }
            }

            if (already)
            {
                handler(reason);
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
                RaiseClosed(null);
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
            using var message = new MemoryStream();
            string? reason = null;
            try
            {
                while (true)
                {
                    var result = await _socket.ReceiveAsync(buffer.AsMemory(), _lifetime.Token).ConfigureAwait(false);
                    if (result.MessageType == WebSocketMessageType.Close)
                    {
                        reason = string.IsNullOrEmpty(_socket.CloseStatusDescription)
                            ? $"code {(int?)_socket.CloseStatus ?? 1005}"
                            : _socket.CloseStatusDescription;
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

                    if (message.Length + result.Count > MaxMessage)
                    {
                        reason = "a message over the size limit";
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
                System.Diagnostics.Trace.TraceInformation($"websocket read ended: {error.Message}");
            }
            finally
            {
                RaiseClosed(reason);
                // A loop that ended on a peer's close or the size limit leaves nothing reading: release the socket.
                Close();
            }
        }

        private void RaiseClosed(string? reason)
        {
            Action<string?>[] handlers;
            lock (_closeHandlers)
            {
                if (_closedRaised)
                {
                    return;
                }

                _closedRaised = true;
                _closedReason = reason;
                handlers = [.. _closeHandlers];
            }

            foreach (var handler in handlers)
            {
                handler(reason);
            }
        }
    }
}
