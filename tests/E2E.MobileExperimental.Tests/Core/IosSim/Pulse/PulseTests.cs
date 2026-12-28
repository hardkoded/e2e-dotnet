// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.InteropServices;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Core.IosSim;
using E2E.MobileExperimental.Tests.Core.IosXctest;
using CoreCall = E2E.MobileExperimental.Core.Call;
using CoreHid = E2E.MobileExperimental.Core.IosSim.Hid;
using CorePulse = E2E.MobileExperimental.Core.IosSim.Pulse;

namespace E2E.MobileExperimental.Tests.Core.IosSim.Pulse;

/// <summary>Upstream's <c>ios_sim/pulse.rs</c> tests.</summary>
public sealed class PulseTests
{
    private const uint MakeSend = 20;

    private static CoreCall Call(int limit) => new("tap", TimeSpan.FromMilliseconds(limit), new CancelToken());

    /// <summary>A service that reads nothing, and a right to send to it.</summary>
    private static (Inbox Service, SendRight Port) Mute()
    {
        var service = Inbox.Open();
        try
        {
            Assert.Equal(0, mach_port_insert_right(CoreHid.TaskSelf(), service.Name, service.Name, MakeSend));
            return (service, new SendRight(service.Name));
        }
        catch
        {
            service.Dispose();
            throw;
        }
    }

    [FactMac]
    public void a_service_whose_queue_is_full_is_waited_for_and_keeps_no_right_of_a_request()
    {
        const uint Send = 0;
        var (service, port) = Mute();
        using var keptService = service;
        using var keptPort = port;
        uint Rights()
        {
            Assert.Equal(0, mach_port_get_refs(CoreHid.TaskSelf(), service.Name, Send, out var refs));
            return refs;
        }

        // A Mach port holds five messages unless it was told otherwise.
        for (var i = 0; i < 5; i++)
        {
            uint[] message = [19, 24, port.Name, 0, 0, 1];
            Assert.Equal(0, CoreHid.OfferMach(message, 24, TimeSpan.Zero));
        }

        var before = Rights();
        for (var i = 0; i < 3; i++)
        {
            var failure = Assert.Throws<DriverFailureException>(() => CorePulse.Ask(port.Name, Call(60)));
            Assert.Equal(DriverErrorCode.Timeout, failure.Failure.Code);
        }

        Assert.Equal(before, Rights());
        // The answer goes to a right the kernel makes, and gives back under a name of its own.
        using var inbox = Inbox.Open();
        uint[] request = [19 | (21 << 8), 32, port.Name, inbox.Name, 0, 1, 0, 1];
        Assert.Equal(CoreHid.SendTimedOut, CoreHid.OfferMach(request, 32, TimeSpan.Zero));
        const uint SendOnce = 2;
        var left = mach_port_get_refs(CoreHid.TaskSelf(), request[3], SendOnce, out var refs);
        Assert.True(request[3] != inbox.Name && (left != 0 || refs == 0), $"{left:x}, {refs}");
    }

    [FactMac]
    public void a_service_that_was_not_found_once_is_looked_up_again()
    {
        var (service, port) = Mute();
        service.Dispose();
        SendRight? known = port;
        static SendRight Missing() => throw new DriverFailureException(DriverFailure.Engine("it is not up yet"));
        // It counts as going on.
        CorePulse.Listen(ref known, Missing, Call(60_000));
        Assert.Null(known);
        CorePulse.Listen(ref known, Missing, Call(60_000));
        var (again, newPort) = Mute();
        using var kept = again;
        CorePulse.Listen(ref known, () => newPort, Call(60_000));
        // It is asked, and mute.
        var failure = Assert.Throws<DriverFailureException>(() => CorePulse.Listen(ref known, Missing, Call(60)));
        Assert.Equal(DriverErrorCode.Timeout, failure.Failure.Code);
        known?.Dispose();
    }

    [FactMac]
    public async Task a_service_that_is_held_up_is_waited_for_and_one_that_is_gone_is_not()
    {
        var (service, port) = Mute();
        using var keptPort = port;
        var name = port.Name;
        Task<bool> waiting;
        // The service goes away while it is asked, so it is disposed before the answer is awaited.
        try
        {
            var failure = Assert.Throws<DriverFailureException>(() => CorePulse.Ask(name, Call(60)));
            Assert.Equal(DriverErrorCode.Timeout, failure.Failure.Code);
            waiting = Task.Run(() => CorePulse.Ask(name, Call(60_000)));
        }
        finally
        {
            service.Dispose();
        }

        await waiting;
        Assert.False(CorePulse.Ask(port.Name, Call(60_000)));
    }

#pragma warning disable SYSLIB1054 // A plain import: LibraryImport would need unsafe blocks in the whole project.
    [DllImport("/usr/lib/libSystem.B.dylib")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int mach_port_insert_right(uint task, uint name, uint port, uint kind);

    [DllImport("/usr/lib/libSystem.B.dylib")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int mach_port_get_refs(uint task, uint name, uint right, out uint refs);
#pragma warning restore SYSLIB1054
}
