// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Buffers.Binary;
using System.Globalization;

namespace E2E.MobileExperimental.Core.Android;

// Screen recordings, made by the device's own `screenrecord`. Upstream's `android/video.rs`.

/// <summary>The setting <c>show_touches</c> as it was before a recording changed it, until it is back.</summary>
internal sealed class Touches
{
    private string? _before;

    public void Show(Device device, Call call)
    {
        // One that is still to be put back is the user's; what the device has now is not.
        _before ??= device.Ask(["settings", "get", "system", "show_touches"], call);
        device.Cmd(["settings", "put", "system", "show_touches", "1"], call);
    }

    /// <summary>Puts the setting back, and keeps what it was when that fails, for the next time.</summary>
    [SlopwatchSuppress("SW003", "As upstream: the setting is kept to be restored the next time")]
    public void Restore(Device device, Call call)
    {
        if (_before is null)
        {
            return;
        }

        try
        {
            if (_before == "null")
            {
                device.Cmd(["settings", "delete", "system", "show_touches"], call);
            }
            else
            {
                device.Cmd(["settings", "put", "system", "show_touches", _before], call);
            }

            _before = null;
        }
        catch (DriverFailureException)
        {
            // Kept for the next time.
        }
    }
}

/// <summary>
/// A recording in progress. Ending it is done in steps that can each be asked for again, so a call that runs out of time
/// loses nothing.
/// </summary>
internal sealed class Recording : IDisposable
{
    private readonly Device _device;
    private readonly Shell _recorder;
    private readonly uint _pid;

    /// <summary>Whether the recorder stops after three minutes, whatever it is told.</summary>
    private readonly bool _limited;

    private readonly string _remote;
    private readonly string _path;
    private bool _signalled;

    private Recording(Device device, Shell recorder, uint pid, bool limited, string path)
    {
        _device = device;
        _recorder = recorder;
        _pid = pid;
        _limited = limited;
        _remote = string.Create(CultureInfo.InvariantCulture, $"{Video.Remote}{pid}.mp4");
        _path = path;
    }

    /// <summary>Whoever holds <paramref name="touches"/> restores it, whether the start works or not.</summary>
    public static Recording Start(Device device, VideoStartParams @params, Touches touches, Call call)
    {
        var path = @params.Path;
        if (
            !Path.IsPathFullyQualified(path)
            || Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(path)) is not { } parent
            || !Directory.Exists(parent)
        )
        {
            throw new DriverFailureException(
                DriverFailure.InvalidArgument(
                    $"{call.Label}: {path} is not an absolute path in a directory that exists"
                )
            );
        }

        if (@params.ShowTouches)
        {
            touches.Show(device, call);
        }

        // What a crash left behind goes once it is a day old, when no one can still want it.
        var command =
            $"limit=180; screenrecord --help 2>&1 | grep -q 'remove the time limit' && limit=0; find {Video.Remote}*.mp4 -mtime +0 -exec rm -f {{}} \\; 2>/dev/null; rm -f {Video.Remote}$$.mp4; echo {Video.Pid}$$:$limit; exec screenrecord --time-limit $limit {Video.Remote}$$.mp4 2>&1";
        var recorder = device.Start(command, call);
        Recording recording;
        try
        {
            var line = recorder.LineAfter(Video.Pid, call);
            var parts = line.Split(':', 2);
            if (!uint.TryParse(parts[0], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var pid))
            {
                throw new DriverFailureException(
                    DriverFailure.Engine($"{call.Label}: the recorder has no process id: {line}")
                );
            }

            recording = new Recording(device, recorder, pid, (parts.Length > 1 ? parts[1] : "") != "0", path);
        }
        catch
        {
            recorder.Dispose();
            throw;
        }

        var started = false;
        try
        {
            recording.WaitForFrames(call);
            started = true;
            return recording;
        }
        catch (DriverFailureException)
        {
            recording.Discard(call);
            throw;
        }
        finally
        {
            if (!started)
            {
                recording.Dispose();
            }
        }
    }

    private void WaitForFrames(Call call)
    {
        var started = Call.Now;
        using var files = _device.Sync(call);
        // The file has a header once the encoder has a frame.
        while (files.Size(_remote, call) is null or 0)
        {
            if (_recorder.HasEnded())
            {
                var output = _recorder.WaitEnd(call).Text();
                while (output.StartsWith(Video.Pid, StringComparison.Ordinal))
                {
                    output = output[Video.Pid.Length..];
                }

                var at = 0;
                while (at < output.Length && (char.IsAsciiDigit(output[at]) || output[at] == ':'))
                {
                    at++;
                }

                throw new DriverFailureException(Adb.Said(call, "the recorder ended", output[at..].Trim()));
            }

            if (Call.Now - started >= Video.FirstFrame)
            {
                throw new DriverFailureException(DriverFailure.Engine($"{call.Label}: the recorder wrote no frame"));
            }

            call.Wait(Video.Poll);
        }
    }

    /// <summary>
    /// Lets the recorder finish its file, which it does on an interrupt alone, and brings the file here. A failure that is
    /// retryable leaves the file on the device for the next stop.
    /// </summary>
    public VideoStopResult Stop(Call call)
    {
        if (!_signalled)
        {
            if (IsOver() && _limited)
            {
                throw new DriverFailureException(
                    DriverFailure
                        .Engine(
                            $"{call.Label}: the recording ended before it was stopped, since screenrecord on this Android stops after 3 minutes"
                        )
                        .WithHint("record less than 3 minutes at a time")
                );
            }

            Interrupt(call);
            _signalled = true;
        }

        // Its stream cannot be opened again, so once that is lost another stop would find nothing new.
        try
        {
            _recorder.WaitEnd(call);
        }
        catch (DriverFailureException thrown)
            when (thrown.Failure.Code is not (DriverErrorCode.Timeout or DriverErrorCode.Cancelled))
        {
            var failure = new DriverFailure(
                thrown.Failure.Code,
                $"{thrown.Failure.Message}, so the recording may not be whole"
            );
            failure = thrown.Failure.Hint is { } hint ? failure.WithHint(hint) : failure;
            throw new DriverFailureException(thrown.Failure.Delivered ? failure.AsDelivered() : failure);
        }

        using (var files = _device.Sync(call))
        {
            files.Pull(_remote, _path, call);
        }

        double? duration;
        try
        {
            using var file = File.OpenRead(_path);
            duration = Video.DurationMs(file);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new DriverFailureException(
                DriverFailure.Engine($"{call.Label}: could not read {_path}: {error.Message}")
            );
        }

        var durationMs = duration
            ?? throw new DriverFailureException(
                DriverFailure.Engine($"{call.Label}: the recording has no index, so it does not play")
            );
        Clean(call);
        return new VideoStopResult { Path = _path, DurationMs = durationMs };
    }

    private bool IsOver() => _recorder.HasEnded() && _recorder.HasExited();

    /// <summary>The process id may be another's by now, as after a reboot, which only a lost connection tells of.</summary>
    private void Interrupt(Call call)
    {
        var command = string.Create(
            CultureInfo.InvariantCulture,
            $"grep -q {_remote} /proc/{_pid}/cmdline 2>/dev/null && kill -INT {_pid} 2>/dev/null"
        );
        if (!IsOver())
        {
            _device.Shell(command, call);
        }
    }

    /// <summary>Ends the recording and drops what it recorded.</summary>
    [SlopwatchSuppress("SW003", "As upstream: a discarded recording is waited for and removed all the same")]
    public void Discard(Call call)
    {
        var ending = call.Cleanup(AndroidBackend.Cleanup);
        try
        {
            Interrupt(ending);
        }
        catch (DriverFailureException)
        {
            // It is waited for all the same.
        }

        try
        {
            _recorder.WaitEnd(ending);
        }
        catch (DriverFailureException)
        {
            // Its file is removed all the same.
        }

        Clean(call);
    }

    [SlopwatchSuppress("SW003", "As upstream: a later recording removes a file that stayed behind")]
    private void Clean(Call call)
    {
        try
        {
            _device.Shell($"rm -f {_remote}", call.Cleanup(AndroidBackend.Cleanup));
        }
        catch (DriverFailureException)
        {
            // A later recording removes what is a day old.
        }
    }

    public void Dispose() => _recorder.Dispose();
}

/// <summary>The free functions and constants of upstream's <c>android/video.rs</c>.</summary>
internal static class Video
{
    public const string Pid = "e2e-pid=";

    /// <summary>Followed by the recorder's process id: two machines may record one device, and neither may touch the other's file.</summary>
    public const string Remote = "/data/local/tmp/e2e-video-";

    public static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(20);

    /// <summary>The encoder starts in well under a second, and a busy emulator takes a few.</summary>
    public static readonly TimeSpan FirstFrame = TimeSpan.FromSeconds(10);

    /// <summary>The largest index an hour of video has, and far more than any test records.</summary>
    private const long MostIndex = 64 << 20;

    /// <summary>How long an MP4 plays, from the index at its end. Null when it has none, as a recording that was cut off.</summary>
    public static double? DurationMs(Stream file)
    {
        var end = file.Seek(0, SeekOrigin.End);
        long at = 0;
        var header = new byte[16];
        while (at + 8 <= end)
        {
            file.Seek(at, SeekOrigin.Begin);
            file.ReadExactly(header, 0, 8);
            ulong size = BinaryPrimitives.ReadUInt32BigEndian(header);
            ulong head = 8;
            if (size == 1 && at + 16 <= end)
            {
                file.ReadExactly(header, 8, 8);
                size = BinaryPrimitives.ReadUInt64BigEndian(header.AsSpan(8));
                head = 16;
            }
            else if (size == 0)
            {
                size = (ulong)(end - at);
            }

            if (size < head || size > (ulong)(end - at))
            {
                return null;
            }

            if (header.AsSpan(4, 4).SequenceEqual("moov"u8))
            {
                var index = new byte[Math.Min((long)(size - head), MostIndex)];
                file.ReadExactly(index);
                return MovieDuration(index);
            }

            at += (long)size;
        }

        return null;
    }

    /// <summary>Reads the <c>mvhd</c> box, whose times are twice as wide in its version 1.</summary>
    private static double? MovieDuration(ReadOnlySpan<byte> index)
    {
        var found = index.IndexOf("mvhd"u8);
        if (found < 0)
        {
            return null;
        }

        var header = index[(found + 4)..];
        if (header.IsEmpty)
        {
            return null;
        }

        uint scale;
        ulong duration;
        if (header[0] == 0)
        {
            if (header.Length < 20)
            {
                return null;
            }

            scale = BinaryPrimitives.ReadUInt32BigEndian(header[12..]);
            duration = BinaryPrimitives.ReadUInt32BigEndian(header[16..]);
        }
        else
        {
            if (header.Length < 32)
            {
                return null;
            }

            scale = BinaryPrimitives.ReadUInt32BigEndian(header[20..]);
            duration = BinaryPrimitives.ReadUInt64BigEndian(header[24..]);
        }

        return scale > 0 ? duration * 1000.0 / scale : null;
    }
}
