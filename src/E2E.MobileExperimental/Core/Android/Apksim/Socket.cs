// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Net.Sockets;
using System.Runtime.Versioning;
using System.Text;

namespace E2E.MobileExperimental.Core.Android.Apksim;

// The control socket of a running engine: a line out, then `OK <bytes>` and as many bytes, or `ERR <reason>`. Upstream's
// `android/apksim/socket.rs`.
//
// The engine serves one connection at a time, and an idle one keeps everybody else waiting. So each command has its own.

/// <summary>The socket of one instance. Upstream's <c>Control</c>.</summary>
[UnsupportedOSPlatform("windows")]
internal sealed class Control(string path)
{
    /// <summary>How long one read or write blocks before the call's token and deadline are looked at again.</summary>
    private static readonly TimeSpan Slice = TimeSpan.FromMilliseconds(20);

    /// <summary>How long an engine has to say that it is there.</summary>
    private static readonly TimeSpan Ping = TimeSpan.FromMilliseconds(500);

    /// <summary>
    /// How long an engine whose queue is full is left alone. Linux says that the queue is full, and macOS refuses the
    /// connection, as it does when nobody listens.
    /// </summary>
    private static readonly TimeSpan QueueFull = TimeSpan.FromMilliseconds(10);

    private const string NoAppYet = "no app process in this instance";

    private const int MostHeader = 32;
    private const int MostReason = 8 * 1024;
    private const int MostPayload = 64 << 20;

    /// <summary>
    /// Why a command has no answer: it never went out whole, so nothing ran; it may have run; or the engine said no, with a
    /// reason that can quote the command. Upstream's <c>Lost</c>.
    /// </summary>
    private abstract record Lost
    {
        internal sealed record Unsent(DriverFailure Failure) : Lost;

        internal sealed record Unanswered(DriverFailure Failure) : Lost;

        internal sealed record Refused(string Reason) : Lost;
    }

    private static DriverFailure NotRunning(Call call) =>
        new DriverFailure(DriverErrorCode.AppNotOpen, $"{call.Label}: no app runs in the apksim instance").WithHint(
            "open the app first"
        );

    private static DriverFailure Ended(Call call) =>
        new(DriverErrorCode.AppNotOpen, $"{call.Label}: the app ended before it answered");

    /// <summary>Asks for a connection and does not wait for it: a full queue may never drain.</summary>
    private System.Net.Sockets.Socket Dial()
    {
        var address = new UnixDomainSocketEndPoint(path);
        var stream = new System.Net.Sockets.Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        try
        {
            stream.Blocking = false;
            stream.Connect(address);
            return stream;
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    private System.Net.Sockets.Socket Connect(Call call)
    {
        var again = true;
        while (true)
        {
            call.Check();
            try
            {
                return Dial();
            }
            catch (ArgumentOutOfRangeException)
            {
                throw new DriverFailureException(
                    DriverFailure
                        .InvalidConfig($"{call.Label}: the path of the apksim instance is too long for a socket")
                        .WithHint("give the instance a shorter name, or set DROIDSIM_ROOT to a shorter path")
                );
            }
            catch (SocketException error) when (Adb.IsSliceOver(error.SocketErrorCode))
            {
                call.Wait(QueueFull);
            }
            catch (SocketException error) when (error.SocketErrorCode == SocketError.ConnectionRefused && again)
            {
                again = false;
                call.Wait(QueueFull);
            }
            // .NET calls a path that is not there an address that is not available.
            catch (SocketException error)
                when (error.SocketErrorCode is SocketError.ConnectionRefused or SocketError.AddressNotAvailable)
            {
                throw new DriverFailureException(NotRunning(call));
            }
            catch (SocketException error)
            {
                throw new DriverFailureException(
                    DriverFailure.Engine($"{call.Label}: could not reach the apksim instance: {error.Message}")
                );
            }
        }
    }

    private static void WriteAll(System.Net.Sockets.Socket stream, ReadOnlySpan<byte> bytes, Call call)
    {
        while (!bytes.IsEmpty)
        {
            call.Check();
            if (!stream.Poll(Slice, SelectMode.SelectWrite))
            {
                continue;
            }

            var count = stream.Send(bytes, SocketFlags.None, out var error);
            if (error == SocketError.Success && count > 0)
            {
                bytes = bytes[count..];
            }
            else if (error is SocketError.Success or SocketError.Shutdown or SocketError.ConnectionReset)
            {
                throw new DriverFailureException(Ended(call));
            }
            else if (!Adb.IsSliceOver(error))
            {
                throw new DriverFailureException(
                    DriverFailure.Engine($"{call.Label}: writing to the apksim engine failed: {error}")
                );
            }
        }
    }

    /// <summary>Appends what is there, waiting for the first byte. Zero is the end of the stream.</summary>
    private static int ReadSome(System.Net.Sockets.Socket stream, Span<byte> buffer, Call call)
    {
        while (true)
        {
            call.Check();
            if (!stream.Poll(Slice, SelectMode.SelectRead))
            {
                continue;
            }

            var count = stream.Receive(buffer, SocketFlags.None, out var error);
            if (error == SocketError.Success)
            {
                return count;
            }

            if (error == SocketError.ConnectionReset)
            {
                return 0;
            }

            if (!Adb.IsSliceOver(error))
            {
                throw new DriverFailureException(
                    DriverFailure.Engine($"{call.Label}: reading from the apksim engine failed: {error}")
                );
            }
        }
    }

    private (byte[]? Payload, Lost? Lost) Exchange(string command, Call call)
    {
        if (command.AsSpan().ContainsAny('\r', '\n', '\0'))
        {
            return (
                null,
                new Lost.Unsent(
                    DriverFailure.InvalidArgument($"{call.Label}: a control character is in the way of the command")
                )
            );
        }

        System.Net.Sockets.Socket? stream = null;
        var sent = false;
        try
        {
            stream = Connect(call);
            // The engine runs a line once its end is there.
            WriteAll(stream, Encoding.UTF8.GetBytes(command + "\n"), call);
            sent = true;
            return Answer(stream, call);
        }
        catch (DriverFailureException failure)
        {
            return (null, sent ? new Lost.Unanswered(failure.Failure) : new Lost.Unsent(failure.Failure));
        }
        finally
        {
            stream?.Dispose();
        }
    }

    private static (byte[]? Payload, Lost? Lost) Answer(System.Net.Sockets.Socket stream, Call call)
    {
        DriverFailureException Strange() =>
            new(DriverFailure.Engine($"{call.Label}: the apksim engine sent no answer this driver knows"));

        var chunk = new byte[64 * 1024];
        using var bytes = new MemoryStream(4096);
        int end;
        while (true)
        {
            var read = bytes.GetBuffer().AsSpan(0, (int)bytes.Length);
            end = read.IndexOf((byte)'\n');
            if (end >= 0)
            {
                break;
            }

            if (read.Length > (read.StartsWith("ERR "u8) ? MostReason : MostHeader))
            {
                throw Strange();
            }

            var count = ReadSome(stream, chunk, call);
            if (count == 0)
            {
                throw new DriverFailureException(Ended(call));
            }

            bytes.Write(chunk, 0, count);
        }

        var header = Encoding.UTF8.GetString(bytes.GetBuffer(), 0, end);
        if (header.StartsWith("ERR", StringComparison.Ordinal))
        {
            return (null, new Lost.Refused(header[3..].Trim()));
        }

        if (
            end > MostHeader
            || !header.StartsWith("OK ", StringComparison.Ordinal)
            || !int.TryParse(
                header.AsSpan(3),
                System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture,
                out var length
            )
            || length > MostPayload
        )
        {
            throw Strange();
        }

        var payload = new byte[length];
        var filled = Math.Min((int)bytes.Length - end - 1, length);
        bytes.GetBuffer().AsSpan(end + 1, filled).CopyTo(payload);
        while (filled < length)
        {
            var count = ReadSome(stream, payload.AsSpan(filled), call);
            if (count == 0)
            {
                throw new DriverFailureException(Ended(call));
            }

            filled += count;
        }

        return (payload, null);
    }

    /// <summary>A command that changes nothing.</summary>
    public byte[] Read(string command, Call call) =>
        Exchange(command, call) switch
        {
            (_, Lost.Unsent unsent) => throw new DriverFailureException(unsent.Failure),
            (_, Lost.Unanswered unanswered) => throw new DriverFailureException(unanswered.Failure),
            (_, Lost.Refused refused) => throw new DriverFailureException(
                DriverFailure.Engine($"{call.Label}: the apksim engine refused `{command}`: {refused.Reason}")
            ),
            var (payload, _) => payload!,
        };

    public string ReadText(string command, Call call) => Encoding.UTF8.GetString(Read(command, call));

    /// <summary>A command that changes the app or the engine, and carries nothing of the user's.</summary>
    public string Act(string command, Call call)
    {
        var answer = Change(command, call, reason =>
            DriverFailure.Engine($"{call.Label}: the apksim engine refused `{command}`: {reason}").AsDelivered()
        );
        return Failed(answer)
            ? throw new DriverFailureException(
                DriverFailure.Engine($"{call.Label}: the app did not take `{command}`").AsDelivered()
            )
            : answer;
    }

    /// <summary>
    /// A command that carries what the user typed or a link, which no failure repeats: <paramref name="refused"/> says what is
    /// wrong instead of the engine. It answers <c>OK</c> when a field refuses a text, and says so in the last word.
    /// </summary>
    public string Deliver(string command, Func<DriverFailure> refused, Call call)
    {
        var answer = Change(command, call, _ => refused().AsDelivered());
        return Failed(answer) ? throw new DriverFailureException(refused().AsDelivered()) : answer;
    }

    private string Change(string command, Call call, Func<string, DriverFailure> refused) =>
        Exchange(command, call) switch
        {
            (_, Lost.Unsent unsent) => throw new DriverFailureException(unsent.Failure),
            (_, Lost.Unanswered unanswered) => throw new DriverFailureException(unanswered.Failure.AsDelivered()),
            // The engine answers before the app in it is there.
            (_, Lost.Refused said) => throw new DriverFailureException(
                said.Reason.Contains(NoAppYet, StringComparison.Ordinal) ? NotRunning(call) : refused(said.Reason)
            ),
            var (payload, _) => Encoding.UTF8.GetString(payload!),
        };

    /// <summary>Whether an engine is there. One that hangs is not.</summary>
    public bool Answers(Call call)
    {
        var (payload, _) = Exchange("ping", call.Capped(Ping));
        call.Check();
        return payload is not null && Encoding.UTF8.GetString(payload).AsSpan().Trim(" \t\r\n\f").SequenceEqual("pong");
    }

    /// <summary>Whether something listens, though it may be too busy to answer. This waits for nothing.</summary>
    public bool Listens()
    {
        try
        {
            using var stream = Dial();
            return true;
        }
        catch (SocketException error)
        {
            return Adb.IsSliceOver(error.SocketErrorCode);
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }
    }

    private static bool Failed(string answer) =>
        answer.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).LastOrDefault() == "FAILED";
}
