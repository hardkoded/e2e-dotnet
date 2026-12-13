// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E;

/// <summary>
/// What <see cref="CoreAgents.CreateAgent"/> reads off a session it did not create: the attempt behind it, the host's project root, and the
/// session's close hooks. Upstream's <c>SessionInternals</c> (<c>core/internals.ts</c>), which keeps it in a <c>WeakMap</c> so that a session
/// object carries none of it; the port's <see cref="Session"/> holds it in an internal member.
/// </summary>
internal sealed class SessionInternals(StandaloneAttempt attempt, string projectRoot, FailureWatch failures)
{
    public StandaloneAttempt Attempt { get; } = attempt;

    /// <summary>The directory the host was launched from, which a relative cache directory resolves against. Upstream's <c>config.projectRoot</c>.</summary>
    public string ProjectRoot { get; } = projectRoot;

    /// <summary>Run in order when the session closes, before its attempt ends: an agent settles its replay cache here.</summary>
    public List<Func<Task>> Closers { get; } = [];

    /// <summary>How the session's steps went, as the replay cache settles what its agents recorded.</summary>
    public AttemptSettlement Settlement() => failures.Settlement(Attempt.Session.Recorder);
}

/// <summary>
/// Watches a session's steps for the agent steps that failed. A test ends at its failure; a program may catch one and go on. So each failure
/// settles only the recordings it found unconfirmed, as a run's failure does: dropped, unless only a missing model explains it. Recordings made
/// after it are confirmed by the checks that pass after them. Upstream's <c>FailureWatch</c> (<c>core/internals.ts</c>).
/// </summary>
internal sealed class FailureWatch
{
    private readonly List<SurvivedFailure> _failures = [];
    private StepRecorder? _steps;

    /// <summary>The <c>onProgress</c> hook the session's attempt reports its steps to.</summary>
    public void OnProgress(StepProgress progress)
    {
        // Only an agent step's failure implicates recordings: a program catches a locator's timeout on purpose, to branch.
        if (
            progress.Phase != StepProgressPhase.End
            || progress.Kind != StepKind.Agent
            || progress.Status is null or StepStatus.Passed
            || _steps is null
        )
        {
            return;
        }

        var code = progress.Error?.Code;
        lock (_failures)
        {
            _failures.Add(
                new SurvivedFailure(
                    _steps.LastVerifiedStepIndex,
                    progress.Identity?.StepIndex ?? int.MaxValue,
                    code is null || !AgentError.ModelUnreachableCodes.Contains(code)
                )
            );
        }
    }

    public void Watch(StepRecorder steps) => _steps = steps;

    /// <summary>
    /// How the session's recordings settle when it closes. A close is not a verdict: a program may end, or be interrupted, between a replay and
    /// the check after it, so what no check confirmed is left as it was, neither written nor evicted.
    /// </summary>
    public AttemptSettlement Settlement(StepRecorder steps)
    {
        lock (_failures)
        {
            return new AttemptSettlement(steps.LastVerifiedStepIndex, false, [.. _failures]);
        }
    }
}

/// <summary>
/// A session's part in the tests around it (<see cref="GuestSteps"/>): it tells a test of each step it takes, so the test's report covers them. Which
/// test is decided once, when the session starts opening; see <see cref="SessionGuests.SessionGuest"/>. Upstream's <c>SessionGuest</c> (<c>core/internals.ts</c>).
/// </summary>
internal interface ISessionGuest
{
    /// <summary>Whether the session records a video for the test it is part of.</summary>
    bool RecordsVideo { get; }

    /// <summary>Cancelled when the test the session is opening for gives it up; a token that never cancels for a session no test owns.</summary>
    CancellationToken Signal { get; }

    /// <summary>
    /// Takes the error the opening failed with: told already when the test gave the session up, else the caller's to meet, and the test's seat is given
    /// back.
    /// </summary>
    void Failed(Exception error);

    /// <summary>
    /// Takes the opening itself, for the test the session is opening for to wait out when it cancels it, and returns the caller's task of it: a fork, so
    /// the attempt's wait marks the opening handled and the caller's task rejects as one nobody handled when the caller never awaits it. Upstream's
    /// <c>opening</c> with <c>waitedOut</c>.
    /// </summary>
    Task<T> Opening<T>(Task<T> work);

    /// <summary>Takes each progress of the session's recorder with its record of the step.</summary>
    void Mirror(StepProgress progress, StepRecord record);

    /// <summary>Hands over the open session. False when the test it was opening for gave it up: it is the caller's to close.</summary>
    bool Attach(IGuestSession session);

    /// <summary>Hands on a screenshot the session captured while its file is still on disk.</summary>
    void Screenshot(SessionScreenshot capture);

    /// <summary>Hands on a recording <c>app.StartRecordingAsync</c> made in the session while its file is still on disk.</summary>
    void Recording(SessionRecording capture);

    /// <summary>Hands on a recording <c>app.StartRecordingAsync</c> made in the session that a hosted service keeps.</summary>
    void RecordingLink(SessionRecordingLink link);

    /// <summary>Hands on a file the app downloaded in the session while it is still on disk.</summary>
    void Download(SessionDownload capture);

    /// <summary>Waits for in-flight screenshot, recording, and download handoffs before the session's host removes its output directory.</summary>
    Task SettleScreenshotsAsync();

    /// <summary>Hands on the videos the session recorded.</summary>
    Task VideosAsync(IReadOnlyList<SessionVideo> recordings);
}

/// <summary>The guest of a session a test owns, which also says whether the test took the open session. Upstream's <c>OwnedGuest</c> (<c>core/internals.ts</c>).</summary>
internal interface IOwnedGuest : ISessionGuest
{
    /// <summary>Whether the test took the open session (<see cref="ISessionGuest.Attach"/>).</summary>
    bool Attached { get; }

    /// <summary>See <see cref="IGuestSteps.Verified"/>. Nothing before the session is attached.</summary>
    void Verified(int index);

    /// <summary>See <see cref="IGuestSteps.Placed"/>. Null before the session is attached.</summary>
    int? Placed(int index);
}

/// <summary>What <see cref="Launch"/> asks of the test around it. Upstream's <c>currentGuests</c> and <c>sessionGuest</c> (<c>core/internals.ts</c>).</summary>
internal static class SessionGuests
{
    /// <summary>
    /// What the test running now offers the caller, when the caller is part of it. A body past its timeout goes on running while the next test does,
    /// and a worker fixture is set up inside the first test that names it and lives on after it: what either opens or steps is no test's to end, so it
    /// is offered nothing (<c>outlivesTest()</c> and <c>PollScope.over</c>).
    /// </summary>
    public static IAttemptGuests? CurrentGuests() =>
        PollScopes.CurrentPollScope()?.Over == true || PollScopes.OutlivesTest()
            ? null
            : Attempts.CurrentAttempt()?.Guests;

    /// <summary>
    /// The guest of a session being opened now. Opened by a running test, it is that test's for good: named now, recorded on video if the test keeps
    /// videos, and closed with the test. Opened outside every test, on a host from a hook or the top of a file, it visits whichever test is running
    /// when it starts a step, and a step outside every test is told to nobody.
    /// </summary>
    public static ISessionGuest SessionGuest() =>
        CurrentGuests() is { } opener ? OwnedGuestOf(opener) : new VisitingGuest();

    /// <summary>The guest of a session a running test is opening: <paramref name="made"/> for a context the test made, else a <c>launch()</c> session, told under the next <c>launch-N</c>. Upstream's <c>ownedGuest</c>.</summary>
    public static IOwnedGuest OwnedGuestOf(IAttemptGuests opener, MadeGuest? made = null) =>
        new OwnedGuest(opener, made);

    // The screenshot handoffs in flight, which closing the session waits for.
    private sealed class PendingScreenshots
    {
        private readonly Lock _gate = new();
        private readonly HashSet<Task> _pending = [];

        public void Track(Task? work)
        {
            if (work is null)
            {
                return;
            }

            lock (_gate)
            {
                _pending.Add(work);
            }

            _ = work.ContinueWith(
                finished =>
                {
                    lock (_gate)
                    {
                        _pending.Remove(finished);
                    }
                },
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default
            );
        }

        public async Task SettleAsync()
        {
            while (true)
            {
                Task[] pending;
                lock (_gate)
                {
                    pending = [.. _pending];
                }

                if (pending.Length == 0)
                {
                    return;
                }

                await Task.WhenAll(pending).ConfigureAwait(false);
            }
        }
    }

    private sealed class OwnedGuest : IOwnedGuest
    {
        private readonly IAttemptGuests _opener;
        private readonly IGuestSeat<IGuestSession, IGuestSteps> _seat;
        private readonly PendingScreenshots _screenshots = new();
        private IGuestSteps? _steps;

        public OwnedGuest(IAttemptGuests opener, MadeGuest? made)
        {
            _opener = opener;
            _seat = opener.Session(made);
        }

        public bool Attached => Volatile.Read(ref _steps) is not null;

        public Task<T> Opening<T>(Task<T> work)
        {
            var fork = OpeningAsync(work);
            _seat.Wait(fork);
            return fork;
        }

        // The caller's fork of the opening: its rejection is the caller's to meet, so the attempt remembers it in case nobody does. An opening the
        // attempt cancelled was given up on already (Failed), and is not remembered.
        private async Task<T> OpeningAsync<T>(Task<T> work)
        {
            try
            {
                return await work.ConfigureAwait(false);
            }
            catch (Exception cause)
            {
                if (!_seat.Signal.IsCancellationRequested)
                {
#pragma warning disable CA1031 // The opening's rejection is remembered whole, whatever it is.
                    _opener.OpeningFailed(cause);
#pragma warning restore CA1031
                }

                throw;
            }
        }

        public bool RecordsVideo => _opener.Video;

        public CancellationToken Signal => _seat.Signal;

        public void Failed(Exception error)
        {
            if (_seat.Signal.IsCancellationRequested)
            {
                _opener.GaveUp(error);
            }
            else
            {
                // The caller meets this rejection, so nothing of the opening is left running in the test.
                _seat.Release();
            }
        }

        public void Mirror(StepProgress progress, StepRecord record) =>
            Volatile.Read(ref _steps)?.Progress(progress, record);

        public bool Attach(IGuestSession session)
        {
            var steps = _seat.Take(session);
            Volatile.Write(ref _steps, steps);
            return steps is not null;
        }

        public void Screenshot(SessionScreenshot capture) =>
            _screenshots.Track(Volatile.Read(ref _steps)?.ScreenshotAsync(capture));

        public void Recording(SessionRecording capture) =>
            _screenshots.Track(Volatile.Read(ref _steps)?.RecordingAsync(capture));

        public void RecordingLink(SessionRecordingLink link) =>
            _screenshots.Track(Volatile.Read(ref _steps)?.RecordingLinkAsync(link));

        public void Download(SessionDownload capture) =>
            _screenshots.Track(Volatile.Read(ref _steps)?.DownloadAsync(capture));

        public void Verified(int index) => Volatile.Read(ref _steps)?.Verified(index);

        public int? Placed(int index) => Volatile.Read(ref _steps)?.Placed(index);

        public Task SettleScreenshotsAsync() => _screenshots.SettleAsync();

        public async Task VideosAsync(IReadOnlyList<SessionVideo> recordings)
        {
            foreach (var recording in recordings)
            {
                if (Volatile.Read(ref _steps) is { } steps)
                {
                    await steps.VideoAsync(recording).ConfigureAwait(false);
                }
            }
        }
    }

    private sealed class VisitingGuest : ISessionGuest
    {
        private readonly Lock _gate = new();
        private readonly PendingScreenshots _screenshots = new();
        private IGuestSession? _session;

        // The test the session last started a step in, and where that test takes its steps.
        private (IAttemptGuests? Guests, IGuestSteps? Steps) _visited;

        public bool RecordsVideo => false;

        public CancellationToken Signal => CancellationToken.None;

        public void Failed(Exception error) { }

        public Task<T> Opening<T>(Task<T> work) => work;

        public void Mirror(StepProgress progress, StepRecord record)
        {
            IGuestSteps? steps;
            lock (_gate)
            {
                if (progress.Phase == StepProgressPhase.Start)
                {
                    var guests = CurrentGuests();
                    if (!ReferenceEquals(guests, _visited.Guests))
                    {
                        _visited = (guests, _session is null ? null : guests?.Visit(_session.Root));
                    }
                }

                steps = _visited.Steps;
            }

            steps?.Progress(progress, record);
        }

        public void Screenshot(SessionScreenshot capture)
        {
            IGuestSteps? steps;
            lock (_gate)
            {
                steps = _visited.Steps;
            }

            _screenshots.Track(steps?.ScreenshotAsync(capture));
        }

        public void Recording(SessionRecording capture) => _screenshots.Track(VisitedSteps()?.RecordingAsync(capture));

        public void RecordingLink(SessionRecordingLink link) =>
            _screenshots.Track(VisitedSteps()?.RecordingLinkAsync(link));

        public void Download(SessionDownload capture) => _screenshots.Track(VisitedSteps()?.DownloadAsync(capture));

        private IGuestSteps? VisitedSteps()
        {
            lock (_gate)
            {
                return _visited.Steps;
            }
        }

        public Task SettleScreenshotsAsync() => _screenshots.SettleAsync();

        public bool Attach(IGuestSession session)
        {
            lock (_gate)
            {
                _session = session;
            }

            return true;
        }

        public Task VideosAsync(IReadOnlyList<SessionVideo> recordings) => Task.CompletedTask;
    }
}
