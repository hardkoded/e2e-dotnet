// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.Json.Nodes;
using E2E.Engine;

namespace E2E.Mobile;

internal sealed partial class MobileSurface
{
    /// <summary>What the worker records its device through when its provider records: the provider, and the lease the slot rides.</summary>
    private readonly LeaseRecorder? _leaseRecorder;

    /// <summary>One recording of the device: agent-device's screen recording, or the device provider's own. Held by the worker, across attempts.</summary>
    internal abstract class Recording
    {
        /// <summary>The directory of its own, below the engine's, this recording is written into: a later recording never replaces the file an earlier segment's <see cref="Blob"/> reads.</summary>
        public abstract string Dir { get; }

        /// <summary>The stop in flight, if any.</summary>
        public abstract Task? Pending { get; }
    }

    /// <summary>agent-device's screen recording: where its file lands, and when the device confirmed it was on.</summary>
    internal sealed class ScreenRecording(string dir, string absolute, string startedAt) : Recording
    {
        public override string Dir { get; } = dir;

        public string Absolute { get; } = absolute;

        public override Task? Pending => Stopping;

        public string StartedAt { get; set; } = startedAt;

        /// <summary>Whether the start made a session of its own, which the stop ends: a stop after an Android reboot does not say so (upstream's <c>recordOnlySession</c>).</summary>
        public bool RecordOnlySession { get; set; }

        /// <summary>The stop in flight, shared: it outlives a caller's cancelled wait, and its result with it (upstream's <c>stopping</c>).</summary>
        public Task<JsonNode?>? Stopping { get; set; }

        /// <summary>
        /// Set when the daemon answered the start with a failure, not when the start was abandoned or its reply was lost. The device may
        /// have begun recording before the step that failed, so the recording stays marked; a stop the device then answers with
        /// <c>no active recording</c> confirms it refused.
        /// </summary>
        public volatile bool StartFailed;

        /// <summary>Set once the device confirms the recording started, so attached sessions never stop someone else's recording.</summary>
        public volatile bool Confirmed;

        /// <summary>The start request once dispatched on an attached session, settled either way (upstream's <c>starting</c>).</summary>
        public Task? Starting { get; set; }
    }

    /// <summary>The engine's own directory, below the attempt's, a recording is written into until the attempt ends.</summary>
    private const string VideoScratch = "engine";

    /// <summary>Every recording started in this attempt, whose stops the removal of the engine's directory waits for (upstream's <c>handle.recordings</c>).</summary>
    private readonly List<Recording> _recordings = [];

    /// <summary>Guards <see cref="_stopCallers"/> and the flags that decide when the recordings' files go.</summary>
    private readonly object _scratchGate = new();

    /// <summary>The <see cref="StopVideoAsync"/> calls in flight: the recordings' files stay for them.</summary>
    private int _stopCallers;

    /// <summary>Set when the attempt's cleanup began while a stop caller waited: that caller reads its <see cref="Blob"/> before the files go.</summary>
    private bool _graceOwed;

    /// <summary>Set when the stops settled while a stop caller still waited: the last one to leave schedules the removal.</summary>
    private bool _deleteWhenIdle;

    /// <summary>How long the files of a recording stay after the last caller waiting on its stop left, for that caller to read its <see cref="Blob"/>.</summary>
    private static readonly TimeSpan BlobReadGrace = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Removes this attempt's recording directories once every recording's stop still running has settled and no <see cref="StopVideoAsync"/>
    /// caller waits on one (upstream's <c>discardVideos</c>). A cleanup budget that expired leaves a stop finalizing into the directory, so
    /// the removal waits for it without extending the caller's budget; a caller still waiting for that stop reads its <see cref="Blob"/> first.
    /// </summary>
    private void DeleteVideoScratchOnceStopsSettle()
    {
        Task[] pending;
        lock (_scratchGate)
        {
            _graceOwed = _stopCallers > 0;
            pending = [.. _recordings.Select(recording => recording.Pending).OfType<Task>().Where(t => !t.IsCompleted)];
        }

        if (pending.Length == 0)
        {
            StopsSettled();
            return;
        }

        _ = Task.WhenAll(pending)
            .ContinueWith(
                _ => StopsSettled(),
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default
            );
    }

    private void StopsSettled()
    {
        bool grace;
        lock (_scratchGate)
        {
            if (_stopCallers > 0)
            {
                _deleteWhenIdle = true;
                return;
            }

            grace = _graceOwed;
        }

        if (grace)
        {
            DeleteAfterGrace();
            return;
        }

        DeleteVideoScratch();
    }

    /// <summary>A stop caller left: the last one, with the removal waiting for it, leaves the files for the grace.</summary>
    private void ReleaseStopCaller()
    {
        lock (_scratchGate)
        {
            if (--_stopCallers != 0 || !_deleteWhenIdle)
            {
                return;
            }

            _deleteWhenIdle = false;
        }

        DeleteAfterGrace();
    }

    private void DeleteAfterGrace() =>
        _ = Task.Delay(BlobReadGrace)
            .ContinueWith(
                _ =>
                {
                    lock (_scratchGate)
                    {
                        _graceOwed = false;
                    }

                    StopsSettled();
                },
                CancellationToken.None,
                TaskContinuationOptions.None,
                TaskScheduler.Default
            );

    /// <summary>
    /// Removes what this attempt's recordings wrote into their own directories; the session has copied it by now. The engine's directory
    /// is shared with the attempts after this one, so it goes only once empty.
    /// </summary>
    private void DeleteVideoScratch()
    {
        if (_artifactsDir is null)
        {
            return;
        }

        Recording[] mine;
        lock (_scratchGate)
        {
            mine = [.. _recordings];
        }

        foreach (var recording in mine)
        {
            if (recording is LeaseRecording lease)
            {
                lease.Discarded = true;
            }

            TryDelete(recording.Dir, recursive: true);
        }

        TryDelete(Path.Combine(_artifactsDir, VideoScratch), recursive: false);
    }

    private static void TryDelete(string dir, bool recursive)
    {
        try
        {
            Directory.Delete(dir, recursive);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A directory that cannot be removed is left; the attempt's own files are what the report names.
            System.Diagnostics.Debug.WriteLine(ex.Message);
        }
    }

    /// <summary>The device provider's recording of the leased device, as its <c>RecordAsync</c> is starting it or started it.</summary>
    internal sealed class LeaseRecording(LeaseRecorder recorder, string dir, Task<ProviderRecording?> started)
        : Recording
    {
        public LeaseRecorder Recorder { get; } = recorder;

        public override string Dir { get; } = dir;

        public override Task? Pending => Stopping;

        public Task<ProviderRecording?> Started { get; } = started;

        /// <summary>The stop in flight, shared: a retry while a stop that ran out of budget is still running waits for it instead of stopping twice.</summary>
        public Task<VideoSegment?>? Stopping { get; set; }

        /// <summary>Set once its handle closed and removed the directory: a later stop writes it again, so removes it once settled (upstream's <c>discarded</c>).</summary>
        public volatile bool Discarded;
    }

    /// <summary>What a worker records its device through when its provider records: the provider, and the lease the slot rides.</summary>
    internal sealed record LeaseRecorder(
        IDeviceProvider Provider,
        DeviceLease Lease,
        string RunId,
        string TargetName,
        string AttemptId,
        IReadOnlyDictionary<string, string?> Env
    );

    /// <summary>A provider's recording that tells the session once its stop is confirmed, before what the provider wrote is checked.</summary>
    private sealed class ConfirmedRecording(ProviderRecording inner, Action stopped) : ProviderRecording
    {
        public override DateTimeOffset StartedAt => inner.StartedAt;

        public override async Task<ProviderRecordingResult> StopAsync(
            ProviderRecordingStopContext context,
            CancellationToken cancellationToken
        )
        {
            var result = await inner.StopAsync(context, cancellationToken).ConfigureAwait(false);
            stopped();
            return result;
        }
    }

    /// <summary>
    /// Asks the device to record its screen into the attempt directory. The recording is the plain screen unless
    /// <see cref="MobileOptions.VideoTouches"/> is <c>true</c>: agent-device draws its touch indicator while the recording
    /// stops, a pass that counts against the attempt's cleanup budget and is wasted on a video the run then discards. A
    /// device provider that records its devices records the attempt instead, when the slot rides one of its leases.
    /// </summary>
    public async Task StartVideoAsync(CancellationToken cancellationToken)
    {
        // The engine's own directory, below the attempt's: the session streams the recording from it into the attempt's folder, and the attempt's end removes it.
        var scratch = Path.Combine(
            _artifactsDir
                ?? throw DeviceSupport.InvalidState(
                    "startVideo outside an attempt: start the session with an artifact directory"
                ),
            VideoScratch
        );
        if (_worker.Recording is not null)
        {
            throw DeviceSupport.InvalidState("a video is already recording");
        }

        if (
            _leaseRecorder is { } recorder
            && await StartLeaseRecordingAsync(RecordingDir(scratch), recorder, cancellationToken).ConfigureAwait(false)
        )
        {
            return;
        }

        var dir = RecordingDir(scratch);
        var absolute = Path.Combine(dir, "video.mp4");
        Directory.CreateDirectory(dir);

        // Marked before the device is asked: a start that outlives its budget still records, and closing the session must be able to stop it.
        if (cancellationToken.IsCancellationRequested)
        {
            throw DeviceSupport.Cancelled("start video recording cancelled");
        }

        var recording = new ScreenRecording(dir, absolute, Now());
        _worker.Recording = recording;
        Track(recording);

        // The whole screen: an app scope refuses to start while no app is open, before app.open() and after closeApp().
        // On an attached session, device selectors are omitted so a closed owner session fails instead of creating a recordOnlySession.
        var attached = IsAttached;
        var dispatched = false;
        (string, JsonNode?)[] properties =
        [
            ("action", JsonValue.Create("start")),
            ("path", JsonValue.Create(absolute)),
            ("quality", JsonValue.Create("medium")),
            ("recordingScope", JsonValue.Create("device")),
            ("hideTouches", Options.VideoTouches ? null : JsonValue.Create(true)),
        ];
        var request = attached ? DeviceArgs.Of(properties) : Selection.ToArgs(properties);

        JsonNode? started;
        try
        {
            started = await CommandAsync(
                    "start video recording",
                    (client, token) =>
                    {
                        dispatched = true;
                        if (!attached)
                        {
                            return client.CallAsync(DeviceMethods.RecordingRecord, request, token);
                        }

                        // On an attached session the request outlives a caller that leaves: the device may confirm it later, and then the
                        // recording is ours to stop. A refused start (the owner is already recording) clears the mark, so cleanup never stops
                        // someone else's recording.
                        var pending = ConfirmAttachedStartAsync(
                            client.CallAsync(DeviceMethods.RecordingRecord, request, CancellationToken.None),
                            recording
                        );
                        recording.Starting = pending.ContinueWith(
                            static _ => { },
                            CancellationToken.None,
                            TaskContinuationOptions.ExecuteSynchronously,
                            TaskScheduler.Default
                        );
                        return pending;
                    },
                    cancellationToken
                )
                .ConfigureAwait(false);
        }
        catch (Exception cause)
        {
            var sent = DeviceErrors.DaemonRequestSent(cause);
            if (!dispatched || sent == false)
            {
                // Nothing reached the device, so there is no recording to stop.
                ClearRecording(_worker, recording);
                TryDelete(dir, recursive: true);
                lock (_scratchGate)
                {
                    _recordings.Remove(recording);
                }
            }
            else if (!cancellationToken.IsCancellationRequested && sent is null)
            {
                // The daemon answered the start with a failure, which is not proof the device refused: it adopts the native recording
                // before steps that can still fail. A stop settles which it was.
                recording.StartFailed = true;
            }

            // A dispatched start stays marked for close and a later stop: one abandoned to a timeout, a cancellation or an unread
            // reply may yet land.
            throw;
        }

        // The device confirmed: it is recording from about now.
        Confirm(recording, started);
    }

    /// <summary>Marks a recording the device confirmed: it is recording from about now, and a stop ends the session a start made of its own, if it did.</summary>
    private static void Confirm(ScreenRecording recording, JsonNode? started)
    {
        recording.Confirmed = true;
        recording.StartedAt = Now();
        recording.RecordOnlySession =
            started is JsonObject { } data
            && data["recordOnlySession"] is JsonValue only
            && only.TryGetValue<bool>(out var recordOnly)
            && recordOnly;
    }

    /// <summary>
    /// The start request of an attached session, confirmed whenever the device answers, even after the caller timed out. A refused start
    /// clears the mark, so cleanup can never stop someone else's recording.
    /// </summary>
    private async Task<JsonNode?> ConfirmAttachedStartAsync(Task<JsonNode?> request, ScreenRecording recording)
    {
        try
        {
            var result = await request.ConfigureAwait(false);
            Confirm(recording, result);
            return result;
        }
        catch (Exception)
        {
            ClearRecording(_worker, recording);
            throw;
        }
    }

    /// <summary>A directory of its own for one recording, below the engine's.</summary>
    private static string RecordingDir(string scratch) =>
        Path.Combine(scratch, Guid.NewGuid().ToString("N").Substring(0, 8));

    private void Track(Recording recording)
    {
        lock (_scratchGate)
        {
            _recordings.Add(recording);
        }
    }

    /// <summary>Stops the recording and returns its one segment, or none when the device wrote nothing.</summary>
    public async Task<IReadOnlyList<VideoSegment>> StopVideoAsync(CancellationToken cancellationToken)
    {
        lock (_scratchGate)
        {
            _stopCallers++;
        }

        try
        {
            return await StopRecordingAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            ReleaseStopCaller();
        }
    }

    private async Task<IReadOnlyList<VideoSegment>> StopRecordingAsync(CancellationToken cancellationToken)
    {
        if (_worker.Recording is LeaseRecording lease)
        {
            return await StopLeaseRecordingAsync(_worker, lease, cancellationToken).ConfigureAwait(false) is { } segment
                ? [segment]
                : [];
        }

        if (_worker.Recording is not ScreenRecording video)
        {
            return [];
        }

        // On an attached session, a start the device never confirmed may be the owner's own recording.
        if (IsAttached && !video.Confirmed)
        {
            return [];
        }

        var result = await StopScreenRecordingAsync(video, cancellationToken).ConfigureAwait(false);

        // The device may finalize the file under a path of its own choosing. The artifact must live where the attempt directory expects it.
        var written = Text(result?["outPath"]) ?? video.Absolute;
        if (written != video.Absolute && File.Exists(written))
        {
            File.Move(written, video.Absolute, overwrite: true);
        }

        return File.Exists(video.Absolute)
            ? [new VideoFile { Data = Blob.OpenAsBlob(video.Absolute, "video/mp4"), StartedAt = video.StartedAt }]
            : [];
    }

    /// <summary>
    /// Stops the device's screen recording. A device-scope recording started with no session made one of its own,
    /// and stopping it ends that session, whatever the test opened in it since, so the session is then as
    /// <see cref="CloseAppAsync"/> leaves it.
    /// </summary>
    private Task<JsonNode?> StopScreenRecordingAsync(ScreenRecording video, CancellationToken cancellationToken) =>
        DeviceErrors.RunCommandAsync(
            "stop video recording",
            _ =>
            {
                if (video.Stopping is { } existing)
                {
                    return existing;
                }

                // Held back until this task is stored, so a stop that fails at once cannot leave a stale one behind it.
                var stored = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                var stopping = Track(StopSharedAsync(video, stored.Task));
                video.Stopping = stopping;
                stored.SetResult();
                return stopping;
            },
            cancellationToken,
            _where
        );

    /// <summary>
    /// The one stop request of a screen recording. It runs on its own, not under a caller's token, so a caller that leaves does not
    /// cancel it. A stop that fails is dropped, so the next caller or the attempt's cleanup sends it again.
    /// </summary>
    private async Task<JsonNode?> StopSharedAsync(ScreenRecording video, Task stored)
    {
        // Held back until the caller stored this task, so a stop that fails at once cannot leave a stale one.
        await stored.ConfigureAwait(false);
        try
        {
            var result = await CommandAsync(
                    "stop video recording",
                    DeviceMethods.RecordingRecord,
                    IsAttached
                        ? DeviceArgs.Of(("action", JsonValue.Create("stop")))
                        : Selection.ToArgs(("action", JsonValue.Create("stop"))),
                    CancellationToken.None
                )
                .ConfigureAwait(false);
            ClearRecording(_worker, video);
            if (
                video.RecordOnlySession
                || (
                    result is JsonObject { } data
                    && data["recordOnlySession"] is JsonValue only
                    && only.TryGetValue<bool>(out var recordOnly)
                    && recordOnly
                )
            )
            {
                ScreenReplaced();
            }

            return result;
        }
        catch (Exception cause) when (video.StartFailed && DeviceErrors.IsNoActiveRecording(cause))
        {
            // A failed start with nothing to stop was a refusal: forgotten, so the next start is not refused for it.
            ClearRecording(_worker, video);
            return null;
        }
        catch (Exception)
        {
            video.Stopping = null;
            throw;
        }
    }

    /// <summary>
    /// Starts the device provider's recording of the leased device. Marked the moment <c>RecordAsync</c> is called, before it settles, as
    /// the screen recording is before its start command: a start that outlives its budget may still come up, and closing the session then
    /// stops it. False when the provider records nothing, which leaves the recording to agent-device.
    /// </summary>
    private async Task<bool> StartLeaseRecordingAsync(
        string dir,
        LeaseRecorder recorder,
        CancellationToken cancellationToken
    )
    {
        var context = new ProviderRecordContext
        {
            RunId = recorder.RunId,
            TargetName = recorder.TargetName,
            AttemptId = recorder.AttemptId,
            Env = recorder.Env,
        };
        var started = DeviceProviders.RecordLeaseAsync(recorder.Provider, recorder.Lease, context, cancellationToken);
        var video = new LeaseRecording(recorder, dir, started);

        // Read, so a start that fails after its caller gave up is not left unobserved.
        _ = started.ContinueWith(
            static settled => settled.Exception,
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default
        );
        _worker.Recording = video;
        Track(video);
        try
        {
            if (await started.WaitAsync(cancellationToken).ConfigureAwait(false) is not null)
            {
                return true;
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The start outlived the caller's budget: it stays marked, so a recording that comes up anyway is stopped when the session closes.
            throw DeviceSupport.Cancelled("start video recording cancelled");
        }
        catch (Exception)
        {
            // A start that failed leaves nothing recording.
            ClearRecording(_worker, video);
            throw;
        }

        // The provider records nothing here.
        ClearRecording(_worker, video);
        return false;
    }

    /// <summary>
    /// Ends the provider's recording as the attempt's one segment, a file in its <c>video</c> directory or a link. Null when the provider
    /// recorded nothing. Shared by every caller: a stop in flight is waited for, not sent twice, and a stop that fails is dropped, so the next
    /// caller sends it again (upstream's <c>stopLeaseRecording</c>, with its <c>stopping</c>).
    /// </summary>
    internal static async Task<VideoSegment?> StopLeaseRecordingAsync(
        DeviceWorker worker,
        LeaseRecording video,
        CancellationToken cancellationToken
    )
    {
        var stopping = video.Stopping;
        if (stopping is null)
        {
            stopping = StopSharedAsync();
            video.Stopping = stopping;

            // Cleared once settled, after the field holds the task, so a stop that finishes at once cannot leave a stale one.
            _ = stopping.ContinueWith(
                settled =>
                {
                    // Read, so a stop that fails after its caller gave up is not left unobserved.
                    _ = settled.Exception;
                    if (ReferenceEquals(video.Stopping, stopping))
                    {
                        video.Stopping = null;
                    }
                },
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default
            );
        }

        try
        {
            return await stopping.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw DeviceSupport.Cancelled("stop video recording cancelled");
        }

        async Task<VideoSegment?> StopSharedAsync()
        {
            var recording = await video.Started.ConfigureAwait(false);
            if (recording is null)
            {
                return null;
            }

            try
            {
                return await ProviderRecordings
                    .StopProviderRecordingAsync(
                        new ConfirmedRecording(recording, () => ClearRecording(worker, video)),
                        new ProviderRecordingTarget
                        {
                            Dir = video.Dir,
                            Provider = $"device provider \"{video.Recorder.Provider.Name}\"",
                            LeaseId = video.Recorder.Lease.Id,
                        },
                        cancellationToken
                    )
                    .ConfigureAwait(false);
            }
            finally
            {
                if (video.Discarded)
                {
                    TryDelete(video.Dir, recursive: true);
                }
            }
        }
    }

    /// <summary>Clears the worker's marked recording once it is confirmed stopped, or reset. Only the recording still marked is cleared.</summary>
    internal static void ClearRecording(DeviceWorker worker, Recording video)
    {
        if (worker.Recording == video)
        {
            worker.Recording = null;
        }
    }

    /// <summary>
    /// Stops the screen recording an attached worker started and the device confirmed, on its own client with no device selector (the
    /// session is the user's, and a selector could open a session of its own). A stop already in flight is waited for, not sent twice.
    /// </summary>
    [SlopwatchSuppress("SW003", "A shared stop that failed is sent again right below, with the caller's own token")]
    internal static async Task StopAttachedRecordingAsync(
        DeviceWorker worker,
        ScreenRecording video,
        CancellationToken cancellationToken
    )
    {
        var client = worker.Client
            ?? throw DeviceSupport.InvalidState("the worker has no device client to stop its recording on");
        if (video.Stopping is { } pending)
        {
            try
            {
                await pending.WaitAsync(cancellationToken).ConfigureAwait(false);
                ClearRecording(worker, video);
                return;
            }
            catch (Exception) when (!cancellationToken.IsCancellationRequested)
            {
                // The shared stop failed: it is sent again below.
            }
        }

        await client
            .CallAsync(
                DeviceMethods.RecordingRecord,
                DeviceArgs.Of(("action", JsonValue.Create("stop"))),
                cancellationToken
            )
            .ConfigureAwait(false);
        ClearRecording(worker, video);
    }

    /// <summary>Stops a provider's recording the worker never collected, best effort. Whatever stops it, the close goes on.</summary>
    internal static async Task StopLeaseQuietlyAsync(
        DeviceWorker worker,
        LeaseRecording video,
        CancellationToken cancellationToken
    )
    {
        try
        {
            await StopLeaseRecordingAsync(worker, video, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // The session is going away either way.
        }
    }

    /// <summary>
    /// Stops a recording the worker never collected, on the client that is closing. A stop already in flight is waited for, not sent
    /// twice, and sent again only if it failed. Whatever stops it, the close goes on.
    /// </summary>
    internal static async Task StopQuietlyAsync(
        IDeviceClient client,
        JsonObject stopArgs,
        ScreenRecording video,
        CancellationToken cancellationToken
    )
    {
        try
        {
            if (video.Stopping is { } pending)
            {
                try
                {
                    await pending.WaitAsync(cancellationToken).ConfigureAwait(false);
                    return;
                }
                catch (Exception) when (!cancellationToken.IsCancellationRequested)
                {
                    // The shared stop failed: it is sent again below.
                }
            }

            await client.CallAsync(DeviceMethods.RecordingRecord, stopArgs, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // The session is going away either way.
        }
    }

    private static string Now() =>
        DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
}
