// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using Microsoft.Playwright;

namespace E2E.Engine;

/// <summary>
/// The video half of the engine (upstream <c>attempt-session.ts</c> <c>startVideo</c> and <c>collectVideo</c>, and the
/// surface's <c>startVideo</c> and <c>stopVideo</c>): an attempt that records video records the provider's own recording of
/// its browser when the provider records, and the screencast of its page otherwise.
/// </summary>
public sealed partial class WebEngineAdapter
{
    /// <summary>Where and how a session records video: the attempt's artifact directory, the provider's recording if any, and the screencast options.</summary>
    private sealed record VideoSetup(
        string? ArtifactsDir,
        Func<CancellationToken, Task<LeaseRecording?>>? Record,
        WebScreencastOptions? Screencast
    );

    private VideoSetup VideoSetupOf(EngineStartOptions options, LeaseScope? lease, object handle) =>
        new(
            options.ArtifactsDir,
            // Upstream's `this.lease !== undefined || !worker.shares(this)`: an attempt's own persistent lease records
            // whichever handle opened first, and in worker scope only the first open handle records the shared browser.
            lease is not null
            && (lease.Connect?.ReconnectEndpoint is not null || !Shares(handle))
                ? lease.Recorder()
                : null,
            _options.Screencast
        );

    private sealed partial class WebSession
    {
        private IAttemptVideo? _video;

        /// <summary>The engine's own directory, below the attempt's, that a recording is written into until the session is disposed.</summary>
        private const string VideoScratch = "engine";

        /// <summary>Removes what the engine recorded into its own directory; the session has copied it by now.</summary>
        private void DeleteVideoScratch()
        {
            if (Video?.ArtifactsDir is not { } attemptDir)
            {
                return;
            }

            try
            {
                Directory.Delete(Path.Combine(attemptDir, VideoScratch), recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // A directory that cannot be removed is left; the attempt's own files are what the report names.
                System.Diagnostics.Debug.WriteLine(ex.Message);
            }
        }

        /// <summary>How the session records video. Null for a session started without an artifact directory.</summary>
        public VideoSetup? Video { get; init; }

        public Task StartVideoAsync(CancellationToken cancellationToken) =>
            StartVideoAsync(OperationContext.Test, cancellationToken);

        /// <summary>
        /// Upstream's <c>artifacts.startVideo</c> bounded by <paramref name="context"/>'s timeout. Arms without opening a tab: the
        /// first page the attempt opens attaches its recorder before navigation.
        /// </summary>
        public Task StartVideoAsync(OperationContext context, CancellationToken cancellationToken) =>
            GuardAsync("video", cancellationToken, async () =>
            {
                var budget = Budget("video", cancellationToken, context.Timeout);
                var setup = Video;
                // The engine's own directory: the session streams what is recorded from it into the attempt's folder, and the dispose removes it.
                var dir = (setup?.ArtifactsDir is { } attemptDir ? Path.Combine(attemptDir, VideoScratch) : null)
                    ?? throw new EngineException(
                        EngineErrorCodes.InvalidState,
                        "video needs the attempt's artifact directory; start the session with EngineStartOptions.ArtifactsDir"
                    );
                using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetime.Token);
                var token = linked.Token;
                try
                {
                    var page = _page;

                    // An attempt may start and stop more than once, never overlapping: the recorder the first start made records again.
                    if (_video is { } again)
                    {
                        await budget.WithinAsync(again.ArmAsync(page, token)).ConfigureAwait(false);
                        return;
                    }

                    if (setup!.Record is { } record)
                    {
                        var provided = new ProviderVideo(record, dir);
                        await budget.WithinAsync(provided.ArmAsync(page, token)).ConfigureAwait(false);
                        if (provided.IsRecording)
                        {
                            _video = provided;
                            return;
                        }
                    }

                    var screencast = new VideoRecorder(dir, setup!.Screencast);
                    var arming = screencast.ArmAsync(page, token);
                    try
                    {
                        await budget.WithinAsync(arming).ConfigureAwait(false);
                    }
                    catch
                    {
                        // A start given up on may still begin: nothing else would stop that recording.
                        _ = arming
                            .ContinueWith(
                                _ => screencast.AbandonAsync(CancellationToken.None),
                                CancellationToken.None,
                                TaskContinuationOptions.None,
                                TaskScheduler.Default
                            )
                            .Unwrap();
                        throw;
                    }

                    _video = screencast;
                }
                catch (OperationCanceledException ex) when (token.IsCancellationRequested)
                {
                    throw new EngineException(EngineErrorCodes.Cancelled, "video cancelled", retryable: false, ex);
                }
                catch (Exception ex) when (WebErrors.IsPlaywright(ex))
                {
                    throw WebErrors.Translate(ex, "video");
                }
            });

        /// <summary>
        /// Collects this attempt's video, independently of a failed connection: a recording is stopped on its own, and a
        /// caller that gives up leaves a stop already under way to finish.
        /// </summary>
        public Task<IReadOnlyList<VideoSegment>> StopVideoAsync(CancellationToken cancellationToken) =>
            StopVideoAsync(OperationContext.Test, cancellationToken);

        /// <summary>Upstream's <c>artifacts.stopVideo</c> bounded by <paramref name="context"/>'s timeout.</summary>
        public async Task<IReadOnlyList<VideoSegment>> StopVideoAsync(
            OperationContext context,
            CancellationToken cancellationToken
        )
        {
            if (_video is not { } video)
            {
                return [];
            }

            var budget = Budget("video", cancellationToken, context.Timeout);

            try
            {
                return await budget
                    .WithinAsync(video.StopAsync(cancellationToken).WaitAsync(cancellationToken))
                    .ConfigureAwait(false);
            }
            catch (EngineException ex) when (ex.Code == EngineErrorCodes.OperationTimeout)
            {
                // The budget ended the wait, not the stop: the stop keeps running (as above), so the recorder is let go and a later start records afresh.
                _video = null;
                throw;
            }
            catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested)
            {
                throw new EngineException(EngineErrorCodes.Cancelled, "video cancelled", retryable: false, ex);
            }
            catch (Exception ex) when (WebErrors.IsPlaywright(ex))
            {
                throw WebErrors.Translate(ex, "video");
            }
        }

        internal void SetVideo(IAttemptVideo video) => _video = video;

        private Task VideoPageOpenedAsync(IPage page) => _video?.PageOpenedAsync(page) ?? Task.CompletedTask;

        private Task VideoPageClosingAsync() => _video?.PageClosingAsync() ?? Task.CompletedTask;

        private Task VideoPageClosedAsync() => _video?.PageClosedAsync() ?? Task.CompletedTask;

        /// <summary>Ends a recording the attempt never collected, within the cleanup timeout; nothing it recorded is reported.</summary>
        private async Task AbandonVideoAsync()
        {
            if (_video is not { } video)
            {
                return;
            }

            using var budget = new CancellationTokenSource(E2EDefaults.CleanupTimeout);
            await video
                .AbandonAsync(budget.Token)
                .WaitAsync(budget.Token)
                .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }
}
