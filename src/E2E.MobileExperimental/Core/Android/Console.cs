// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace E2E.MobileExperimental.Core.Android;

// The console of an Android emulator: lines of text on the port its serial names. It sets the sensors that no command of
// Android itself reaches. Upstream's `android/console.rs`.

internal enum Posture
{
    Closed = 1,
    HalfOpened = 2,
    Opened = 3,
}

internal sealed class Console : IDisposable
{
    /// <summary>The console answers in under a millisecond. Some commands never do on an emulator that lacks the part they set. Upstream's <c>ANSWER</c>.</summary>
    private static readonly TimeSpan AnswerLimit = TimeSpan.FromSeconds(3);

    /// <summary>What a shake looks like to an app that samples at the slowest rate meant for a user interface.</summary>
    private const int Shakes = 10;

    private const double ShakeForce = 20.0;
    private static readonly TimeSpan ShakeStep = TimeSpan.FromMilliseconds(80);

    /// <summary>A fingerprint id that no enrollment uses.</summary>
    private const uint Stranger = 9999;

    private readonly Socket _socket;
    private readonly List<byte> _inbox = [];

    private Console(Socket socket) => _socket = socket;

    /// <summary>The console port in an emulator's serial, <c>emulator-&lt;port&gt;</c>.</summary>
    public static ushort? PortOf(string serial) =>
        serial.StartsWith("emulator-", StringComparison.Ordinal) ? Adb.Port(serial["emulator-".Length..]) : null;

    public static Console Open(ushort port, Call call)
    {
        var home = Environment.GetFolderPath(
            Environment.SpecialFolder.UserProfile,
            Environment.SpecialFolderOption.DoNotVerify
        );
        var token = home.Length == 0 ? null : Path.Combine(home, ".emulator_console_auth_token");
        return OpenWith(port, token, call);
    }

    internal static Console OpenWith(ushort port, string? token, Call call)
    {
        Socket socket;
        try
        {
            socket = Socket.Connect(new IPEndPoint(IPAddress.Loopback, port), AnswerLimit, call);
        }
        catch (SocketException error)
        {
            throw new DriverFailureException(
                DriverFailure.Engine(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{call.Label}: no emulator console answers on port {port}: {error.Message}"
                    )
                )
            );
        }

        var console = new Console(socket);
        try
        {
            var (greeting, refused) = console.Answer("connect", call);
            if (refused is not null)
            {
                throw new DriverFailureException(refused);
            }

            // An empty token file turns the authentication off.
            if (greeting.Contains("Authentication required", StringComparison.Ordinal))
            {
                console.Authenticate(token, call);
            }

            return console;
        }
        catch
        {
            console.Dispose();
            throw;
        }
    }

    private void Authenticate(string? token, Call call)
    {
        var secret = (token is null ? null : Emulator.ReadToString(token)) ?? "";
        try
        {
            Run($"auth {secret.Trim()}", call);
        }
        catch (DriverFailureException failure) when (failure.Failure.Code == DriverErrorCode.EngineFailure)
        {
            throw new DriverFailureException(
                DriverFailure
                    .Engine($"{call.Label}: the emulator console did not take the token")
                    .WithHint("run as the user who started the emulator, whose ~/.emulator_console_auth_token holds it")
            );
        }
    }

    /// <summary>Sends one line, and answers with the lines that came before its <c>OK</c>.</summary>
    public string Run(string command, Call call)
    {
        var (body, refused) = Ask(command, call);
        return refused is null ? body : throw new DriverFailureException(refused);
    }

    /// <summary>The returned failure is the console's own refusal, after which nothing happened. A thrown one leaves that open.</summary>
    private (string Body, DriverFailure? Refused) Ask(string command, Call call)
    {
        _socket.WriteAll(Encoding.UTF8.GetBytes($"{command}\r\n"), call);
        // The token is no part of a message.
        return Answer(command.Split(' ')[0], call);
    }

    private (string Body, DriverFailure? Refused) Answer(string command, Call call)
    {
        var limited = call.Capped(AnswerLimit);
        var body = new StringBuilder();
        var chunk = new byte[4096];
        while (true)
        {
            while (_inbox.IndexOf((byte)'\n') is var end and >= 0)
            {
                var line = Encoding.UTF8.GetString(_inbox.GetRange(0, end).ToArray()).Trim();
                _inbox.RemoveRange(0, end + 1);
                if (line == "OK" || line.StartsWith("OK:", StringComparison.Ordinal))
                {
                    return (body.ToString(), null);
                }

                if (line.StartsWith("KO", StringComparison.Ordinal))
                {
                    var reason = line[2..].TrimStart(':').Trim();
                    return (
                        "",
                        DriverFailure.Engine($"{call.Label}: the emulator console refused {command}: {reason}")
                    );
                }

                body.Append(line).Append('\n');
            }

            int read;
            try
            {
                read = _socket.ReadSome(chunk, limited);
            }
            catch (DriverFailureException failure)
                when (failure.Failure.Code == DriverErrorCode.Timeout
                    && !call.Token.IsCancelled
                    && call.Remaining > TimeSpan.Zero
                )
            {
                throw new DriverFailureException(
                    DriverFailure.Engine($"{call.Label}: the emulator console never answered {command}")
                );
            }

            if (read == 0)
            {
                throw new DriverFailureException(DriverFailure.Engine($"{call.Label}: the emulator console closed"));
            }

            _inbox.AddRange(chunk.AsSpan(0, read));
        }
    }

    public void SetLocation(double latitude, double longitude, Call call) =>
        Run($"geo fix {Display(longitude)} {Display(latitude)}", call);

    public void TouchFingerprint(bool known, Call call)
    {
        call.Check();
        var finger = (known ? 1 : Stranger).ToString(CultureInfo.InvariantCulture);
        DriverFailure? touched = null;
        DriverFailure? refused = null;
        try
        {
            refused = Ask($"finger touch {finger}", call).Refused;
        }
        catch (DriverFailureException failure)
        {
            touched = failure.Failure.AsDelivered();
        }

        if (refused is not null)
        {
            throw new DriverFailureException(refused);
        }

        // Even a call that gave up must not leave the finger on the sensor.
        DriverFailure? lifted = null;
        try
        {
            Run("finger remove", call.Cleanup(AnswerLimit));
        }
        catch (DriverFailureException failure)
        {
            lifted = failure.Failure.AsDelivered();
        }

        if ((touched ?? lifted) is { } failed)
        {
            throw new DriverFailureException(failed);
        }
    }

    /// <summary>Swings the accelerometer, and puts back what it read before.</summary>
    public void Shake(Call call)
    {
        var read = Run("sensor get acceleration", call).Trim();
        string? rest = null;
        if (read.StartsWith("acceleration", StringComparison.Ordinal))
        {
            var after = read["acceleration".Length..].Trim();
            rest = after.StartsWith('=') ? after[1..].Trim() : null;
        }

        var colon = rest?.IndexOf(':', StringComparison.Ordinal) ?? -1;
        if (colon < 0)
        {
            throw new DriverFailureException(
                DriverFailure.Engine($"{call.Label}: the emulator reports no accelerometer reading")
            );
        }

        var across = rest![(colon + 1)..];
        DriverFailure? shaken = null;
        try
        {
            for (var step = 0; step < Shakes; step++)
            {
                var force = step % 2 == 0 ? ShakeForce : -ShakeForce;
                Run($"sensor set acceleration {Display(force)}:{across}", call);
                call.Wait(ShakeStep);
            }
        }
        catch (DriverFailureException failure)
        {
            shaken = failure.Failure;
        }

        // Even a call that gave up must not leave the device in mid-air.
        DriverFailure? restored = null;
        try
        {
            Run($"sensor set acceleration {rest}", call.Cleanup(AnswerLimit));
        }
        catch (DriverFailureException failure)
        {
            restored = failure.Failure;
        }

        if ((shaken ?? restored) is { } failed)
        {
            throw new DriverFailureException(failed.AsDelivered());
        }
    }

    /// <summary>Whether the emulator has a hinge. One without it never answers a fold.</summary>
    public bool HasHinge(Call call) =>
        AndroidBackend
            .Lines(Run("sensor status", call))
            .Any(line =>
                line.StartsWith("hinge-angle0:", StringComparison.Ordinal)
                && line["hinge-angle0:".Length..].Trim().StartsWith("enabled", StringComparison.Ordinal)
            );

    public void SetPosture(Posture posture, Call call) =>
        Run(string.Create(CultureInfo.InvariantCulture, $"posture {(int)posture}"), call);

    /// <summary>The name of the virtual device that runs.</summary>
    public string Avd(Call call) => Run("avd name", call).Trim();

    /// <summary>Ends the emulator.</summary>
    public void Kill(Call call) => Run("kill", call);

    public void Dispose() => _socket.Dispose();

    /// <summary>A number as Rust writes an <c>f64</c>: the shortest form that reads back, never with an exponent. .NET-only.</summary>
    internal static string Display(double value)
    {
        if (double.IsInfinity(value))
        {
            return value > 0 ? "inf" : "-inf";
        }

        var shortest = value.ToString("R", CultureInfo.InvariantCulture);
        var e = shortest.IndexOf('E', StringComparison.Ordinal);
        if (e < 0)
        {
            return shortest;
        }

        var exponent = int.Parse(shortest.AsSpan(e + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        var sign = shortest[0] == '-' ? "-" : "";
        var digits = shortest[sign.Length..e].Replace(".", "", StringComparison.Ordinal);
        // Where the point goes among the digits.
        var point = exponent + 1;
        if (point <= 0)
        {
            return $"{sign}0.{new string('0', -point)}{digits}";
        }

        return point >= digits.Length
            ? $"{sign}{digits}{new string('0', point - digits.Length)}"
            : $"{sign}{digits[..point]}.{digits[point..]}";
    }
}
