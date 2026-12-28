// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using E2E.Engine;

namespace E2E.MobileExperimental;

/// <summary>A device's own screen recorder. Upstream's <c>ScreenRecorder</c>.</summary>
internal interface IScreenRecorder
{
    Task Start(string file, EngineCall operation);

    Task Stop(EngineCall operation);
}

/// <summary>One recording in progress, and the videos it belongs to. Upstream's <c>Recording</c>.</summary>
internal sealed class Recording(string file, AttemptVideos videos, string startedAt)
{
    public string File { get; } = file;

    public AttemptVideos Videos { get; } = videos;

    public string StartedAt { get; set; } = startedAt;

    public bool Finished { get; set; }

    public Task? Stopping { get; set; }
}

/// <summary>The video files of one open handle. Upstream's <c>AttemptVideos</c>.</summary>
internal sealed class AttemptVideos
{
    private string? _directory;
    private bool _discarded;
    private readonly List<Recording> _recordings = [];

    public string File(string name)
    {
        _directory ??= Directory.CreateTempSubdirectory("e2e-mobile-video-").FullName;
        return Path.Combine(_directory, name);
    }

    public void Add(Recording recording)
    {
        ArgumentNullException.ThrowIfNull(recording);
        _recordings.Add(recording);
    }

    public void Finish(Recording recording)
    {
        ArgumentNullException.ThrowIfNull(recording);
        recording.Finished = true;
        RemoveIfIdle();
    }

    public async Task Discard()
    {
        await Task.WhenAll(
                _recordings.Where(recording => recording.Stopping is not null).Select(recording => recording.Stopping!)
            )
            .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        DiscardWhenIdle();
    }

    public void DiscardWhenIdle()
    {
        _discarded = true;
        RemoveIfIdle();
    }

    [SlopwatchSuppress(
        "SW003",
        "As upstream: a scratch folder that cannot be removed leaves the videos where they are"
    )]
    private void RemoveIfIdle()
    {
        if (!_discarded || _directory is null || _recordings.Any(recording => !recording.Finished))
        {
            return;
        }

        try
        {
            Directory.Delete(_directory, recursive: true);
            _directory = null;
        }
#pragma warning disable CA1031 // As upstream: a removal that fails is ignored.
        catch (Exception) { }
#pragma warning restore CA1031
    }
}

/// <summary>Upstream's <c>video.ts</c>.</summary>
internal sealed class VideoRecorder(IScreenRecorder screen)
{
    private readonly IScreenRecorder _screen = screen;
    private Recording? _recording;

    public bool Active => _recording is not null;

    public async Task Start(AttemptVideos videos, EngineCall operation)
    {
        ArgumentNullException.ThrowIfNull(videos);
        ArgumentNullException.ThrowIfNull(operation);
        if (operation.Signal.IsCancellationRequested)
        {
            throw Errors.Cancelled("start video recording cancelled");
        }

        if (_recording is not null)
        {
            throw Support.InvalidState("a video is already recording");
        }

        var recording = new Recording(videos.File($"video-{Guid.NewGuid().ToString("N")[..8]}.mp4"), videos, NowIso());
        _recording = recording;
        videos.Add(recording);
        try
        {
            await _screen.Start(recording.File, operation).ConfigureAwait(false);
            recording.StartedAt = NowIso();
        }
        catch (Exception cause)
        {
            if (Errors.DriverFailureOf(cause)?.Delivered == false && !operation.Signal.IsCancellationRequested)
            {
                Finished(recording);
            }

            throw;
        }
    }

    public async Task<IReadOnlyList<VideoSegment>> Stop(EngineCall operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        var video = _recording;
        if (video is null)
        {
            return [];
        }

        await StopScreen(video, operation).ConfigureAwait(false);
        if (!File.Exists(video.File))
        {
            return [];
        }

        return [new VideoFile { Data = Blob.OpenAsBlob(video.File, "video/mp4"), StartedAt = video.StartedAt }];
    }

    public async Task<bool> Settle(EngineCall operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        var video = _recording;
        if (video is null)
        {
            return true;
        }

        try
        {
            await StopScreen(video, operation).ConfigureAwait(false);
            return true;
        }
#pragma warning disable CA1031 // As upstream: a stop that fails reports that the video did not settle.
        catch (Exception)
#pragma warning restore CA1031
        {
            return false;
        }
    }

    public void Forget()
    {
        var video = _recording;
        if (video is null)
        {
            return;
        }

        Finished(video);
        video.Videos.DiscardWhenIdle();
    }

    private void Finished(Recording recording)
    {
        if (ReferenceEquals(_recording, recording))
        {
            _recording = null;
        }

        recording.Videos.Finish(recording);
    }

    private Task StopScreen(Recording video, EngineCall operation) =>
        Timing.RaceAbortAsync(
            () =>
            {
                if (video.Stopping is not null)
                {
                    return video.Stopping;
                }

                var stop = StopAndFinish(video, operation);
                if (!stop.IsCompleted)
                {
                    video.Stopping = stop;
                }

                return stop;
            },
            operation.Signal,
            "stop video recording",
            operation.TimeoutSignal
        );

    private async Task StopAndFinish(Recording video, EngineCall operation)
    {
        try
        {
            await _screen
                .Stop(new EngineCall(CancellationToken.None, operation.Timeout, operation.Origin))
                .ConfigureAwait(false);
            Finished(video);
        }
        catch (Exception cause)
        {
            video.Stopping = null;
            if (Errors.DriverFailureOf(cause)?.Delivered == true)
            {
                Finished(video);
            }

            throw;
        }
    }

    private static string NowIso() =>
        DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
}
