// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;

namespace E2E;

/// <summary>
/// The video of one attempt, from the runner's side (upstream <c>execute.ts</c> <c>launchSession</c>, <c>closeSession</c>,
/// <c>stopVideo</c>, and <c>registerVideos</c>): starts the video the attempt's mode asks for once the engine is up, and
/// after the verdict collects it, keeps it or deletes it by the mode, and checks what the engine handed back. A video a
/// default mode asked for fails quietly; one somebody set fails the launch or the cleanup.
/// </summary>
internal sealed class ExecuteVideo
{
    private readonly VideoRecording _recording;
    private readonly SessionRecordings _recordings;
    private readonly string _artifactsDir;

    private ExecuteVideo(VideoRecording recording, SessionRecordings recordings, string artifactsDir)
    {
        _recording = recording;
        _recordings = recordings;
        _artifactsDir = artifactsDir;
    }

    /// <summary>
    /// The video this attempt asks for, or null for none. Whether the handle records it is known only once it opens, so a video
    /// a handle cannot record is skipped then (<see cref="Supported"/>), or refused when a target or a test set it. Upstream
    /// <c>validateEngine</c>, which no longer grades the engine before the run.
    /// </summary>
    public static VideoRecording? Plan(E2ESessionOptions options) =>
        RecordingModes.AttemptVideo(options.Video, options.Attempt - 1);

    /// <summary>
    /// The video a session was given in place of its target's mode (<see cref="E2ESessionOptions.VideoRecording"/>): recorded when the
    /// handle can, and none otherwise, since the one who gave it asked for a best effort.
    /// </summary>
    public static VideoRecording? PlanGiven(E2ESessionOptions options, VideoRecording given) => given;

    /// <summary>
    /// The video to start on a handle that records <paramref name="records"/>. A handle that cannot record a video a target or a test
    /// set fails the attempt with <c>UNSUPPORTED_CAPABILITY</c>; a run-wide or default mode is skipped, and a run-wide one says so to
    /// <paramref name="onUnavailable"/> (upstream's <c>videoUnavailable</c> in <c>execute.ts</c>).
    /// </summary>
    public static VideoRecording? Supported(
        VideoRecording? recording,
        bool records,
        string targetName,
        string engineName,
        Action<string>? onUnavailable = null
    )
    {
        if (recording is null || records)
        {
            return recording;
        }

        if (recording.Source is RecordingSource.Target or RecordingSource.Test)
        {
            var setBy = recording.Source == RecordingSource.Test ? "test" : "target";
            throw new ConfigurationException(
                "UNSUPPORTED_CAPABILITY",
                $"target \"{targetName}\" (engine {engineName}) cannot record video: the handle it opened declares no artifacts.startVideo, and the {setBy} sets video"
            );
        }

        if (recording.Source == RecordingSource.Run)
        {
            onUnavailable?.Invoke(
                $"video records only on targets whose engine can record it; target \"{targetName}\" (engine {engineName}) records no video"
            );
        }

        return null;
    }

    /// <summary>
    /// Starts the video within the launch timeout. A required video's failure fails the start; a default one's is dropped.
    /// A cancel of <paramref name="cancellationToken"/> is never dropped.
    /// </summary>
    public static async Task<ExecuteVideo?> StartAsync(
        VideoRecording? recording,
        SessionRecordings recordings,
        string artifactsDir,
        TimeSpan launchTimeout,
        CancellationToken cancellationToken
    )
    {
        if (recording is null)
        {
            return null;
        }

        using var launch = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        if (launchTimeout > TimeSpan.Zero && launchTimeout != Timeout.InfiniteTimeSpan)
        {
            launch.CancelAfter(launchTimeout);
        }

        try
        {
            await recordings.StartAttemptVideoAsync(launchTimeout, launch.Token).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // A default video is best effort: whatever stops it, the attempt goes on without one.
        catch (Exception)
            when (recording.Policy == VideoPolicy.BestEffort && !cancellationToken.IsCancellationRequested)
#pragma warning restore CA1031
        {
            return null;
        }
        catch (Exception ex)
            when ((
                    ex is OperationCanceledException
                    || ex is EngineException { Code: EngineErrorCodes.Cancelled or EngineErrorCodes.OperationTimeout }
                )
                && launch.IsCancellationRequested
                && !cancellationToken.IsCancellationRequested
            )
        {
            throw new EngineException(
                "ENVIRONMENT_UNAVAILABLE",
                "The video did not start within the launch timeout ("
                    + launchTimeout.TotalMilliseconds.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + " ms).",
                ex
            );
        }

        return new ExecuteVideo(recording, recordings, artifactsDir);
    }

    /// <summary>How a final attempt ended, from the error the framework reports for it.</summary>
    public static AttemptStatus StatusOf(Exception? error) =>
        error switch
        {
            null => AttemptStatus.Passed,
            SkipException => AttemptStatus.Skipped,
            OperationCanceledException => AttemptStatus.Interrupted,
            E2EException { Code: "TEST_TIMEOUT" } => AttemptStatus.TimedOut,
            _ => AttemptStatus.Failed,
        };

    /// <summary>The segments the attempt keeps, set by <see cref="StopAsync"/> even when it then throws.</summary>
    public IReadOnlyList<SessionVideoSegment> Kept { get; private set; } = [];

    /// <summary>
    /// Finalizes the video within the cleanup timeout and sets <see cref="Kept"/> to the segments the attempt keeps. A video
    /// the mode does not keep for this verdict is deleted. A required video that cannot be finalized throws, since it is a
    /// cleanup failure, and so does a link that is not an http(s) URL, once every other recording is kept; a default video
    /// that cannot be finalized is dropped.
    /// </summary>
    public async Task StopAsync(AttemptStatus status, TimeSpan cleanupTimeout, IArtifactSink? sink = null)
    {
        using var cleanup = new CancellationTokenSource();
        if (cleanupTimeout > TimeSpan.Zero && cleanupTimeout != Timeout.InfiniteTimeSpan)
        {
            cleanup.CancelAfter(cleanupTimeout);
        }

        try
        {
            var segments = await _recordings.StopAttemptVideoAsync(cleanupTimeout, cleanup.Token).ConfigureAwait(false);

            // Recorded so a failure could be looked at; a pass has nothing to show.
            if (!RecordingModes.Keeps(_recording.Keep, status))
            {
                var files = segments
                    .OfType<SessionVideoSegmentFile>()
                    .Select(file => ArtifactPaths.ArtifactFile(_artifactsDir, file.Path));
                foreach (var file in files.ToList())
                {
                    File.Delete(file);
                }

                return;
            }

            Register(segments, sink);
        }
#pragma warning disable CA1031 // A default video is best effort: whatever stops it, the attempt reports none.
        catch (Exception) when (_recording.Policy == VideoPolicy.BestEffort)
#pragma warning restore CA1031
        { }
    }

    /// <summary>
    /// Keeps an attempt's recordings, in order: a file by its path, a link by its URL. An engine's own link is held to what a
    /// provider's is, an http(s) URL; one that is not fails the cleanup once every other recording is kept, so it costs no
    /// other video. Upstream <c>registerVideos</c>.
    /// </summary>
    private void Register(IReadOnlyList<SessionVideoSegment> segments, IArtifactSink? sink)
    {
        var rejected = segments
            .OfType<SessionVideoSegmentLink>()
            .Where(link => Urls.HostedVideoUrl(link.Url) is null)
            .ToList();
        Kept = [.. segments.Where(segment => segment is not SessionVideoSegmentLink link || !rejected.Contains(link))];
        foreach (var segment in Kept)
        {
            var startedAt = DateTimeOffset.TryParse(
                segment.StartedAt,
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.AssumeUniversal,
                out var parsed
            )
                ? parsed
                : (DateTimeOffset?)null;
            switch (segment)
            {
                case SessionVideoSegmentFile file when sink is not null:
                    sink.Register(
                        E2E.Reports.ArtifactKind.Video,
                        file.Path,
                        new ArtifactRegistration { StartedAt = startedAt }
                    );
                    break;
                case SessionVideoSegmentLink link:
                    sink?.Link(link.Url, new ArtifactLink(link.MediaType, startedAt ?? DateTimeOffset.UtcNow));
                    break;
            }
        }

        if (rejected.Count > 0)
        {
            throw new EngineException(
                EngineErrorCodes.EngineFailure,
                "the engine returned a video link that is not an http(s) URL: "
                    + string.Join(", ", rejected.Select(link => $"\"{link.Url}\"")),
                retryable: false
            );
        }
    }
}
