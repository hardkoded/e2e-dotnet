// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Core.Android;
using E2E.MobileExperimental.Tests.Core.Adb;
using CoreCall = E2E.MobileExperimental.Core.Call;
using CoreEmulator = E2E.MobileExperimental.Core.Android.Emulator;

namespace E2E.MobileExperimental.Tests.Core.Emulator;

/// <summary>Upstream's <c>android/emulator/tests.rs</c>.</summary>
public sealed class EmulatorTests
{
#pragma warning disable SYSLIB1054 // A plain import: LibraryImport would need unsafe blocks.
    [DllImport("libc", EntryPoint = "kill")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int Kill(int pid, int signal);
#pragma warning restore SYSLIB1054

    [Fact]
    public void Virtual_devices_are_the_ini_files_of_the_avd_directory()
    {
        var home = Path.Combine(Path.GetTempPath(), $"e2e-avds-{Guid.NewGuid():N}");
        void Config(string name, string text)
        {
            var directory = Path.Combine(home, $"{name}.avd");
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "config.ini"), text);
            File.WriteAllText(
                Path.Combine(home, $"{name}.ini"),
                $"avd.ini.encoding=UTF-8\npath={directory}\ntarget=android-36\n"
            );
        }

        Config("Pixel_9", "avd.ini.displayname=Pixel 9 Pro\ntag.id = google_apis\n");
        Config("Living_Room", "tag.id=android-tv\n");
        var read = CoreEmulator
            .AvdsIn(home)
            .Select(avd => avd.Info())
            .Select(info => (info.Id, info.Name, info.Kind, info.Booted))
            .ToList();
        Directory.Delete(home, recursive: true);
        Assert.Equal(
            [
                ("Living_Room", "Living Room", DeviceKind.Tv, false),
                ("Pixel_9", "Pixel 9 Pro", DeviceKind.Emulator, false),
            ],
            read
        );
        // A machine without a directory has none.
        Assert.Empty(CoreEmulator.AvdsIn(home));
    }

    [Fact]
    public void An_emulator_whose_console_does_not_answer_may_run_any_virtual_device()
    {
        Avd[] avds = [new("Pixel_9", null), new("Tablet", null)];
        var (listener, _) = FakeAdb.Listen();
        var port = ((IPEndPoint)listener.LocalEndPoint!).Port;
        listener.Dispose();
        IReadOnlyList<string> Sources(string serial) =>
            CoreEmulator.SourcesOf(serial, avds, new CoreCall("reserve", TimeSpan.FromSeconds(5), new CancelToken()));
        Assert.Equal(["Pixel_9", "Tablet"], Sources(string.Create(CultureInfo.InvariantCulture, $"emulator-{port}")));
        // A phone runs none.
        Assert.Empty(Sources("R5CT10ABCDE"));
    }

    [FactUnix]
    public void An_emulator_runs_on_after_its_boot_and_is_waited_for_when_it_ends()
    {
        var start = new ProcessStartInfo("/bin/cat") { RedirectStandardInput = true, RedirectStandardOutput = true };
        var child = Process.Start(start)!;
        var (input, pid) = (child.StandardInput, child.Id);
        var waiter = CoreEmulator.Reap(child);
        // It still runs.
        Assert.True(waiter.IsAlive);
        input.Close();
        Assert.True(waiter.Join(TimeSpan.FromSeconds(30)));
        // A signal of 0 is not sent, and only asks whether the process is there. A zombie would be.
        Assert.Equal(-1, Kill(pid, 0));
    }

    [Fact]
    public void Boots_under_way_at_once_never_share_a_port()
    {
        var claims = Path.Combine(Path.GetTempPath(), $"e2e-ports-{Guid.NewGuid():N}");
        var held = new (ushort Port, LockedFile Hold)[2];
        var boots = new[] { 0, 1 }
            .Select(at => new Thread(() => held[at] = CoreEmulator.ReservePort(claims, [])!.Value))
            .ToList();
        boots.ForEach(boot => boot.Start());
        boots.ForEach(boot => Assert.True(boot.Join(TimeSpan.FromSeconds(30))));
        // Another process has only the files in common, and any handle of its own finds them locked.
        bool IsLocked(ushort port)
        {
            var file = LockedFile.TryLock(
                Path.Combine(claims, string.Create(CultureInfo.InvariantCulture, $"~emulator-port-{port}.lock"))
            );
            file?.Release();
            return file is null;
        }

        var ports = held.Select(boot => boot.Port).ToList();
        Assert.NotEqual(ports[0], ports[1]);
        Assert.Equal([true, true], ports.Select(IsLocked));
        foreach (var (_, hold) in held)
        {
            hold.Release();
        }

        // A boot that ended leaves its port to the next one.
        Assert.Equal([false, false], ports.Select(IsLocked));
        Directory.Delete(claims, recursive: true);
    }

    [Fact]
    public void An_emulator_that_never_got_its_port_leaves_the_one_that_did_alone()
    {
        var (listener, _) = FakeAdb.Listen();
        using var console = listener;
        console.Blocking = false;
        var port = (ushort)((IPEndPoint)console.LocalEndPoint!).Port;
        // It ends well, as the launcher on Windows does.
        var start = OperatingSystem.IsWindows()
            ? new ProcessStartInfo("cmd.exe", ["/c", "exit", "0"])
            : new ProcessStartInfo("/bin/sh", ["-c", "exit 0"]);
        using var child = Process.Start(start)!;
        Assert.True(child.WaitForExit(TimeSpan.FromSeconds(30)));
        CoreEmulator.End(
            child,
            "Pixel_9",
            port,
            false,
            new CoreCall("boot", TimeSpan.FromSeconds(5), new CancelToken())
        );
        // Nothing spoke to the other emulator.
        var error = Assert.Throws<SocketException>(() => console.Accept().Dispose());
        Assert.Equal(SocketError.WouldBlock, error.SocketErrorCode);
    }
}
