// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Runtime.InteropServices;

namespace E2E.MobileExperimental.Core.IosSim;

// Whether `backboardd`, the process of the simulator that passes on touches and draws the screen, goes on. Upstream's
// `ios_sim/pulse.rs`.
//
// On a busy Mac it can be held up while the app is not. The touches of that time then reach the app all at once, and a
// screen that nothing is drawn on looks as if it were at rest.

/// <summary>A port of this process that takes one answer.</summary>
internal sealed class Inbox : IDisposable
{
    private const string SystemPath = "/usr/lib/libSystem.B.dylib";
    private const uint Receive = 1;

    private Inbox(uint name) => Name = name;

    public uint Name { get; }

    public static Inbox Open()
    {
        var code = mach_port_allocate(Hid.TaskSelf(), Receive, out var name);
        return code == 0
            ? new Inbox(name)
            : throw new DriverFailureException(
                DriverFailure.Engine(
                    string.Create(CultureInfo.InvariantCulture, $"no Mach port to be answered on: 0x{code:x}")
                )
            );
    }

    public void Dispose()
    {
        _ = mach_port_mod_refs(Hid.TaskSelf(), Name, Receive, -1);
        GC.SuppressFinalize(this);
    }

#pragma warning disable SYSLIB1054 // A plain import: LibraryImport would need unsafe blocks in the whole project.
    [DllImport(SystemPath)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int mach_port_allocate(uint task, uint right, out uint name);

    [DllImport(SystemPath)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int mach_port_mod_refs(uint task, uint name, uint right, int change);
#pragma warning restore SYSLIB1054
}

internal sealed class Pulse : IDisposable
{
    /// <summary>Served by <c>backboardd</c>, with a Mach interface that refuses a request it does not know right away.</summary>
    private const string Service = "com.apple.iohideventsystem";

    private readonly Device _device;

    /// <summary>Null while the service was not found, and then it counts as going on.</summary>
    private SendRight? _service;

    /// <summary>Whether it is one that answers.</summary>
    private bool _answers = true;

    private Pulse(Device device, SendRight? service)
    {
        _device = device;
        _service = service;
    }

    public static Pulse Connect(Device device, Call call)
    {
        var pulse = new Pulse(device, TryLookUp(() => device.Lookup(Service)));
        // Another version of iOS may leave the request unanswered for good.
        try
        {
            pulse.Wait(call.Capped(TimeSpan.FromSeconds(1)));
        }
        catch (DriverFailureException)
        {
            try
            {
                call.Check();
            }
            catch
            {
                pulse.Dispose();
                throw;
            }

            pulse._answers = false;
        }

        return pulse;
    }

    /// <summary>Waits until the process answers, which takes far less than a millisecond unless it is held up.</summary>
    public void Wait(Call call)
    {
        if (_answers)
        {
            Listen(ref _service, () => _device.Lookup(Service), call);
        }
    }

    public void Dispose() => _service?.Dispose();

    /// <summary>
    /// Asks the service, and looks it up for the next time when it is not there: it starts again under another port, and may
    /// take a while to.
    /// </summary>
    internal static void Listen(ref SendRight? service, Func<SendRight> lookUp, Call call)
    {
        if (service is null || !Ask(service.Name, call))
        {
            service?.Dispose();
            service = TryLookUp(lookUp);
        }
    }

    private static SendRight? TryLookUp(Func<SendRight> lookUp)
    {
        try
        {
            return lookUp();
        }
        catch (DriverFailureException)
        {
            return null;
        }
    }

    /// <summary>Sends a request that no service knows, and waits for any answer. False when the port is gone.</summary>
    internal static bool Ask(uint port, Call call)
    {
        const uint CopySend = 19;
        const uint MakeSendOnce = 21;
        const uint Unknown = 1;
        const int ReceiveMessage = 2;
        const int ReceiveTimeout = 0x100;
        const int TimedOut = 0x1000_4003;
        const uint Size = 8 * sizeof(uint);
        call.Check();
        Inbox? inbox = null;
        try
        {
            while (inbox is null)
            {
                var candidate = Inbox.Open();
                try
                {
                    uint[] request = [CopySend | (MakeSendOnce << 8), Size, port, candidate.Name, 0, Unknown, 0, 1];
                    var code = Hid.OfferMach(request, Size, Shorter(call.Remaining));
                    if (code == 0)
                    {
                        inbox = candidate;
                    }
                    else if (code == Hid.SendTimedOut)
                    {
                        // So many requests wait already that the service takes no more. It is held up, and still there.
                        call.Check();
                    }
                    else
                    {
                        return false;
                    }
                }
                finally
                {
                    if (inbox != candidate)
                    {
                        candidate.Dispose();
                    }
                }
            }

            while (true)
            {
                var answer = new uint[128];
                var limit = (uint)Shorter(call.Remaining).TotalMilliseconds;
                // A service that drops the request, or ends, has the system answer for it.
                var code = Hid.MachMsg(
                    answer,
                    ReceiveMessage | ReceiveTimeout,
                    0,
                    (uint)(answer.Length * sizeof(uint)),
                    inbox.Name,
                    limit
                );
                if (code != TimedOut)
                {
                    return true;
                }

                call.Check();
            }
        }
        finally
        {
            inbox?.Dispose();
        }

        static TimeSpan Shorter(TimeSpan remaining) => remaining < Device.Tick ? remaining : Device.Tick;
    }
}
