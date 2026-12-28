// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Net;
using System.Net.Sockets;
using System.Text.Json.Nodes;

namespace E2E.MobileExperimental.Core.IosXctest;

// One client of a runner: it connects, sends a request, and reads the answer, inside the call's own time. Upstream's
// `ios_xctest/client.rs`.
//
// A runner that is gone is started again when this machine can, but a request that may have reached it is never sent
// twice unless it only reads.

/// <summary>
/// A connection that blocks for a time slice at most. Upstream's <c>Wire</c>. <see cref="Read"/> and <see cref="Write"/>
/// answer null when the slice ran out, 0 when the connection closed, and throw when it broke.
/// </summary>
internal interface IWire : IDisposable
{
    int? Read(byte[] buffer);

    int? Write(byte[] bytes, int offset, int count);
}

/// <summary>Where a runner listens.</summary>
internal abstract record Route
{
    /// <summary>A simulator on this Mac's loopback, or a phone inside CoreDevice's tunnel.</summary>
    internal sealed record Tcp(string Host, ushort Port) : Route;

    /// <summary>A phone on a cable.</summary>
    internal sealed record Usb(string Udid, ushort Port) : Route;

    /// <summary>Connects on a task of its own, since neither the lookup of a name nor <c>connect</c> can be told to stop.</summary>
    public IWire Open(Call call)
    {
        var limit = call.Remaining < Client.ConnectLimit ? call.Remaining : Client.ConnectLimit;
        var until = Call.Now + limit;
        var opened = Task.Run(() => Connect(limit));
        try
        {
            while (true)
            {
                var done = opened.Wait(Client.Slice);
                call.Check();
                if (done)
                {
                    return opened.Result;
                }

                if (Call.Now >= until)
                {
                    throw new DriverFailureException(Unreachable("it took too long", call));
                }
            }
        }
        catch (AggregateException error)
        {
            var cause = error.GetBaseException();
            if (cause is not (IOException or SocketException or OperationCanceledException))
            {
                throw;
            }

            throw new DriverFailureException(Unreachable(cause.Message, call));
        }
        catch (DriverFailureException)
        {
            // One that connects after all is closed.
            _ = opened.ContinueWith(
                late =>
                {
                    if (late.Status == TaskStatus.RanToCompletion)
                    {
                        late.Result.Dispose();
                    }
                    else
                    {
                        _ = late.Exception;
                    }
                },
                TaskScheduler.Default
            );
            throw;
        }
    }

    internal static DriverFailure Unreachable(string why, Call call) =>
        DriverFailure.Engine($"{call.Label}: the XCTest runner cannot be reached: {why}").AsRetryable();

    private IWire Connect(TimeSpan limit)
    {
        if (this is Usb(var udid, var usbPort))
        {
            return new SocketWire(Usbmuxd.System().Connect(udid, usbPort, limit));
        }

        var (host, port) = (Tcp)this;
        var until = Call.Now + limit;
        Exception failure = new IOException($"{host} has no address");
        foreach (var address in Dns.GetHostAddresses(host))
        {
            var left = until - Call.Now;
            var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
            try
            {
                using var stop = new CancellationTokenSource(
                    left > TimeSpan.FromMilliseconds(1) ? left : TimeSpan.FromMilliseconds(1)
                );
                socket.ConnectAsync(new IPEndPoint(address, port), stop.Token).AsTask().GetAwaiter().GetResult();
                socket.NoDelay = true;
                return new SocketWire(socket);
            }
            catch (Exception error) when (error is SocketException or OperationCanceledException)
            {
                socket.Dispose();
                failure = error is SocketException ? error : new IOException("it took too long");
            }
        }

        throw failure;
    }
}

/// <summary>.NET-only: a socket that blocks for <see cref="Client.Slice"/> at most.</summary>
internal sealed class SocketWire : IWire
{
    private readonly Socket _socket;

    public SocketWire(Socket socket)
    {
        _socket = socket;
        _socket.Blocking = false;
    }

    public int? Read(byte[] buffer)
    {
        var count = _socket.Receive(buffer, 0, buffer.Length, SocketFlags.None, out var error);
        return Outcome(count, error, SelectMode.SelectRead);
    }

    public int? Write(byte[] bytes, int offset, int count)
    {
        var sent = _socket.Send(bytes, offset, count, SocketFlags.None, out var error);
        return Outcome(sent, error, SelectMode.SelectWrite);
    }

    public void Dispose() => _socket.Dispose();

    private int? Outcome(int count, SocketError error, SelectMode mode)
    {
        if (error == SocketError.Success)
        {
            return count;
        }

        if (error is not (SocketError.WouldBlock or SocketError.Interrupted or SocketError.IOPending))
        {
            throw new SocketException((int)error);
        }

        _socket.Poll(Client.Slice, mode);
        return null;
    }
}

/// <summary>Where a runner is, and what it takes to be let in.</summary>
internal sealed record Link(Route Route, string Token)
{
    /// <summary>Leaves the token out.</summary>
    public override string ToString() => $"Link {{ Route = {Route} }}";
}

/// <summary>Starts the runner again, brings the named app back to the front, and says where the runner is now.</summary>
internal delegate Link Restart(string? restore, Call call);

/// <summary>Whether a request can be sent again when its answer was lost.</summary>
internal enum Effect
{
    Read,
    Act,
}

/// <summary>What the runner says about itself and its device.</summary>
internal sealed record Greeting
{
    public required double Scale { get; init; }
}

internal sealed class Client : IDisposable
{
    /// <summary>How long a socket blocks before the call's cancel and deadline are looked at again.</summary>
    public static readonly TimeSpan Slice = TimeSpan.FromMilliseconds(50);

    /// <summary>The longest a connection may take to open, and the runner behind it to say who it is.</summary>
    public static readonly TimeSpan ConnectLimit = TimeSpan.FromSeconds(5);

    /// <summary>
    /// A connection unused for this long is tried with a ping before input goes over it, since a dead one takes the input's
    /// bytes and only then says so.
    /// </summary>
    private static readonly TimeSpan s_stale = TimeSpan.FromSeconds(1);

    private readonly Restart? _restart;
    private Link _link;
    private IWire? _wire;
    private TimeSpan _used;

    /// <summary><paramref name="restart"/> is for a runner that this machine can start again.</summary>
    public Client(Link link, Restart? restart)
    {
        _link = link;
        _restart = restart;
    }

    /// <summary>A client on a connection that is open already, for the tests.</summary>
    internal Client(Link link, IWire wire)
        : this(link, restart: null)
    {
        _wire = wire;
        _used = Call.Now;
    }

    /// <summary>The app that a runner which is started again brings back.</summary>
    public string? Restore { get; set; }

    /// <summary>Asks the runner who it is, which also proves that the token is right and nothing else answers on the port.</summary>
    public Greeting Greet(Call call) => Send(Effect.Read, new JsonObject { ["op"] = "ping" }, call).Read<Greeting>();

    /// <summary>Sends one request. A failure after it may have run is delivered, unless the request only reads.</summary>
    public Reply Send(Effect effect, JsonObject request, Call call)
    {
        if (effect == Effect.Act && _wire is not null && Call.Now - _used > s_stale)
        {
            ExchangeUntilAnswered(Effect.Read, new JsonObject { ["op"] = "ping" }, call);
        }

        return ExchangeUntilAnswered(effect, request, call);
    }

    public void Dispose() => Drop();

    [SlopwatchSuppress("SW003", "As upstream: the next turn of the loop says that the call ended")]
    private Reply ExchangeUntilAnswered(Effect effect, JsonObject request, Call call)
    {
        var retried = false;
        var busy = false;
        while (true)
        {
            try
            {
                call.Check();
                Connect(call);
            }
            catch (DriverFailureException failure) when (busy && failure.Failure.Code == DriverErrorCode.Timeout)
            {
                throw new DriverFailureException(
                    new DriverFailure(failure.Failure.Code, $"{call.Label}: another client drives the XCTest runner")
                );
            }

            request["token"] = _link.Token;
            Broken broken;
            try
            {
                var reply = Exchange(request, call);
                if (reply.Refusal() is { } refusal)
                {
                    if (refusal.IsBusy())
                    {
                        // The runner may still finish a request whose caller gave up, and then it closes that connection.
                        Drop();
                        busy = true;
                        try
                        {
                            call.Wait(TimeSpan.FromMilliseconds(20));
                        }
                        catch (DriverFailureException)
                        {
                            // The next turn says so.
                        }

                        continue;
                    }

                    throw new DriverFailureException(Refused(refusal.IntoFailure(call.Label), effect));
                }

                try
                {
                    // The engine gave up on it, whatever the runner did.
                    call.Check();
                }
                catch (DriverFailureException stopped) when (effect == Effect.Act)
                {
                    throw new DriverFailureException(stopped.Failure.AsDelivered());
                }

                return reply;
            }
            catch (Broken caught)
            {
                broken = caught;
            }

            Drop();
            var delivered = broken.Sent && effect == Effect.Act;
            DriverFailure lost;
            if (broken.Stopped is { } why)
            {
                lost = why;
            }
            else if (!delivered && !retried)
            {
                retried = true;
                continue;
            }
            else
            {
                lost = DriverFailure
                    .Engine($"{call.Label}: the connection to the XCTest runner was lost: {broken.Message}")
                    .AsRetryable();
            }

            throw new DriverFailureException(delivered ? lost.AsDelivered() : lost);
        }
    }

    /// <summary>Connects when there is no connection, and starts the runner first when it is gone.</summary>
    private void Connect(Call call)
    {
        if (_wire is not null)
        {
            return;
        }

        try
        {
            Reach(call);
            return;
        }
        catch (DriverFailureException)
        {
            call.Check();
            if (_restart is null)
            {
                throw;
            }
        }

        // Bringing the app back changes the device, but nothing of this request went out.
        try
        {
            _link = _restart(Restore, call);
        }
        catch (DriverFailureException failure) when (failure.Failure.Delivered)
        {
            var undelivered = new DriverFailure(failure.Failure.Code, failure.Failure.Message);
            throw new DriverFailureException(
                failure.Failure.Hint is { } hint ? undelivered.WithHint(hint) : undelivered
            );
        }

        Reach(call);
    }

    /// <summary>
    /// Opens a connection, and has the runner prove that it knows the token before the token goes out: when a runner ends,
    /// any program on this machine can take its port.
    /// </summary>
    private void Reach(Call call)
    {
        var wire = _link.Route.Open(call);
        var kept = false;
        try
        {
            var nonce = Protocol.Nonce();
            var hello = Protocol.RequestFrame(new JsonObject { ["op"] = "hello", ["nonce"] = nonce });
            var limited = call.Capped(ConnectLimit);
            Reply? answer = null;
            Broken? broken = null;
            try
            {
                WriteAll(wire, hello, limited);
                answer = ReadReply(wire, limited);
            }
            catch (Broken caught)
            {
                broken = caught;
            }

            call.Check();
            if (answer is null)
            {
                var why = broken?.Stopped is null ? broken?.Message ?? "" : "it did not answer";
                throw new DriverFailureException(Route.Unreachable(why, call));
            }

            if (!Proves(answer, nonce))
            {
                throw new DriverFailureException(
                    DriverFailure
                        .InvalidConfig(
                            $"{call.Label}: what answers at the XCTest runner's address does not know the session's token"
                        )
                        .WithHint("end the program that took the runner's port, and open the session again")
                );
            }

            _wire = wire;
            _used = Call.Now;
            kept = true;
        }
        finally
        {
            if (!kept)
            {
                wire.Dispose();
            }
        }
    }

    private bool Proves(Reply answer, string nonce)
    {
        try
        {
            return answer.Read<Proof>().Text == Protocol.Prove(_link.Token, nonce);
        }
        catch (DriverFailureException)
        {
            return false;
        }
    }

    private Reply Exchange(JsonObject request, Call call)
    {
        byte[] frame;
        try
        {
            frame = Protocol.RequestFrame(request);
        }
        catch (DriverFailureException failure)
        {
            throw new Broken(failure.Failure);
        }

        var wire = _wire ?? throw new Broken("no connection");
        WriteAll(wire, frame, call);
        try
        {
            return ReadReply(wire, call);
        }
        catch (Broken broken)
        {
            broken.Sent = true;
            throw;
        }
        finally
        {
            _used = Call.Now;
        }
    }

    private void Drop()
    {
        _wire?.Dispose();
        _wire = null;
    }

    /// <summary>The runner cannot tell a request that reads from one that acts, and calls either delivered when it cannot be sure.</summary>
    private static DriverFailure Refused(DriverFailure failure, Effect effect)
    {
        if (effect == Effect.Act)
        {
            return failure;
        }

        var undelivered = new DriverFailure(failure.Code, failure.Message);
        return failure.Code == DriverErrorCode.EngineFailure ? undelivered.AsRetryable() : undelivered;
    }

    private static Reply ReadReply(IWire wire, Call call)
    {
        var received = new MemoryStream();
        ReadUntil(wire, received, Protocol.ReplyHeadSize, call);
        var head = ReplyHead.Parse(received.GetBuffer().AsSpan(0, Protocol.ReplyHeadSize))
            ?? throw new Broken("something else answers on its port");
        ReadUntil(wire, received, Protocol.ReplyHeadSize + head.Body(), call);
        return head.Reply(received.GetBuffer().AsSpan(Protocol.ReplyHeadSize, head.Body()));
    }

    /// <summary>Reads until <paramref name="received"/> holds <paramref name="wanted"/> bytes or more. A runner that sends a little at a time gets no more than the call's time.</summary>
    private static void ReadUntil(IWire wire, MemoryStream received, int wanted, Call call)
    {
        var buffer = new byte[Math.Clamp(wanted - (int)received.Length, 4 << 10, 256 << 10)];
        while (received.Length < wanted)
        {
            Check(call);
            var count = Guard(() => wire.Read(buffer));
            if (count == 0)
            {
                throw new Broken("it closed the connection");
            }

            received.Write(buffer, 0, count ?? 0);
        }
    }

    private static void WriteAll(IWire wire, byte[] bytes, Call call)
    {
        for (var offset = 0; offset < bytes.Length; )
        {
            Check(call);
            var count = Guard(() => wire.Write(bytes, offset, bytes.Length - offset));
            if (count == 0)
            {
                throw new Broken("it closed the connection");
            }

            offset += count ?? 0;
        }
    }

    private static void Check(Call call)
    {
        try
        {
            call.Check();
        }
        catch (DriverFailureException failure)
        {
            throw new Broken(failure.Failure);
        }
    }

    /// <summary>Any error but a time slice that ran out is the connection's end.</summary>
    private static int? Guard(Func<int?> transfer)
    {
        try
        {
            return transfer();
        }
        catch (Exception error) when (error is IOException or SocketException)
        {
            throw new Broken(error.Message);
        }
    }

    /// <summary>An exchange that did not get its answer. Upstream's <c>Broken</c> and <c>Why</c>.</summary>
    private sealed class Broken : Exception
    {
        /// <summary>The connection was lost.</summary>
        public Broken(string cause)
            : base(cause) { }

        /// <summary>The call was cancelled or ran out of time.</summary>
        public Broken(DriverFailure stopped)
            : base(stopped.Message)
        {
            Stopped = stopped;
        }

        public DriverFailure? Stopped { get; }

        /// <summary>The whole request went out, so the runner may have carried it out.</summary>
        public bool Sent { get; set; }
    }
}
