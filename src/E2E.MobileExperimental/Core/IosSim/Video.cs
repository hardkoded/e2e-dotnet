// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace E2E.MobileExperimental.Core.IosSim;

// Recordings of the screen, encoded by the Mac's own H.264 encoder from the pixels this process already maps. Upstream's
// `ios_sim/video.rs`.
//
// `simctl io recordVideo` does the same from a process of its own, which takes most of a second to start and cannot show
// where the finger is.

/// <summary>What a recording needs to show a finger.</summary>
internal sealed record Touches(StrongBox<Mark?> Finger, double Scale);

/// <summary>What a recording ended with. .NET-only: Rust's <c>Outcome&lt;Duration&gt;</c>.</summary>
internal sealed record VideoEnd(TimeSpan Length, DriverFailure? Failure)
{
    public static VideoEnd Ok(TimeSpan length) => new(length, null);
}

internal sealed class Recording : IDisposable
{
    private const string AvFoundation = "/System/Library/Frameworks/AVFoundation.framework/AVFoundation";

    /// <summary>The most frames recorded: 60 a second.</summary>
    private static readonly TimeSpan s_frame = TimeSpan.FromMicroseconds(16_667);

    /// <summary>The radius of the mark that shows a finger, in points.</summary>
    internal const double MarkRadius = 14.0;

    /// <summary>How long a mark stays after the finger lifted. A tap alone is shorter than a frame.</summary>
    private static readonly TimeSpan s_linger = TimeSpan.FromMilliseconds(150);

    private readonly string _path;
    private Mpsc.Sender<bool>? _stop;
    private readonly Mpsc.Receiver<VideoEnd> _ended;

    internal Recording(string path, Mpsc.Sender<bool>? stop, Mpsc.Receiver<VideoEnd> ended)
    {
        _path = path;
        _stop = stop;
        _ended = ended;
    }

    /// <summary>Starts to record, and returns once the first frame is written.</summary>
    [SlopwatchSuppress("SW003", "As upstream: a recording nobody wants any more is left to end")]
    public static Recording Start(string path, Screen screen, Touches? touches, Call call)
    {
        var trimmed = Path.TrimEndingDirectorySeparator(path);
        if (
            !Path.IsPathFullyQualified(path)
            || Path.GetDirectoryName(trimmed) is not { } parent
            || !Directory.Exists(parent)
        )
        {
            throw new DriverFailureException(
                DriverFailure.InvalidArgument($"{path} is not an absolute path in a directory that exists")
            );
        }

        if (Directory.Exists(path))
        {
            throw new DriverFailureException(DriverFailure.InvalidArgument($"{path} is a directory"));
        }

        ObjC.Load(AvFoundation);
        var (stop, stopped) = Mpsc.Channel<bool>(1);
        var (begun, first) = Mpsc.Channel<bool>(1);
        var (end, ended) = Mpsc.Channel<VideoEnd>(1);
        var recording = new Recording(path, stop, ended);
        var target = path;
        Worker.Spawn("ios-sim-video", () =>
        {
            using var begunSender = begun;
            using var endSender = end;
            VideoEnd outcome;
            try
            {
                try
                {
                    outcome = VideoEnd.Ok(
                        ObjC.AutoreleasePool(() =>
                            Record(target, screen, touches, stopped, () => _ = begunSender.TrySend(true))
                        )
                    );
                }
                catch (DriverFailureException failure)
                {
                    outcome = new VideoEnd(default, failure.Failure);
                }
            }
            catch (Exception error)
            {
                Console.Error.WriteLine($"the iOS simulator video driver panicked: {error.Message}");
                return;
            }

            try
            {
                endSender.Send(outcome);
            }
            catch (InvalidOperationException)
            {
                // Nobody wants the recording any more.
            }
        });
        try
        {
            while (true)
            {
                var answer = first.RecvTimeout(Device.Tick);
                switch (answer.Kind)
                {
                    case Mpsc.RecvKind.Received:
                        return recording;
                    case Mpsc.RecvKind.Timeout:
                        call.Check();
                        break;
                    default:
                        var endedAnswer = recording._ended.RecvTimeout(TimeSpan.FromSeconds(1));
                        if (endedAnswer.Kind == Mpsc.RecvKind.Received && endedAnswer.Value!.Failure is { } failure)
                        {
                            throw new DriverFailureException(failure);
                        }

                        throw new DriverFailureException(
                            DriverFailure.Engine("the recording ended before its first frame")
                        );
                }
            }
        }
        catch
        {
            recording.Dispose();
            throw;
        }
    }

    /// <summary>Stops the recording that runs. A failure that is <c>delivered</c> ended it too.</summary>
    public static VideoStopResult End(ref Recording? running, Call call)
    {
        var video = running ?? throw new DriverFailureException(DriverFailure.InvalidArgument("no recording runs"));
        try
        {
            var stopped = video.Stop(call);
            running = null;
            return stopped;
        }
        catch (DriverFailureException failure)
            when (failure.Failure.Code is DriverErrorCode.Timeout or DriverErrorCode.Cancelled)
        {
            throw;
        }
        catch (DriverFailureException failure)
        {
            // Its file can take longer than the call, and then the next one goes on waiting for it.
            running = null;
            throw new DriverFailureException(failure.Failure.AsDelivered());
        }
    }

    /// <summary>
    /// Ends the recording, and returns once its file is complete. After a call that ended first, another can wait for the same.
    /// </summary>
    private VideoStopResult Stop(Call call)
    {
        _stop?.Dispose();
        _stop = null;
        while (true)
        {
            var answer = _ended.RecvTimeout(Device.Tick);
            switch (answer.Kind)
            {
                case Mpsc.RecvKind.Received:
                    var result = answer.Value!;
                    if (result.Failure is { } failure)
                    {
                        throw new DriverFailureException(failure);
                    }

                    return new VideoStopResult { Path = _path, DurationMs = result.Length.TotalMilliseconds };
                case Mpsc.RecvKind.Timeout:
                    call.Check();
                    break;
                default:
                    throw new DriverFailureException(DriverFailure.Engine("the recording was lost"));
            }
        }
    }

    public void Dispose()
    {
        _stop?.Dispose();
        _stop = null;
        // The index of the file is written last, and without it nothing plays. Nothing is waited for once the end was taken.
        _ = _ended.RecvTimeout(TimeSpan.FromSeconds(2));
    }

    private static TimeSpan Record(
        string path,
        Screen screen,
        Touches? touches,
        Mpsc.Receiver<bool> stopped,
        Action first
    )
    {
        var writer = Writer.Open(path, screen.Size(), screen.InterfaceOrientation());
        var started = Call.Now;
        Action? begin = first;
        (ulong Frames, Point? At)? last = null;
        DriverFailure? outcomeFailure = null;
        while (true)
        {
            var taken = Call.Now;
            var now = (screen.Frames, Finger(touches));
            if (last != now)
            {
                var mark = now.Item2 is { } at ? (at, touches?.Scale ?? 1.0) : ((Point, double)?)null;
                try
                {
                    if (ObjC.AutoreleasePool(() => writer.Add(screen, mark, Call.Now - started)))
                    {
                        last = now;
                        if (begin is not null)
                        {
                            begin();
                            begin = null;
                        }
                    }
                }
                catch (DriverFailureException failure)
                {
                    outcomeFailure = failure.Failure;
                    break;
                }
            }

            // The encoder is behind: the next round tries again.
            var pause = s_frame - (Call.Now - taken);
            var signal = stopped.RecvTimeout(pause > TimeSpan.Zero ? pause : TimeSpan.Zero);
            if (signal.Kind != Mpsc.RecvKind.Timeout)
            {
                break;
            }
        }

        var length = Call.Now - started;
        // A simulator that shut down ends its recording, whose file still holds all that came before.
        DriverFailure? finishedFailure = null;
        try
        {
            writer.Finish(length);
        }
        catch (DriverFailureException failure)
        {
            finishedFailure = failure.Failure;
        }

        if (last is null)
        {
            throw new DriverFailureException(
                outcomeFailure ?? finishedFailure ?? DriverFailure.Engine("the recording has no frames")
            );
        }

        if (finishedFailure is not null)
        {
            throw new DriverFailureException(finishedFailure);
        }

        return length;
    }

    private static Point? Finger(Touches? touches)
    {
        if (touches is null)
        {
            return null;
        }

        lock (touches.Finger)
        {
            if (touches.Finger.Value is not { } mark)
            {
                return null;
            }

            return mark.Lifted is { } lifted && Call.Now - lifted >= s_linger ? null : mark.At;
        }
    }

    private sealed class Writer
    {
        private readonly Id _writer;
        private readonly Id _input;
        private readonly Id _adaptor;
        private TimeSpan _last;

        private Writer(Id writer, Id input, Id adaptor)
        {
            _writer = writer;
            _input = input;
            _adaptor = adaptor;
        }

        [SlopwatchSuppress("SW003", "As upstream: a file that is gone already needs no removal")]
        public static Writer Open(string path, (int Width, int Height) size, Orientation orientation)
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
            {
                // Nothing to replace.
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                throw new DriverFailureException(
                    DriverFailure.InvalidArgument($"{path} cannot be replaced: {error.Message}")
                );
            }

            // H.264 has no odd sizes.
            var width = size.Width & ~1;
            var height = size.Height & ~1;
            return ObjC.Guard("starting a recording", () =>
            {
                var url = ObjC.FileUrl(path);
                var (reply, error) = ObjC.SendError(
                    ObjC.Class("AVAssetWriter"),
                    "assetWriterWithURL:fileType:error:",
                    url,
                    ObjC.Ns("public.mpeg-4")
                );
                var writer = ObjC.SomeOr(reply.Id, "opening the video file", error);
                var wide = ObjC.Number(width);
                var high = ObjC.Number(height);
                var settings = ObjC.Dict(
                    ("AVVideoCodecKey", ObjC.Ns("avc1")),
                    ("AVVideoWidthKey", wide),
                    ("AVVideoHeightKey", high)
                );
                var input = ObjC.Send(
                    ObjC.Class("AVAssetWriterInput"),
                    "assetWriterInputWithMediaType:outputSettings:",
                    ObjC.Ns("vide"),
                    settings
                ).Id!;
                ObjC.Send(input, "setExpectsMediaDataInRealTime:", true);
                SetTransform(input, orientation, width, height);
                var format = ObjC.Number(unchecked((int)0x42475241));
                var pixels = ObjC.Dict(
                    ("PixelFormatType", format),
                    ("Width", wide),
                    ("Height", high),
                    ("IOSurfaceProperties", ObjC.Dict())
                );
                var adaptor = ObjC.Send(
                    ObjC.Class("AVAssetWriterInputPixelBufferAdaptor"),
                    "assetWriterInputPixelBufferAdaptorWithAssetWriterInput:sourcePixelBufferAttributes:",
                    input,
                    pixels
                ).Id!;
                ObjC.Send(writer, "addInput:", input);
                if (!ObjC.Send(writer, "startWriting").Bool)
                {
                    throw Why(writer, "starting the recording");
                }

                var start = Time.At(TimeSpan.Zero);
                ObjCShim.AvStartSession(writer.Handle, start.Value, start.Scale, start.Flags, start.Epoch);
                return new Writer(writer, input, adaptor);
            });
        }

        /// <summary>Adds what the screen shows. Answers false when the encoder has no room for it yet.</summary>
        public bool Add(Screen screen, (Point At, double Scale)? mark, TimeSpan at) =>
            ObjC.Guard("recording a frame", () =>
            {
                var ready = ObjC.Send(_input, "isReadyForMoreMediaData").Bool;
                var pool = ObjC.Send(_adaptor, "pixelBufferPool").Object;
                if (pool == 0)
                {
                    throw Why(_writer, "the encoder");
                }

                if (!ready || CVPixelBufferPoolCreatePixelBuffer(0, pool, out var buffer) != 0)
                {
                    return false;
                }

                try
                {
                    Fill(buffer, screen, mark);
                    var time = Time.At(at);
                    var added = ObjCShim.AvAppendPixelBuffer(
                        _adaptor.Handle,
                        buffer,
                        time.Value,
                        time.Scale,
                        time.Flags,
                        time.Epoch
                    );
                    if (!added)
                    {
                        throw Why(_writer, "recording a frame");
                    }

                    _last = at;
                    return true;
                }
                finally
                {
                    CVPixelBufferRelease(buffer);
                }
            });

        public void Finish(TimeSpan length)
        {
            var finished = new ManualResetEventSlim();
            using var onEnd = new Block(finished.Set);
            ObjC.Guard("finishing the recording", () =>
            {
                ObjC.Send(_input, "markAsFinished");
                var end = Time.At(length > _last ? length : _last);
                ObjCShim.AvEndSession(_writer.Handle, end.Value, end.Scale, end.Flags, end.Epoch);
                ObjC.Send(_writer, "finishWritingWithCompletionHandler:", onEnd.Handle);
            });
            if (!finished.Wait(TimeSpan.FromSeconds(20)))
            {
                throw new DriverFailureException(DriverFailure.Engine("the video file was not finished in time"));
            }

            const long Completed = 2;
            var status = ObjC.Guard("finishing the recording", () => ObjC.Send(_writer, "status").Long);
            if (status != Completed)
            {
                throw Why(_writer, "finishing the recording");
            }
        }

        private static void SetTransform(Id input, Orientation orientation, double width, double height) =>
            ObjCShim.AvSetTransform(input.Handle, Transform.Turning(orientation, width, height).Values);

        private static void Fill(nint buffer, Screen screen, (Point At, double Scale)? mark)
        {
            if (CVPixelBufferLockBaseAddress(buffer, 0) != 0)
            {
                throw new DriverFailureException(DriverFailure.Engine("a video frame could not be written"));
            }

            try
            {
                var baseAddress = CVPixelBufferGetBaseAddress(buffer);
                var stride = (long)CVPixelBufferGetBytesPerRow(buffer);
                // The buffer's own height: the screen may have changed its size since the recording started.
                var height = (long)CVPixelBufferGetHeight(buffer);
                screen.CopyTo(baseAddress, stride, height);
                if (mark is { } finger)
                {
                    DrawMark(
                        baseAddress,
                        stride,
                        height,
                        new Point(finger.At.X * finger.Scale, finger.At.Y * finger.Scale),
                        MarkRadius * finger.Scale
                    );
                }
            }
            finally
            {
                _ = CVPixelBufferUnlockBaseAddress(buffer, 0);
            }
        }

        private static DriverFailureException Why(Id writer, string what)
        {
            var error = ObjC.Guarded(() => ObjC.Send(writer, "error").Id);
            return ObjC.Failure(what, error);
        }
    }

    /// <summary>The transform that turns the upright screen the way the user sees it, as <see cref="Frame.Turned"/> does with its pixels.</summary>
    internal readonly record struct Transform(double A, double B, double C, double D, double Tx, double Ty)
    {
        internal double[] Values => [A, B, C, D, Tx, Ty];

        public static Transform Turning(Orientation to, double width, double height) =>
            to switch
            {
                Orientation.Portrait => new(1.0, 0.0, 0.0, 1.0, 0.0, 0.0),
                Orientation.PortraitUpsideDown => new(-1.0, 0.0, 0.0, -1.0, width, height),
                Orientation.LandscapeLeft => new(0.0, -1.0, 1.0, 0.0, 0.0, width),
                Orientation.LandscapeRight => new(0.0, 1.0, -1.0, 0.0, height, 0.0),
                _ => new(1.0, 0.0, 0.0, 1.0, 0.0, 0.0),
            };
    }

    /// <summary><c>CMTime</c>, as the source time of a frame.</summary>
    private readonly record struct Time(long Value, int Scale, uint Flags, long Epoch)
    {
        public static Time At(TimeSpan after)
        {
            const uint Valid = 1;
            return new Time(after.Ticks / 10, 1_000_000, Valid, 0);
        }
    }

    /// <summary>A half transparent disc with a light rim, which shows on any background.</summary>
    internal static void DrawMark(nint pixels, long stride, long height, Point at, double radius)
    {
        var xLimit = stride / 4;
        var yStart = (int)Math.Max(at.Y - radius, 0.0);
        var yEnd = (int)Math.Min(Math.Ceiling(Math.Max(at.Y + radius, 0.0)), height);
        var xStart = (int)Math.Max(at.X - radius, 0.0);
        var xEnd = (int)Math.Min(Math.Ceiling(Math.Max(at.X + radius, 0.0)), xLimit);
        for (var y = yStart; y < yEnd; y++)
        {
            for (var x = xStart; x < xEnd; x++)
            {
                var away = double.Hypot((x + 0.5) - at.X, (y + 0.5) - at.Y);
                if (away <= radius)
                {
                    var shade = away > radius * 0.85 ? 255 : 90;
                    var offset = (y * stride) + (x * 4);
                    for (var channel = 0; channel < 3; channel++)
                    {
                        var current = Marshal.ReadByte(pixels, (int)(offset + channel));
                        Marshal.WriteByte(pixels, (int)(offset + channel), (byte)((current + shade) / 2));
                    }
                }
            }
        }
    }

#pragma warning disable SYSLIB1054 // A plain import: LibraryImport would need unsafe blocks in the whole project.
    [DllImport("/System/Library/Frameworks/CoreVideo.framework/CoreVideo")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int CVPixelBufferPoolCreatePixelBuffer(nint allocator, nint pool, out nint buffer);

    [DllImport("/System/Library/Frameworks/CoreVideo.framework/CoreVideo")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern nuint CVPixelBufferGetHeight(nint buffer);

    [DllImport("/System/Library/Frameworks/CoreVideo.framework/CoreVideo")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int CVPixelBufferLockBaseAddress(nint buffer, ulong flags);

    [DllImport("/System/Library/Frameworks/CoreVideo.framework/CoreVideo")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int CVPixelBufferUnlockBaseAddress(nint buffer, ulong flags);

    [DllImport("/System/Library/Frameworks/CoreVideo.framework/CoreVideo")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern nint CVPixelBufferGetBaseAddress(nint buffer);

    [DllImport("/System/Library/Frameworks/CoreVideo.framework/CoreVideo")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern nuint CVPixelBufferGetBytesPerRow(nint buffer);

    [DllImport("/System/Library/Frameworks/CoreVideo.framework/CoreVideo")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern void CVPixelBufferRelease(nint buffer);
#pragma warning restore SYSLIB1054
}
