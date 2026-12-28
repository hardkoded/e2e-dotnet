// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace E2E.MobileExperimental.Core.IosXctest;

// Finds the runner that is up on a device, or starts one. Upstream's `ios_xctest/launch.rs`.
//
// A runner outlives the session and the process that started it, and ends itself when nobody asks it for anything. What
// the next session needs to find it is in a file only this user can read.

/// <summary>A device, and how its runner is built. <see cref="Signing"/> is null for a simulator.</summary>
internal sealed record Place(string Udid, Signing? Signing)
{
    public static Place New(string udid, IKeys keys)
    {
        if (SessionManager.IsSimulator(udid))
        {
            return new Place(udid, null);
        }

        if (udid.Length == 0 || !udid.All(letter => char.IsAsciiLetterOrDigit(letter) || letter == '-'))
        {
            throw new DriverFailureException(
                DriverFailure
                    .InvalidConfig($"deviceId \"{udid}\" is not the UDID of an iPhone or iPad")
                    .WithHint("list them with: xcrun devicectl list devices")
            );
        }

        return new Place(udid, Signing.Resolve(udid, keys));
    }

    public bool IsPhone() => Signing is not null;
}

internal sealed record Running(Link Link, DeviceInfo Device, Greeting Greeting);

/// <summary>Starts and finds the runners of this machine. <see cref="_root"/> holds the builds, and one file for each device's runner.</summary>
internal sealed class Launcher
{
    /// <summary>How long a runner stays with nobody asking for anything, in seconds.</summary>
    private const int IdleSeconds = 600;

    private static readonly TimeSpan s_poll = TimeSpan.FromMilliseconds(15);

    /// <summary>A runner that answers at all answers its first ping within this.</summary>
    private static readonly TimeSpan s_answer = TimeSpan.FromSeconds(5);

    /// <summary>How long ending a runner that no session can use may take.</summary>
    private static readonly TimeSpan s_cleanup = TimeSpan.FromSeconds(5);

    private static readonly JsonSerializerOptions s_saved = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private readonly string _root;

    public Launcher()
    {
        var home = Environment.GetFolderPath(
            Environment.SpecialFolder.UserProfile,
            Environment.SpecialFolderOption.DoNotVerify
        );
        _root = Path.Combine(home.Length == 0 ? Path.GetTempPath() : home, ".e2e", "ios-runner");
    }

    /// <summary>Attaches to the runner that is up, or starts one. A runner built from other sources or with another Xcode is replaced.</summary>
    public Running Open(Place place, Call call)
    {
        var key = Build.CurrentKey(place.Signing);
        if (Attach(place, key, call) is { } attached)
        {
            return attached;
        }

        var (artifact, installing) = Build.Ensure(_root, key, place.Signing, place.IsPhone() ? place.Udid : null, call);
        using (installing)
        {
            Build.PrivateDir(Path.Combine(_root, "sessions"));
            // Two processes that open one device at once would start two runners, and each would end the other's.
            using var turn = Build.Lock(FileOf(place.Udid, "lock"), call);
            return Attach(place, artifact.Key, call)
                ?? (
                    place.Signing is { } signing
                        ? StartOnPhone(place, artifact, signing, call)
                        : StartOnSimulator(place, artifact, call)
                );
        }
    }

    internal static List<(string Name, string Value)> RunnerEnvironment(ushort port, string token, bool anyInterface)
    {
        List<(string, string)> variables =
        [
            ("E2E_PORT", port.ToString(CultureInfo.InvariantCulture)),
            ("E2E_TOKEN", token),
            ("E2E_IDLE_SECONDS", IdleSeconds.ToString(CultureInfo.InvariantCulture)),
        ];
        if (anyInterface)
        {
            variables.Add(("E2E_BIND", "any"));
        }

        return variables;
    }

    private static Greeting Greet(Link link, Call call)
    {
        // One that hangs must not take the time that starting another needs.
        using var client = new Client(link, restart: null);
        return client.Greet(call.Capped(s_answer));
    }

    /// <summary>A secret for one runner: every app on the device can reach its port.</summary>
    private static string Token() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));

    private static ushort FreePort()
    {
        try
        {
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            return (ushort)((IPEndPoint)listener.LocalEndpoint).Port;
        }
        catch (SocketException error)
        {
            throw new DriverFailureException(DriverFailure.Engine($"no free port: {error.Message}"));
        }
    }

    private static DriverFailure WithLog(DriverFailure failure, string log)
    {
        var said = Tool.Tail(log, 8);
        return said.Length == 0 ? failure : failure.WithMessage($"{failure.Message}\n{said}");
    }

    private static string ReadText(string path)
    {
        try
        {
            return Encoding.UTF8.GetString(File.ReadAllBytes(path));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return "";
        }
    }

    /// <summary>Asks the runner until it answers. <paramref name="ended"/> says when it never will.</summary>
    private static Greeting WaitUntilReady(Link link, TimeSpan limit, Call call, Func<DriverFailure?> ended) =>
        call.Until(limit, s_poll, () =>
        {
            try
            {
                return Greet(link, call);
            }
            catch (DriverFailureException failure) when (failure.Failure.Code != DriverErrorCode.InvalidConfig)
            {
                return ended() is { } never ? throw new DriverFailureException(never) : null;
            }
        }) ?? throw new DriverFailureException(DriverFailure.Engine(string.Create(CultureInfo.InvariantCulture, $"{call.Label}: the XCTest runner did not answer within {(long)limit.TotalSeconds} s")));

    /// <summary>A process id is used again after its process ends, so one from a file may be anyone's.</summary>
    private static bool IsXcodebuild(int pid, Call call)
    {
        try
        {
            var asked = Tool.Run(
                new Command("/bin/ps").Args("-o", "comm=", "-p", pid.ToString(CultureInfo.InvariantCulture)),
                call
            );
            return asked.Text().EndsWith("xcodebuild", StringComparison.Ordinal);
        }
        catch (DriverFailureException)
        {
            return false;
        }
    }

    private string FileOf(string udid, string extension) =>
        Path.Combine(_root, "sessions", $"{udid.ToUpperInvariant()}.{extension}");

    private Saved? SavedFor(string udid)
    {
        try
        {
            return JsonSerializer.Deserialize<Saved>(File.ReadAllBytes(FileOf(udid, "json")), s_saved);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    private Running? Attach(Place place, string key, Call call)
    {
        if (SavedFor(place.Udid) is not { } saved || saved.Key != key)
        {
            return null;
        }

        Route route =
            saved.Host is { } host ? new Route.Tcp(host, saved.Port)
            : place.IsPhone() ? new Route.Usb(place.Udid, saved.Port)
            : new Route.Tcp("127.0.0.1", saved.Port);
        var link = new Link(route, saved.Token);
        try
        {
            var greeting = Greet(link, call);
            return new Running(link, saved.Device with { Booted = true }, greeting);
        }
        catch (DriverFailureException)
        {
            call.Check();
            return null;
        }
    }

    private void Save(Artifact artifact, Running running, int? keeper)
    {
        var (host, port) = running.Link.Route switch
        {
            Route.Tcp(var address, var number) => (
                address.StartsWith("127.", StringComparison.Ordinal) ? null : address,
                number
            ),
            var usb => ((string?)null, ((Route.Usb)usb).Port),
        };
        var saved = new Saved
        {
            Key = artifact.Key,
            Host = host,
            Port = port,
            Token = running.Link.Token,
            Keeper = keeper,
            Device = running.Device,
        };
        Build.PrivateFile(FileOf(running.Device.Id, "json"), JsonSerializer.SerializeToUtf8Bytes(saved, s_saved));
    }

    /// <summary>Launches the runner's app itself: it finds the test daemon on its own, and needs only the path to the XCTest
    /// frameworks, which a simulator loads from this Mac.</summary>
    [SlopwatchSuppress("SW003", "As upstream: the failure that led to the cleanup goes up")]
    private Running StartOnSimulator(Place place, Artifact artifact, Call call)
    {
        var udid = place.Udid;
        var device = Simctl.Find(udid, call);
        if (!device.Booted)
        {
            throw new DriverFailureException(
                DriverFailure
                    .Engine($"{call.Label}: the simulator {device.Name} is not booted")
                    .WithHint($"boot it: xcrun simctl boot {udid}")
            );
        }

        InstallOnSimulator(udid, artifact, call);
        var port = FreePort();
        var link = new Link(new Route.Tcp("127.0.0.1", port), Token());
        var platform = Path.Combine(Tool.DeveloperDir(), "Platforms/iPhoneSimulator.platform/Developer");
        // It is under the simulator's own data folder.
        const string Log = "/tmp/e2e-runner.log";
        var launch = Simctl.Command("launch", "--terminate-running-process");
        launch.Args($"--stdout={Log}", $"--stderr={Log}", udid, artifact.BundleId);
        launch.Env(
            "SIMCTL_CHILD_DYLD_FRAMEWORK_PATH",
            $"{platform}/Library/Frameworks:{platform}/Library/PrivateFrameworks"
        );
        launch.Env("SIMCTL_CHILD_DYLD_LIBRARY_PATH", $"{platform}/usr/lib");
        foreach (var (name, value) in RunnerEnvironment(port, link.Token, anyInterface: false))
        {
            launch.Env($"SIMCTL_CHILD_{name}", value);
        }

        var ready = false;
        try
        {
            var started = Tool.Run(launch, call);
            if (!started.Ok)
            {
                throw new DriverFailureException(
                    DriverFailure.Engine($"{call.Label}: the XCTest runner did not start: {started.Complaint()}")
                );
            }

            Greeting greeting;
            try
            {
                greeting = WaitUntilReady(link, TimeSpan.FromSeconds(60), call, () => null);
            }
            catch (DriverFailureException failure)
            {
                var home = Environment.GetFolderPath(
                    Environment.SpecialFolder.UserProfile,
                    Environment.SpecialFolderOption.DoNotVerify
                );
                var said = ReadText(
                    Path.Combine(home, "Library/Developer/CoreSimulator/Devices", udid, "data", Log.TrimStart('/'))
                );
                throw new DriverFailureException(WithLog(failure.Failure, said));
            }

            var running = new Running(link, device, greeting);
            Save(artifact, running, keeper: null);
            ready = true;
            return running;
        }
        finally
        {
            if (!ready)
            {
                // Nobody else knows its token.
                try
                {
                    Tool.Run(Simctl.Command("terminate", udid, artifact.BundleId), call.Cleanup(s_cleanup));
                }
                catch (DriverFailureException)
                {
                    // The failure that led here goes up.
                }
            }
        }
    }

    /// <summary>Installs the runner unless the simulator has this very build, which a file inside the installed app says.</summary>
    [SlopwatchSuppress("SW003", "As upstream: without the mark the next start installs the build again")]
    private static void InstallOnSimulator(string udid, Artifact artifact, Call call)
    {
        string? Installed() =>
            Simctl.Container(udid, artifact.BundleId, "app", call) is { } app ? Path.Combine(app, "e2e-build") : null;
        if (Installed() is { } mark && ReadText(mark) == artifact.Key)
        {
            return;
        }

        var output = Tool.Run(Simctl.Command("install", udid, artifact.App()), call);
        if (!output.Ok)
        {
            throw new DriverFailureException(
                DriverFailure.Engine($"{call.Label}: the XCTest runner could not be installed: {output.Complaint()}")
            );
        }

        if (Installed() is { } written)
        {
            try
            {
                File.WriteAllText(written, artifact.Key);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // Without it, the next start installs the same build again.
            }
        }
    }

    private Running StartOnPhone(Place place, Artifact artifact, Signing signing, Call call)
    {
        var udid = place.Udid;
        var phone = Devicectl.Find(udid, call);
        if (phone.Obstacle() is { } obstacle)
        {
            throw new DriverFailureException(obstacle);
        }

        bool locked;
        try
        {
            locked = Devicectl.IsLockedPhone(udid, call);
        }
        catch (DriverFailureException)
        {
            locked = false;
        }

        if (locked)
        {
            throw new DriverFailureException(
                DriverFailure
                    .Engine($"{phone.Name} is locked")
                    .WithHint("unlock it, and turn Auto-Lock off")
                    .AsRetryable()
            );
        }

        var cabled = Usbmuxd.System().Has(udid);
        var port = FreePort();
        Route route = cabled
            ? new Route.Usb(udid, port)
            : new Route.Tcp(Devicectl.TunnelAddress(udid, call).ToString(), port);
        var link = new Link(route, Token());
        if (SavedFor(udid)?.Keeper is { } old && IsXcodebuild(old, call))
        {
            ChildProcess.EndGroup(old);
        }

        // The probes above answer without what they could not ask in time.
        call.Check();
        var keeper = Keep(udid, artifact, RunnerEnvironment(port, link.Token, !cabled));
        string Log() => ReadText(FileOf(udid, "log"));
        var kept = false;
        try
        {
            Greeting greeting;
            try
            {
                greeting = WaitUntilReady(link, TimeSpan.FromSeconds(120), call, () =>
                    keeper.TryWait()
                        ? DriverFailure.Engine($"{call.Label}: xcodebuild could not start the XCTest runner")
                        : null
                );
            }
            catch (DriverFailureException failure)
            {
                // Once: its id may be another's after it was collected.
                kept = true;
                keeper.End();
                call.Check();
                throw new DriverFailureException(Signing.Explain(Log(), signing) ?? WithLog(failure.Failure, Log()));
            }

            var running = new Running(link, phone.Info(), greeting);
            Save(artifact, running, keeper.Id);
            kept = true;
            // It ends with the runner, and someone has to ask how it ended.
            new Thread(keeper.WaitForExit) { IsBackground = true, Name = "e2e-runner-keeper" }.Start();
            return running;
        }
        finally
        {
            if (!kept)
            {
                keeper.End();
            }
        }
    }

    /// <summary>Starts the <c>xcodebuild</c> that installs the runner and stays for as long as it runs. It leads a process group of its
    /// own, so it outlives this process.</summary>
    private ChildProcess Keep(string udid, Artifact artifact, IReadOnlyList<(string Name, string Value)> environment)
    {
        var plan = artifact.SessionPlan(udid, environment);
        var (log, results) = (FileOf(udid, "log"), FileOf(udid, "xcresult"));
        Build.TryRemove(results);
        Build.PrivateFile(log, []);
        var xcodebuild = Tool.XcodeTool("xcodebuild").Args("test-without-building", "-xctestrun", plan);
        xcodebuild.Args(
            "-destination",
            $"id={udid}",
            "-destination-timeout",
            "20",
            "-only-testing:E2EMobileRunner/Runner/testServe"
        );
        xcodebuild.Args(
            "-parallel-testing-enabled",
            "NO",
            "-test-timeouts-enabled",
            "NO",
            "-collect-test-diagnostics",
            "never",
            "-resultBundlePath",
            results
        );
        try
        {
            return ChildProcess.Spawn(xcodebuild, log);
        }
        catch (IOException error)
        {
            throw new DriverFailureException(DriverFailure.Engine($"xcodebuild could not start: {error.Message}"));
        }
    }

    /// <summary>How to reach the runner that was started last on a device.</summary>
    private sealed record Saved
    {
        public required string Key { get; init; }

        /// <summary>The host of a runner in a tunnel; none for a simulator's or a cabled phone's.</summary>
        public string? Host { get; init; }

        public required ushort Port { get; init; }

        public required string Token { get; init; }

        /// <summary>The <c>xcodebuild</c> that keeps a phone's runner alive.</summary>
        public int? Keeper { get; init; }

        public required DeviceInfo Device { get; init; }
    }
}
