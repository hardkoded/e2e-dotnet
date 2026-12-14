// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Runtime.CompilerServices;
using E2E.Engine;
using E2E.Internal;

namespace E2E;

/// <summary>What <see cref="AttemptGuestSessions"/> is given. Upstream's <c>AttemptGuestOptions</c> (<c>run/guests.ts</c>).</summary>
internal sealed record AttemptGuestOptions
{
    /// <summary>The attempt's own video rule, null when it records none: a session's video is kept, or dropped, by the same rule.</summary>
    public Keep? Keep { get; init; }

    /// <summary>Goes before a video's file name. A serial group's members share one artifact directory and name their sessions alike, so each passes its own.</summary>
    public string VideoPrefix { get; init; } = "";

    /// <summary>How long closing one host or session may take, every phase of its own cleanup included.</summary>
    public TimeSpan CleanupTimeout { get; init; }
}

/// <summary>
/// The hosts and sessions a test opened beside its own with <see cref="Launch"/>, as one attempt keeps them: their steps in its record, each under the
/// session's name, the videos they recorded among its artifacts, and their end. What the test opened and left open is closed with it; a session opened
/// outside every test only has its steps recorded. Upstream's <c>AttemptGuestSessions</c> (<c>run/guests.ts</c>).
/// </summary>
internal sealed class AttemptGuestSessions
{
    // Where an attempt's videos go, beside its own video; a report path, so POSIX.
    private const string VideoDir = "video";

    // Where an attempt's screenshots go, beside its own; a report path, so POSIX.
    private const string ScreenshotDir = "screenshots";

    // Where a session's `app.startRecording` recordings go, as the test's own do.
    private const string RecordingDir = "recordings";

    // Where a session's downloads go, as the test's own do.
    private const string DownloadDir = "downloads";

    private readonly StepRecorder _steps;
    private readonly Func<IArtifactSink?> _sinkOf;
    private readonly AttemptGuestOptions _options;
    private readonly Lock _gate = new();

    // The sessions the test opened, which the attempt closes.
    private readonly List<IGuestSession> _sessions = [];

    // The hosts the test launched, which the attempt closes.
    private readonly List<IGuestHost> _hosts = [];
    private readonly List<GuestMirror> _mirrors = [];

    // The openings in flight: seats reserved and not taken yet, by what cancels each, with the call it is.
    private readonly Dictionary<CancellationTokenSource, string> _opening = [];

    // The openings not settled yet, each with the call it is: a cancelled one is still closing what it had opened.
    private readonly Dictionary<Task, string> _unsettled = [];

    // The openings that rejected, held until the body's end: a rejection nobody awaited cannot be collected and reported before then.
    private readonly List<Task> _faultedOpenings = [];

    // What an opening rejected with, each with the order it rejected in: remembered so the rejection that nobody met is the test's, at the body's end.
    private readonly ConditionalWeakTable<Exception, object> _openingRejections = new();

    // What each host or session the attempt closes is, for the failure of a close that does not finish: by the object, as `Held.label` is upstream.
    private readonly Dictionary<object, string> _labels = new(ReferenceEqualityComparer.Instance);

    // Each close this attempt asked for, by what it closes: asked again, it is the same wait, not a second budget.
    private readonly Dictionary<object, Task> _closing = new(ReferenceEqualityComparer.Instance);
    private readonly List<HeldVideo> _videos = [];

    // Screenshot, recording, and download paths reserved under the attempt's artifacts so concurrent or repeated captures never collide.
    private readonly HashSet<string> _reserved = [];

    // Serializes guest screenshot copies so report artifact order matches capture order.
    private Task _screenshotQueue = Task.CompletedTask;

    // Copies still being written; Settle waits for them, so none outlives it unregistered.
    private readonly HashSet<Task> _copying = [];

    // The failures cleanup found, each with the order its wait began in: waits of one budget end together, and the report names them in the order they began.
    private readonly List<(long Order, Exception Error)> _failures = [];
    private long _ticket;

    // Sessions named so far: launch-1, launch-2, in the order they joined.
    private int _named;

    // The names of the contexts one test made, by either create(): the registry MadeContexts and a launch()'s siblings share, so one open context per name whatever made it.
    internal ContextNames Names { get; } = new();

    // Whether the attempt still takes hosts and sessions; false from the start of Settle.
    private bool _taking = true;

    // Whether a session may still hand over a video: until the ones Settle closes have.
    private bool _holding = true;

    /// <summary>Takes where the attempt registers what it keeps as a function, since the port makes the attempt's artifact directory on first use.</summary>
    public AttemptGuestSessions(StepRecorder steps, Func<IArtifactSink?> sinkOf, AttemptGuestOptions options)
    {
        _steps = steps;
        _sinkOf = sinkOf;
        _options = options;
        Offer = new Offered(this);
    }

    /// <summary>What the attempt publishes for <see cref="Launch"/> to find.</summary>
    public IAttemptGuests Offer { get; }

    /// <summary>
    /// Fails the steps the body left running on the sessions it opened and closes those sessions, which cancels the steps: teardown starts with none of
    /// them running, as it does for the test's own. Returns the errors naming them.
    /// </summary>
    public async Task<IReadOnlyList<Exception>> AbandonRunningAsync()
    {
        // An opening that rejected while the body ran and that nobody awaited fails the test with its own rejection, before what it left running is
        // named: collected now, because an opening still in flight rejects only when Quiesce cancels it, and that rejection is expected.
        var errors = CollectUnobservedOpenings();

        List<IGuestSession> sessions;
        List<string> calls;
        lock (_gate)
        {
            sessions = [.. _sessions];
            calls = [.. _opening.Values];
        }
        foreach (var session in sessions)
        {
            if (session.AbandonRunning() is { } error)
            {
                errors.Add(error);
            }
        }

        // An opening still in flight was not awaited either; Quiesce cancels it, and its rejection is expected.
        errors.AddRange(
            calls.Select(call => new TestException(
                "STEP_NOT_AWAITED",
                TextRules.WithHint($"the test body returned before {call} finished", "put `await` in front of it")
            ))
        );
        await QuiesceAsync().ConfigureAwait(false);
        return errors;
    }

    // Remembers what an opening rejected with, in the order it rejected: the caller may meet it by awaiting the opening, or never meet it at all.
    private void TrackOpeningRejection(Exception cause)
    {
        if (AbandonedWork.IsRejection(cause))
        {
            return;
        }

        _openingRejections.TryAdd(cause, Interlocked.Increment(ref _ticket));
    }

    // The openings that rejected and that nobody awaited by the body's end, in the order they rejected. A .NET task that faults unobserved is
    // reported only when it is collected, so the collection is forced here (upstream's event loop reports a fork nobody handled at once); an
    // opening the caller awaited, even to catch its rejection, is observed and reports nothing.
    private List<Exception> CollectUnobservedOpenings()
    {
        lock (_gate)
        {
            if (_faultedOpenings.Count == 0)
            {
                return [];
            }

            // Let go, so the openings can be collected and report the rejections nobody met.
            _faultedOpenings.Clear();
        }

        var captured = new List<(long Order, Exception Error)>();
        void OnUnobserved(object? sender, UnobservedTaskExceptionEventArgs args)
        {
            var only = args.Exception.Flatten().InnerExceptions is [var single] ? single : args.Exception;
            if (
                !_openingRejections.TryGetValue(only, out var order)
                && !_openingRejections.TryGetValue(args.Exception, out order)
            )
            {
                return;
            }

            args.SetObserved();
            if (AbandonedWork.IsRejection(only))
            {
                return;
            }

            lock (_gate)
            {
                if (captured.All(each => !ReferenceEquals(each.Error, only)))
                {
                    captured.Add(((long)order!, only));
                }
            }
        }

        TaskScheduler.UnobservedTaskException += OnUnobserved;
        try
        {
            StrayRejections.Collect();
        }
        finally
        {
            TaskScheduler.UnobservedTaskException -= OnUnobserved;
        }

        lock (_gate)
        {
            return [.. captured.OrderBy(each => each.Order).Select(each => each.Error)];
        }
    }

    /// <summary>
    /// Stops what the body left in flight once it is over, however it ended: an opening still under way is cancelled, and a session the test opened with a
    /// step still running is closed, which cuts the step. A timeout or an interrupt cuts the test's own steps at once, and a session's must not go on
    /// driving the app through teardown.
    /// </summary>
    public async Task QuiesceAsync()
    {
        CancelOpenings();
        List<IGuestSession> busy;
        lock (_gate)
        {
            busy = [.. _sessions.Where(session => session.Busy())];
        }

        await Task.WhenAll(busy.Select(CloseAsync)).ConfigureAwait(false);
    }

    /// <summary>
    /// Ends the attempt's part in what the test opened: closes its sessions and hosts, then keeps or drops the videos they handed over by how the attempt
    /// ended. Returns what closing found. Call it once the status is set and before the artifacts settle.
    /// </summary>
    public async Task<IReadOnlyList<Exception>> SettleAsync(AttemptStatus status)
    {
        List<IGuestSession> sessions;
        lock (_gate)
        {
            _taking = false;
            sessions = [.. _sessions];
        }

        CancelOpenings();

        // A cancelled opening closes what it had opened by itself: the attempt only waits for that, so none of it runs into the next test.
        List<KeyValuePair<Task, string>> unsettled;
        lock (_gate)
        {
            unsettled = [.. _unsettled];
        }

        await Task.WhenAll(
                sessions
                    .Select(CloseAsync)
                    .Concat(
                        unsettled.Select(pair => WaitOutAsync(pair.Key, pair.Value, Interlocked.Increment(ref _ticket)))
                    )
            )
            .ConfigureAwait(false);

        // A host closes its open session first, so that session's video is handed over before the copies are waited for.
        List<IGuestHost> hosts;
        lock (_gate)
        {
            hosts = [.. _hosts];
        }

        await Task.WhenAll(hosts.Select(CloseAsync)).ConfigureAwait(false);
        lock (_gate)
        {
            _holding = false;
        }

        while (true)
        {
            List<Task> copying;
            lock (_gate)
            {
                copying = [.. _copying];
            }

            if (copying.Count == 0)
            {
                break;
            }

            await Task.WhenAll(copying).ConfigureAwait(false);
        }
        List<GuestMirror> mirrors;
        List<HeldVideo> videos;
        lock (_gate)
        {
            mirrors = [.. _mirrors];
            videos = [.. _videos];
            _videos.Clear();
        }

        foreach (var mirror in mirrors)
        {
            mirror.Cut();
        }

        var kept = _options.Keep is { } keep && RecordingModes.Keeps(keep, status);
        var sink = videos.Count == 0 ? null : _sinkOf();
        foreach (var video in videos)
        {
            if (video.Url is not null)
            {
                if (kept)
                {
                    sink?.Link(
                        video.Url,
                        new ArtifactLink(video.MediaType!, video.StartedAt ?? DateTimeOffset.UtcNow, video.Actor)
                    );
                }
            }
            else if (kept)
            {
                sink?.Register(
                    E2E.Reports.ArtifactKind.Video,
                    video.File!,
                    new ArtifactRegistration { Actor = video.Actor, StartedAt = video.StartedAt }
                );
            }
            else
            {
                if (sink is not null)
                {
                    File.Delete(Path.Combine(sink.Dir, video.File!));
                }
            }
        }

        lock (_gate)
        {
            return [.. _failures.OrderBy(failure => failure.Order).Select(failure => failure.Error)];
        }
    }

    /// <summary>
    /// Stops sharing the secrets of the hosts the test launched and the contexts it made. Call it last, once the artifacts have settled: a download still being rewritten is
    /// redacted with them.
    /// </summary>
    public void Release()
    {
        List<IGuestHost> hosts;
        List<IGuestSession> sessions;
        lock (_gate)
        {
            hosts = [.. _hosts];
            sessions = [.. _sessions];
        }

        foreach (var host in hosts)
        {
            host.Release();
        }

        foreach (var session in sessions)
        {
            session.Release();
        }
    }

    private void CancelOpenings()
    {
        List<CancellationTokenSource> openings;
        lock (_gate)
        {
            openings = [.. _opening.Keys];
        }

        foreach (var opening in openings)
        {
            opening.Cancel();
        }
    }

    // The next `launch()` session's name, which its files are named after too.
    private GuestName NextLaunch()
    {
        var actor = $"launch-{Interlocked.Increment(ref _named).ToString(CultureInfo.InvariantCulture)}";
        return new GuestName(actor, actor);
    }

    // Waits for an opening the attempt cancelled within the cleanup budget; one still closing past it is the attempt's cleanup failure.
    private async Task WaitOutAsync(Task opening, string call, long order)
    {
        try
        {
            await Time.WithTimeout(
                    Wait(opening),
                    _options.CleanupTimeout > TimeSpan.Zero ? _options.CleanupTimeout : Timeout.InfiniteTimeSpan,
                    () =>
                        new EngineException(
                            "CLEANUP_TIMEOUT",
                            $"{call} was cancelled when the test ended, and did not finish closing what it had opened"
                        )
                )
                .ConfigureAwait(false);
        }
#pragma warning disable CA1031 // An opening that does not finish in time is the attempt's cleanup failure, not a throw.
        catch (Exception cause)
#pragma warning restore CA1031
        {
            lock (_gate)
            {
                _failures.Add((order, cause));
            }
        }
    }

    // A seat whose opening is cancelled when the body ends or the attempt settles before it is taken.
    private Seat<TOpened, TTaken> SeatFor<TOpened, TTaken>(string call, Func<TOpened, TTaken> take)
    {
        var opening = new CancellationTokenSource();
        lock (_gate)
        {
            if (_taking)
            {
                _opening[opening] = call;
            }
            else
            {
                opening.Cancel();
            }
        }

        return new Seat<TOpened, TTaken>(
            opening.Token,
            opened =>
            {
                bool taking;
                lock (_gate)
                {
                    _opening.Remove(opening);
                    taking = _taking && !opening.IsCancellationRequested;
                }

                return taking ? take(opened) : default;
            },
            () =>
            {
                lock (_gate)
                {
                    _opening.Remove(opening);
                }
            },
            work =>
            {
                // Its rejection is the caller's to meet; here it only says the opening is over.
                var settled = work.ContinueWith(
                    static _ => { },
                    CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default
                );

                // Held until the body's end, so its rejection is still there to collect when nobody met it.
                _ = work.ContinueWith(
                    finished =>
                    {
                        lock (_gate)
                        {
                            _faultedOpenings.Add(finished);
                        }
                    },
                    CancellationToken.None,
                    TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default
                );
                lock (_gate)
                {
                    _unsettled[settled] = call;
                }

                _ = settled.ContinueWith(
                    finished =>
                    {
                        lock (_gate)
                        {
                            _unsettled.Remove(finished);
                        }
                    },
                    CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default
                );
            }
        );
    }

    private IGuestSteps MirrorOf(GuestName name, string root)
    {
        var (actor, key) = (name.Actor, name.Key);
        var mirror = GuestSteps.MirrorGuestSteps(_steps, actor, root);
        lock (_gate)
        {
            _mirrors.Add(mirror);
        }

        return new Steps(
            mirror,
            recording => HoldAsync(actor, key, recording),
            capture => HoldScreenshotAsync(actor, key, mirror, capture),
            capture => HoldRecordingAsync(actor, key, mirror, capture),
            capture => HoldDownloadAsync(actor, key, mirror, capture),
            link => HoldRecordingLinkAsync(actor, mirror, link)
        );
    }

    // Closes a host or session within the cleanup budget, once; a failure is the attempt's cleanup failure, not a throw.
    private Task CloseAsync(object what)
    {
        TaskCompletionSource done;
        lock (_gate)
        {
            if (_closing.TryGetValue(what, out var existing))
            {
                return existing;
            }

            done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _closing[what] = done.Task;
        }

        _ = CloseOnceAsync(what, done, Interlocked.Increment(ref _ticket));
        return done.Task;
    }

    private async Task CloseOnceAsync(object what, TaskCompletionSource done, long order)
    {
        try
        {
            var closing = what is IGuestSession session ? session.CloseAsync() : ((IGuestHost)what).CloseAsync();

            // A close the timeout gives up on must not fault unobserved.
            _ = closing.ContinueWith(
                static finished => _ = finished.Exception,
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default
            );
            await Time.WithTimeout(
                    Wait(closing),
                    _options.CleanupTimeout > TimeSpan.Zero ? _options.CleanupTimeout : Timeout.InfiniteTimeSpan,
                    () => new EngineException("CLEANUP_TIMEOUT", $"{LabelOf(what)} did not close")
                )
                .ConfigureAwait(false);
        }
#pragma warning disable CA1031 // A close that fails is the attempt's cleanup failure, not a throw.
        catch (Exception cause)
#pragma warning restore CA1031
        {
            // A close that found several failures throws them as one AggregateException (HostLifecycle.ThrowClosingErrors): each is the attempt's own cleanup failure, with its own code.
            lock (_gate)
            {
                _failures.AddRange(
                    (cause is AggregateException found ? found.Flatten().InnerExceptions : [cause]).Select(error =>
                        (order, error)
                    )
                );
            }
        }
        finally
        {
            done.SetResult();
        }
    }

    private string LabelOf(object what)
    {
        lock (_gate)
        {
            return _labels.TryGetValue(what, out var label) ? label : "a host or session the test opened";
        }
    }

    private static async Task<bool> Wait(Task work)
    {
        await work.ConfigureAwait(false);
        return true;
    }

    // Takes a video a session recorded. A file is copied under the attempt's artifacts first: its host deletes the original when it closes.
    private Task HoldAsync(string actor, string key, SessionVideo recording)
    {
        if (_options.Keep is null || _sinkOf() is not { } sink)
        {
            return Task.CompletedTask;
        }

        string name;
        string file;
        Task copying;
        lock (_gate)
        {
            if (!_holding)
            {
                return Task.CompletedTask;
            }

            if (recording is SessionVideoLink link)
            {
                _videos.Add(new HeldVideo(actor, key, null, link.Url, link.MediaType, link.StartedAt));
                return Task.CompletedTask;
            }

            var source = (SessionVideoFile)recording;
            // By key, not by actor: a context made again under a closed one's name has its own video, not a later part of that one's.
            var earlier = _videos.Count(video => video.Key == key && video.File is not null);

            // `~` is in no session's name, so a part's file is no other session's: one named `guest-part2` keeps `guest-part2.webm`.
            name =
                _options.VideoPrefix
                + key
                + (earlier == 0 ? "" : $"~part{(earlier + 1).ToString(CultureInfo.InvariantCulture)}")
                + Path.GetExtension(source.Path);
            file = VideoDir + "/" + name;

            // Counted before the copy starts, so a second part of the same session takes the next name.
            _videos.Add(new HeldVideo(actor, key, file, null, null, source.StartedAt));
            copying = CopyAsync(sink.Dir, source.Path, name, file);
            _copying.Add(copying);
        }

        _ = copying.ContinueWith(
            finished =>
            {
                lock (_gate)
                {
                    _copying.Remove(finished);
                }
            },
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default
        );
        return copying;
    }

    private async Task CopyAsync(string dir, string from, string name, string file)
    {
        try
        {
            Directory.CreateDirectory(Path.Combine(dir, VideoDir));
            await using var source = new FileStream(
                from,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete,
                4096,
                FileOptions.Asynchronous
            );
            await using var target = new FileStream(
                Path.Combine(dir, VideoDir, name),
                FileMode.Create,
                FileAccess.Write,
                FileShare.None,
                4096,
                FileOptions.Asynchronous
            );
            await source.CopyToAsync(target).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // A copy that fails is the attempt's cleanup failure, and its video is dropped.
        catch (Exception cause)
#pragma warning restore CA1031
        {
            lock (_gate)
            {
                _failures.Add((Interlocked.Increment(ref _ticket), cause));
                _videos.RemoveAll(video => video.File == file);
            }
        }
    }

    // Takes a screenshot a session captured. The file is copied under the attempt's artifacts first (its host removes the original on close unless
    // `artifactsDir` was set), then registered on the attempt's sink and attached to the mirrored step that captured it. Copies run one after the other,
    // so the report's artifact order matches the capture order.
    private Task HoldScreenshotAsync(string actor, string key, GuestMirror mirror, SessionScreenshot capture) =>
        HoldFileAsync(
            new Held(
                E2E.Reports.ArtifactKind.Screenshot,
                ScreenshotDir,
                ("screenshot", ".png"),
                capture.Path,
                capture.RelativePath,
                capture.StepId,
                null,
                true
            ),
            actor,
            key,
            mirror
        );

    // Takes a recording `app.startRecording` made in a session, whatever the test's `video` says: the test asked for this one by name. Copied for the
    // reason a screenshot is, and filed as the test's own recordings are.
    private Task HoldRecordingAsync(string actor, string key, GuestMirror mirror, SessionRecording capture) =>
        HoldFileAsync(
            new Held(
                E2E.Reports.ArtifactKind.Video,
                RecordingDir,
                ("recording", ".webm"),
                capture.Path,
                capture.RelativePath,
                capture.StepId,
                capture.StartedAt,
                false
            ),
            actor,
            key,
            mirror
        );

    // Takes a file the app downloaded in a session. Copied for the reason a screenshot is, then registered on the attempt's sink, which scans a text
    // download against the test's secret ledger, and attached to the mirrored step it came in.
    private Task HoldDownloadAsync(string actor, string key, GuestMirror mirror, SessionDownload capture) =>
        HoldFileAsync(
            new Held(
                E2E.Reports.ArtifactKind.Download,
                DownloadDir,
                ("download", ""),
                capture.Path,
                capture.RelativePath,
                capture.StepId,
                null,
                false
            ),
            actor,
            key,
            mirror
        );

    // Takes a recording `app.startRecording` made in a session that a hosted service keeps, whatever the test's `video` says, as HoldRecordingAsync
    // takes a file: linked on the attempt's sink under the session's actor and attached to the mirrored step that stopped it. Nothing is copied,
    // since the service keeps the video; a link that is not `http(s)` is refused.
    private Task HoldRecordingLinkAsync(string actor, GuestMirror mirror, SessionRecordingLink link)
    {
        if (_sinkOf() is not { } sink)
        {
            return Task.CompletedTask;
        }

        lock (_gate)
        {
            if (!_holding)
            {
                return Task.CompletedTask;
            }

            var url = ProviderRecordings.HostedVideoUrl(link.Url);
            if (url is null)
            {
                _failures.Add(
                    (
                        Interlocked.Increment(ref _ticket),
                        new EngineException(
                            EngineErrorCodes.EngineFailure,
                            $"session \"{actor}\" handed on a recording link that is not an http(s) URL"
                        )
                    )
                );
                return Task.CompletedTask;
            }

            var step = mirror.Step(link.StepId);
            var id = sink.Link(url, new ArtifactLink(link.MediaType, link.StartedAt, actor, step?.Id));
            step?.AttachArtifact(id);
        }

        return Task.CompletedTask;
    }

    private Task HoldFileAsync(Held held, string actor, string key, GuestMirror mirror)
    {
        if (_sinkOf() is not { } sink)
        {
            return Task.CompletedTask;
        }

        Task copying;
        lock (_gate)
        {
            if (!_holding)
            {
                return Task.CompletedTask;
            }

            var step = mirror.Step(held.StepId);
            var file = ReservePath(sink.Dir, held, key);
            copying = CopyFileAsync(held.Queued ? _screenshotQueue : Task.CompletedTask, sink, step, file, held, actor);
            if (held.Queued)
            {
                _screenshotQueue = copying;
            }

            _copying.Add(copying);
        }

        _ = copying.ContinueWith(
            finished =>
            {
                lock (_gate)
                {
                    _copying.Remove(finished);
                }
            },
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default
        );
        return copying;
    }

    private async Task CopyFileAsync(
        Task previous,
        IArtifactSink sink,
        GuestRecord? step,
        string file,
        Held held,
        string actor
    )
    {
        await previous.ConfigureAwait(false);
        try
        {
            Directory.CreateDirectory(Path.Combine(sink.Dir, held.Dir));
            await using (
                var source = new FileStream(
                    held.Path,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete,
                    4096,
                    FileOptions.Asynchronous
                )
            )
            await using (
                var target = new FileStream(
                    Path.Combine(sink.Dir, file),
                    FileMode.Create,
                    FileAccess.Write,
                    FileShare.None,
                    4096,
                    FileOptions.Asynchronous
                )
            )
            {
                await source.CopyToAsync(target).ConfigureAwait(false);
            }

            var id = sink.Register(
                held.Kind,
                file,
                new ArtifactRegistration
                {
                    Actor = actor,
                    StepId = step?.Id,
                    StartedAt = held.StartedAt,
                }
            );
            step?.AttachArtifact(id);
        }
#pragma warning disable CA1031 // A copy that fails is the attempt's cleanup failure, and its file is dropped.
        catch (Exception cause)
#pragma warning restore CA1031
        {
            lock (_gate)
            {
                _failures.Add((Interlocked.Increment(ref _ticket), cause));
            }
        }
    }

    // Reserves a report-relative path under `dir` for one file a guest hands on, deduplicating collisions; the fallback names one that has no usable name.
    // Called with the gate held.
    private string ReservePath(string root, Held held, string key)
    {
        var rawBase = held.RelativePath.Replace('\\', '/');
        rawBase = rawBase[(rawBase.LastIndexOf('/') + 1)..];
        var safeBase = rawBase is "" or "." or ".." ? held.Fallback.Name + held.Fallback.Ext : rawBase;
        var extension = Path.GetExtension(safeBase);
        if (extension.Length == 0)
        {
            extension = Path.GetExtension(held.Path);
        }

        if (extension.Length == 0)
        {
            extension = held.Fallback.Ext;
        }

        var stem =
            extension.Length > 0 && safeBase.EndsWith(extension, StringComparison.Ordinal)
                ? safeBase[..^extension.Length]
                : safeBase;
        var prefix = _options.VideoPrefix + key + "-" + stem;
        var file = held.Dir + "/" + prefix + extension;
        for (var n = 2; _reserved.Contains(file) || File.Exists(Path.Combine(root, file)); n++)
        {
            file = held.Dir + "/" + prefix + "-" + n.ToString(CultureInfo.InvariantCulture) + extension;
        }

        _reserved.Add(file);
        return file;
    }

    // One file a guest hands on, with where it is kept and how it is filed.
    private sealed record Held(
        E2E.Reports.ArtifactKind Kind,
        string Dir,
        (string Name, string Ext) Fallback,
        string Path,
        string RelativePath,
        string? StepId,
        DateTimeOffset? StartedAt,
        bool Queued
    );

    // A video a session handed over: the attempt's own copy of a file, or a hosted link.
    private sealed record HeldVideo(
        string Actor,
        string Key,
        string? File,
        string? Url,
        string? MediaType,
        DateTimeOffset? StartedAt
    );

    // Who a session's steps and files are the attempt's under: what its steps and artifacts are told under, and what its files are named after.
    private sealed record GuestName(string Actor, string Key);

    private sealed class Seat<TOpened, TTaken>(
        CancellationToken signal,
        Func<TOpened, TTaken?> take,
        Action release,
        Action<Task> wait
    ) : IGuestSeat<TOpened, TTaken>
    {
        public CancellationToken Signal { get; } = signal;

        public TTaken? Take(TOpened opened) => take(opened);

        public void Release() => release();

        public void Wait(Task opening) => wait(opening);
    }

    private sealed class Steps(
        GuestMirror mirror,
        Func<SessionVideo, Task> video,
        Func<SessionScreenshot, Task> screenshot,
        Func<SessionRecording, Task> recording,
        Func<SessionDownload, Task> download,
        Func<SessionRecordingLink, Task> recordingLink
    ) : IGuestSteps
    {
        public Task ScreenshotAsync(SessionScreenshot capture) => screenshot(capture);

        public Task RecordingAsync(SessionRecording capture) => recording(capture);

        public Task DownloadAsync(SessionDownload capture) => download(capture);

        public Task RecordingLinkAsync(SessionRecordingLink link) => recordingLink(link);

        public void Verified(int index) => mirror.Verified(index);

        public int? Placed(int index) => mirror.Placed(index);

        public void Progress(StepProgress progress, StepRecord record) => mirror.Progress(progress, record);

        public Task VideoAsync(SessionVideo recording) => video(recording);
    }

    private sealed class Offered(AttemptGuestSessions owner) : IAttemptGuests
    {
        public bool Video => owner._options.Keep is not null;

        public ContextNames Names => owner.Names;

        public MadeGuest LaunchName()
        {
            var name = owner.NextLaunch();
            return new MadeGuest(name.Actor, name.Key);
        }

        public IGuestSeat<IGuestHost, bool> Host() => owner.SeatFor<IGuestHost, bool>("launch()", host =>
            {
                lock (owner._gate)
                {
                    owner._hosts.Add(host);
                    owner._labels[host] = "the host the test opened with launch()";
                }

                return true;
            });

        public IGuestSeat<IGuestSession, IGuestSteps> Session(MadeGuest? made = null, string? call = null)
        {
            var name = made is null ? owner.NextLaunch() : new GuestName(made.Name, made.Key);
            return owner.SeatFor<IGuestSession, IGuestSteps>(
                call ?? (made is null ? "launch()" : "context.CreateAsync()"),
                session =>
                {
                    lock (owner._gate)
                    {
                        owner._sessions.Add(session);
                        owner._labels[session] =
                            call == "launch()" || made is null
                                ? "the context the test opened with launch()"
                                : $"the context \"{made.Name}\" the test made with context.CreateAsync()";
                    }

                    return owner.MirrorOf(name, session.Root);
                }
            );
        }

        public IGuestSteps Visit(string root) => owner.MirrorOf(owner.NextLaunch(), root);

        public void GaveUp(Exception error) => AbandonedWork.MarkRejection(error);

        public void OpeningFailed(Exception error) => owner.TrackOpeningRejection(error);
    }
}
