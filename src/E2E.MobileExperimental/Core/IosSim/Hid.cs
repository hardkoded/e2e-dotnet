// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.InteropServices;

namespace E2E.MobileExperimental.Core.IosSim;

// Upstream's `ios_sim/hid.rs`. Sending input is not ported yet (#4733): only where a point is on the upright screen, the
// right to a Mach port, and sending a message to one are here, which the device needs.

/// <summary>A right to send to a Mach port, given up when it is disposed.</summary>
internal sealed class SendRight(uint name) : IDisposable
{
    private uint _name = name;

    public uint Name => _name;

    /// <summary>For an object that keeps the right as long as it lives.</summary>
    public uint IntoName()
    {
        GC.SuppressFinalize(this);
        return Interlocked.Exchange(ref _name, 0);
    }

    public void Dispose()
    {
        Deallocate();
        GC.SuppressFinalize(this);
    }

    ~SendRight()
    {
        Deallocate();
    }

    private void Deallocate()
    {
        if (Interlocked.Exchange(ref _name, 0) is var owned && owned != 0)
        {
            Hid.Deallocate(owned);
        }
    }
}

internal static class Hid
{
    /// <summary>What <c>mach_msg</c> answers when nobody took the message in time.</summary>
    public const int SendTimedOut = 0x1000_0004;

    private const string SystemPath = "/usr/lib/libSystem.B.dylib";
    private const string Gone = "the simulator's input port is gone; did it shut down?";

    /// <summary>This task's own port, which <c>mach_task_self_</c> names.</summary>
    public static uint TaskSelf() =>
        (uint)Marshal.ReadInt32(NativeLibrary.GetExport(NativeLibrary.Load(SystemPath), "mach_task_self_"));

    public static void Deallocate(uint name) => mach_port_deallocate(TaskSelf(), name);

    /// <summary>
    /// Sends a Mach message whose header is filled in, and answers with the kernel's code. A message that nobody took in
    /// <paramref name="limit"/> comes back with rights of its own to the ports it names, which are given up here.
    /// </summary>
    public static int OfferMach(uint[] message, uint size, TimeSpan limit)
    {
        const int Send = 1;
        const int SendTimeout = 0x10;
        const int HeaderWords = 6;
        System.Diagnostics.Debug.Assert(size <= message.Length * sizeof(uint) && message.Length >= HeaderWords);
        var code = mach_msg(message, Send | SendTimeout, size, 0, 0, (uint)limit.TotalMilliseconds, 0);
        if (code == SendTimedOut)
        {
            // The header's third and fourth word name the destination and the port to answer on.
            foreach (var name in (ReadOnlySpan<uint>)[message[2], message[3]])
            {
                if (name != 0)
                {
                    Deallocate(name);
                }
            }
        }

        return code;
    }

    /// <summary>Sends a Mach message whose header is filled in, and gives a stuck simulator a second to take it.</summary>
    public static void SendMach(uint[] message, uint size)
    {
        var failure = OfferMach(message, size, TimeSpan.FromSeconds(1)) switch
        {
            0 => null,
            0x1000_0003 => DriverFailure.Engine(Gone),
            SendTimedOut => DriverFailure
                .Engine("the simulator does not read its input")
                .WithHint("restart the simulator"),
            var code => DriverFailure.Engine(
                string.Create(
                    System.Globalization.CultureInfo.InvariantCulture,
                    $"sending input failed with 0x{code:x}"
                )
            ),
        };
        if (failure is not null)
        {
            throw new DriverFailureException(failure);
        }
    }

    /// <summary>
    /// A point of the interface as the user sees it, on the screen held upright, which is how touches are reported however
    /// the device is turned. <paramref name="size"/> is the upright screen.
    /// </summary>
    public static Point Upright(Point point, Orientation orientation, ViewportSize size)
    {
        var (x, y) = point;
        return orientation switch
        {
            Orientation.PortraitUpsideDown => new Point(size.Width - x, size.Height - y),
            Orientation.LandscapeLeft => new Point(size.Width - y, x),
            Orientation.LandscapeRight => new Point(y, size.Height - x),
            _ => point,
        };
    }

#pragma warning disable SYSLIB1054 // A plain import: LibraryImport would need unsafe blocks in the whole project.
    [DllImport(SystemPath)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int mach_port_deallocate(uint task, uint name);

    [DllImport(SystemPath)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int mach_msg(
        uint[] message,
        int option,
        uint send,
        uint receive,
        uint receiveName,
        uint timeout,
        uint notify
    );
#pragma warning restore SYSLIB1054
}
