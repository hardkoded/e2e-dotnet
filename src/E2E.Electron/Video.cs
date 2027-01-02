// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using E2E.Engine;
using CdpSession = E2E.Engine.Cdp.Session;

namespace E2E.Electron;

/// <summary>
/// A recording of the app: the DevTools screencast of whichever window is shown, its JPEG frames encoded to one VP9 webm by ffmpeg. The file
/// outlives a window: switching windows, or relaunching the app, moves the screencast to the window shown next, and the gap holds the last
/// frame. Port of upstream's <c>Recorder</c> in <c>video.ts</c>.
/// </summary>
internal sealed class Recorder
{
    /// <summary>Frames a second of the encoded video. Upstream's <c>FPS</c>.</summary>
    internal const int Fps = 25;

    private const int JpegQuality = 90;

    /// <summary>How long the last frame holds past the end: a viewer needs a moment on the final screen. Upstream's <c>FRAME_GRACE_MS</c>.</summary>
    internal static readonly TimeSpan FrameGrace = TimeSpan.FromSeconds(1);

    /// <summary>How long ffmpeg gets to take the queued frames and write the file before it is killed. Upstream's <c>CLOSE_TIMEOUT_MS</c>.</summary>
    internal static readonly TimeSpan CloseTimeout = TimeSpan.FromSeconds(10);

    /// <summary>How long a window gets to hand over its last screen when the recording stops. Upstream's <c>LAST_SCREEN_MS</c>.</summary>
    private static readonly TimeSpan LastScreen = TimeSpan.FromSeconds(2);

    /// <summary>How long the end of a recording waits for a window switch, which a window that does not answer can hold up. Upstream's <c>SWITCH_WAIT_MS</c>.</summary>
    private static readonly TimeSpan SwitchWait = TimeSpan.FromSeconds(2);

    /// <summary>How long a window gets to answer the end of its screencast: a busy main process answers no DevTools call. Upstream's <c>STOP_SCREENCAST_MS</c>.</summary>
    private static readonly TimeSpan StopScreencast = TimeSpan.FromSeconds(2);

    /// <summary>How long a window gets to say its size before the recording keeps the part it has. Upstream's <c>VIEWPORT_MS</c>.</summary>
    private static readonly TimeSpan Viewport = TimeSpan.FromSeconds(2);

    /// <summary>How much wider or taller than the video a window is before it starts a new part. Upstream's <c>SPLIT_GROWTH</c>.</summary>
    private const double SplitGrowth = 1.25;

    private readonly string _ffmpeg;
    private readonly string _directory;
    private readonly string _relative;
    private readonly TimeProvider _clock;
    private readonly object _gate = new();

    // Source switches run one at a time, in the order the windows were shown.
    private Task _switching = Task.CompletedTask;
    private Part? _part;
    private readonly List<(FrameEncoder Encoder, Task<VideoFile?> Done)> _finished = [];
    private Source? _source;
    private volatile bool _stopped;

    /// <summary>Records into <paramref name="relative"/>, a file under the attempt's artifacts.</summary>
    /// <param name="ffmpeg">The ffmpeg executable.</param>
    /// <param name="artifactsDir">The attempt's artifacts directory.</param>
    /// <param name="relative">The video's path under it.</param>
    /// <param name="clock">.NET-only: the clock the encoder's timeline and idle ticker run on, which a test moves where upstream fakes vitest's timers.</param>
    public Recorder(string ffmpeg, string artifactsDir, string relative, TimeProvider? clock = null)
    {
        _ffmpeg = ffmpeg;
        _directory = artifactsDir;
        _relative = relative;
        _clock = clock ?? TimeProvider.System;
    }

    /// <summary>Records <paramref name="page"/> from now on, or nothing when the app shows no window. Upstream's <c>follow</c>.</summary>
    public void Follow(PageTarget? page)
    {
        lock (_gate)
        {
            _switching = SwitchAfterAsync(_switching, page);
        }
    }

    /// <summary>
    /// Ends the recording and returns its files, one a part, or nothing when no window was ever shown. Upstream's <c>stop</c>.
    /// </summary>
    public Task<IReadOnlyList<VideoFile>> StopAsync() =>
        WithinCloseTimeAsync<IReadOnlyList<VideoFile>>(async () =>
        {
            await SettleSwitchingAsync().ConfigureAwait(false);
            var source = _source;
            try
            {
                await SnapAsync().ConfigureAwait(false);
                if (source is not null)
                {
                    await source.StopAsync().ConfigureAwait(false);
                }
            }
            finally
            {
                _source = null;
                lock (_gate)
                {
                    var part = _part;
                    _part = null;
                    if (part is not null)
                    {
                        Retire(part);
                    }
                }
            }

            var finished = FinishedParts();
            // Every part gets to end; the first that failed is then reported.
            Task all = Task.WhenAll(finished);
            await all.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            foreach (var done in finished)
            {
                await done.ConfigureAwait(false);
            }

            return [.. finished.Select(done => done.Result).OfType<VideoFile>()];
        });

    /// <summary>
    /// Adds the shown window as it stands to the video. A screencast sends a frame only when the window repaints, so a still window is
    /// captured here: once the app has launched, and when the recording ends. Upstream's <c>snap</c>.
    /// </summary>
    public async Task SnapAsync()
    {
        var (source, part) = (_source, _part);
        if (source is null || part is null || source.Page.IsClosed())
        {
            return;
        }

        var generation = source.Page.Generation;
        var screen = await Budgets
            .AnswerWithinAsync(
                source.Page.Session.SendAsync("Page.captureScreenshot", new { format = "jpeg", quality = JpegQuality }),
                LastScreen
            )
            .ConfigureAwait(false);
        if (screen.ValueKind == JsonValueKind.Undefined || source.Page.Generation != generation)
        {
            return;
        }

        await part
            .Encoder.FrameAsync(Convert.FromBase64String(screen.GetProperty("data").GetString()!))
            .ConfigureAwait(false);
    }

    /// <summary>Ends a recording nobody collects: the file it wrote is removed. Upstream's <c>abandon</c>.</summary>
    public Task AbandonAsync() =>
        WithinCloseTimeAsync(async () =>
        {
            await SettleSwitchingAsync().ConfigureAwait(false);
            var source = _source;
            if (source is not null)
            {
                await source.StopAsync().ConfigureAwait(false);
            }

            _source = null;
            if (_part is { } part)
            {
                await part.Encoder.AbortAsync().ConfigureAwait(false);
            }

            Task ended = Task.WhenAll(FinishedParts());
            await ended.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

            return true;
        });

    private async Task SwitchAfterAsync(Task before, PageTarget? page)
    {
        await before.ConfigureAwait(false);
        try
        {
            await SwitchToAsync(page).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Upstream's follow swallows a failed switch: the next window shown is recorded.
        catch (Exception cause) when (cause is not OperationCanceledException)
#pragma warning restore CA1031
        {
            Debug.WriteLine($"a window switch of the recording failed: {cause.Message}");
        }
    }

    private async Task SwitchToAsync(PageTarget? page)
    {
        if (_stopped || ReferenceEquals(_source?.Page, page))
        {
            return;
        }

        if (_source is not null)
        {
            await _source.StopAsync().ConfigureAwait(false);
        }

        // The recording ended while the window before was stopped: the window shown next gets no screencast.
        if (_stopped)
        {
            return;
        }

        _source = null;
        if (page is null || page.IsClosed())
        {
            return;
        }

        var session = page.Session;
        var measuring = session.SendAsync(
            "Runtime.evaluate",
            new { expression = "[innerWidth, innerHeight]", returnByValue = true }
        );
        var read = _part is null
            ? await measuring.ConfigureAwait(false)
            : await Budgets.AnswerWithinAsync(measuring, Viewport).ConfigureAwait(false);
        Part? part;
        lock (_gate)
        {
            // The recording ended while the window was asked: it gets no encoder.
            if (_stopped)
            {
                return;
            }

            // A window that never said its size records into the part there is.
            part =
                read.ValueKind == JsonValueKind.Object
                && read.GetProperty("result").TryGetProperty("value", out var size)
                && size.ValueKind == JsonValueKind.Array
                    ? Fit(new FrameSize(Even(size[0].GetDouble()), Even(size[1].GetDouble())))
                    : _part;
        }

        if (part is null)
        {
            return;
        }

        var encoder = part.Encoder;
        var off = session.On("Page.screencastFrame", frame =>
        {
            // Acknowledged once the encoder took it, so the window sends no faster than ffmpeg encodes.
            var taken = encoder.FrameAsync(Convert.FromBase64String(frame.GetProperty("data").GetString()!));
            _ = AcknowledgeAsync(session, taken, frame.GetProperty("sessionId").GetInt32());
        });
        page.SetRecording(true);
        var source = new Source(page, async () =>
        {
            off.Dispose();
            var stopped = session.SendAsync("Page.stopScreencast");
            page.SetRecording(false);
            await Budgets.AnswerWithinAsync(stopped, StopScreencast).ConfigureAwait(false);
        });
        _source = source;
        try
        {
            await session
                .SendAsync(
                    "Page.startScreencast",
                    new
                    {
                        format = "jpeg",
                        quality = JpegQuality,
                        maxWidth = encoder.Size.Width,
                        maxHeight = encoder.Size.Height,
                    }
                )
                .ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Upstream's catch takes any failure: a window that closed as it was shown.
        catch (Exception cause) when (cause is not OperationCanceledException)
#pragma warning restore CA1031
        {
            // A window that closed as it was shown: the next one shown is recorded.
            Debug.WriteLine($"the screencast did not start: {cause.Message}");
            off.Dispose();
            page.SetRecording(false);
            _source = null;
            return;
        }

        // The recording ended while the screencast started: it sends no frame to an encoder that closed.
        if (_stopped && !ReferenceEquals(_source, source))
        {
            await source.StopAsync().ConfigureAwait(false);
            return;
        }

        // A window shown again repaints nothing: the video would hold the window before it.
        await SnapAsync().ConfigureAwait(false);
    }

    // Even sides: the encoder's pixel format halves them.
    private static int Even(double side) => Math.Max(2, (int)Math.Floor(side / 2) * 2);

    /// <summary>
    /// The part a window of <paramref name="size"/> records into: the current one, or a new one large enough for both once the
    /// window is much wider or taller than it. Called with <c>_gate</c> held. Upstream's <c>fit</c>.
    /// </summary>
    private Part Fit(FrameSize size)
    {
        var current = _part;
        if (
            current is not null
            && size.Width <= current.Encoder.Size.Width * SplitGrowth
            && size.Height <= current.Encoder.Size.Height * SplitGrowth
        )
        {
            return current;
        }

        if (current is not null)
        {
            Retire(current);
            _part = null;
        }

        var count = _finished.Count;
        var relative =
            count == 0
                ? _relative
                : Path.ChangeExtension(_relative, null)
                    + $"-part{(count + 1).ToString(CultureInfo.InvariantCulture)}.webm";
        var file = Path.Combine(_directory, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var larger = new FrameSize(
            Math.Max(size.Width, current?.Encoder.Size.Width ?? 0),
            Math.Max(size.Height, current?.Encoder.Size.Height ?? 0)
        );
        var startedAt = DateTimeOffset.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
        return _part = new Part(new FrameEncoder(_ffmpeg, larger, file, _clock), file, relative, startedAt);
    }

    /// <summary>Closes a part in the background, keeping its outcome for the end of the recording. Upstream's <c>retire</c>.</summary>
    private void Retire(Part part)
    {
        var done = FinishAsync(part);
        _ = done.ContinueWith(
            static task => _ = task.Exception,
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted,
            TaskScheduler.Default
        );
        _finished.Add((part.Encoder, done));
    }

    private Task<VideoFile?>[] FinishedParts()
    {
        lock (_gate)
        {
            return [.. _finished.Select(finished => finished.Done)];
        }
    }

    /// <summary>Closes a part's encoder and returns its file, or nothing when it wrote none. Upstream's <c>finish</c>.</summary>
    private static async Task<VideoFile?> FinishAsync(Part part)
    {
        try
        {
            await part.Encoder.CloseAsync().ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Upstream's catch takes any failure of the encoder.
        catch (Exception cause) when (cause is not OperationCanceledException)
#pragma warning restore CA1031
        {
            // What ffmpeg wrote before it failed still plays; an empty file is no video.
            if (!(File.Exists(part.File) && new FileInfo(part.File).Length > 0))
            {
                File.Delete(part.File);
                throw new EngineException(
                    EngineErrorCodes.EngineFailure,
                    $"the video {part.Relative} could not be finalized: {cause.Message}",
                    false,
                    cause
                );
            }
        }

        return File.Exists(part.File)
            ? new VideoFile { Data = Blob.OpenAsBlob(part.File, "video/webm"), StartedAt = part.StartedAt }
            : null;
    }

    private static async Task AcknowledgeAsync(CdpSession session, Task taken, int sessionId)
    {
#pragma warning disable CA1031 // Upstream's `.catch(() => undefined)`: a frame that cannot be acknowledged is dropped.
        try
        {
            await taken.ConfigureAwait(false);
            await session.SendAsync("Page.screencastFrameAck", new { sessionId }).ConfigureAwait(false);
        }
        catch (Exception cause) when (cause is not OperationCanceledException)
        {
            Debug.WriteLine($"a screencast frame was not acknowledged: {cause.Message}");
        }
#pragma warning restore CA1031
    }

    /// <summary>
    /// Waits for the window switch in progress, for at most <see cref="SwitchWait"/>: a window that does not answer the switch's DevTools
    /// calls holds it up for good. A switch that answers later backs out (<c>_stopped</c>). Upstream's <c>settleSwitching</c>.
    /// </summary>
    private async Task SettleSwitchingAsync()
    {
        Task switching;
        lock (_gate)
        {
            switching = _switching;
        }

        await Budgets.AnswerWithinAsync(Completed(switching), SwitchWait).ConfigureAwait(false);
        _stopped = true;
    }

    private static async Task<bool> Completed(Task task)
    {
        await task.ConfigureAwait(false);
        return true;
    }

    /// <summary>
    /// Runs the end of a recording with the encoder killed once it has had <see cref="CloseTimeout"/>: an ffmpeg that stops reading holds a
    /// frame's write, and the window switch and the last snapshot that wait on it, before its own close would start a timer. Upstream's
    /// <c>withinCloseTime</c>.
    /// </summary>
    private async Task<T> WithinCloseTimeAsync<T>(Func<Task<T>> end)
    {
        using var stuck = new Timer(
            _ =>
            {
                lock (_gate)
                {
                    _part?.Encoder.Kill();
                    foreach (var (encoder, _) in _finished)
                    {
                        encoder.Kill();
                    }
                }
            },
            null,
            CloseTimeout,
            Timeout.InfiniteTimeSpan
        );
        return await end().ConfigureAwait(false);
    }

    /// <summary>One video file of the recording and its encoder. Upstream's <c>Part</c>.</summary>
    private sealed record Part(FrameEncoder Encoder, string File, string Relative, string StartedAt);

    /// <summary>The window being recorded, and how to stop its screencast. Upstream's <c>Source</c>.</summary>
    private sealed record Source(PageTarget Page, Func<Task> StopAsync);
}

/// <summary>A frame's size in pixels. Upstream's <c>Size</c> in <c>video.ts</c>.</summary>
internal readonly record struct FrameSize(int Width, int Height);

/// <summary>
/// Encodes screencast frames to a constant-rate VP9 webm with ffmpeg. The output is a timeline of <see cref="Recorder.Fps"/> ticks from the
/// encoder's start: a frame takes the tick it arrives in, a tick a frame already took leaves the newer one for the next, and a tick with no
/// new frame repeats the last. A frame of another size (a second window, a dense display) is scaled down to fit and padded. Writes are
/// serialized through ffmpeg's input pipe. Upstream's <c>FrameEncoder</c>.
/// </summary>
internal sealed class FrameEncoder
{
    /// <summary>How much of ffmpeg's error output a failed encode reports. Upstream's <c>STDERR_TAIL</c>.</summary>
    private const int StderrTail = 2000;

    /// <summary>How often a still window's last frame is repeated while the recording runs. Upstream's <c>1_000</c> of the ticker.</summary>
    private static readonly TimeSpan IdleTick = TimeSpan.FromSeconds(1);

    private readonly Process _process;
    private readonly string _output;
    private readonly TimeProvider _clock;
    private readonly long _startedAt;
    private readonly object _gate = new();
    private readonly Task _stderrRead;
    private ITimer? _ticker;
    private byte[]? _last;
    private int _written;
    private int _pending;
    private Task _writing = Task.CompletedTask;
    private string _stderr = "";
    private Exception? _failure;
    private volatile bool _killed;

    /// <summary>
    /// Starts ffmpeg writing <paramref name="output"/>. <paramref name="clock"/> is .NET-only: the clock the timeline and the idle ticker run
    /// on, which a test moves where upstream fakes vitest's timers.
    /// </summary>
    public FrameEncoder(string ffmpeg, FrameSize size, string output, TimeProvider? clock = null)
    {
        Size = size;
        _output = output;
        _clock = clock ?? TimeProvider.System;
        _startedAt = _clock.GetTimestamp();
        var info = new ProcessStartInfo(ffmpeg)
        {
            RedirectStandardInput = true,
            RedirectStandardError = true,
            RedirectStandardOutput = false,
            UseShellExecute = false,
        };
        foreach (
            var argument in new[]
            {
                "-loglevel",
                "error",
                "-f",
                "image2pipe",
                "-framerate",
                Recorder.Fps.ToString(CultureInfo.InvariantCulture),
                "-c:v",
                "mjpeg",
                "-i",
                "pipe:0",
                "-y",
                "-an",
                "-c:v",
                "libvpx-vp9",
                "-qmin",
                "0",
                "-qmax",
                "50",
                "-crf",
                "8",
                "-deadline",
                "realtime",
                "-cpu-used",
                "8",
                "-b:v",
                "1M",
                "-row-mt",
                "1",
                "-vf",
                $"scale=w='min(iw,{size.Width})':h='min(ih,{size.Height})':force_original_aspect_ratio=decrease,pad={size.Width}:{size.Height}:0:0:gray,format=yuv420p",
                output,
            }
        )
        {
            info.ArgumentList.Add(argument);
        }

        _process = new Process { StartInfo = info };
        try
        {
            _process.Start();
            _stderrRead = ReadStderrAsync();
        }
#pragma warning disable CA1031 // Upstream's 'error' handler records any failure to start.
        catch (Exception cause) when (cause is System.ComponentModel.Win32Exception or InvalidOperationException)
#pragma warning restore CA1031
        {
            _failure = cause;
            _stderrRead = Task.CompletedTask;
        }

        if (_failure is null)
        {
            // Upstream's `ticker.unref()` has no counterpart: a .NET timer does not keep the process alive.
            _ticker = _clock.CreateTimer(_ => Tick(), null, IdleTick, IdleTick);
            _ = ClearTickerWhenExitedAsync();
        }
    }

    /// <summary>The size the video is encoded at.</summary>
    public FrameSize Size { get; }

    /// <summary>Takes the next frame; completes once the encoder took every frame up to it. Upstream's <c>frame</c>.</summary>
    public Task FrameAsync(byte[] jpeg)
    {
        lock (_gate)
        {
            var due = Due(TimeSpan.Zero);
            Fill(due);
            if (_written == due)
            {
                Write(jpeg);
            }

            _last = jpeg;
            return _writing;
        }
    }

    /// <summary>
    /// Holds the last frame until now and a moment past it, then closes the input and completes once ffmpeg wrote the file. A recording that
    /// never got a frame writes none. Upstream's <c>close</c>.
    /// </summary>
    public async Task CloseAsync()
    {
        ClearTicker();
        Task writing;
        lock (_gate)
        {
            if (_last is null)
            {
                writing = null!;
            }
            else
            {
                Fill(Due(Recorder.FrameGrace));
                writing = _writing;
            }
        }

        if (writing is null)
        {
            await AbortAsync().ConfigureAwait(false);
            return;
        }

        try
        {
            await FinishAsync(writing).ConfigureAwait(false);
        }
        finally
        {
            await ReleaseAsync().ConfigureAwait(false);
        }
    }

    private async Task FinishAsync(Task writing)
    {
        // ffmpeg never started: the saved reason is the failure to report.
        if (_failure is not null && !HasStarted())
        {
            throw new InvalidOperationException($"ffmpeg failed: {_failure.Message}", _failure);
        }

        using var timer = new Timer(_ => KillProcess(), null, Recorder.CloseTimeout, Timeout.InfiniteTimeSpan);
        if (!_process.HasExited)
        {
            await Task.WhenAny(writing, _process.WaitForExitAsync()).ConfigureAwait(false);
        }

        CloseInput();
        await WaitForExitAsync().ConfigureAwait(false);
        if (_failure is not null)
        {
            throw new InvalidOperationException($"ffmpeg failed: {_failure.Message}", _failure);
        }

        var exitCode = _process.ExitCode;
        if (exitCode != 0)
        {
            var tail = _stderr.Trim();
            // .NET-only: a killed process reports only an exit code, where Node names the signal, so the encoder keeps that it killed it.
            // An ffmpeg that exited by itself as the kill was sent keeps its own code. A killed one reports the code .NET's kill
            // gives it: -1 on Windows, 128 + SIGKILL elsewhere.
            var ended =
                _killed && exitCode == (OperatingSystem.IsWindows() ? -1 : 128 + 9)
                    ? "was killed (SIGKILL)"
                    : $"exited with {exitCode.ToString(CultureInfo.InvariantCulture)}";
            throw new InvalidOperationException($"ffmpeg {ended}{(tail == "" ? "" : $": {tail}")}");
        }
    }

    /// <summary>Kills the encoder: the frames it holds are dropped, and a write waiting on it returns. Upstream's <c>kill</c>.</summary>
    public void Kill()
    {
        ClearTicker();
        KillProcess();
        // Its input closes on this side too, so a write waiting for room in it returns whatever still holds the pipe.
        CloseInput();
    }

    /// <summary>Kills the encoder and removes what it wrote. Upstream's <c>abort</c>.</summary>
    public async Task AbortAsync()
    {
        ClearTicker();
        KillProcess();
        try
        {
            await WaitForExitAsync().ConfigureAwait(false);
        }
        finally
        {
            await ReleaseAsync().ConfigureAwait(false);
        }

        File.Delete(_output);
    }

    /// <summary>The tick the timeline is at, <paramref name="ahead"/> from now. Upstream's <c>due</c>.</summary>
    private int Due(TimeSpan ahead) =>
        (int)Math.Floor((_clock.GetElapsedTime(_startedAt) + ahead).TotalSeconds * Recorder.Fps);

    /// <summary>Repeats the last frame for every tick before <paramref name="due"/> with none. Upstream's <c>fill</c>.</summary>
    private void Fill(int due)
    {
        if (_last is null)
        {
            return;
        }

        while (_written < due)
        {
            Write(_last);
        }
    }

    /// <summary>Repeats the last frame once a second while the window is still and the encoder has caught up. Upstream's ticker callback.</summary>
    private void Tick()
    {
        lock (_gate)
        {
            if (Volatile.Read(ref _pending) == 0)
            {
                Fill(Due(TimeSpan.Zero));
            }
        }
    }

    private void ClearTicker() => Interlocked.Exchange(ref _ticker, null)?.Dispose();

    /// <summary>Stops the idle ticker once ffmpeg exits, as upstream's <c>exited.then(clearInterval)</c>.</summary>
    private async Task ClearTickerWhenExitedAsync()
    {
        try
        {
            await _process.WaitForExitAsync().ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Upstream's `exited` resolves on a process error too, and clears the ticker either way.
        catch (Exception cause)
            when (cause is InvalidOperationException or ObjectDisposedException or System.ComponentModel.Win32Exception)
#pragma warning restore CA1031
        {
            Debug.WriteLine($"ffmpeg's exit could not be awaited to clear the ticker: {cause.Message}");
        }

        ClearTicker();
    }

    private void Write(byte[] jpeg)
    {
        _written++;
        Interlocked.Increment(ref _pending);
        _writing = PushAfterAsync(_writing, jpeg);
    }

    private async Task PushAfterAsync(Task before, byte[] jpeg)
    {
        try
        {
            await before.ConfigureAwait(false);
            await PushAsync(jpeg).ConfigureAwait(false);
        }
        finally
        {
            Interlocked.Decrement(ref _pending);
        }
    }

    /// <summary>Hands one frame to ffmpeg, waiting for its input to drain when full. Upstream's <c>push</c>.</summary>
    private async Task PushAsync(byte[] jpeg)
    {
        try
        {
            // Inside the handler: a write that resumes after the process was released reads a disposed process.
            if (_failure is not null || _process.HasExited)
            {
                return;
            }

            var stdin = _process.StandardInput.BaseStream;
            await stdin.WriteAsync(jpeg).ConfigureAwait(false);
            await stdin.FlushAsync().ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Upstream's stdin 'error' handler records any failure of the pipe.
        catch (Exception cause) when (cause is IOException or ObjectDisposedException or InvalidOperationException)
#pragma warning restore CA1031
        {
            // A write the kill cut short is not the failure: the kill is. .NET-only: Node's destroyed stream reports no error.
            if (!_killed)
            {
                _failure ??= cause;
            }
        }
    }

    private async Task ReadStderrAsync()
    {
        var buffer = new char[1024];
        while (true)
        {
            var read = await _process.StandardError.ReadAsync(buffer).ConfigureAwait(false);
            if (read == 0)
            {
                return;
            }

            var text = _stderr + new string(buffer, 0, read);
            _stderr = text.Length > StderrTail ? text[^StderrTail..] : text;
        }
    }

    private async Task WaitForExitAsync()
    {
        // .NET-only: a process that never started, or one released after an earlier exit (an abandon after a stop), has no process to wait for.
        if (!HasStarted())
        {
            return;
        }

        await _process.WaitForExitAsync().ConfigureAwait(false);
        await _stderrRead.ConfigureAwait(false);
    }

    /// <summary>
    /// Frees the process and its redirected streams, on success and on failure alike. The process is killed first, so the stderr reader reaches
    /// its end before it is disposed. .NET-only: upstream's streams close with the process.
    /// </summary>
    private async Task ReleaseAsync()
    {
        KillProcess();
        try
        {
            await _stderrRead.ConfigureAwait(false);
        }
#pragma warning disable CA1031 // The reader's failure is already in the encoder's report; release goes on.
        catch (Exception cause) when (cause is not OperationCanceledException)
#pragma warning restore CA1031
        {
            Debug.WriteLine($"ffmpeg's stderr could not be read to its end: {cause.Message}");
        }

        if (HasStarted())
        {
            // The process does not close a stream the encoder reached for: its input and error reader go with it.
            CloseInput();
            _process.StandardError.Dispose();
        }

        _process.Dispose();
    }

    private bool HasStarted()
    {
        try
        {
            return _process.Id != 0;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    private void CloseInput()
    {
        try
        {
            _process.StandardInput.Close();
        }
        catch (Exception cause) when (cause is IOException or ObjectDisposedException or InvalidOperationException)
        {
            Debug.WriteLine($"ffmpeg's input was already closed: {cause.Message}");
        }
    }

    private void KillProcess()
    {
        try
        {
            if (HasStarted() && !_process.HasExited)
            {
                _killed = true;
                _process.Kill(entireProcessTree: true);
            }
        }
        catch (Exception cause) when (cause is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            Debug.WriteLine($"ffmpeg was already gone: {cause.Message}");
        }
    }
}
