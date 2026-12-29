// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Net.Sockets;
using System.Runtime.Versioning;
using System.Text;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Core.Android;
using E2E.MobileExperimental.Core.Android.Apksim;
using E2E.MobileExperimental.Tests.Core.Adb;
using CoreCall = E2E.MobileExperimental.Core.Call;
using Socket = System.Net.Sockets.Socket;

namespace E2E.MobileExperimental.Tests.Core.Android.Apksim;

/// <summary>The helpers of upstream's <c>android/apksim/tests.rs</c>.</summary>
internal static class ApksimFakes
{
    public static CoreCall Call(int ms) => FakeAdb.Call(ms);

    /// <summary>A captured answer.</summary>
    public static byte[] Fixture(string name)
    {
        using var stream = typeof(ApksimFakes).Assembly.GetManifestResourceStream($"apksim.{name}.reply")!;
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        return bytes.ToArray();
    }

    /// <summary>What a captured answer holds after its header.</summary>
    public static byte[] Payload(byte[] reply)
    {
        var end = Array.IndexOf(reply, (byte)'\n');
        Assert.Equal($"OK {reply.Length - end - 1}", Encoding.UTF8.GetString(reply, 0, end));
        return reply[(end + 1)..];
    }

    public static byte[] Ok(byte[] payload) => [.. Encoding.UTF8.GetBytes($"OK {payload.Length}\n"), .. payload];

    public static byte[] Ok(string payload) => Ok(Encoding.UTF8.GetBytes(payload));

    public static Socket Listen(string path, int queue = 128)
    {
        var listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        listener.Bind(new UnixDomainSocketEndPoint(path));
        listener.Listen(queue);
        return listener;
    }
}

/// <summary>The instances of a test, in a directory whose path is short enough for a socket, which <c>TMPDIR</c> may not be.</summary>
[UnsupportedOSPlatform("windows")]
internal sealed class Home : IDisposable
{
    private static int s_homes;

    public Home()
    {
        Root = $"/tmp/e2e-as{Environment.ProcessId}-{Interlocked.Increment(ref s_homes)}";
        OwnDirectory(Path.Combine(Root, "run"));
    }

    public string Root { get; }

    /// <summary>One that only its user writes in, whatever this user lets others do by default.</summary>
    private static void OwnDirectory(string path) =>
        Directory.CreateDirectory(
            path,
            UnixFileMode.UserRead
                | UnixFileMode.UserWrite
                | UnixFileMode.UserExecute
                | UnixFileMode.GroupRead
                | UnixFileMode.GroupExecute
                | UnixFileMode.OtherRead
                | UnixFileMode.OtherExecute
        );

    public Instances Instances() => new(Root);

    public Instance Create(string name)
    {
        OwnDirectory(Path.Combine(Root, "run", name));
        return Instances().Instance(name, ApksimFakes.Call(5000));
    }

    public void Dispose()
    {
        if (Directory.Exists(Root))
        {
            Directory.Delete(Root, recursive: true);
        }
    }
}

/// <summary>An engine that answers from a script, one connection at a time as the real one does.</summary>
[UnsupportedOSPlatform("windows")]
internal sealed class FakeEngine : IDisposable
{
    private static readonly string[] s_reads = ["ping", "dump-views", "windows", "layers", "input ime", "screenshot"];

    private readonly Socket _listener;
    private readonly List<string> _asked = [];
    private readonly List<Socket> _held = [];

    /// <param name="answer">Writes the answer to a command, and says whether the connection stays open.</param>
    public FakeEngine(Func<string, Socket, bool> answer)
    {
        Home = new Home();
        _listener = ApksimFakes.Listen(Path.Combine(Home.Create("demo").Directory, "control.sock"));
        new Thread(() => Serve(answer)) { IsBackground = true }.Start();
    }

    public Home Home { get; }

    /// <summary>One that answers each command with a whole reply.</summary>
    public static FakeEngine Replying(Func<string, byte[]> reply) =>
        new(
            (command, stream) =>
            {
                Send(stream, reply(command));
                return false;
            }
        );

    [SlopwatchSuppress("SW003", "The driver hung up, which the test asserts on its side")]
    public static void Send(Socket stream, byte[] bytes)
    {
        try
        {
            stream.Send(bytes);
        }
        catch (SocketException)
        {
            // The driver hung up.
        }
    }

    private static string? Line(Socket stream)
    {
        var line = new MemoryStream();
        var one = new byte[1];
        while (stream.Receive(one) == 1)
        {
            if (one[0] == '\n')
            {
                return Encoding.UTF8.GetString(line.ToArray());
            }

            line.WriteByte(one[0]);
        }

        return null;
    }

    [SlopwatchSuppress("SW003", "The driver hung up, which the test asserts on its side")]
    private void Serve(Func<string, Socket, bool> answer)
    {
        while (true)
        {
            Socket stream;
            try
            {
                // Not `Accept()`: on macOS, `Dispose` of a Unix socket never returns while a thread is blocked in it.
                stream = _listener.AcceptAsync().GetAwaiter().GetResult();
            }
            catch (Exception error) when (error is SocketException or ObjectDisposedException)
            {
                return;
            }

            var keep = false;
            try
            {
                if (Line(stream) is { } command)
                {
                    lock (_asked)
                    {
                        _asked.Add(command);
                    }

                    keep = answer(command, stream);
                }
            }
            catch (SocketException)
            {
                // The driver hung up.
            }

            if (keep)
            {
                lock (_held)
                {
                    _held.Add(stream);
                }
            }
            else
            {
                stream.Dispose();
            }
        }
    }

    public E2E.MobileExperimental.Core.Android.Apksim.Control Control() => Home.Create("demo").Control();

    public ApksimSession Session() =>
        ApksimSession.Open(Home.Create("demo"), AndroidCoordinates.Px, ApksimFakes.Call(5000));

    /// <summary>Every command that came.</summary>
    public List<string> Asked()
    {
        lock (_asked)
        {
            return [.. _asked];
        }
    }

    /// <summary>The commands that change something.</summary>
    public List<string> Changes() => Asked().Where(command => !s_reads.Contains(command)).ToList();

    public void Dispose()
    {
        _listener.Dispose();
        lock (_held)
        {
            _held.ForEach(stream => stream.Dispose());
        }

        Home.Dispose();
    }
}
