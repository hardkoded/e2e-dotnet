// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace E2E.MobileExperimental.Core.IosSim;

// .NET-only: upstream's `block2::RcBlock`, for a `void (^)(int)`, a `void (^)(id)`, and a `void (^)(void)`, laid out as the
// blocks ABI has it. A block that a CoreSimulator proxy sends over XPC has to name its types.

/// <summary>A block the Objective-C runtime counts: it lives as long as anyone holds it, and so does its managed handler.</summary>
internal sealed class Block : IDisposable
{
    private const int HasCopyDispose = 1 << 25;
    private const int HasSignature = 1 << 30;

    private static readonly InvokeInt s_invokeInt = OnInvokeInt;
    private static readonly InvokeObject s_invokeObject = OnInvokeObject;
    private static readonly InvokeNone s_invokeNone = OnInvokeNone;
    private static readonly CopyHelper s_copy = OnCopy;
    private static readonly DisposeHelper s_dispose = OnDispose;
    private static readonly Lazy<nint> s_descriptor = new(() => Describe(null));
    private static readonly ConcurrentDictionary<string, nint> s_signed = new(StringComparer.Ordinal);

    private nint _heap;

    public Block(Action<int> handler) => Start(handler, s_invokeInt, signature: null);

    /// <summary>The block of a completion or a display callback, which takes one object.</summary>
    public Block(Action<nint> handler) => Start(handler, s_invokeObject, "v16@?0@8");

    /// <summary>A block that takes nothing, such as the end of a video file.</summary>
    public Block(Action handler) => Start(handler, s_invokeNone, "v8@?0");

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void InvokeInt(nint block, int value);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void InvokeObject(nint block, nint value);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void InvokeNone(nint block);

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

    private void Start(Delegate handler, Delegate invoke, string? signature)
    {
        var system = NativeLibrary.Load("/usr/lib/libSystem.B.dylib");
        var literal = new Literal
        {
            Isa = NativeLibrary.GetExport(system, "_NSConcreteStackBlock"),
            Flags = HasCopyDispose | (signature is null ? 0 : HasSignature),
            Invoke = Marshal.GetFunctionPointerForDelegate(invoke),
            Descriptor = signature is null ? s_descriptor.Value : s_signed.GetOrAdd(signature, Describe),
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

    private static nint Describe(string? signature)
    {
        var descriptor = new Descriptor
        {
            Size = (ulong)Marshal.SizeOf<Literal>(),
            Copy = Marshal.GetFunctionPointerForDelegate(s_copy),
            Dispose = Marshal.GetFunctionPointerForDelegate(s_dispose),
            Signature = signature is null ? 0 : Marshal.StringToHGlobalAnsi(signature),
        };
        // Never freed: every block of the process points at it.
        var at = Marshal.AllocHGlobal(Marshal.SizeOf<Descriptor>());
        Marshal.StructureToPtr(descriptor, at, false);
        return at;
    }

    private static nint HandlerAt(nint block) =>
        Marshal.ReadIntPtr(block, (int)Marshal.OffsetOf<Literal>(nameof(Literal.Handler)));

    private static void OnInvokeInt(nint block, int value)
    {
        var handler = (Action<int>)GCHandle.FromIntPtr(HandlerAt(block)).Target!;
        handler(value);
    }

    private static void OnInvokeObject(nint block, nint value)
    {
        var handler = (Action<nint>)GCHandle.FromIntPtr(HandlerAt(block)).Target!;
        handler(value);
    }

    private static void OnInvokeNone(nint block)
    {
        var handler = (Action)GCHandle.FromIntPtr(HandlerAt(block)).Target!;
        handler();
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
        public nint Signature;
        public nint Layout;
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
