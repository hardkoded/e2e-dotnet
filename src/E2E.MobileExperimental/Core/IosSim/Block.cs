// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.InteropServices;

namespace E2E.MobileExperimental.Core.IosSim;

// .NET-only: upstream's `block2::RcBlock`, for a `void (^)(int)`, laid out as the blocks ABI has it.

/// <summary>A block the Objective-C runtime counts: it lives as long as anyone holds it, and so does its managed handler.</summary>
internal sealed class Block : IDisposable
{
    private const int HasCopyDispose = 1 << 25;

    private static readonly InvokeInt s_invoke = OnInvoke;
    private static readonly CopyHelper s_copy = OnCopy;
    private static readonly DisposeHelper s_dispose = OnDispose;
    private static readonly Lazy<nint> s_descriptor = new(Describe);

    private nint _heap;

    public Block(Action<int> handler)
    {
        var system = NativeLibrary.Load("/usr/lib/libSystem.B.dylib");
        var literal = new Literal
        {
            Isa = NativeLibrary.GetExport(system, "_NSConcreteStackBlock"),
            Flags = HasCopyDispose,
            Invoke = Marshal.GetFunctionPointerForDelegate(s_invoke),
            Descriptor = s_descriptor.Value,
            Handler = GCHandle.ToIntPtr(GCHandle.Alloc(handler)),
        };
        var stack = Marshal.AllocHGlobal(Marshal.SizeOf<Literal>());
        try
        {
            Marshal.StructureToPtr(literal, stack, false);
            // The copy owns the handle from here on, and frees it when its last holder lets go.
            _heap = _Block_copy(stack);
        }
        finally
        {
            Marshal.FreeHGlobal(stack);
        }
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void InvokeInt(nint block, int value);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void CopyHelper(nint to, nint from);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void DisposeHelper(nint block);

    public nint Handle => _heap;

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _heap, 0) is var heap && heap != 0)
        {
            _Block_release(heap);
        }
    }

    private static nint Describe()
    {
        var descriptor = new Descriptor
        {
            Size = (ulong)Marshal.SizeOf<Literal>(),
            Copy = Marshal.GetFunctionPointerForDelegate(s_copy),
            Dispose = Marshal.GetFunctionPointerForDelegate(s_dispose),
        };
        // Never freed: every block of the process points at it.
        var at = Marshal.AllocHGlobal(Marshal.SizeOf<Descriptor>());
        Marshal.StructureToPtr(descriptor, at, false);
        return at;
    }

    private static nint HandlerAt(nint block) =>
        Marshal.ReadIntPtr(block, (int)Marshal.OffsetOf<Literal>(nameof(Literal.Handler)));

    private static void OnInvoke(nint block, int value)
    {
        var handler = (Action<int>)GCHandle.FromIntPtr(HandlerAt(block)).Target!;
        handler(value);
    }

    // The runtime copied the bytes, and the handle moves with them.
    private static void OnCopy(nint to, nint from) { }

    private static void OnDispose(nint block) => GCHandle.FromIntPtr(HandlerAt(block)).Free();

    [StructLayout(LayoutKind.Sequential)]
    private struct Literal
    {
        public nint Isa;
        public int Flags;
        public int Reserved;
        public nint Invoke;
        public nint Descriptor;
        public nint Handler;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Descriptor
    {
        public ulong Reserved;
        public ulong Size;
        public nint Copy;
        public nint Dispose;
    }

#pragma warning disable SYSLIB1054 // A plain import: LibraryImport would need unsafe blocks in the whole project.
    [DllImport("/usr/lib/libSystem.B.dylib")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern nint _Block_copy(nint block);

    [DllImport("/usr/lib/libSystem.B.dylib")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern void _Block_release(nint block);
#pragma warning restore SYSLIB1054
}
