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
