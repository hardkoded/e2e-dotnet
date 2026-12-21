// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace E2E.Mobile.Tests;

/// <summary>
/// A scripted agent-device daemon over its socket transport (newline-delimited JSON on a TCP loopback port), for the .NET-only tests of
/// <see cref="AgentDeviceDaemon"/> and <see cref="AgentDeviceRpcClient"/>. Each request line is recorded and answered by the callback.
/// </summary>
internal sealed class FakeSocketDaemon : IDisposable
{
    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _stop = new();
    private readonly Func<JsonObject, string> _answer;
    private readonly Task _accepting;
    private readonly List<JsonObject> _requests = [];

    public FakeSocketDaemon(Func<JsonObject, string>? answer = null)
    {
        _answer = answer ?? (_ => """{"ok":true,"data":{}}""");
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _accepting = Task.Run(AcceptAsync);
    }

    public int Port { get; }

    public JsonObject[] Requests()
    {
        lock (_requests)
        {
            return [.. _requests];
        }
    }

    private async Task AcceptAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync(_stop.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (SocketException)
            {
                return;
            }

            _ = Task.Run(() => AnswerAsync(client));
        }
    }

    private async Task AnswerAsync(TcpClient client)
    {
        using (client)
        {
            try
            {
                using var stream = client.GetStream();
                using var reader = new StreamReader(
                    stream,
                    new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
                    detectEncodingFromByteOrderMarks: false,
                    bufferSize: 4096,
                    leaveOpen: true
                );
                var line = await reader.ReadLineAsync().ConfigureAwait(false);
                if (line is null)
                {
                    return;
                }

                var request = JsonNode.Parse(line)!.AsObject();
                lock (_requests)
                {
                    _requests.Add((JsonObject)request.DeepClone());
                }

                var body = Encoding.UTF8.GetBytes(_answer((JsonObject)request.DeepClone()) + "\n");
                await stream.WriteAsync(body).ConfigureAwait(false);
                await stream.FlushAsync().ConfigureAwait(false);
            }
            catch (Exception cause) when (cause is IOException or JsonException or OperationCanceledException)
            {
                System.Diagnostics.Debug.WriteLine($"Fake socket daemon ignored: {cause.Message}");
            }
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _listener.Stop();
        try
        {
            _accepting.Wait(TimeSpan.FromSeconds(2));
        }
        catch (AggregateException cause)
        {
            System.Diagnostics.Debug.WriteLine($"Fake socket daemon accept loop ended: {cause.Message}");
        }

        _stop.Dispose();
    }
}
