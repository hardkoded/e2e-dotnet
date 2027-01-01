// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Internal;
using E2E.Reports;

namespace E2E;

/// <summary>How <see cref="Screen.StartRecordingAsync"/> names its file (upstream's <c>RecordingOptions</c>).</summary>
public sealed record RecordingOptions
{
    /// <summary>File name stem, <c>recordings/001-&lt;name&gt;.&lt;ext&gt;</c>; defaults to <c>recording</c>.</summary>
    public string? Name { get; init; }
}

/// <summary>One video <see cref="Screen.StopRecordingAsync"/> returns: a file, or a link to a recording a hosted service keeps (upstream's <c>RecordedVideo</c>).</summary>
public abstract record RecordedVideo
{
    /// <summary>When it started recording, as an ISO timestamp.</summary>
    public required string StartedAt { get; init; }
}

/// <summary>A video file under the attempt's <c>recordings/</c> directory (upstream's <c>RecordedVideoFile</c>).</summary>
public sealed record RecordedVideoFile : RecordedVideo
{
    /// <summary>Absolute path of the file.</summary>
    public required string Path { get; init; }
}

/// <summary>A recording a hosted browser or device service keeps, by URL (upstream's <c>RecordedVideoLink</c>).</summary>
public sealed record RecordedVideoLink : RecordedVideo
{
    /// <summary><c>http(s)</c> URL of the recording.</summary>
    public required string Url { get; init; }

    /// <summary>Media type of what the URL serves: <c>video/mp4</c>, or <c>text/html</c> for a player page.</summary>
    public required string MediaType { get; init; }
}

/// <summary>What <see cref="SessionRecordings.StopSpanAsync(IArtifactSink, CancellationToken)"/> hands back: the artifacts it registered and the videos the test sees.</summary>
internal sealed record StoppedSpan(IReadOnlyList<string> Ids, IReadOnlyList<RecordedVideo> Videos);

/// <summary>
/// The engine's one video recorder, shared by the attempt's <c>video</c> and the spans a test records with
/// <c>Screen.StartRecordingAsync()</c> / <c>Screen.StopRecordingAsync()</c>. Both ride the engine's <c>StartVideoAsync</c> /
/// <c>StopVideoAsync</c>, so only one may hold the recorder at a time: a span refuses to start while the attempt's video
/// records, and the attempt's video never collects a span's segments. A span is moved out of the engine's <c>video/</c>
/// directory into <c>recordings/</c> as soon as it stops, so the next span or the attempt's video never overwrites it.
/// Upstream's <c>SessionRecordings</c> (<c>run/recordings.ts</c>).
/// </summary>
internal sealed partial class SessionRecordings
{
    /// <summary>A span <c>Screen.StartRecordingAsync</c> started: its number in the attempt and its file name stem.</summary>
    private sealed record Span(int Index, string Stem)
    {
        /// <summary>When the recorded page closed or was replaced while the span ran, in call order. Upstream's <c>pageEnds</c>.</summary>
        public List<PageEnd> PageEnds { get; } = [];
    }

    private sealed class PageEnd(DateTimeOffset at)
    {
        public DateTimeOffset At { get; } = at;
    }

    private static readonly object AttemptHolder = new();

    /// <summary>Held while a span's stop is still in the engine, so no start overlaps it (upstream's <c>'stopping'</c>).</summary>
    private static readonly object StoppingHolder = new();

    private readonly ITargetSession _session;
    private readonly string _targetName;
    private readonly bool _recordsVideo;

    // Either AttemptHolder, StoppingHolder, a Span, or null.
    private object? _holder;
    private int _spans;

    /// <param name="session">The session whose recorder this is.</param>
    /// <param name="targetName">The target, named in the refusal of an engine that records no video.</param>
    public SessionRecordings(ITargetSession session, string targetName)
    {
        _session = session;
        _targetName = targetName;
        _recordsVideo = session.Artifacts.StartVideo is not null && session.Artifacts.StopVideo is not null;
    }

    /// <summary>Where the times coverage is measured from are read (.NET-only: a test moves it, as upstream's tests mock <c>Date.now</c>).</summary>
    internal TimeProvider Clock { get; set; } = TimeProvider.System;

    /// <summary>The URL of the app the session drives, upstream's <c>session.baseUrl</c>: only a recording of an HTTP(S) app is remembered.</summary>
    internal string? BaseUrl { get; set; }

    /// <summary>
    /// Marks that the recorded page closes or is replaced now, so what the running span covers ends here. Returns what takes the mark back,
    /// for a call that left the page as it was, or null while no span records. Upstream's <c>pageEnding</c>.
    /// </summary>
    internal Action? PageEnding()
    {
        if (_holder is not Span span)
        {
            return null;
        }

        var end = new PageEnd(Clock.GetUtcNow());
        lock (span.PageEnds)
        {
            span.PageEnds.Add(end);
        }

        return () =>
        {
            lock (span.PageEnds)
            {
                span.PageEnds.Remove(end);
            }
        };
    }

    /// <summary>Throws the first failure the engine reported that no step threw yet. Upstream's <c>session.throwPending</c>, reached from <c>screen.stopRecording</c>.</summary>
    internal void ThrowPending() => _session.ThrowPending();

    /// <summary>The session's <c>artifacts.startVideo</c> under the caller's cancellation; <c>UNSUPPORTED_CAPABILITY</c> without the video hooks.</summary>
    private Task StartVideoAsync(OperationContext context, CancellationToken cancellationToken) =>
        (
            _session.Artifacts.StartVideo
            ?? throw new ConfigurationException(
                "UNSUPPORTED_CAPABILITY",
                $"target \"{_targetName}\" has no engine capability for video recording: its engine does not implement it"
            )
        )(context with { Signal = cancellationToken });

    /// <summary>The session's <c>artifacts.stopVideo</c> under the caller's cancellation; <c>UNSUPPORTED_CAPABILITY</c> without the video hooks.</summary>
    private Task<IReadOnlyList<SessionVideoSegment>> StopVideoAsync(
        OperationContext context,
        CancellationToken cancellationToken
    ) =>
        (
            _session.Artifacts.StopVideo
            ?? throw new ConfigurationException(
                "UNSUPPORTED_CAPABILITY",
                $"target \"{_targetName}\" has no engine capability for video recording: its engine does not implement it"
            )
        )(context with { Signal = cancellationToken });

    // A window that is unbounded (zero or infinite) gives the call no timeout of its own.
    private static TimeSpan? Bounded(TimeSpan timeout) =>
        timeout > TimeSpan.Zero && timeout != Timeout.InfiniteTimeSpan ? timeout : null;

    /// <summary>True while a span records, so the attempt's end can stop it.</summary>
    public bool SpanRunning => _holder is Span;

    /// <summary>
    /// Starts the attempt's video. The recorder counts as held from the call on, even when the start fails: the engine may
    /// still be recording, and the attempt's close stops it either way.
    /// </summary>
    public Task StartAttemptVideoAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        _holder = AttemptHolder;
        // The harness's own call, not a step, so a failure the engine reported on open stays for the first step.
        return StartVideoAsync(
            OperationContext.DiagnosticCall(OperationContext.Test with { Timeout = Bounded(timeout) }),
            cancellationToken
        );
    }

    /// <summary>Stops the attempt's video and returns its segments.</summary>
    public Task<IReadOnlyList<SessionVideoSegment>> StopAttemptVideoAsync(
        TimeSpan timeout,
        CancellationToken cancellationToken
    )
    {
        if (ReferenceEquals(_holder, AttemptHolder))
        {
            _holder = null;
        }

        return StopVideoAsync(OperationContext.Test with { Timeout = Bounded(timeout) }, cancellationToken);
    }

    /// <summary>
    /// Starts a span. Refused when the engine records no video, while the attempt's video records, and while another span
    /// records or stops. A start that fails is stopped, so the next one begins from nothing.
    /// </summary>
    public Task StartSpanAsync(string? name, CancellationToken cancellationToken) =>
        StartSpanAsync(name, OperationContext.Test, cancellationToken);

    /// <summary><see cref="StartSpanAsync(string?, CancellationToken)"/> with the video start and any cleanup stop run on <paramref name="context"/>.</summary>
    public async Task StartSpanAsync(string? name, OperationContext context, CancellationToken cancellationToken)
    {
        if (!_recordsVideo)
        {
            throw new ConfigurationException(
                "UNSUPPORTED_CAPABILITY",
                $"screen.startRecording(): target \"{_targetName}\" has an engine that records no video"
            );
        }

        if (ReferenceEquals(_holder, AttemptHolder))
        {
            throw new ConfigurationException(
                "UNSUPPORTED_CAPABILITY",
                "screen.startRecording() cannot record while the test's video records, since the engine has one recorder; set video: 'off' on the test: test('...', { video: 'off' }, ...)"
            );
        }

        if (_holder is not null)
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                "screen.startRecording(): a recording is already running; await screen.stopRecording() before starting another"
            );
        }

        var index = _spans + 1;
        var span = new Span(index, index.ToString("000", CultureInfo.InvariantCulture) + "-" + FileStem(name));
        _holder = span;
        try
        {
            await StartVideoAsync(context, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception)
        {
            _holder = null;

            // The engine may still have come up, so it is stopped within the cleanup budget: whatever that does, the start's own failure is the one to tell.
            using var budget = new CancellationTokenSource(E2EDefaults.CleanupTimeout);
            await ((Task)StopVideoAsync(context, budget.Token)).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            throw;
        }

        _spans = index;
    }

    /// <summary>
    /// Stops the running span, moves its files into <c>recordings/</c>, and registers each file or link as a video artifact;
    /// returns their artifact ids and what the test sees, absolute paths and links in play order.
    /// </summary>
    public Task<StoppedSpan> StopSpanAsync(IArtifactSink sink, CancellationToken cancellationToken) =>
        StopSpanAsync(sink, OperationContext.Test, cancellationToken);

    /// <summary><see cref="StopSpanAsync(IArtifactSink, CancellationToken)"/> with the video stop run on <paramref name="context"/>.</summary>
    public async Task<StoppedSpan> StopSpanAsync(
        IArtifactSink sink,
        OperationContext context,
        CancellationToken cancellationToken
    )
    {
        if (_holder is not Span span)
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                "screen.stopRecording(): no recording is running; call screen.startRecording() first"
            );
        }

        _holder = StoppingHolder;
        var stopRequestedAt = Clock.GetUtcNow();
        IReadOnlyList<SessionVideoSegment> segments;
        try
        {
            segments = await StopVideoAsync(context, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            if (ReferenceEquals(_holder, StoppingHolder))
            {
                _holder = null;
            }
        }

        var ids = new List<string>();
        var videos = new List<RecordedVideo>();
        var directory = Path.GetFullPath(sink.Dir);
        // Every file is checked before the first one moves, so a refused path leaves none half-moved.
        foreach (var segment in segments)
        {
            if (segment is SessionVideoSegmentFile checkedFile)
            {
                ArtifactPaths.ArtifactFile(sink.Dir, checkedFile.Path);
            }
        }

        for (var position = 0; position < segments.Count; position++)
        {
            var segment = segments[position];
            if (segment is SessionVideoSegmentLink link)
            {
                var url = Urls.HostedVideoUrl(link.Url)
                    ?? throw new EngineException(
                        EngineErrorCodes.EngineFailure,
                        "the engine returned a video link that is not an http(s) URL: "
                            + System.Text.Json.JsonSerializer.Serialize(link.Url),
                        retryable: false
                    );
                var startedAt = ParseStartedAt(link.StartedAt) ?? DateTimeOffset.UtcNow;
                ids.Add(sink.Link(url, new ArtifactLink(link.MediaType, startedAt, Recording: true)));
                videos.Add(
                    new RecordedVideoLink
                    {
                        Url = url,
                        MediaType = link.MediaType,
                        StartedAt = link.StartedAt,
                    }
                );
                continue;
            }

            var file = (SessionVideoSegmentFile)segment;
            var part = position == 0 ? "" : "-part" + (position + 1).ToString(CultureInfo.InvariantCulture);
            var relative = "recordings/" + span.Stem + part + Path.GetExtension(file.Path);
            var absolute = Path.GetFullPath(Path.Combine(directory, relative));

            var source = ArtifactPaths.ArtifactFile(sink.Dir, file.Path);

            Directory.CreateDirectory(Path.GetDirectoryName(absolute)!);
            File.Move(source, absolute, overwrite: true);
            ids.Add(
                sink.Register(
                    ArtifactKind.Video,
                    relative,
                    new ArtifactRegistration { StartedAt = ParseStartedAt(file.StartedAt), Recording = true }
                )
            );
            videos.Add(new RecordedVideoFile { Path = absolute, StartedAt = file.StartedAt });
        }

        if (videos.Count == 0)
        {
            throw new TestException("ACTION_FAILED", "nothing was shown while recording");
        }

        List<DateTimeOffset> ends;
        lock (span.PageEnds)
        {
            ends = [.. span.PageEnds.Select(end => end.At), stopRequestedAt];
        }

        var result = videos.AsReadOnly();
        RememberSpan(result, ends);
        return new StoppedSpan(ids, result);
    }

    // A span of one local file of an HTTP(S) app is the only recording whose coverage is known.
    private void RememberSpan(IReadOnlyList<RecordedVideo> videos, List<DateTimeOffset> ends)
    {
        if (
            videos is not [RecordedVideoFile video]
            || !Uri.TryCreate(BaseUrl, UriKind.Absolute, out var app)
            || (app.Scheme != Uri.UriSchemeHttp && app.Scheme != Uri.UriSchemeHttps)
            || Recordings.RecordingStamp(video.Path) is not { } stamp
            || ParseStartedAt(video.StartedAt) is not { } startedAt
        )
        {
            return;
        }

        // The millisecond both were read in, as `Date.now()` and the ISO timestamp are upstream's.
        var started = startedAt.ToUnixTimeMilliseconds();
        var ended = ends.Select(at => at.ToUnixTimeMilliseconds()).FirstOrDefault(at => at >= started, started);
        Recordings.Remember(videos, video.Path, stamp, ended - started);
    }

    private static DateTimeOffset? ParseStartedAt(string startedAt) =>
        DateTimeOffset.TryParse(startedAt, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed)
            ? parsed
            : null;

    /// <summary>A recording name as a file name stem: letters, digits, <c>-</c>, and <c>_</c>, at most 64 characters.</summary>
    private static string FileStem(string? name)
    {
        var stem = UnsafeStemCharacters().Replace(name ?? "recording", "_");
        stem = stem.Length > 64 ? stem[..64] : stem;
        return stem.Length == 0 ? "recording" : stem;
    }

    [GeneratedRegex("[^A-Za-z0-9_-]")]
    private static partial Regex UnsafeStemCharacters();
}

/// <summary>What <see cref="Recordings.RecordedVideoInfo"/> knows of a recording.</summary>
internal sealed record RecordedVideoInfo(string File, long CapturedMs, bool HasAppSecrets);

/// <summary>The recorder state of the sessions (upstream's <c>sessionRecordings</c>, <c>run/recordings.ts</c>).</summary>
internal static class Recordings
{
    private static readonly ConditionalWeakTable<ITargetSession, SessionRecordings> BySession = [];

    // Keyed by the list itself, so a copy of it is not the recording.
    private static readonly ConditionalWeakTable<object, Tuple<string, string, long>> Facts = [];

    /// <summary>What says a file is still the one that was recorded: its size and write time; null for anything but a regular file. Upstream's <c>recordingStamp</c>.</summary>
    internal static string? RecordingStamp(string file)
    {
        try
        {
            var info = new FileInfo(file);
            return info.Exists && info.LinkTarget is null
                ? string.Create(CultureInfo.InvariantCulture, $"{info.Length}/{info.LastWriteTimeUtc.Ticks}")
                : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    internal static void Remember(IReadOnlyList<RecordedVideo> videos, string file, string stamp, long capturedMs) =>
        Facts.AddOrUpdate(videos, Tuple.Create(file, stamp, capturedMs));

    /// <summary>
    /// What is known of the recording <c>screen.stopRecording()</c> returned, as long as the list and its file are unaltered; null for
    /// anything else. Upstream's <c>recordedVideoInfo</c>.
    /// </summary>
    internal static RecordedVideoInfo? RecordedVideoInfo(IReadOnlyList<RecordedVideo> videos) =>
        Facts.TryGetValue(videos, out var saved)
        && videos is [RecordedVideoFile video]
        && video.Path == saved.Item1
        && RecordingStamp(saved.Item1) == saved.Item2
            ? new RecordedVideoInfo(saved.Item1, saved.Item3, Secrecy.ProcessHasSeenAppSecret())
            : null;

    /// <summary>Marks the page of <paramref name="session"/>'s running span as ending now. Upstream's <c>recordedPageEnding</c>.</summary>
    internal static Action? RecordedPageEnding(ITargetSession? session) =>
        session is not null && BySession.TryGetValue(session, out var recordings) ? recordings.PageEnding() : null;

    /// <summary>
    /// The recorder state of one session, created on first use and shared by everyone who borrows the target session (upstream keys it by the session the same way).
    /// <paramref name="targetName"/> is only read when the state is created.
    /// </summary>
    public static SessionRecordings SessionRecordings(ITargetSession session, string targetName) =>
        BySession.GetValue(session, key => new SessionRecordings(key, targetName));
}
