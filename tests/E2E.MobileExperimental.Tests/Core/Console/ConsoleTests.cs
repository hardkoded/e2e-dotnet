// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Core.Android;
using E2E.MobileExperimental.Tests.Core.Adb;
using CoreCall = E2E.MobileExperimental.Core.Call;
using CoreConsole = E2E.MobileExperimental.Core.Android.Console;
using Socket = System.Net.Sockets.Socket;

namespace E2E.MobileExperimental.Tests.Core.Console;

/// <summary>Upstream's <c>android/console/tests.rs</c>.</summary>
public sealed class ConsoleTests
{
    /// <summary>A console that answers each line with <c>answer</c>, and says nothing for null.</summary>
    private sealed class Fake : IDisposable
    {
        private readonly Socket _listener;
        private readonly List<string> _heard = [];

        public Fake(string greeting, Func<string, string?> answer)
        {
            var (listener, _) = FakeAdb.Listen();
            _listener = listener;
            Port = (ushort)((IPEndPoint)listener.LocalEndPoint!).Port;
            FakeAdb.Serve(listener, stream =>
            {
                FakeAdb.Write(stream, $"{greeting}\r\n");
                using var network = new NetworkStream(stream);
                using var lines = new StreamReader(network, Encoding.UTF8);
                while (lines.ReadLine() is { } line)
                {
                    lock (_heard)
                    {
                        _heard.Add(line);
                    }

                    if (answer(line) is { } said)
                    {
                        FakeAdb.Write(stream, $"{said}\r\n");
                    }
                }
            });
        }

        public ushort Port { get; }

        public List<string> Heard
        {
            get
            {
                lock (_heard)
                {
                    return [.. _heard];
                }
            }
        }

        public void Dispose() => _listener.Dispose();
    }

    private static CoreCall Call(int ms) => FakeAdb.Call(ms);

    private static DriverFailure Failure(Action act) => Assert.Throws<DriverFailureException>(act).Failure;

    [Fact]
    public void A_locked_console_takes_the_token_and_a_wrong_one_is_never_repeated()
    {
        const string Greeting =
            "Android Console: Authentication required\r\nAndroid Console: type 'auth <auth_token>' to authenticate\r\nOK";
        static string? Answer(string line) =>
            line == "auth s3cret" ? "Android Console: type 'help'\r\nOK" : "KO: authentication token does not match";
        var token = Path.Combine(Path.GetTempPath(), $"e2e-console-token-{Guid.NewGuid():N}");
        try
        {
            File.WriteAllText(token, "s3cret\n");
            using (var fake = new Fake(Greeting, Answer))
            {
                using var taken = CoreConsole.OpenWith(fake.Port, token, Call(5000));
            }

            File.WriteAllText(token, "wr0ng");
            using var wrong = new Fake(Greeting, Answer);
            var refused = Failure(() => CoreConsole.OpenWith(wrong.Port, token, Call(5000)).Dispose());
            Assert.Contains(".emulator_console_auth_token", refused.Hint!, StringComparison.Ordinal);
            Assert.DoesNotContain("wr0ng", refused.Message, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(token);
        }
    }

    [Fact]
    public void A_place_is_sent_longitude_first()
    {
        using var fake = new Fake("OK", _ => "OK");
        using var console = CoreConsole.OpenWith(fake.Port, null, Call(5000));
        console.SetLocation(50.0614, 19.9366, Call(5000));
        Assert.Equal(["geo fix 19.9366 50.0614"], fake.Heard);
    }

    [Fact]
    public void A_shake_that_is_cancelled_still_puts_the_sensor_back()
    {
        var token = new CancelToken();
        using var fake = new Fake("OK", line =>
        {
            if (line.Contains("-20", StringComparison.Ordinal))
            {
                token.Cancel();
            }

            return line.StartsWith("sensor get", StringComparison.Ordinal)
                ? "acceleration = 0:9.77631:0.812349\r\nOK"
                : "OK";
        });
        var shaking = new CoreCall("shake", TimeSpan.FromSeconds(5), token);
        using var console = CoreConsole.OpenWith(fake.Port, null, shaking);
        var failure = Failure(() => console.Shake(shaking));
        Assert.Equal((DriverErrorCode.Cancelled, true), (failure.Code, failure.Delivered));
        Assert.Equal("sensor set acceleration 20:9.77631:0.812349", fake.Heard[1]);
        var restored = Call(5000)
            .Until(TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(1), () =>
                fake.Heard.LastOrDefault() == "sensor set acceleration 0:9.77631:0.812349" ? "" : null
            );
        Assert.True(restored is not null, string.Join(", ", fake.Heard));
    }

    [Fact]
    public void A_fingerprint_that_is_cancelled_still_lifts_the_finger()
    {
        var token = new CancelToken();
        using var fake = new Fake("OK", line =>
        {
            // The touch is out, and no answer to it comes.
            if (line.StartsWith("finger touch", StringComparison.Ordinal))
            {
                token.Cancel();
                return null;
            }

            return "OK";
        });
        var touching = new CoreCall("fingerprint", TimeSpan.FromSeconds(5), token);
        using var console = CoreConsole.OpenWith(fake.Port, null, touching);
        var failure = Failure(() => console.TouchFingerprint(true, touching));
        Assert.Equal((DriverErrorCode.Cancelled, true), (failure.Code, failure.Delivered));
        Assert.Equal(["finger touch 1", "finger remove"], fake.Heard);
    }

    [Fact]
    public void A_fingerprint_is_out_unless_the_console_itself_refused_it()
    {
        using var fake = new Fake("OK", _ => "KO: no fingerprint sensor");
        using var console = CoreConsole.OpenWith(fake.Port, null, Call(5000));
        var refused = Failure(() => console.TouchFingerprint(true, Call(5000)));
        Assert.False(refused.Delivered);
        Assert.Contains("no fingerprint sensor", refused.Message, StringComparison.Ordinal);
        Assert.Equal(["finger touch 1"], fake.Heard);

        var (listener, _) = FakeAdb.Listen();
        using var listening = listener;
        var port = (ushort)((IPEndPoint)listener.LocalEndPoint!).Port;
        FakeAdb.Serve(listener, stream =>
        {
            FakeAdb.Write(stream, "OK\r\n"u8);
            using var network = new NetworkStream(stream);
            using var lines = new StreamReader(network, Encoding.UTF8);
            lines.ReadLine();
        });
        using var lost = CoreConsole.OpenWith(port, null, Call(5000));
        var failure = Failure(() => lost.TouchFingerprint(true, Call(5000)));
        Assert.Equal((DriverErrorCode.EngineFailure, true), (failure.Code, failure.Delivered));
    }

    [Fact]
    public void Only_an_enabled_hinge_folds()
    {
        static bool Hinge(string status)
        {
            using var fake = new Fake("OK", _ => status);
            using var console = CoreConsole.OpenWith(fake.Port, null, Call(5000));
            return console.HasHinge(Call(5000));
        }

        Assert.True(Hinge("acceleration: enabled.\r\nhinge-angle0: enabled.\r\nOK"));
        Assert.False(Hinge("acceleration: enabled.\r\nhinge-angle0: disabled.\r\nOK"));
    }

    /// <summary><c>posture</c> on an emulator with no hinge.</summary>
    [Fact]
    public void A_command_that_is_never_answered_ends_with_the_call()
    {
        using var fake = new Fake("OK", _ => null);
        using var console = CoreConsole.OpenWith(fake.Port, null, Call(5000));
        Assert.Equal(DriverErrorCode.Timeout, Failure(() => console.SetPosture(Posture.Closed, Call(60))).Code);
    }

    [Fact]
    public void A_serial_names_the_console_port()
    {
        string[] serials = ["emulator-5554", "R58M123", "10.0.0.2:5555", "emulator-x"];
        Assert.Equal([(ushort?)5554, null, null, null], serials.Select(CoreConsole.PortOf));
    }
}
