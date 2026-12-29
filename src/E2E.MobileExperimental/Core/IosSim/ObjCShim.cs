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
        #import <AVFoundation/AVFoundation.h>
        #import <CoreGraphics/CoreGraphics.h>
        #import <CoreMedia/CoreMedia.h>
        #import <CoreVideo/CoreVideo.h>

        // Sends one message, whatever its signature, with each argument in 16 bytes of its own. Answers what an exception
        // said, retained, or nil when none was raised. A proxy can raise already when asked for its signature.
        void *e2e_send(void *target, void *selector, void *arguments, long count, void *answer) {
            @try {
                id receiver = (id)target;
                SEL message = (SEL)selector;
                NSMethodSignature *signature = [receiver methodSignatureForSelector:message];
                if (signature == nil) {
                    return [[NSString stringWithFormat:@"unrecognized selector %@", NSStringFromSelector(message)] retain];
                }
                NSInvocation *invocation = [NSInvocation invocationWithMethodSignature:signature];
                [invocation setTarget:receiver];
                [invocation setSelector:message];
                for (long index = 0; index < count; index++) {
                    [invocation setArgument:(char *)arguments + 16 * index atIndex:index + 2];
                }
                [invocation invoke];
                NSUInteger length = [signature methodReturnLength];
                if (length > 0 && length <= 16) {
                    [invocation getReturnValue:answer];
                }
                return NULL;
            } @catch (id exception) {
                return [[exception description] retain];
            }
        }

        void e2e_av_set_transform(void *input, double a, double b, double c, double d, double tx, double ty) {
            CGAffineTransform transform = { a, b, c, d, tx, ty };
            [(AVAssetWriterInput *)input setTransform:transform];
        }

        void e2e_av_start_session(void *writer, int64_t value, int32_t scale, uint32_t flags, int64_t epoch) {
            CMTime time = { value, scale, flags, epoch };
            [(AVAssetWriter *)writer startSessionAtSourceTime:time];
        }

        void e2e_av_end_session(void *writer, int64_t value, int32_t scale, uint32_t flags, int64_t epoch) {
            CMTime time = { value, scale, flags, epoch };
            [(AVAssetWriter *)writer endSessionAtSourceTime:time];
        }

        int e2e_av_append_pixel_buffer(void *adaptor, void *buffer, int64_t value, int32_t scale, uint32_t flags, int64_t epoch) {
            CMTime time = { value, scale, flags, epoch };
            return [(AVAssetWriterInputPixelBufferAdaptor *)adaptor appendPixelBuffer:(CVPixelBufferRef)buffer withPresentationTime:time] ? 1 : 0;
        }
        """;

    private static readonly Lock s_turn = new();
    private static Built? s_built;

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate nint Sender(nint target, nint selector, nint arguments, long count, nint answer);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate void SetTransformCallback(nint input, double a, double b, double c, double d, double tx, double ty);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate void SetSessionCallback(nint writer, long value, int scale, uint flags, long epoch);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate int AppendFrameCallback(nint adaptor, nint buffer, long value, int scale, uint flags, long epoch);

    /// <summary>Compiled once in each process. A failure is not kept: the next message tries again.</summary>
    public static Sender Send => Holder().Send;

    public static void AvSetTransform(nint input, double[] transform) =>
        Holder()
            .SetTransform(input, transform[0], transform[1], transform[2], transform[3], transform[4], transform[5]);

    public static void AvStartSession(nint writer, long value, int scale, uint flags, long epoch) =>
        Holder().StartSession(writer, value, scale, flags, epoch);

    public static void AvEndSession(nint writer, long value, int scale, uint flags, long epoch) =>
        Holder().EndSession(writer, value, scale, flags, epoch);

    public static bool AvAppendPixelBuffer(nint adaptor, nint buffer, long value, int scale, uint flags, long epoch) =>
        Holder().AppendFrame(adaptor, buffer, value, scale, flags, epoch) != 0;

    private static Built Holder()
    {
        lock (s_turn)
        {
            return s_built ??= Build();
        }
    }

    private static Built Build()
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
                "-framework",
                "AVFoundation",
                "-framework",
                "CoreGraphics",
                "-framework",
                "CoreMedia",
                "-framework",
                "CoreVideo",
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

            var loaded = NativeLibrary.Load(library);
            return new Built(
                Marshal.GetDelegateForFunctionPointer<Sender>(NativeLibrary.GetExport(loaded, "e2e_send")),
                Marshal.GetDelegateForFunctionPointer<SetTransformCallback>(
                    NativeLibrary.GetExport(loaded, "e2e_av_set_transform")
                ),
                Marshal.GetDelegateForFunctionPointer<SetSessionCallback>(
                    NativeLibrary.GetExport(loaded, "e2e_av_start_session")
                ),
                Marshal.GetDelegateForFunctionPointer<SetSessionCallback>(
                    NativeLibrary.GetExport(loaded, "e2e_av_end_session")
                ),
                Marshal.GetDelegateForFunctionPointer<AppendFrameCallback>(
                    NativeLibrary.GetExport(loaded, "e2e_av_append_pixel_buffer")
                )
            );
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private sealed record Built(
        Sender Send,
        SetTransformCallback SetTransform,
        SetSessionCallback StartSession,
        SetSessionCallback EndSession,
        AppendFrameCallback AppendFrame
    );
}
