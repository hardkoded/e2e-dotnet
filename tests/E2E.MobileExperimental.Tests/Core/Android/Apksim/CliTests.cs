// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Globalization;
using System.Runtime.Versioning;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Core.Android.Apksim;
using E2E.MobileExperimental.Tests.Core.Adb;
using static E2E.MobileExperimental.Tests.Core.Android.Apksim.ApksimFakes;
using CoreCall = E2E.MobileExperimental.Core.Call;

namespace E2E.MobileExperimental.Tests.Core.Android.Apksim;

/// <summary>Upstream's <c>tests</c> of <c>android/apksim/cli.rs</c>.</summary>
[UnsupportedOSPlatform("windows")]
public sealed class CliTests
{
    private static CoreCall Call(int ms) => FakeAdb.Call(ms);

    private static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(10);

    /// <summary>
    /// A CLI that is this script. Another process writes it: a program cannot start while it is open for writing, as it would
    /// be in every process that a test forks meanwhile.
    /// </summary>
    private static (Cli Cli, string Program) Scripted(string directory, string script)
    {
        Directory.CreateDirectory(directory);
        var program = Path.Combine(directory, "android");
        var write = new ProcessStartInfo("/bin/sh");
        foreach (
            var argument in (string[])
                ["-c", "printf '#!/bin/sh\\n%s\\n' \"$2\" > \"$1\" && chmod 755 \"$1\"", "sh", program, script]
        )
        {
            write.ArgumentList.Add(argument);
        }

        using var written = Process.Start(write)!;
        written.WaitForExit();
        Assert.Equal(0, written.ExitCode);
        return (new Cli(program), program);
    }

    /// <summary>An engine whose app writes down its environment and which process it is, and then never ends by itself.</summary>
    internal static (Cli.Engine Engine, int Pid) Started(string directory)
    {
        var says = Path.Combine(directory, "pid");
        var (cli, _) = Scripted(
            directory,
            $"env > '{says}.env'\necho $$ > '{says}.part' && mv '{says}.part' '{says}'\nexec sleep 600"
        );
        var engine = cli.Start("dev.app", [], [], Demo(directory), Call(30_000));
        var waiting = Call(30_000);
        while (!File.Exists(says))
        {
            waiting.Wait(Poll);
        }

        var pid = int.Parse(File.ReadAllText(says).Trim(), CultureInfo.InvariantCulture);
        File.Delete(says);
        return (engine, pid);
    }

    internal static void Kill(int pid) => _ = Posix.Kill(pid, Posix.SigKill);

    private static Instance Demo(string directory) => new("demo", directory);

    private static string Scratch(string name) =>
        Path.Combine(Path.GetTempPath(), $"e2e-apksim-cli-{name}-{Guid.NewGuid():N}");

    private static bool IsAlive(int pid)
    {
        // Signal zero only asks whether the process is there.
        if (Posix.Kill(pid, 0) != 0)
        {
            return false;
        }

        // In a container whose PID 1 never reaps orphans, a killed grandchild stays a zombie and `kill(pid, 0)` still
        // answers 0.
        var status = $"/proc/{pid}/status";
        try
        {
            return !File.Exists(status)
                || !File.ReadLines(status)
                    .Any(line => line.StartsWith("State:", StringComparison.Ordinal) && line.Contains('Z'));
        }
        catch (IOException)
        {
            return false;
        }
    }

    private static void WaitUntilGone(int pid)
    {
        var waiting = Call(30_000);
        while (IsAlive(pid))
        {
            waiting.Wait(Poll);
        }
    }

    [FactUnix]
    public void An_app_ends_with_its_session_and_with_the_process_that_started_it()
    {
        var directory = Scratch("ends");
        var (engine, pid) = Started(directory);
        using (engine)
        {
            Assert.False(engine.HasEnded());
        }

        WaitUntilGone(pid);

        var (orphaned, left) = Started(directory);
        using (orphaned)
        {
            // All that is left of a process that was killed: its end of the pipe closes.
            orphaned.Lifeline.Close();
            WaitUntilGone(left);
        }

        Directory.Delete(directory, recursive: true);
    }

    [FactUnix]
    public void An_app_gets_no_secret_of_the_environment()
    {
        string[] kept =
        [
            "HOME",
            "PATH",
            "TMPDIR",
            "LC_ALL",
            "XDG_RUNTIME_DIR",
            "ANDROID_CLI_APKSIM",
            "ANDROID_USER_HOME",
            "DROIDSIM_ROOT",
            "JAVA_HOME",
        ];
        string[] secret =
        [
            "AI_GATEWAY_API_KEY",
            "GITHUB_TOKEN",
            "ANDROID_KEYSTORE_PASSWORD",
            "DYLD_INSERT_LIBRARIES",
            "LD_PRELOAD",
            "MY_HOME",
            "home",
        ];
        var all = kept.Concat(secret).Select(name => KeyValuePair.Create(name, "value"));
        Assert.Equal(kept, Cli.Passed(all).Select(variable => variable.Key));

        const string StandIn = "E2E_APKSIM_STAND_IN_SECRET";
        Environment.SetEnvironmentVariable(StandIn, "value");
        var directory = Scratch("env");
        try
        {
            var (engine, _) = Started(directory);
            engine.Dispose();
            var environment = File.ReadAllLines(Path.Combine(directory, "pid.env"));
            bool Has(string start) => environment.Any(line => line.StartsWith(start, StringComparison.Ordinal));
            Assert.False(Has(StandIn));
            Assert.True(
                Has("PATH=") && Has("HOME=") && Has("ANDROID_CLI_APKSIM=1") && Has("DROIDSIM_CONFIG=none"),
                string.Join('\n', environment)
            );
        }
        finally
        {
            Environment.SetEnvironmentVariable(StandIn, null);
            Directory.Delete(directory, recursive: true);
        }
    }

    [FactUnix]
    public void An_install_answers_with_nothing_but_a_package()
    {
        var directory = Scratch("package");
        // The fifth word is the APK.
        var (cli, _) = Scripted(directory, "echo \"Success: $5\"");
        Assert.Equal("dev.app", cli.Install("dev.app", Demo(directory), Call(30_000)));
        foreach (var odd in (string[])["../..", "/", "/Users/me", "dev.app/../..", "-rf", "app"])
        {
            var failure = Assert
                .Throws<DriverFailureException>(() => cli.Install(odd, Demo(directory), Call(30_000)))
                .Failure;
            Assert.Equal((DriverErrorCode.EngineFailure, true), (failure.Code, failure.Delivered));
        }

        Directory.Delete(directory, recursive: true);
    }

    [FactUnix]
    public void A_command_ends_though_something_it_started_holds_its_output()
    {
        var directory = Scratch("held");
        var left = Path.Combine(directory, "left");
        var (cli, _) = Scripted(directory, $"sleep 60 &\necho $! > '{left}'\necho 'Success: dev.app'");
        var asked = CoreCall.Now;
        Assert.Equal("dev.app", cli.Install("app.apk", Demo(directory), Call(60_000)));
        Assert.True(CoreCall.Now - asked < TimeSpan.FromSeconds(30));
        Kill(int.Parse(File.ReadAllText(left).Trim(), CultureInfo.InvariantCulture));
        Directory.Delete(directory, recursive: true);
    }

    [FactUnix]
    public void A_command_changed_something_only_once_it_started()
    {
        var directory = Scratch("delivered");
        var instance = Demo(directory);
        (DriverErrorCode, bool)[] Outcomes(Cli cli, int time)
        {
            Action[] changes =
            [
                () => cli.Install("app.apk", instance, Call(time)),
                () => cli.Uninstall("dev.app", instance, Call(time)),
            ];
            return changes
                .Select(change => Assert.Throws<DriverFailureException>(change).Failure)
                .Select(failure => (failure.Code, failure.Delivered))
                .ToArray();
        }

        var missing = new Cli(Path.Combine(directory, "missing"));
        Assert.Equal(
            [(DriverErrorCode.EngineFailure, false), (DriverErrorCode.EngineFailure, false)],
            Outcomes(missing, 30_000)
        );
        Assert.Equal([(DriverErrorCode.Timeout, false), (DriverErrorCode.Timeout, false)], Outcomes(missing, 0));
        var (endless, _) = Scripted(directory, "exec sleep 600");
        Assert.Equal([(DriverErrorCode.Timeout, true), (DriverErrorCode.Timeout, true)], Outcomes(endless, 500));
        Directory.Delete(directory, recursive: true);
    }
}
