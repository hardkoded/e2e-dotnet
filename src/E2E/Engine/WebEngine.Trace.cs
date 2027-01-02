// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;
using Microsoft.Playwright;

namespace E2E.Engine;

/// <summary>
/// The trace half of the engine (upstream <c>surface.ts</c>: <c>startAttempt</c> builds the <c>TraceFeed</c> and installs the app log,
/// and <c>acted</c> and <c>navigating</c> feed them): what an attempt tells its trace. The app log is <see cref="AppLog"/>.
/// </summary>
public sealed partial class WebEngineAdapter
{
    private sealed partial class WebSession
    {
        // What the attempt tells its trace beside the app log; null for a session started without a harness to tell.
        private TraceFeed? _trace;

        // The harness's sinks for what the app did on its own. A persistent session installs its app log before it knows them.
        private volatile Action<AppLogEntry>? _appLog;
        private volatile Action<string>? _navigation;

        // What the attempt takes a finished download for its report; null when the attempt keeps no report.
        private volatile Func<EngineDownload, Task>? _download;

        // Where the failures of the handlers nobody awaits go, as `error` events; null when the harness hears none.
        private volatile Action<EngineEvent>? _onEvent;

        // One entry per navigation the engine has in flight: the app log leaves the tab's navigation to the step that asked for it, and
        // the entry is set to the URL of a document request a test route aborted during it.
        private readonly List<RouteAbortWatch> _navigationAborts = [];

        // Whether the attempt keeps a trace, which is what makes the network trace tell successful requests and read error bodies.
        private volatile bool _traced;

        // Upstream's networkTraces: one per context, drained when the attempt settles.
        private readonly System.Collections.Concurrent.ConcurrentDictionary<
            IBrowserContext,
            NetworkTraceHandle
        > _networkTraces = new();

        // A request the app made goes to the harness as an event; a session started with only an app log gets the line of a failed one.
        private void ReportNetwork(EngineEvent.Network network)
        {
            if (_onEvent is { } tell)
            {
                tell(network);
            }
            else if (network.Error is not null || network.Status >= 400)
            {
                _appLog?.Invoke(global::E2E.AppLogRoute.AppLogEntryOf(network));
            }
        }

        /// <summary>Opens the attempt's trace feed over the sinks the harness handed <paramref name="options"/>.</summary>
        internal WebSession TraceTo(EngineStartOptions options)
        {
            _trace = new TraceFeed(options.Screen, options.Environment, OpenPage, CaptureScreenAsync, _seams.Clock);
            _appLog = options.AppLog;
            _navigation = options.Navigation;
            _download = options.Download;
            _onEvent = options.OnEvent;
            _traced = options.Screen is not null;
            return this;
        }

        /// <summary>
        /// The attempt's open page, or null, for a reader beside the test (the trace): unlike <see cref="Page"/>, it never throws.
        /// </summary>
        private IPage? OpenPage() =>
            (_scope.Value?.Page ?? _request.Value?.Target?.Page ?? _page) is { IsClosed: false } page ? page : null;

        /// <summary>
        /// Captures the page as an observation without publishing it: the refs, frames, and twins the test and the model act on
        /// stay as the last real observation left them, in the page too.
        /// </summary>
        private async Task<Observation> CaptureScreenAsync(OperationBudget budget)
        {
            var page = OpenPage() ?? throw new EngineException(EngineErrorCodes.InvalidState, "no app page is open");
            var walk = new FrameWalk { Publish = false, Site = Site };
            var roots = await CollectAsync(page.MainFrame, walk, budget, framePath: []).ConfigureAwait(false) ?? [];
            // The location the read decided, as the observation's (upstream's captured.location).
            var url = walk.Location ?? page.Url;
            return new Observation
            {
                Route = Routes.LocationOf(url),
                Location = url,
                Roots = roots.Select(node => ToNode(node, _testIdAttribute, located: false)).ToList(),
                Truncated = walk.Truncated,
                Viewport = walk.Viewport,
            };
        }

        /// <summary>
        /// Runs one navigation the engine itself makes, so the app log leaves it to the step that asked for it. Tells the trace what the
        /// attempt runs on once it is done. A navigation that fails after a test route aborted its document request, or while the test
        /// holds the browser offline, failed because of what the test did: an action failure, not an engine fault. With
        /// <paramref name="openPage"/>, marks the tab the first navigation created as uncommitted until it succeeds; a tab whose first
        /// navigation fails is closed (upstream's <c>needsNavigation</c>). With <paramref name="settleScripts"/> (upstream's option of the
        /// same name), the navigation is the app's own from the new document's DOMContentLoaded on, so a history change the page makes
        /// while its scripts start is reported (upstream deletes the watch on <c>Page.domContentEventFired</c> after the commit).
        /// </summary>
        private async Task NavigatingAsync(
            Func<Task> work,
            bool openPage = false,
            bool settleScripts = false,
            CancellationToken cancellationToken = default
        )
        {
            var page = _scope.Value?.Page ?? _request.Value?.Target?.Page ?? _page;
            var watch = new RouteAbortWatch { Page = page };
            var uncommitted = openPage && _scope.Value?.Tab is { NeedsNavigation: true } tab ? tab : null;
            lock (_navigationAborts)
            {
                _navigationAborts.Add(watch);
            }

            void ClearPending()
            {
                if (page is not null)
                {
                    _pendingErrorPages.TryRemove(page, out _);
                }
            }

            // Subscribed before the navigation runs, so its error page is counted.
            var documents =
                page is not null && _options.BrowserName == BrowserName.Chromium ? ErrorDocumentsOf(page) : null;

            // An aborted navigation commits no error page, so there is none to wait for (upstream's pendingErrorNavigation).
            void MarkPending(Exception failure)
            {
                if (documents is not null && !WebErrors.IsAborted(failure))
                {
                    _pendingErrorPages[page!] = documents.BeforeCommit;
                }
            }

            // Whether the main frame committed a document while the work ran (upstream's `committed` of `navigating`): a load wait that
            // times out after the document committed keeps the tab.
            var committed = false;
            EventHandler<IFrame>? onCommit = null;
            EventHandler<IPage>? onDomContentLoaded = null;
            if (page is not null && (uncommitted is not null || settleScripts))
            {
                onCommit = (_, frame) =>
                {
                    if (
                        ReferenceEquals(frame, page.MainFrame)
                        && !frame.Url.StartsWith("chrome-error://", StringComparison.Ordinal)
                    )
                    {
                        committed = true;
                    }
                };
                page.FrameNavigated += onCommit;
            }

            if (settleScripts && page is not null)
            {
                onDomContentLoaded = (_, _) =>
                {
                    if (!committed)
                    {
                        return;
                    }

                    lock (_navigationAborts)
                    {
                        watch.Own = false;
                    }
                };
                page.DOMContentLoaded += onDomContentLoaded;
            }

            // Upstream's retire: a deadline or a cancel forgets an uncommitted tab at once, so no later call reads it while its close is in flight.
            using var retire = cancellationToken.Register(() =>
            {
                if (uncommitted is { } retired && !committed)
                {
                    ApplyClose(retired, retired.Page);
                }
            });

            try
            {
                try
                {
                    await work().ConfigureAwait(false);
                }
                finally
                {
                    if (onCommit is not null)
                    {
                        page!.FrameNavigated -= onCommit;
                        if (committed && uncommitted is not null)
                        {
                            uncommitted.NeedsNavigation = false;
                            uncommitted = null;
                        }
                    }

                    if (onDomContentLoaded is not null)
                    {
                        page!.DOMContentLoaded -= onDomContentLoaded;
                    }
                }

                if (uncommitted is not null)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    uncommitted.NeedsNavigation = false;
                    uncommitted = null;
                }

                _trace?.TellEnvironment();
            }
            catch (Exception cause)
                when (watch.Url is { } url
                    && cause is not (E2EException or System.TimeoutException or OperationCanceledException)
                )
            {
                MarkPending(cause);
                throw new TestException(
                    "ACTION_FAILED",
                    $"navigation failed: a route aborted the request for {url}: {WebErrors.Message(cause)}",
                    cause
                );
            }
            catch (Exception cause)
                when (cause is not (E2EException or System.TimeoutException or OperationCanceledException)
                    && NavigatedOffline(page)
                )
            {
                MarkPending(cause);
                throw new TestException(
                    "ACTION_FAILED",
                    $"navigation failed: the browser is offline (context.setNetwork('offline')): {WebErrors.Message(cause)}",
                    cause
                );
            }
            catch (Exception cause)
                when (cause is not (E2EException or System.TimeoutException or OperationCanceledException)
                    && WebErrors.IsNavigationWithoutDocument(cause)
                )
            {
                // A response that is no document (204 No Content, a download) leaves the page where it was: the test asked for a page
                // that never came, not an engine fault.
                ClearPending();
                var words = cause is NavigationError { Replacement: { } replacement } replaced
                    ? $"net::ERR_ABORTED at {replaced.Url}: the page replaced it with its own navigation to {replacement}"
                    : WebErrors.Message(cause);
                throw new TestException("ACTION_FAILED", $"navigation failed: {words}", cause);
            }
            catch (Exception cause)
                when (openPage
                    && !(cause is NavigationError && ProbesAddress)
                    && cause is not (E2EException or System.TimeoutException or OperationCanceledException)
                    && Unreachable.Reason(WebErrors.Message(cause)) is { } unreachable
                )
            {
                // Nothing answered at the app URL: the app is down, not a test failure (upstream's APP_UNREACHABLE of navigating).
                MarkPending(cause);
                throw new EngineException(EngineErrorCodes.AppUnreachable, unreachable, retryable: false, cause);
            }
            catch (NavigationError cause)
            {
                MarkPending(cause);
                throw await NavigationFailureAsync(cause, openPage, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception cause)
                when (cause is not (E2EException or System.TimeoutException or OperationCanceledException))
            {
                MarkPending(cause);
                throw;
            }
            finally
            {
                lock (_navigationAborts)
                {
                    _navigationAborts.Remove(watch);
                }

                // Chromium leaves its error document, or the blank page it opened on, in a tab whose first navigation committed no app document.
                if (uncommitted is not null)
                {
                    await CloseTabAsync(uncommitted).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                }
            }
        }

        /// <summary>
        /// Whether a failed app open asks the address what is wrong with it: Firefox and WebKit, whose words upstream's engine reads as
        /// unspecified, in a browser on this machine. A browser on another machine reaches other addresses than this one.
        /// </summary>
        private bool ProbesAddress =>
            _options.BrowserName != BrowserName.Chromium && _options.Connect is null && _options.Browser is null;

        /// <summary>
        /// A navigation the browser failed is the test's to see, <c>ACTION_FAILED</c> (upstream's <c>NavigationError</c> branch of
        /// <c>navigating</c>). Opening the app where <see cref="ProbesAddress"/>, the address says what is wrong with it (upstream's
        /// <c>unspecifiedNavigationFailure</c>); when it answers, the browser's own words stand.
        /// </summary>
        private async Task<E2EException> NavigationFailureAsync(
            NavigationError cause,
            bool openPage,
            CancellationToken cancellationToken
        )
        {
            var message = $"navigation failed: {WebErrors.Message(cause)}";
            if (!openPage || !ProbesAddress)
            {
                return new TestException("ACTION_FAILED", message, cause);
            }

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            // At least a millisecond, as upstream's probe gets one past its deadline.
            var bound = TimeSpan.FromMilliseconds(Math.Max(1, cause.Left.TotalMilliseconds));
            timeout.CancelAfter(bound < ConnectionProbeTimeout ? bound : ConnectionProbeTimeout);
            var problem = await Reachability.ConnectionProblemAsync(cause.Url, timeout.Token).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (problem is { Unreachable: false })
            {
                return new TestException("ACTION_FAILED", $"{message} ({problem.Code})", cause);
            }

            return (problem?.Code ?? Unreachable.Reason(WebErrors.Message(cause))) is { } reason
                ? new EngineException(EngineErrorCodes.AppUnreachable, reason, retryable: false, cause)
                : new TestException("ACTION_FAILED", message, cause);
        }

        /// <summary>Upstream's <c>CONNECTION_PROBE_MS</c>.</summary>
        private static readonly TimeSpan ConnectionProbeTimeout = TimeSpan.FromSeconds(2);

        /// <summary>Whether the engine has a navigation in flight on <paramref name="page"/>, shown or not (upstream's <c>navigates</c>).</summary>
        private bool Navigates(IPage page)
        {
            lock (_navigationAborts)
            {
                return _navigationAborts.Exists(watch => watch.Own && ReferenceEquals(watch.Page, page));
            }
        }

        /// <summary>
        /// Records a request a test route is about to abort, when it loads the document of the attempt's page. Never throws: the abort must follow.
        /// </summary>
        private void NoteRouteAbort(IRequest request)
        {
            if (!request.IsNavigationRequest || FrameOf(request) is not { } frame)
            {
                return;
            }

            lock (_navigationAborts)
            {
                foreach (var watch in _navigationAborts)
                {
                    if (ReferenceEquals(watch.Page?.MainFrame, frame))
                    {
                        watch.Url ??= request.Url;
                    }
                }
            }
        }

        // The frame a request belongs to; null for a popup's first navigation, which Playwright issues before the popup's frame exists.
        private static IFrame? FrameOf(IRequest request)
        {
            try
            {
                return request.Frame;
            }
            catch (PlaywrightException)
            {
                return null;
            }
        }

        /// <summary>One navigation in flight, set to the URL of a document request a test route aborted during it.</summary>
        private sealed class RouteAbortWatch
        {
            /// <summary>The page it navigates, once its tab resolved.</summary>
            public IPage? Page { get; init; }

            /// <summary>
            /// Whether the app log still leaves the navigation to the step that asked for it: cleared at DOMContentLoaded when the
            /// navigation settles scripts (upstream deletes the watch from <c>navigations</c> on <c>Page.domContentEventFired</c>).
            /// </summary>
            public bool Own { get; set; } = true;

            public string? Url { get; set; }
        }

        /// <summary>Runs one action, then hands the trace the screen it left. An action that failed leaves none.</summary>
        private async Task ActedAsync(CancellationToken cancellationToken, Func<Task> work)
        {
            await work().ConfigureAwait(false);
            if (_trace is { } trace)
            {
                await trace.ScreenAfterActionAsync(cancellationToken).ConfigureAwait(false);
            }
        }
    }
}
