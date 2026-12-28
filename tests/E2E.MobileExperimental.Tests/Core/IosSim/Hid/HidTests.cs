// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.InteropServices;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Core.IosSim;
using E2E.MobileExperimental.Tests.Core.IosXctest;
using CoreHid = E2E.MobileExperimental.Core.IosSim.Hid;

namespace E2E.MobileExperimental.Tests.Core.IosSim.Hid;

/// <summary>Upstream's <c>ios_sim/hid.rs</c> tests of what is ported; the ones of sending input come with #4733.</summary>
public sealed class HidTests
{
    private const uint SendRightKind = 0;
    private const uint ReceiveRightKind = 1;
    private const uint MakeSend = 20;

    [Fact]
    public void a_point_turns_back_to_the_upright_screen()
    {
        var screen = new ViewportSize(390, 844);
        Point Turned(Orientation orientation) => CoreHid.Upright(new Point(100, 30), orientation, screen);
        Assert.Equal(new Point(100, 30), Turned(Orientation.Portrait));
        Assert.Equal(new Point(290, 814), Turned(Orientation.PortraitUpsideDown));
        Assert.Equal(new Point(360, 100), Turned(Orientation.LandscapeLeft));
        Assert.Equal(new Point(30, 744), Turned(Orientation.LandscapeRight));
    }

    [FactMac]
    public void a_send_right_is_given_back_when_its_message_failed_too()
    {
        var task = CoreHid.TaskSelf();
        uint Refs(uint port)
        {
            Assert.Equal(0, mach_port_get_refs(task, port, SendRightKind, out var refs));
            return refs;
        }

        Assert.Equal(0, mach_port_allocate(task, ReceiveRightKind, out var name));
        for (var i = 0; i < 2; i++)
        {
            Assert.Equal(0, mach_port_insert_right(task, name, name, MakeSend));
        }

        Assert.Equal(2u, Refs(name));
        static void Failing(uint name)
        {
            using var port = new SendRight(name);
            throw new DriverFailureException(DriverFailure.Engine($"{port.Name} took no message"));
        }

        Assert.Throws<DriverFailureException>(() => Failing(name));
        Assert.Equal(1u, Refs(name));
        using var owned = new SendRight(name);
        Assert.Equal(name, owned.IntoName());
        owned.Dispose();
        Assert.Equal(1u, Refs(name)); // its new owner has it
        _ = mach_port_mod_refs(task, name, ReceiveRightKind, -1);
    }

#pragma warning disable SYSLIB1054 // A plain import: LibraryImport would need unsafe blocks in the whole project.
    [DllImport("/usr/lib/libSystem.B.dylib")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int mach_port_allocate(uint task, uint right, out uint name);

    [DllImport("/usr/lib/libSystem.B.dylib")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int mach_port_insert_right(uint task, uint name, uint port, uint kind);

    [DllImport("/usr/lib/libSystem.B.dylib")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int mach_port_get_refs(uint task, uint name, uint right, out uint refs);

    [DllImport("/usr/lib/libSystem.B.dylib")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int mach_port_mod_refs(uint task, uint name, uint right, int change);
#pragma warning restore SYSLIB1054
}
