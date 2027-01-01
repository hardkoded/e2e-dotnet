// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace E2E.MobileExperimental.Core.Android;

// The Android virtual devices of this machine: which there are, and how one is booted. Upstream's `android/emulator.rs`.

internal sealed record Avd(string Name, string? Directory)
{
    public DeviceInfo Info()
    {
        var config = Directory is { } directory
            ? Emulator.ReadToString(Path.Combine(directory, "config.ini")) ?? ""
            : "";
        string? Value(string key) =>
            AndroidBackend
                .Lines(config)
                .Select(line => line.Split('=', 2))
                .Where(pair => pair.Length == 2 && pair[0].Trim() == key)
                .Select(pair => pair[1].Trim())
                .FirstOrDefault();
        var tv = Value("tag.id")?.Contains("tv", StringComparison.Ordinal) == true;
        return new DeviceInfo
        {
            Id = Name,
            Name = Value("avd.ini.displayname") ?? Name.Replace('_', ' '),
            Platform = Platform.Android,
            Kind = tv ? DeviceKind.Tv : DeviceKind.Emulator,
            Backend = DeviceBackend.Android,
            Booted = false,
        };
    }
}

/// <summary>The free functions of upstream's <c>android/emulator.rs</c>.</summary>
internal static class Emulator
{
    /// <summary>The console ports an ADB server looks for emulators on. Each takes the next one too, for its adbd.</summary>
    private const ushort FirstPort = 5554;

    private const ushort LastPort = 5584;

    private static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(250);

    /// <summary>How long to wait for word from the ADB server before looking whether the emulator itself still runs.</summary>
    private static readonly TimeSpan Look = TimeSpan.FromSeconds(1);

    /// <summary>How long the lock screen of an emulator that just booted may take to leave.</summary>
    private static readonly TimeSpan LockLeaves = TimeSpan.FromSeconds(10);

    // .NET-only: a process group of its own and output into the log, which `Process` cannot ask for. The shell takes the log as
    // `$0` and the emulator with its arguments as `$@`, and becomes the emulator, so its pid stays the child's.
    private const string Detached =
        "exec >\"$0\" 2>&1; "
        + "if command -v perl >/dev/null 2>&1; then exec perl -e 'setpgrp(0, 0); exec @ARGV or die \"exec: $!\\n\"' \"$@\"; "
        + "elif command -v setsid >/dev/null 2>&1; then exec setsid \"$@\"; "
        + "else exec \"$@\"; fi";

    private static string? AvdHome()
    {
        static string? Variable(string name) =>
            Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value : null;
        if (Variable("ANDROID_AVD_HOME") is { } avdHome)
        {
            return avdHome;
        }

        if ((Variable("ANDROID_USER_HOME") ?? Variable("ANDROID_EMULATOR_HOME")) is { } home)
        {
            return Path.Combine(home, "avd");
        }

        var profile = Environment.GetFolderPath(
            Environment.SpecialFolder.UserProfile,
            Environment.SpecialFolderOption.DoNotVerify
        );
        return profile.Length == 0 ? null : Path.Combine(profile, ".android", "avd");
    }

    /// <summary>The AVDs, by the files <c>emulator -list-avds</c> reads, without the second that starting it takes.</summary>
    public static List<Avd> Avds() => AvdHome() is { } home ? AvdsIn(home) : [];

    public static List<Avd> AvdsIn(string home)
    {
        string[] entries;
        try
        {
            entries = System.IO.Directory.GetFileSystemEntries(home);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return [];
        }

        var avds = new List<Avd>();
        foreach (var path in entries)
        {
            var file = Path.GetFileName(path);
            // A file that is all extension has none.
            if (
                file.Length <= 4
                || !file.EndsWith(".ini", StringComparison.Ordinal)
                || ReadToString(path) is not { } ini
            )
            {
                continue;
            }

            var directory = AndroidBackend
                .Lines(ini)
                .Where(line => line.StartsWith("path=", StringComparison.Ordinal))
                .Select(line => line["path=".Length..].Trim())
                .FirstOrDefault();
            avds.Add(new Avd(file[..^4], directory));
        }

        avds.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
        return avds;
    }

    /// <summary>
    /// Boots an AVD on a free port, and returns once a session can open on it. The emulator outlives this process; it is ended
    /// again only when the boot fails.
    /// </summary>
    public static DeviceInfo Boot(Server server, string avd, Call call)
    {
        var taken = server.Devices(call).Select(device => Console.PortOf(device.Serial)).OfType<ushort>().ToList();
        var (port, hold) = ReservePort(SessionManager.Claims(), taken)
            ?? throw new DriverFailureException(
                DriverFailure
                    .Engine($"{call.Label}: every emulator port of this machine is taken")
                    .WithHint("shut an emulator down first")
            );
        try
        {
            return BootOn(server, avd, port, [], call);
        }
        finally
        {
            hold.Release();
        }
    }

    /// <summary>
    /// A free port that no other boot on this machine gets while its lock is held. An emulator takes its port only a while
    /// after it started.
    /// </summary>
    public static (ushort Port, LockedFile Hold)? ReservePort(string claims, IReadOnlyList<ushort> taken)
    {
        static bool IsFree(ushort port)
        {
            using var listener = new System.Net.Sockets.Socket(
                AddressFamily.InterNetwork,
                SocketType.Stream,
                ProtocolType.Tcp
            );
            try
            {
                listener.Bind(new IPEndPoint(IPAddress.Loopback, port));
                listener.Listen();
                return true;
            }
            catch (SocketException)
            {
                return false;
            }
        }

        try
        {
            System.IO.Directory.CreateDirectory(claims);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new DriverFailureException(DriverFailure.Engine($"could not create {claims}: {error.Message}"));
        }

        for (var port = FirstPort; port <= LastPort; port += 2)
        {
            if (taken.Contains(port))
            {
                continue;
            }

            // No claim of a device has a `~` in its name.
            var path = Path.Combine(claims, string.Create(CultureInfo.InvariantCulture, $"~emulator-port-{port}.lock"));
            LockedFile? file;
            try
            {
                file = LockedFile.TryLock(path);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                throw new DriverFailureException(
                    DriverFailure.Engine(
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"could not claim the emulator port {port}: {path}: {error.Message}"
                        )
                    )
                );
            }

            if (file is null)
            {
                continue;
            }

            // Looked at under the lock: a boot that ended since holds the port by now.
            if (IsFree(port) && IsFree((ushort)(port + 1)))
            {
                return (port, file);
            }

            file.Release();
        }

        return null;
    }

    private static DeviceInfo BootOn(Server server, string avd, ushort port, IReadOnlyList<string> options, Call call)
    {
        var emulator = Adb.SdkTool("emulator", "emulator");
        var log = Path.Combine(
            Path.GetTempPath(),
            string.Create(CultureInfo.InvariantCulture, $"e2e-emulator-{port}-{Environment.ProcessId}.log")
        );
        try
        {
            File.Create(log).Dispose();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new DriverFailureException(
                DriverFailure.Engine($"{call.Label}: could not write {log}: {error.Message}")
            );
        }

        List<string> arguments =
        [
            "-avd",
            avd,
            "-port",
            port.ToString(CultureInfo.InvariantCulture),
            "-no-snapshot",
            "-no-boot-anim",
            .. options,
        ];
        if (IsHeadless())
        {
            arguments.AddRange(["-no-window", "-no-audio"]);
        }

        Process child;
        IDisposable? output;
        try
        {
            (child, output) = Spawn(emulator, arguments, log);
        }
        catch (Exception error) when (error is Win32Exception or IOException or UnauthorizedAccessException)
        {
            Delete(log);
            throw new DriverFailureException(
                DriverFailure
                    .Engine($"{call.Label}: could not run {emulator}: {error.Message}")
                    .WithHint("install the Android emulator, and set ANDROID_HOME to the SDK that has it")
            );
        }

        var serial = string.Create(CultureInfo.InvariantCulture, $"emulator-{port}");
        var reaped = false;
        var cameUp = false;
        try
        {
            var booted = WaitUntilBooted(server, serial, (child, log), call);
            // WaitUntilBooted only returns once the emulator booted, and throws otherwise.
            cameUp = true;
            UnlockBoot(server, serial, call);
            call.Check();
            Reap(child);
            reaped = true;
            return booted;
        }
        finally
        {
            if (!reaped)
            {
                End(child, avd, port, cameUp, call);
                child.Dispose();
            }

            output?.Dispose();
            Delete(log);
        }
    }

    /// <summary>
    /// The boot worked, and an app that is opened on a lock screen fails with a reason of its own.
    /// </summary>
    [SlopwatchSuppress("SW003", "As upstream: the unlock's outcome is left out")]
    private static void UnlockBoot(Server server, string serial, Call call)
    {
        var unlocking = call.Capped(LockLeaves);
        try
        {
            var device = server.Device(serial, unlocking);
            LeaveLockScreen(device, unlocking);
        }
        catch (DriverFailureException)
        {
            // Upstream leaves the unlock's outcome out.
        }
    }

    /// <summary>
    /// Android starts on its lock screen, which no app opens over. A new virtual device has one that only takes a
    /// swipe, and one with a credential is left to its owner.
    /// </summary>
    private static void LeaveLockScreen(Device device, Call call)
    {
        var started = Call.Now;
        while (true)
        {
            string policy;
            try
            {
                policy = device.Shell("dumpsys window policy", call).Text();
            }
            catch (DriverFailureException)
            {
                return;
            }

            var settings = KeyguardSettings(policy);
            if (!PolicySays(settings, "showing"))
            {
                return;
            }

            if (PolicySays(settings, "secure"))
            {
                return;
            }

            device.Cmd(["window", "dismiss-keyguard"], call);
            if (Call.Now - started >= LockLeaves)
            {
                return;
            }

            call.Wait(Poll);
        }
    }

    // The keyguard settings Android prints under the `KeyguardServiceDelegate` heading.
    private static List<string> KeyguardSettings(string policy)
    {
        var lines = policy.Split('\n');
        var heading = Array.FindIndex(lines, line => line.Trim() == "KeyguardServiceDelegate");
        if (heading < 0)
        {
            return [];
        }

        var indent = Indent(lines[heading]);
        var settings = new List<string>();
        for (var at = heading + 1; at < lines.Length; at++)
        {
            if (Indent(lines[at]) <= indent)
            {
                break;
            }

            settings.Add(lines[at].Trim());
        }

        return settings;
    }

    private static int Indent(string line) => line.Length - line.TrimStart().Length;

    private static bool PolicySays(IReadOnlyList<string> settings, string flag) => settings.Contains($"{flag}=true");

    // Removes the boot's log, as far as it can be.
    [SlopwatchSuppress("SW003", "As upstream: a log that cannot be removed stays behind")]
    private static void Delete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // It stays behind.
        }
    }

    // Starts the emulator with its output in the log. .NET-only: Rust hands the child the file itself, which only the Unix way
    // here does too, so an emulator that outlives this process keeps a stream to write on.
    private static (Process Child, IDisposable? Output) Spawn(string emulator, List<string> arguments, string log)
    {
        // A bare name is looked up in PATH only: Windows would search the program's and the current directory first.
        var program = Path.GetFileName(emulator) == emulator ? Adb.OnPath(emulator) : emulator;
        if (OperatingSystem.IsWindows())
        {
            var command = Adb.Quiet(program);
            arguments.ForEach(command.ArgumentList.Add);
            var output = new LogOutput(log);
            try
            {
                return (output.Start(command), output);
            }
            catch
            {
                output.Dispose();
                throw;
            }
        }

        // The shell would start all the same, and fail where no one reads why. Rust's spawn fails here.
        if (!File.Exists(program))
        {
            throw new Win32Exception($"{program} does not exist");
        }

        const UnixFileMode Executable =
            UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;
        if ((File.GetUnixFileMode(program) & Executable) == 0)
        {
            throw new Win32Exception($"{program} is not executable");
        }

        var shell = new ProcessStartInfo("/bin/sh")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
        };
        foreach (var argument in (string[])["-c", Detached, log, program, .. arguments])
        {
            shell.ArgumentList.Add(argument);
        }

        var child = new Process { StartInfo = shell };
        try
        {
            child.Start();
            child.StandardInput.Close();
            return (child, null);
        }
        catch
        {
            child.Dispose();
            throw;
        }
    }

    /// <summary>The AVD that the emulator of a serial runs, by its console, which answers long before Android does.</summary>
    public static string? AvdOf(string serial, Call call)
    {
        if (Console.PortOf(serial) is not { } port)
        {
            return null;
        }

        try
        {
            using var console = Console.Open(port, call);
            return console.Avd(call);
        }
        catch (DriverFailureException)
        {
            return null;
        }
    }

    /// <summary>The AVDs that the emulator of a serial may run: any of them when its console does not tell, and none for a phone.</summary>
    public static IReadOnlyList<string> SourcesOf(string serial, IReadOnlyList<Avd> avds, Call call)
    {
        if (Console.PortOf(serial) is null)
        {
            return [];
        }

        return AvdOf(serial, call) is { } avd ? [avd] : avds.Select(found => found.Name).ToList();
    }

    /// <summary>A machine nobody watches has no screen to show a window on.</summary>
    private static bool IsHeadless()
    {
        static bool Set(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 };
        return Set("CI") || (OperatingSystem.IsLinux() && !Set("DISPLAY") && !Set("WAYLAND_DISPLAY"));
    }

    /// <summary>Waits for an emulator to end, on a thread of its own. Without that it stays a zombie for as long as this process runs.</summary>
    public static Thread Reap(Process child)
    {
        var waiter = new Thread(() =>
        {
            using (child)
            {
                child.WaitForExit();
            }
        })
        {
            Name = "e2e-emulator",
            IsBackground = true,
        };
        waiter.Start();
        return waiter;
    }

    /// <summary>How a started emulator ended, once it did. On Windows the child only launches it, and may be done while it runs.</summary>
    private static int? Ended(Process child) =>
        child.HasExited && !(OperatingSystem.IsWindows() && child.ExitCode == 0) ? child.ExitCode : null;

    [SlopwatchSuppress("SW003", "As upstream: the child is killed whatever the console says, and may be gone already")]
    public static void End(Process child, string avd, ushort port, bool cameUp, Call call)
    {
        // On Windows ending the child leaves the emulator, which its console ends. Once the child is gone, only a boot
        // that came up tells that the emulator on the port is the one it started.
        if (OperatingSystem.IsWindows() && (cameUp || !child.HasExited))
        {
            var ending = call.Cleanup(TimeSpan.FromSeconds(2));
            try
            {
                using var console = Console.Open(port, ending);
                if (console.Avd(ending) == avd)
                {
                    console.Kill(ending);
                }
            }
            catch (DriverFailureException)
            {
                // The child is killed all the same.
            }
        }

        try
        {
            child.Kill();
        }
        catch (Exception error) when (error is InvalidOperationException or Win32Exception)
        {
            // It is gone already.
        }

        child.WaitForExit(TimeSpan.FromSeconds(5));
    }

    /// <summary>Waits until Android on the device has started, which is well after ADB first lists it.</summary>
    [SlopwatchSuppress("SW003", "As upstream: a device that is not listed or not ready yet is asked again")]
    public static DeviceInfo WaitUntilBooted(
        Server server,
        string serial,
        (Process Child, string Log)? started,
        Call call
    )
    {
        while (true)
        {
            var looking = call.Capped(Look);
            Listed? listed = null;
            try
            {
                listed = server.TrackDevices(looking, devices =>
                    devices.FirstOrDefault(device => device.Serial == serial && device.IsReady())
                );
            }
            catch (DriverFailureException failure) when (failure.Failure.Code == DriverErrorCode.Timeout)
            {
                // Not listed yet.
            }

            if (listed is not null)
            {
                // A device that just appeared drops its first connections.
                var limited = call.Capped(TimeSpan.FromSeconds(5));
                var ready = false;
                try
                {
                    var device = server.Device(serial, limited);
                    ready =
                        device.Shell("getprop sys.boot_completed", limited).Text() == "1"
                        && device
                            .Ask(["package", "path", "android"], limited)
                            .StartsWith("package:", StringComparison.Ordinal);
                }
                catch (DriverFailureException)
                {
                    // Not ready yet.
                }

                if (ready)
                {
                    return AndroidBackend.Describe(server, listed, call);
                }
            }

            if (started is var (child, log) && Ended(child) is { } status)
            {
                var reasons = AndroidBackend
                    .Lines(ReadLog(log))
                    .Where(line =>
                        new[] { "ERROR", "FATAL", "PANIC" }.Any(level => line.Contains(level, StringComparison.Ordinal))
                    );
                // As Rust's `ExitStatus` names itself, save for a signal, which .NET folds into the code.
                var ended = OperatingSystem.IsWindows() ? "exit code" : "exit status";
                throw new DriverFailureException(
                    DriverFailure.Engine(
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"{call.Label}: the emulator ended with {ended}: {status}: {string.Join("; ", reasons)}"
                        )
                    )
                );
            }

            call.Check();
            if (listed is not null)
            {
                call.Wait(Poll);
            }
        }
    }

    /// <summary>A file as text, or null when it cannot be read as such. .NET-only: Rust's <c>read_to_string</c>.</summary>
    internal static string? ReadToString(string path)
    {
        try
        {
            return new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(File.ReadAllBytes(path));
        }
        catch (Exception error)
            when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    private static string ReadLog(string log)
    {
        try
        {
            using var file = new FileStream(
                log,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete
            );
            using var reader = new StreamReader(file);
            return reader.ReadToEnd();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return "";
        }
    }

    // .NET-only: the pipes of an emulator on Windows, copied into its log until the boot ends, and drained after it.
    private sealed class LogOutput(string log) : IDisposable
    {
        private readonly Lock _writing = new();

        private StreamWriter? _writer = new(
            new FileStream(log, FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete)
        )
        {
            AutoFlush = true,
        };

        public Process Start(ProcessStartInfo command)
        {
            var child = new Process { StartInfo = command };
            try
            {
                child.OutputDataReceived += (_, line) => Write(line.Data);
                child.ErrorDataReceived += (_, line) => Write(line.Data);
                child.Start();
                child.StandardInput.Close();
                child.BeginOutputReadLine();
                child.BeginErrorReadLine();
                return child;
            }
            catch
            {
                child.Dispose();
                throw;
            }
        }

        public void Dispose()
        {
            lock (_writing)
            {
                _writer?.Dispose();
                _writer = null;
            }
        }

        private void Write(string? line)
        {
            lock (_writing)
            {
                if (line is not null)
                {
                    _writer?.WriteLine(line);
                }
            }
        }
    }
}
