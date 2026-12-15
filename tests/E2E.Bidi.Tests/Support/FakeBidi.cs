// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Buffers;
using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using WebDriverBiDi;
using WebDriverBiDi.Protocol;

namespace E2E.Bidi.Tests;

/// <summary>One command the fake browser received: its method, and its parameters as the protocol carries them.</summary>
/// <param name="Id">The command's id.</param>
/// <param name="Method">The command's method, such as <c>script.callFunction</c>.</param>
/// <param name="Params">The command's parameters.</param>
internal sealed record FakeCommand(long Id, string Method, JsonElement Params);

/// <summary>What the fake browser answers a command with: the JSON of a result, or a protocol error.</summary>
internal abstract record FakeAnswer
{
    /// <summary>A success carrying <paramref name="json"/> as its result.</summary>
    public static FakeAnswer Success(string json) => new Succeeded(json);

    /// <summary>An error answer: the protocol's error code and message.</summary>
    public static FakeAnswer Error(string code, string message = "") => new Failed(code, message);

    internal sealed record Succeeded(string Json) : FakeAnswer;

    internal sealed record Failed(string Code, string Message) : FakeAnswer;
}

/// <summary>
/// .NET-only: a connection nothing real is behind, which hands each command to a test and sends back what the test answers. Upstream's unit
/// tests give <c>BidiConnection</c> a <c>BidiTransport</c> of their own; the port's protocol client is the library's
/// <see cref="BiDiDriver"/>, which takes a <see cref="Connection"/> in the same place.
/// </summary>
internal sealed class FakeConnection(Func<FakeCommand, Task<FakeAnswer>> handler) : Connection
{
    private readonly Channel<byte[]> _incoming = Channel.CreateUnbounded<byte[]>();
    private volatile bool _open;

    /// <inheritdoc />
    public override ConnectionKind ConnectionKind => ConnectionKind.WebSocket;

    /// <inheritdoc />
    protected override bool IsConnectionOpen => _open;

    /// <summary>.NET-only: the method of each response written, in the order written, so a test can wait until a given answer is on its way.</summary>
    public ConcurrentQueue<string> Responses { get; } = new();

    /// <summary>Sends an event to the driver, as the browser would.</summary>
    public void Emit(string method, string paramsJson) =>
        _incoming.Writer.TryWrite(
            Encoding.UTF8.GetBytes($$"""{"type":"event","method":"{{method}}","params":{{paramsJson}}}""")
        );

    /// <summary>Tells the driver the remote end went away, as a crashed browser's connection does. Upstream's tests call <c>connection.shutDown(reason)</c>.</summary>
    public Task LoseAsync() => NotifyRemoteDisconnectedObserversAsync();

    /// <inheritdoc />
    protected override Task StartConnectionAsync(CancellationToken cancellationToken)
    {
        _open = true;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    protected override Task StopConnectionAsync(CancellationToken cancellationToken)
    {
        _open = false;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    protected override async Task SendConnectionDataAsync(
        ReadOnlyMemory<byte> data,
        CancellationToken cancellationToken
    )
    {
        using var document = JsonDocument.Parse(data);
        var root = document.RootElement;
        var command = new FakeCommand(
            root.GetProperty("id").GetInt64(),
            root.GetProperty("method").GetString()!,
            root.TryGetProperty("params", out var parameters) ? parameters.Clone() : default
        );
        _ = Task.Run(
            async () =>
            {
                var answer =
                    command.Method == "session.new"
                        ? FakeAnswer.Success(SessionNew)
                        : await handler(command).ConfigureAwait(false);
                var text = answer switch
                {
                    FakeAnswer.Succeeded ok => $$"""{"type":"success","id":{{command.Id}},"result":{{ok.Json}}}""",
                    FakeAnswer.Failed failed =>
                        $$"""{"type":"error","id":{{command.Id}},"error":{{JsonSerializer.Serialize(failed.Code)}},"message":{{JsonSerializer.Serialize(failed.Message)}}}""",
                    _ => throw new InvalidOperationException("An answer is a success or an error."),
                };
                _incoming.Writer.TryWrite(Encoding.UTF8.GetBytes(text));
                Responses.Enqueue(command.Method);
            },
            CancellationToken.None
        );
        await Task.CompletedTask.ConfigureAwait(false);
    }

    /// <inheritdoc />
    protected override async Task ReceiveDataAsync()
    {
        try
        {
            while (await _incoming.Reader.WaitToReadAsync(ConnectionCancellationToken).ConfigureAwait(false))
            {
                while (_incoming.Reader.TryRead(out var bytes))
                {
                    await NotifyDataReceivedObserverAsync(new Owner(bytes), bytes.Length).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // The connection stopped: nothing more arrives.
            _incoming.Writer.TryComplete();
        }
    }

    /// <inheritdoc />
    protected override ValueTask DisposeAsyncCore() => ValueTask.CompletedTask;

    private const string SessionNew =
        """{"sessionId":"session","capabilities":{"acceptInsecureCerts":false,"browserName":"fake","browserVersion":"1","platformName":"linux","setWindowRect":false,"userAgent":"fake"}}""";

    private sealed class Owner(byte[] bytes) : IMemoryOwner<byte>
    {
        public Memory<byte> Memory { get; } = bytes;

        public void Dispose() { }
    }
}

/// <summary>A browser the engine drives over a connection nothing real is behind: each test answers the commands it cares about.</summary>
internal sealed class FakeBrowser : IAsyncDisposable
{
    private readonly FakeConnection _connection;

    private FakeBrowser(Func<FakeCommand, Task<FakeAnswer>> handler)
    {
        _connection = new FakeConnection(handler);
        Driver = new BiDiDriver(TimeSpan.FromSeconds(5), new Transport(_connection));
    }

    /// <summary>The protocol session over the fake connection.</summary>
    public BiDiDriver Driver { get; }

    /// <summary>Starts a driver whose commands <paramref name="handler"/> answers.</summary>
    public static async Task<FakeBrowser> StartAsync(Func<FakeCommand, Task<FakeAnswer>> handler)
    {
        var browser = new FakeBrowser(handler);
        await browser.Driver.StartAsync("ws://fake").ConfigureAwait(false);
        return browser;
    }

    /// <inheritdoc cref="StartAsync(Func{FakeCommand, Task{FakeAnswer}})"/>
    public static Task<FakeBrowser> StartAsync(Func<FakeCommand, FakeAnswer> handler) =>
        StartAsync(command => Task.FromResult(handler(command)));

    /// <summary>Sends an event to the driver, as the browser would.</summary>
    public void Emit(string method, string paramsJson) => _connection.Emit(method, paramsJson);

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await Driver.StopAsync().ConfigureAwait(false);
        await Driver.DisposeAsync().ConfigureAwait(false);
    }
}
