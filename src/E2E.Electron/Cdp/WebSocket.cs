// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Net.WebSockets;
using System.Text;

namespace E2E.Electron.Cdp;

/// <content><c>webSocketTransport</c>, upstream's <c>electron/src/cdp/websocket.ts</c>.</content>
public static partial class Transports
{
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
