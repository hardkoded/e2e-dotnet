// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.InteropServices;
using E2E.MobileExperimental.Core.IosXctest;

namespace E2E.MobileExperimental.Core.IosSim;

// .NET-only: upstream's `objc2::exception::catch`. An Objective-C exception that reaches a managed frame ends the process,
// and C# cannot write `@catch`, so the one function that can is compiled with Xcode's clang, which this backend needs anyway.

internal static class ObjCShim
{
    private const string Source = """
        #import <Foundation/Foundation.h>

        // Invokes, and answers what an exception said, retained, or nil when none was raised.
        void *e2e_invoke(void *invocation) {
            @try {
                [(NSInvocation *)invocation invoke];
                return NULL;
            } @catch (id exception) {
                return [[exception description] retain];
            }
        }
        """;

    private static readonly Lock s_turn = new();
    private static Invoker? s_invoke;

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate nint Invoker(nint invocation);

    /// <summary>Compiled once in each process. A failure is not kept: the next message tries again.</summary>
    public static Invoker Invoke
    {
        get
        {
            lock (s_turn)
            {
                return s_invoke ??= Build();
            }
        }
    }

    private static Invoker Build()
    {
        // Only this user can read or write it, and a loaded library outlives its file.
        var directory = Directory.CreateTempSubdirectory("e2e-objc-").FullName;
        try
        {
            var source = Path.Combine(directory, "invoke.m");
            var library = Path.Combine(directory, "invoke.dylib");
            File.WriteAllText(source, Source);
            var command = new IosXctest.Command("/usr/bin/xcrun").Args(
                "--sdk",
                "macosx",
                "clang",
                "-dynamiclib",
                "-fobjc-exceptions",
                "-framework",
                "Foundation",
                "-o",
                library,
                source
            );
            var output = Tool.Run(command, new Call("iOS simulator", TimeSpan.FromSeconds(60), new CancelToken()));
            if (!output.Ok)
            {
                throw new DriverFailureException(
                    DriverFailure
                        .Engine($"clang could not build the Objective-C helper: {output.Complaint()}")
                        .WithHint("install Xcode, open it once, and let it install its components")
                );
            }

            var export = NativeLibrary.GetExport(NativeLibrary.Load(library), "e2e_invoke");
            return Marshal.GetDelegateForFunctionPointer<Invoker>(export);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
