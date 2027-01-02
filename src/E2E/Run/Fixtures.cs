// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Internal;
using E2E.Reports;

namespace E2E;

/// <summary>What the producer of an artifact knows about it beyond its file (upstream's <c>ArtifactRegistration</c>).</summary>
internal sealed record ArtifactRegistration
{
    /// <summary>When a time-based artifact (a video segment) began recording.</summary>
    public DateTimeOffset? StartedAt { get; init; }

    /// <summary>The session that produced it when it is not the test's own; see <see cref="StepRecord.Actor"/>.</summary>
    public string? Actor { get; init; }

    /// <summary>The step that produced it, when not the recorder's currently running own step.</summary>
    public string? StepId { get; init; }

    /// <summary>
    /// A download its producer scanned for secrets before writing it, and the label the scan earned. The sink keeps the label and does
    /// not read the file again. Upstream's <c>redaction</c> of <c>ArtifactRegistration</c>.
    /// </summary>
    public ArtifactRedaction? Redaction { get; init; }

    /// <summary>A video <c>Screen.StartRecordingAsync</c> recorded, which the sink tells its owner of (<c>OnRecording</c>). Upstream's <c>recording</c>.</summary>
    public bool Recording { get; init; }
}

/// <summary>A provider-hosted recording (upstream's <c>ArtifactSink.link</c> argument, <c>ArtifactLink</c>).</summary>
/// <param name="MediaType">Its media type.</param>
/// <param name="StartedAt">When the recording began.</param>
/// <param name="Actor">The session that produced it when it is not the test's own; see <see cref="StepRecord.Actor"/>.</param>
/// <param name="StepId">The step that produced it, when not the recorder's currently running own step.</param>
/// <param name="Recording">A video <c>Screen.StartRecordingAsync</c> recorded, which the sink tells its owner of (<c>OnRecordingLink</c>).</param>
internal sealed record ArtifactLink(
    string MediaType,
    DateTimeOffset StartedAt,
    string? Actor = null,
    string? StepId = null,
    bool Recording = false
);

/// <summary>
/// Where an attempt registers the files and links it produced (upstream's <c>ArtifactSink</c>, <c>run/fixtures.ts</c>). Registration is
/// synchronous and cheap; the size, digest, and hand-off to a store finish in the background (see <c>AttemptArtifacts.SettleAsync</c>).
/// </summary>
internal interface IArtifactSink
{
    /// <summary>The absolute attempt artifact directory (upstream's <c>dir</c>).</summary>
    string Dir { get; }

    /// <summary>Registers a file under <see cref="Dir"/> (upstream's <c>register</c>) and returns the artifact's id.</summary>
    string Register(ArtifactKind kind, string relativePath, ArtifactRegistration? registration = null);

    /// <summary>Registers a video a hosted service keeps, by its URL (upstream's <c>link</c>), and returns the artifact's id.</summary>
    string Link(string url, ArtifactLink link);
}

/// <summary>
/// Opens and resets the app under test. A relative URL is resolved against
/// <see cref="BaseUrl"/>; no URL opens the base URL.
/// </summary>
public partial class App
{
    private readonly ITargetSession _session;
    private readonly string? _baseUrl;
    private readonly Func<CancellationToken> _token;

    /// <summary>The budget an app call on the named api has (the browser's, bounded by the test); null outside a session, where a call has none.</summary>
    internal Func<string, TimeSpan>? OperationBudget { get; set; }

    /// <summary>What bounds an open, a restart, or a link open: the default a program set, else the test's timeout (upstream's <c>lifecycleMs</c>); null outside a session.</summary>
    internal Func<TimeSpan>? LifecycleBudget { get; set; }

    private readonly StepRecorder? _steps;
    private readonly bool _pinnedApp;
    private readonly string _target;

    internal App(
        ITargetSession session,
        string? baseUrl,
        Func<CancellationToken> token,
        StepRecorder? steps,
        bool pinnedApp,
        string target
    )
    {
        _session = session;
        _pinnedApp = pinnedApp;
        _target = target;
        _baseUrl = baseUrl;
        _token = token;
        _steps = steps;
        (Logs, Errors) = (steps?.AppLogs ?? new AppLogStore(text => text)).Streams(
            new LogViewParts("app", null, steps, session)
        );
    }

    /// <summary>
    /// What the app wrote to its console during the attempt, on every screen (upstream's <c>app.logs</c>). Reads before <see cref="OpenAsync"/>
    /// and after a screen closes hold what was kept. Needs an engine that declares <see cref="EngineCapabilities.Logs"/>; any other fails with
    /// <c>UNSUPPORTED_CAPABILITY</c>. See <see cref="LogStream{T}"/>.
    /// </summary>
    public LogStream<LogEntry> Logs { get; }

    /// <summary>
    /// The errors nothing in the app caught during the attempt, on every screen (upstream's <c>app.errors</c>). Needs an engine that declares
    /// <see cref="EngineCapabilities.Errors"/>; any other fails with <c>UNSUPPORTED_CAPABILITY</c>. See <see cref="LogStream{T}"/>.
    /// </summary>
    public LogStream<AppError> Errors { get; }

    /// <summary>The target's <c>app.linkBase</c>, the base a deep link is named against when the target has no <c>app.url</c> (upstream's <c>labelBaseOf</c>).</summary>
    internal string? LinkBase { get; set; }

    /// <summary>The name of the target's engine, which the refusal of a navigate it cannot run names.</summary>
    internal string? EngineName { get; set; }

    /// <summary>What the engine adds to the app, set by the context that made it.</summary>
    internal EngineMembers? EngineMembers { get; set; }

    /// <summary>
    /// What the engine adds to the app (<see cref="EngineExtension.App"/>), as <typeparamref name="T"/>, the type it declares. Throws
    /// <c>UNSUPPORTED_CAPABILITY</c> when the engine adds none. Upstream's <c>createApp</c> copies them onto the app through <c>addMembers</c>; a C#
    /// object takes no members at run time.
    /// </summary>
    public T Members<T>()
        where T : class => (EngineMembers ?? E2E.EngineMembers.None("the app")).Get<T>("app.Members");

    /// <summary>Copies an app onto one screen (<see cref="OnScreen"/>).</summary>
    private App(App other)
    {
        _session = other._session;
        _baseUrl = other._baseUrl;
        _token = other._token;
        _steps = other._steps;
        Logs = other.Logs;
        Errors = other.Errors;
        EngineMembers = other.EngineMembers;
        _pinnedApp = other._pinnedApp;
        _target = other._target;
        LinkBase = other.LinkBase;
        EngineName = other.EngineName;
        PinnedScreen = other.PinnedScreen;
        OperationBudget = other.OperationBudget;
        LifecycleBudget = other.LifecycleBudget;
        Recordings = other.Recordings;
        SinkOf = other.SinkOf;
        ArtifactsDir = other.ArtifactsDir;
        Redact = other.Redact;
        Attach = other.Attach;
        UnreachableHint = other.UnreachableHint;
    }

    /// <summary>
    /// The resolved base URL of the target's app, with no trailing
    /// slash, so <c>$"{BaseUrl}/api/users"</c> joins with one slash; null when the test declares none. <see cref="OpenAsync"/> still
    /// resolves a relative URL against <c>app.url</c> as declared: a base path that ends in <c>/</c> is kept, and one without it is replaced.
    /// </summary>
    public string? BaseUrl => _baseUrl is null ? null : Urls.BaseUrlOf(_baseUrl);

    /// <summary>
    /// Opens the app: its base URL on the web, the pinned app on a device. A running app keeps its page. With
    /// <see cref="AppOpenOptions.Restart"/> it opens the app again, keeping cookies and storage. To open a path or URL, call
    /// <see cref="Screen.NavigateAsync(string, CancellationToken)"/>. Upstream's <c>app.open</c>.
    /// Throws <c>APP_URL_REQUIRED</c> when the test declares no base URL, and <c>APP_UNREACHABLE</c>, naming the URL, when the network refused
    /// the navigation because nothing answers there (a refused connection, a name that does not resolve, an unreachable host, or a connection
    /// that timed out); another navigation the web browser fails, such as for a
    /// certificate it does not trust, is <c>ACTION_FAILED</c>, where Firefox and WebKit also name what the address answered, such as
    /// <c>DEPTH_ZERO_SELF_SIGNED_CERT</c>. A crashed page, a closed target, and a failed open on a device are <c>ENGINE_FAILURE</c>. On a device with no <c>app.bundleId</c>, throws
    /// <c>UNSUPPORTED_CAPABILITY</c> until the target's build is installed with <c>Device.InstallAppAsync</c>.
    /// </summary>
    /// <param name="options">What to open with; see <see cref="AppOpenOptions"/>.</param>
    /// <param name="cancellationToken">Cancels the open.</param>
    public Task OpenAsync(AppOpenOptions? options = null, CancellationToken cancellationToken = default)
    {
        if (options is not null)
        {
            Time.CheckStepTimeout(options.Timeout, "app.open option");
        }

        if (_session.App.HasOpen)
        {
            return RunStepAsync("app.open", options?.Restart == true ? "{ restart: true }" : "", () =>
            {
                if (options?.Restart == true)
                {
                    _ = E2E.Recordings.RecordedPageEnding(_session);
                }

                return OpenAppAsync(options, cancellationToken);
            });
        }

        if (options?.Restart == true)
        {
            return RunStepAsync("app.open", "{ restart: true }", () =>
            {
                _ = E2E.Recordings.RecordedPageEnding(_session);
                return string.IsNullOrWhiteSpace(_baseUrl) && _pinnedApp
                        ? _session.App.OpenAppAsync(
                            OpenWithin(Lifecycle(OperationContext.Test), options).WithSignal(Token(cancellationToken)),
                            Options.WithoutTimeout(options)
                        )
                    : string.IsNullOrWhiteSpace(_baseUrl)
                        ? Task.FromException(
                            new TestException(
                                "APP_URL_REQUIRED",
                                "app.open({ restart: true }) needs an app URL; the target declares no app.url"
                            )
                        )
                    : SteerAsync(
                        "app.open",
                        (context, token) => _session.App.RestartAsync(context.WithSignal(token)),
                        Token(cancellationToken),
                        options
                    );
            });
        }

        if (string.IsNullOrWhiteSpace(_baseUrl) && _pinnedApp)
        {
            return LaunchPinnedAppAsync(null, cancellationToken, openOptions: options);
        }

        return RunStepAsync("app.open", "", () =>
            OpenAtAsync(
                _baseUrl ?? "",
                Token(cancellationToken),
                failedOpen: !string.IsNullOrWhiteSpace(_baseUrl),
                openOptions: options
            )
        );
    }

    /// <summary>
    /// Opens the app through the engine's <see cref="ISessionApp.OpenAppAsync"/> hook: the web keeps a running page and brings the first
    /// tab forward, and a device launches or foregrounds its pinned app (upstream's <c>open</c> through the engine's <c>openApp</c>).
    /// </summary>
    private async Task OpenAppAsync(AppOpenOptions? options, CancellationToken cancellationToken)
    {
        try
        {
            await _session
                .App.OpenAppAsync(
                    OpenWithin(Lifecycle(OperationContext.Test), options).WithSignal(Token(cancellationToken)),
                    Options.WithoutTimeout(options)
                )
                .ConfigureAwait(false);
        }
        catch (Exception cause)
            when (UnreachableApp(cause, Urls.NavigationLabel(ShownUrl(_baseUrl ?? "")), UnreachableHint)
                    is { } unreachable
            )
        {
            throw unreachable;
        }
        catch (Exception cause) when (cause is not OperationCanceledException && !string.IsNullOrWhiteSpace(_baseUrl))
        {
            var failed = FailedOpen(_baseUrl, LabelBase, _baseUrl, cause);
            if (ReferenceEquals(failed, cause))
            {
                throw;
            }

            throw failed;
        }
    }

    /// <summary>
    /// Opens the configured URL or pinned app before the first observation, and says whether there was anything to open: a session with no
    /// <c>openApp</c>, no pinned app, and no <c>app.url</c> has nothing. What the engine throws opening its app is the caller's to see.
    /// Upstream's <c>openInitial</c> of the app lifecycle, behind <c>openInitialApp</c> (<c>run/app.ts</c>).
    /// </summary>
    internal async Task<bool> OpenInitialAsync(CancellationToken cancellationToken = default)
    {
        if (!_session.App.HasOpen && !_pinnedApp && string.IsNullOrWhiteSpace(_baseUrl))
        {
            return false;
        }

        await OpenAsync(null, cancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <summary>
    /// <c>app.open()</c> on a target with no URL whose engine pins an app, a device: it launches the pinned app fresh, and is what a test
    /// calls before it looks at the screen. <see cref="NavigateAsync"/> opens a path as a link in the app when the target declares <c>app.linkBase</c> (<c>APP_URL_REQUIRED</c>
    /// without it) and a link on http(s) or the base's scheme; any other scheme is <c>POLICY_DENIED</c>. Upstream's <c>launchPinnedApp</c> in <c>run/fixtures.ts</c>.
    /// </summary>
    private Task LaunchPinnedAppAsync(
        string? url,
        CancellationToken cancellationToken,
        string? screen = null,
        ActionOptions? options = null,
        AppOpenOptions? openOptions = null
    )
    {
        var label = url is null ? "" : Urls.NavigationLabel(url, LabelBase);
        return RunStepAsync(url is null && screen is null ? "app.open" : "screen.navigate", label, async () =>
        {
            if (url is not null && RefuseWithoutNavigate() is { } refused)
            {
                await refused.ConfigureAwait(false);
            }

            var context = OpenWithin(Lifecycle(OperationContext.Test), openOptions);
            if (screen is not null)
            {
                context = context with { Screen = screen };
            }

            if (options?.Timeout is { } timeout)
            {
                context = context with { Timeout = timeout == TimeSpan.Zero ? Time.Unbounded : timeout };
            }

            if (url is not null)
            {
                // The engine joins a path to the target's `app.linkBase` and checks the scheme: `APP_URL_REQUIRED` for a path with no base,
                // `POLICY_DENIED` for a refused scheme.
                try
                {
                    await _session
                        .App.OpenLinkAsync(url, context.WithSignal(Token(cancellationToken)), EngineOptionsOf(options))
                        .ConfigureAwait(false);
                }
                catch (Exception cause) when (cause is not OperationCanceledException)
                {
                    // Upstream's navigate reports a failed link as failedOpen does any other navigation: nothing of the URL in it.
                    var failed = FailedOpen(_baseUrl, LabelBase, url, cause);
                    if (ReferenceEquals(failed, cause))
                    {
                        throw;
                    }

                    throw failed;
                }

                return;
            }

            await _session
                .App.OpenAppAsync(context.WithSignal(Token(cancellationToken)), Options.WithoutTimeout(openOptions))
                .ConfigureAwait(false);
        });
    }

    /// <summary>
    /// Opens <paramref name="url"/> as written on the screen <paramref name="screen"/> names (null for the active one), as the engine's navigate resolves it: the
    /// <c>screen.navigate</c> step. Upstream's <c>navigate</c> of the app lifecycle (<c>run/app.ts</c>); <see cref="Screen.NavigateAsync(string, CancellationToken)"/> and
    /// <c>context.NewScreenAsync(url)</c> call it.
    /// </summary>
    internal Task NavigateAsync(
        string? screen,
        string url,
        CancellationToken cancellationToken,
        ActionOptions? options = null
    )
    {
        ArgumentNullException.ThrowIfNull(url);
        if (options is not null)
        {
            Time.CheckStepTimeout(options.Timeout, "screen.navigate option");
        }

        if (string.IsNullOrWhiteSpace(_baseUrl) && _pinnedApp)
        {
            return LaunchPinnedAppAsync(url, cancellationToken, screen, options);
        }

        return RunStepAsync("screen.navigate", Urls.NavigationLabel(url, LabelBase), () =>
            RefuseWithoutNavigate()
            ?? OpenAtAsync(url, Token(cancellationToken), screen, failedOpen: true, options: options)
        );
    }

    /// <summary>
    /// The engine-specific part of <c>screen.navigate</c>'s <paramref name="options"/>: core strips <see cref="ActionOptions.Timeout"/>, so a
    /// plain <see cref="ActionOptions"/> forwards nothing and a subclass (an engine's own options, such as the mobile engine's) forwards itself.
    /// Upstream's destructuring of <c>timeout</c> out of the options in <c>navigate</c> (<c>run/app.ts</c>).
    /// </summary>
    private static ActionOptions? EngineOptionsOf(ActionOptions? options) =>
        options is not null ? Options.WithoutTimeout(options) : null;

    /// <summary>
    /// The refusal of <c>screen.navigate</c> on an engine that opens no URL or link (an Electron, desktop, or mobile target with no <c>app.linkBase</c>):
    /// it launches the app and takes no path. Null when the engine navigates. Upstream's check of <c>verbs.has('navigate')</c> in <c>navigate</c> (<c>run/app.ts</c>).
    /// </summary>
    private Task? RefuseWithoutNavigate() =>
        _session.Verbs.Contains("navigate")
            ? null
            : Task.FromException(
                new ConfigurationException(
                    EngineErrorCodes.UnsupportedCapability,
                    $"screen.navigate() cannot run on target \"{_target}\": engine {EngineName} opens no URL or link, it launches the app and takes no path"
                )
            );

    /// <summary>Goes back one entry in the history. With no earlier entry the web and Electron engines fail with <c>NOT_ACTIONABLE</c>.</summary>
    /// <param name="options">The options of the call: <see cref="ActionOptions.Timeout"/> bounds the call; upstream's options have no key beyond <c>timeout</c>.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    internal Task BackAsync(ActionOptions? options = null, CancellationToken cancellationToken = default)
    {
        if (options is not null)
        {
            Time.CheckStepTimeout(options.Timeout, "screen.back option");
        }
        return RunStepAsync("screen.back", "", () => RefuseWithoutBack() ?? BackCoreAsync(options, cancellationToken));
    }

    /// <summary>
    /// The refusal of <c>screen.back</c> on an engine that has no back verb: it takes no path. Null when the engine backs.
    /// Upstream's check of <c>verbs.has('back')</c> in <c>back</c> (<c>run/app.ts</c>).
    /// </summary>
    private Task? RefuseWithoutBack() =>
        _session.Verbs.Contains("back")
            ? null
            : Task.FromException(
                new ConfigurationException(
                    EngineErrorCodes.UnsupportedCapability,
                    $"screen.back() is unavailable on target \"{_target}\""
                )
            );

    /// <summary>
    /// The back itself: the target's back verb runs the operation, whose timeout the options may set.
    /// </summary>
    private Task BackCoreAsync(ActionOptions? options, CancellationToken cancellationToken)
    {
        var operation = Operation("screen.back", OperationContext.Test);
        if (options?.Timeout is { } timeout)
        {
            operation = operation with { Timeout = timeout };
        }
        return _session.App.BackAsync(operation.WithSignal(Token(cancellationToken)));
    }

    /// <summary>
    /// Closes the app and keeps the context: a browser closes every tab while keeping its cookies, storage, routes, and scripts, and a device,
    /// Electron, or desktop app quits. Storage, cookies, and routes stay, and the next <see cref="OpenAsync"/> starts the app fresh. Screen reads then fail with
    /// <c>APP_NOT_OPEN</c> and <see cref="WindowScreen.IsClosedAsync"/> is true until <see cref="OpenAsync"/> opens the app again on the same first
    /// screen; on the web, <see cref="Screen.NavigateAsync(string, CancellationToken)"/> opens a fresh tab. Upstream's <c>app.close</c>.
    /// Throws <c>UNSUPPORTED_CAPABILITY</c> on an engine that cannot close its app.
    /// </summary>
    /// <param name="cancellationToken">Cancels the close.</param>
    public Task CloseAsync(CancellationToken cancellationToken = default)
    {
        return RunStepAsync("app.close", "", () =>
        {
            _ = E2E.Recordings.RecordedPageEnding(_session);
            return _session.App.CloseAppAsync(Lifecycle(OperationContext.Test).WithSignal(Token(cancellationToken)));
        });
    }

    /// <summary>
    /// Closes the current document and reopens the app at <see cref="BaseUrl"/>. Cookies and storage are kept. The reopen, which
    /// happens when a base URL is set, throws <c>APP_UNREACHABLE</c> when nothing answers, as <see cref="OpenAsync"/> does.
    /// On a device with no <c>app.bundleId</c>, throws <c>UNSUPPORTED_CAPABILITY</c> until the target's build is installed.
    /// </summary>
    public Task RestartAsync(CancellationToken cancellationToken = default)
    {
        return RunStepAsync("app.restart", "", () =>
        {
            _ = E2E.Recordings.RecordedPageEnding(_session);
            return SteerAsync(
                "app.restart",
                (context, token) => _session.App.RestartAsync(context.WithSignal(token)),
                Token(cancellationToken)
            );
        });
    }

    /// <summary>
    /// Captures an evidence screenshot. The file is an attempt artifact under
    /// <c>screenshots/</c>, and the returned path is absolute (upstream's <c>screen.screenshot</c>, <c>appLifecycle</c> in <c>run/app.ts</c>).
    /// A screenshot taken while the page navigates captures the document showing.
    /// Throws <c>UNSUPPORTED_CAPABILITY</c> on an engine that keeps no screenshots.
    /// </summary>
    /// <param name="label">Names the step and joins the file name.</param>
    /// <param name="options">The part of the screen to keep: the whole page with <see cref="AppScreenshotOptions.FullPage"/>, or the rectangle <see cref="AppScreenshotOptions.Clip"/> names.</param>
    /// <param name="cancellationToken">Cancels the capture.</param>
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    internal async Task<string> ScreenshotAsync(
        string? label = null,
        AppScreenshotOptions? options = null,
        CancellationToken cancellationToken = default
    )
    {
        var call = AppScreenshots.ParseAppScreenshotCall(label, options);
        var path = "";
        var artifactsDir = ArtifactsDir
            ?? throw new EngineException(
                EngineErrorCodes.InvalidState,
                "screenshot outside an attempt: the app has no artifact directory"
            );
        await RunStepAsync("screen.screenshot", AppScreenshots.DescribeAppScreenshot(call), async () =>
            {
                // .NET-only hardening: the label joins the file name and the artifact path, so a secret spelled into it stops here.
                var relative = await AppScreenshots
                    .CaptureAppScreenshotAsync(
                        _session,
                        artifactsDir,
                        call with
                        {
                            Label = label is null ? null : Redact(label),
                        },
                        () => Operation("screen.screenshot", OperationContext.Test),
                        Token(cancellationToken)
                    )
                    .ConfigureAwait(false);
                Attach("screenshot", relative);
                path = Path.GetFullPath(Path.Combine(artifactsDir, relative));
            })
            .ConfigureAwait(false);
        return path;
    }

    /// <inheritdoc cref="Screen.ScreenshotAsync(string?, AppScreenshotOptions?, CancellationToken)"/>
    internal Task<string> ScreenshotAsync(
        AppScreenshotOptions options,
        CancellationToken cancellationToken = default
    ) => ScreenshotAsync(null, options, cancellationToken);

    /// <summary>
    /// Captures an evidence screenshot as <see cref="Screen.ScreenshotAsync(string?, AppScreenshotOptions?, CancellationToken)"/> does, of the viewport.
    /// </summary>
    /// <param name="label">Names the step and joins the file name.</param>
    /// <param name="cancellationToken">Cancels the capture.</param>
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    internal Task<string> ScreenshotAsync(string? label, CancellationToken cancellationToken) =>
        ScreenshotAsync(label, null, cancellationToken);

    /// <summary>
    /// Starts recording the screen, until <see cref="Screen.StopRecordingAsync"/>. One recording at a time, and none while the test's
    /// <c>video</c> records, since the engine has one recorder: set the test's video to <c>off</c>. A recording still running when the
    /// test ends is stopped and kept. Like the test's video, a recording masks nothing. Upstream's <c>screen.startRecording</c>.
    /// Throws <c>UNSUPPORTED_CAPABILITY</c> while the test's video records or when the engine records no video, and
    /// <c>INVALID_ARGUMENT</c> when another recording is running or its stop is still finishing.
    /// </summary>
    /// <param name="options">Names the file: <c>recordings/001-&lt;name&gt;.&lt;ext&gt;</c>.</param>
    /// <param name="cancellationToken">Cancels the start.</param>
    internal async Task StartRecordingAsync(
        RecordingOptions? options = null,
        CancellationToken cancellationToken = default
    )
    {
        var recordings = Recordings
            ?? throw new EngineException(
                EngineErrorCodes.InvalidState,
                "recording outside an attempt: the app has no recorder"
            );
        _ = SinkOf()
            ?? throw new EngineException(
                EngineErrorCodes.InvalidState,
                "recording outside an attempt: the app has no artifact directory"
            );
        var name = options?.Name;
        await RunStepAsync("screen.startRecording", name ?? "", () =>
                recordings.StartSpanAsync(name, Recording("screen.startRecording"), Token(cancellationToken))
            )
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Stops the recording and returns its videos, in play order: a file (absolute <c>Path</c>) under the attempt's <c>recordings/</c>,
    /// named <c>001-&lt;name&gt;.&lt;ext&gt;</c>, or a link when a hosted browser or device keeps the recording. There is one video, except on
    /// the web when the page was replaced while it recorded (<c>app.RestartAsync()</c>, <c>context.Storage.ClearAsync()</c>): then one per page.
    /// The step links each video in the trace. Never empty. Upstream's <c>screen.stopRecording</c>. Throws <c>INVALID_ARGUMENT</c> when no
    /// recording is running and <c>ACTION_FAILED</c> when nothing was shown while recording.
    /// </summary>
    /// <param name="cancellationToken">Cancels the stop.</param>
    internal async Task<IReadOnlyList<RecordedVideo>> StopRecordingAsync(CancellationToken cancellationToken = default)
    {
        var recordings = Recordings
            ?? throw new EngineException(
                EngineErrorCodes.InvalidState,
                "recording outside an attempt: the app has no recorder"
            );
        var sink = SinkOf()
            ?? throw new EngineException(
                EngineErrorCodes.InvalidState,
                "recording outside an attempt: the app has no artifact directory"
            );
        IReadOnlyList<RecordedVideo> videos = [];
        await RunStepAsync("screen.stopRecording", "", async () =>
            {
                var stopped = await recordings
                    .StopSpanAsync(sink, Recording("screen.stopRecording"), Token(cancellationToken))
                    .ConfigureAwait(false);
                foreach (var id in stopped.Ids)
                {
                    _steps?.AttachArtifact(id);
                }

                // Save the recording before surfacing a pending engine error.
                recordings.ThrowPending();

                videos = stopped.Videos;
            })
            .ConfigureAwait(false);
        return videos;
    }

    /// <summary>The engine's one recorder, shared with the attempt's video (upstream's <c>sessionRecordings</c>).</summary>
    internal SessionRecordings? Recordings { get; set; }

    /// <summary>Where the attempt registers the videos a recording produced (upstream's <c>environment.artifacts</c>); read when a recording stops, since asking for it creates the attempt's directory.</summary>
    internal Func<IArtifactSink?> SinkOf { get; set; } = static () => null;

    /// <summary>The attempt's artifact directory, which a screenshot's artifact-relative path is resolved against (upstream's <c>environment.artifacts.dir</c>).</summary>
    internal string? ArtifactsDir { get; set; }

    /// <summary>Replaces the secrets the attempt knows in text that reaches a file name; identity outside a session.</summary>
    internal Func<string, string> Redact { get; set; } = static text => text;

    /// <summary>Keeps a file the fixture wrote as an artifact of the running step (upstream's <c>attachArtifact</c>). Nothing outside a session keeps it.</summary>
    internal Action<string, string> Attach { get; set; } = static (_, _) => { };

    /// <summary>The hint an <c>APP_UNREACHABLE</c> error words: the target's app unreachable hint, from its command (upstream's <c>unreachableHint</c>); null outside a target with a command.</summary>
    internal string? UnreachableHint { get; set; }

    // Each call that steers the app is a recorded step of the attempt, which maps the engine error the call throws (upstream's fixture
    // runtime), or runs as it is without a timeline.
    private Task RunStepAsync(string api, string label, Func<Task> body) =>
        _steps is null
            ? body()
            : _steps.RunAsync(StepKind.App, api, label, () => FixtureRecording.Translated(api, label, body));

    // A steering hook ends at a blank surface, so the app is reopened at its base URL
    // inside the same step. Without a base URL there is nothing to reopen.
    private async Task SteerAsync(
        string api,
        Func<OperationContext, CancellationToken, Task> hook,
        CancellationToken cancellationToken,
        AppOpenOptions? openOptions = null
    )
    {
        await hook(OpenWithin(Lifecycle(OperationContext.Test), openOptions), cancellationToken).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(_baseUrl))
        {
            await OpenAtAsync(_baseUrl!, cancellationToken, openOptions: openOptions).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// A navigation the engine reported as <c>APP_UNREACHABLE</c> means the app is down, which is the first thing a new project runs into and the last thing an
    /// engine failure message suggests. Named by its own code, with the URL and the three ways to fix it. The engine's message is echoed only as a bare network
    /// error token, never as free-form text that could carry a query token. Upstream's <c>unreachableApp</c>.
    /// </summary>
    private static EngineException? UnreachableApp(Exception cause, string url, string? hint)
    {
        if (cause is not EngineException { Code: EngineErrorCodes.AppUnreachable } engine)
        {
            return null;
        }

        var reason = engine.Message.Trim();
        var detail = BareToken.IsMatch(reason) ? reason : "";
        var effectiveHint = hint ?? TargetApps.UnreachableHint;
        return new EngineException(
            EngineErrorCodes.AppUnreachable,
            detail.Length == 0
                ? $"nothing answered at {url}; {effectiveHint}"
                : $"nothing answered at {url} ({detail}); {effectiveHint}",
            // Driver errors and nested causes can echo the original URL.
            new InvalidOperationException(detail.Length == 0 ? EngineErrorCodes.AppUnreachable : detail)
        )
        {
            Mapped = true,
        };
    }

    private static readonly Regex BareToken = new(
        @"^[A-Za-z0-9_.-]{1,64}\z",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(2)
    );

    /// <summary>
    /// Opens <paramref name="url"/> as written through the engine's navigate, which resolves it and enforces its scheme policy; a refused
    /// connection is reported as the app being down, at the URL resolved against the app's for display (upstream's <c>openAt</c>).
    /// </summary>
    private async Task OpenAtAsync(
        string url,
        CancellationToken cancellationToken,
        string? screen = null,
        bool failedOpen = false,
        ActionOptions? options = null,
        AppOpenOptions? openOptions = null
    )
    {
        try
        {
            var context = OpenWithin(Lifecycle(OperationContext.Test), openOptions);
            if (screen is not null)
            {
                context = context with { Screen = screen };
            }

            if (options?.Timeout is { } timeout)
            {
                context = context with { Timeout = timeout == TimeSpan.Zero ? Time.Unbounded : timeout };
            }

            await _session
                .App.OpenAsync(url, context.WithSignal(cancellationToken), EngineOptionsOf(options))
                .ConfigureAwait(false);
        }
        catch (Exception cause)
            when (UnreachableApp(cause, Urls.NavigationLabel(ShownUrl(url)), UnreachableHint) is { } unreachable)
        {
            throw unreachable;
        }
        catch (Exception cause) when (failedOpen && cause is not OperationCanceledException)
        {
            var failed = FailedOpen(_baseUrl, LabelBase, url, cause);
            if (ReferenceEquals(failed, cause))
            {
                throw;
            }

            throw failed;
        }
    }

    /// <summary>The target's navigation base for step labels: the app's URL, else a declared deep-link base such as <c>app.linkBase</c>. Upstream's <c>labelBaseOf</c>.</summary>
    private string? LabelBase =>
        !string.IsNullOrWhiteSpace(_baseUrl) ? _baseUrl
        : string.IsNullOrWhiteSpace(LinkBase) ? null
        : LinkBase;

    private static bool HasSensitiveUrl(string text) => Urls.RedactUrlsInText(text) != text;

    private static bool CauseHasSensitiveUrl(Exception? cause, HashSet<Exception>? seen = null)
    {
        if (cause is null)
        {
            return false;
        }

        seen ??= new HashSet<Exception>(ReferenceEqualityComparer.Instance);
        if (!seen.Add(cause))
        {
            return false;
        }

        if (HasSensitiveUrl(cause.Message))
        {
            return true;
        }

        if (CauseHasSensitiveUrl(cause.InnerException, seen))
        {
            return true;
        }

        return cause is AggregateException aggregate
            && aggregate.InnerExceptions.Any(each => CauseHasSensitiveUrl(each, seen));
    }

    // Upstream's BROWSER_ERROR_TEXT, read off the start of Playwright's message, which has no errorText of its own.
    [GeneratedRegex(
        @"^(?:\w+\.\w+: )?(?<reason>net::ERR_[A-Z0-9_]{1,64}|Download is starting|Navigation failed \([A-Z0-9_]{1,64}\))(?![A-Za-z0-9_])",
        RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 2000
    )]
    private static partial Regex BrowserErrorText();

    // Upstream's navigationReason: why a navigation failed, in words that hold nothing of its URL.
    private static string? NavigationReason(Exception cause)
    {
        if (Time.IsOperationTimeout(cause))
        {
            return "operation timed out";
        }

        var seen = new HashSet<Exception>(ReferenceEqualityComparer.Instance);
        for (var current = cause; current is not null && seen.Add(current); current = current.InnerException)
        {
            if (current is Engine.NavigationError { Replacement: not null })
            {
                return "net::ERR_ABORTED: the page replaced it with its own navigation";
            }

            if (BrowserErrorText().Match(current.Message) is { Success: true } match)
            {
                return match.Groups["reason"].Value;
            }
        }

        return null;
    }

    /// <summary>
    /// Preserves the error category and a scrubbed diagnostic without carrying a credential-bearing driver message or nested cause into the
    /// report. Returns <paramref name="cause"/> itself when nothing in it is sensitive. Upstream's <c>failedOpen</c>.
    /// </summary>
    internal static Exception FailedOpen(string? baseHref, string? labelBase, string url, Exception cause)
    {
        var resolved = WhatwgUrl.Parse(url, baseHref);
        var label = Urls.NavigationLabel(url, labelBase);
        var trimmed = url.Trim();
        var resolvedSensitive =
            resolved is not null
            && (resolved.Username != "" || resolved.Password != "" || resolved.Search != "" || resolved.Hash != "");
        if (label == trimmed && !resolvedSensitive && !CauseHasSensitiveUrl(cause))
        {
            return cause;
        }

        // Keep URL-free configuration/setup diagnostics (APP_URL_REQUIRED, TEST_SETUP_FAILED) when they never echo the raw input.
        var question = trimmed.IndexOf('?');
        var hash = trimmed.IndexOf('#');
        if (
            cause
                is E2EException
                {
                    Code: "APP_URL_REQUIRED" or "TEST_SETUP_FAILED" or "POLICY_DENIED" or "INVALID_ARGUMENT"
                }
            && !cause.Message.Contains(trimmed, StringComparison.Ordinal)
            && !CauseHasSensitiveUrl(cause)
            && (question == -1 || !cause.Message.Contains(trimmed[question..], StringComparison.Ordinal))
            && (hash == -1 || !cause.Message.Contains(trimmed[hash..], StringComparison.Ordinal))
        )
        {
            return cause;
        }

        var (category, code, _, retryable) = ErrorSerializer.Classify(cause);
        var reason = NavigationReason(cause);
        var fallback =
            "navigation" + (label == "" ? "" : $" to {label}") + " failed" + (reason is null ? "" : $": {reason}");
        // When the caller's own input or base URL carried sensitive parts, never echo driver text.
        if (label != trimmed || resolvedSensitive)
        {
            return ErrorSerializer.Rebuild(category, code, fallback, retryable);
        }

        // For clean inputs whose driver error quoted a sensitive redirect URL, keep the scrubbed diagnostic.
        var scrubbed = Urls.RedactUrlsInText(cause.Message);
        var safe = string.IsNullOrWhiteSpace(scrubbed) ? fallback : scrubbed;
        return ErrorSerializer.Rebuild(category, code, safe, retryable);
    }

    /// <summary><paramref name="url"/> resolved against the app's base for display, or as written when it cannot be.</summary>
    private string ShownUrl(string url)
    {
        try
        {
            return Routes.Resolve(_baseUrl, url);
        }
        catch (TestException)
        {
            return url;
        }
    }

    private CancellationToken Token(CancellationToken cancellationToken) => Time.Link(cancellationToken, _token());

    /// <summary>The context of an open, a restart, or a link open: <paramref name="context"/> with the lifecycle budget as its <c>Timeout</c>, or as it is outside a session.</summary>
    /// <summary>The context of an open on <paramref name="options"/>: with its own <see cref="AppOpenOptions.Timeout"/> as the deadline when it has one; zero is no limit of the open's own. Upstream's <c>stepTimeout(requested, 'app.open') ?? lifecycleMs()</c> (<c>run/app.ts</c>).</summary>
    private static OperationContext OpenWithin(OperationContext context, AppOpenOptions? options) =>
        options?.Timeout is { } timeout
            ? context with
            {
                Timeout = timeout == TimeSpan.Zero ? Time.Unbounded : timeout,
            }
            : context;

    private OperationContext Lifecycle(OperationContext context) =>
        LifecycleBudget is { } budget
            ? context with
            {
                Timeout = Time.Between(budget(), TimeSpan.FromMilliseconds(1), Time.Unbounded),
                Screen = PinnedScreen,
            }
            : context with
            {
                Screen = PinnedScreen,
            };

    /// <summary>The context of an app call on <paramref name="api"/>: <paramref name="context"/> with the call's budget as its <c>Timeout</c>, or as it is outside a session.</summary>
    private OperationContext Operation(string api, OperationContext context) =>
        OperationBudget is { } budget
            ? context with
            {
                Timeout = Time.Between(budget(api), TimeSpan.FromMilliseconds(1), Time.Unbounded),
                Screen = PinnedScreen,
            }
            : context with
            {
                Screen = PinnedScreen,
            };

    /// <summary>The context of a recording call: the session recorder follows the active screen even when called on a background tab, so it names none (upstream's <c>recordingOperation</c>).</summary>
    private OperationContext Recording(string api) => Operation(api, OperationContext.Test) with { Screen = null };

    /// <summary>
    /// The screen every call of this app names (<see cref="OperationContext.Screen"/>): <see cref="OperationContext.FirstScreen"/> where the engine
    /// addresses screens, so a test's <c>app</c> stays on the first screen as its <c>screen</c> does; null for the active one. Upstream's <c>createApp</c> builds
    /// the app over the pinned engine.
    /// </summary>
    internal string? PinnedScreen { get; set; }

    /// <summary>
    /// The lifecycle over the screen <paramref name="screenId"/> names, which a screen's <c>Back</c>, <c>Screenshot</c>, and recording members run on
    /// (upstream's <c>lifecycle(context.engine)</c> of <c>screenLifecycle</c>, <c>run/screen-lifecycle.ts</c>).
    /// </summary>
    internal App OnScreen(string? screenId) => new(this) { PinnedScreen = screenId };
}

/// <summary>The fixtures for one test. Call <see cref="Skip"/> before the first step when a precondition is missing.</summary>
public sealed class TestContext
{
    public required App App { get; init; }

    /// <summary>The engine platform, such as <c>web</c> or <c>document</c>.</summary>
    public required string Platform { get; init; }

    public required Agent Agent { get; init; }

    public required Screen Screen { get; init; }

    /// <summary>
    /// The <c>request</c> fixture: HTTP calls from the test, each one a step bounded by the attempt's budget (upstream's <c>request</c>
    /// fixture, <c>run/fixtures.ts</c>). A path resolves against the target's app URL.
    /// </summary>
    public required APIRequest Request { get; init; }

    /// <summary>
    /// The test's own context: its <see cref="App"/>, <see cref="Screen"/>, and <see cref="Agent"/>, and on an engine with tabs or windows (a
    /// <see cref="WindowContext"/>), its other screens. Upstream's <c>context</c> fixture.
    /// </summary>
    public Context? Context { get; init; }

    /// <summary>
    /// The test's persisted storage: cookies and local storage on a browser, app data on a device. <see cref="ContextStorage.SetAsync"/> and
    /// <see cref="ContextStorage.ClearAsync"/> close the app and leave it closed: call <c>App.OpenAsync()</c> to load it. Upstream's
    /// <c>context.storage</c>, on the test's own context, <see cref="Context"/>.
    /// </summary>
    public ContextStorage Storage =>
        (
            Context
            ?? throw new ConfigurationException(
                "UNSUPPORTED_CAPABILITY",
                "context.Storage is unavailable: the test has no context"
            )
        ).Storage;

    /// <summary>
    /// The values the config's services yielded, keyed by name (upstream's <c>services</c> fixture, <c>TestFixtures.services</c>). Empty when the
    /// config has none. A test runs in the process that started the services, so a value is the object the service yielded, not a copy.
    /// </summary>
    public ServiceValues Services { get; init; } = ServiceValues.Empty;

    public CancellationToken CancellationToken { get; init; }

    public void Skip(bool condition, string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        if (condition)
        {
            throw new SkipException(reason);
        }
    }
}

/// <summary>Upstream's <c>FixtureScope</c> (<c>types/fixtures.ts</c>): how long a fixture lives.</summary>
public static class FixtureScope
{
    /// <summary>One test attempt.</summary>
    public const string Test = "test";

    /// <summary>The worker.</summary>
    public const string Worker = "worker";
}

/// <summary>
/// How long a core fixture lives (upstream's <c>CoreFixtureScope</c>, <c>run/fixtures.ts</c>): one test attempt, the worker, or, for
/// <see cref="Engine"/>, as long as the state behind the engine's own fixtures, which the engine declares (<c>isolation</c>).
/// </summary>
internal static class CoreFixtureScope
{
    public const string Test = "test";
    public const string Worker = "worker";
    public const string Engine = "engine";
}

/// <summary>
/// What the built-in fixtures of a target are read from (upstream's <c>BuiltInTarget</c>): its name, its platform, its engine's name, fixtures,
/// and isolation, and the fixture scopes of every target.
/// </summary>
internal sealed record BuiltInTarget(
    string Name,
    string Platform,
    IReadOnlyDictionary<string, string> FixtureScopes,
    ResolvedEngine? Engine = null
)
{
    /// <summary>The target as <see cref="ResolvedTarget"/> holds it.</summary>
    public static BuiltInTarget Of(ResolvedTarget target) =>
        new(target.Name, target.Platform, target.FixtureScopes, target.Engine);
}

/// <summary>
/// Upstream's <c>CORE_FIXTURES</c> table (<c>run/fixtures.ts</c>): the fixtures every attempt has, whatever its engine, each one's name and scope.
/// Differences: the port builds a fixture's value where the session is built (<c>Create</c> has no home here), so the table holds the scope
/// and, for the fixtures built from the target and the worker alone (<c>ofWorker</c>), how to build them.
/// </summary>
internal static class CoreFixtures
{
    /// <summary>Upstream's <c>CORE_FIXTURES</c>: each core fixture's scope; the value is its <c>ofWorker</c> builder, or null when an attempt builds it.</summary>
    public static readonly IReadOnlyDictionary<
        string,
        (string Scope, Func<BuiltInTarget, IReadOnlyDictionary<string, object?>, object?>? OfWorker)
    > Table = new Dictionary<string, (string, Func<BuiltInTarget, IReadOnlyDictionary<string, object?>, object?>?)>
    {
        ["agent"] = (CoreFixtureScope.Test, null),
        ["app"] = (CoreFixtureScope.Engine, null),
        ["screen"] = (CoreFixtureScope.Engine, null),
        ["context"] = (CoreFixtureScope.Test, null),
        ["launch"] = (CoreFixtureScope.Test, null),
        ["platform"] = (CoreFixtureScope.Worker, (target, _) => target.Platform),
        ["request"] = (CoreFixtureScope.Test, null),
        ["services"] = (CoreFixtureScope.Worker, (_, services) => services),
        ["session"] = (CoreFixtureScope.Test, null),
    };

    /// <summary>The table's entry for <paramref name="name"/> (upstream's <c>coreFixture</c>), when it is a core fixture.</summary>
    internal static (string Scope, Func<BuiltInTarget, IReadOnlyDictionary<string, object?>, object?>? OfWorker)? Get(
        string name
    ) => Table.TryGetValue(name, out var fixture) ? fixture : null;

    /// <summary>Whether reading <paramref name="name"/> requires an attempt: every fixture except core fixtures derived from the target or worker (upstream's <c>needsAttempt</c>).</summary>
    internal static bool NeedsAttempt(string name) => Get(name) is not { OfWorker: not null };
}

/// <summary>
/// The built-in fixtures of a target (upstream's <c>BuiltInFixtures</c> and <c>builtInFixtures</c>, <c>run/fixtures.ts</c>): the core ones and the ones its
/// engine contributes. The one place that knows their names, their scopes, and which of them need an attempt.
/// </summary>
internal sealed class BuiltInFixtures : IBuiltInScopes
{
    /// <summary>Fixtures other runners hand out, each pointed at the e2e way of doing the same thing (upstream's <c>FOREIGN_FIXTURE_HINTS</c>).</summary>
    private static readonly Dictionary<string, string> ForeignFixtureHints = new()
    {
        ["page"] =
            "there is no Playwright page: open the app with app.open() and find elements through screen; browser-only APIs are on the browser fixture of a Playwright target",
        ["context"] =
            "the browser context is owned by the engine: cookies, routes, and storage are on the browser fixture of a Playwright target",
        ["driver"] =
            "there is no WebDriver session: drive the device through app, screen, and (on an agent-device target) device",
    };

    private readonly BuiltInTarget _target;
    private readonly IReadOnlyDictionary<string, object?> _services;
    private readonly IReadOnlyList<string> _contributed;

    private BuiltInFixtures(BuiltInTarget target, IReadOnlyDictionary<string, object?> services)
    {
        _target = target;
        _services = services;
        _contributed = target.Engine?.Fixtures ?? [];
        Names = [.. CoreFixtures.Table.Keys.Concat(_contributed).Concat(target.FixtureScopes.Keys).Distinct()];
    }

    /// <summary>
    /// The built-in fixtures as a <c>test.extend()</c> call can know them, before any target is (upstream's <c>DECLARED_BUILT_INS</c>): the core ones whose scope no
    /// engine changes. Every other name is <c>unresolved</c>, since an engine may contribute it, so none is missing.
    /// </summary>
    public static IBuiltInScopes Declared { get; } = new DeclaredBuiltInScopes();

    /// <summary>The target the fixtures are of, for an error to name.</summary>
    public string? TargetName => _target.Name;

    /// <summary>Every built-in fixture name: the core ones, the engine's, then the ones only other targets have.</summary>
    public IReadOnlyList<string> Names { get; }

    /// <summary>Upstream's <c>builtInFixtures</c>: the built-in fixtures for <paramref name="target"/> with the worker's <paramref name="services"/> values.</summary>
    public static BuiltInFixtures Of(BuiltInTarget target, IReadOnlyDictionary<string, object?>? services = null) =>
        new(target, services ?? new Dictionary<string, object?>());

    /// <summary>
    /// How long <paramref name="name"/> lives: one test attempt or the worker. The engine's own fixtures, <c>app</c>, and <c>screen</c> live as long as the
    /// state behind them, which the engine declares (<c>isolation</c>). A fixture only other targets have takes its scope from them. Null when no
    /// target has a built-in fixture of that name.
    /// </summary>
    public string? Scope(string name)
    {
        var engineScope = _target.Engine?.Isolation == EngineIsolation.Worker ? FixtureScope.Worker : FixtureScope.Test;
        var scope = CoreFixtures.Get(name)?.Scope
            ?? (
                _contributed.Contains(name) ? CoreFixtureScope.Engine
                : _target.FixtureScopes.TryGetValue(name, out var shared) ? shared
                : null
            );
        return scope == CoreFixtureScope.Engine ? engineScope : scope;
    }

    /// <summary>Whether reading <paramref name="name"/> requires an engine attempt, which is every built-in except those derived from the target or worker.</summary>
    public bool NeedsAttempt(string name) =>
        (_contributed.Contains(name) || !_target.FixtureScopes.ContainsKey(name)) && CoreFixtures.NeedsAttempt(name);

    /// <summary>The value of a built-in that needs no attempt; null for any other name.</summary>
    public object? Attemptless(string name) => CoreFixtures.Get(name)?.OfWorker?.Invoke(_target, _services);

    /// <summary>Why the target has no fixture <paramref name="name"/>, beside the fixtures <paramref name="available"/> to the code that asked (upstream's <c>unknownFixtureMessage</c>).</summary>
    public string Missing(string name, IReadOnlyList<string> available)
    {
        var contributed =
            $"engine {_target.Engine?.Name ?? "none"} contributes {(_contributed.Count == 0 ? "no fixtures" : string.Join(", ", _contributed))}";
        var hint = ForeignFixtureHints.TryGetValue(name, out var foreign)
            ? $"; {foreign}"
            : Suggestions.DidYouMean(name, available);
        return $"target \"{_target.Name}\" has no \"{name}\" fixture; available: {string.Join(", ", available)} ({contributed}){hint}";
    }
}

/// <summary>
/// What the fixture planner reads of the built-in fixtures (upstream's <c>Omit&lt;BuiltInFixtures, 'attemptless'&gt;</c>, <c>collect/fixture-plan.ts</c>):
/// the target's, or, while a <c>test.extend()</c> call is checked, the ones known before any target is (<see cref="BuiltInFixtures.Declared"/>).
/// .NET-only: C# has no <c>Omit</c>.
/// </summary>
internal interface IBuiltInScopes
{
    /// <summary>The target the fixtures are of, for an error to name; null before any target is known.</summary>
    string? TargetName { get; }

    /// <summary>Every built-in fixture name.</summary>
    IReadOnlyList<string> Names { get; }

    /// <summary>How long <paramref name="name"/> lives, <c>unresolved</c> where an engine decides, null for a name no target has.</summary>
    string? Scope(string name);

    /// <summary>Whether reading <paramref name="name"/> requires an engine attempt.</summary>
    bool NeedsAttempt(string name);

    /// <summary>Why <paramref name="name"/> is no built-in fixture, beside the fixtures <paramref name="available"/>.</summary>
    string Missing(string name, IReadOnlyList<string> available);
}

/// <summary>The scope a fixture the engine decides has before a target is known (upstream's <c>unresolved</c>, <c>collect/fixture-plan.ts</c>).</summary>
internal static class UnresolvedScope
{
    public const string Value = "unresolved";
}

internal sealed class DeclaredBuiltInScopes : IBuiltInScopes
{
    public string? TargetName => null;

    public IReadOnlyList<string> Names { get; } = [.. CoreFixtures.Table.Keys];

    public string? Scope(string name)
    {
        var scope = CoreFixtures.Get(name)?.Scope ?? CoreFixtureScope.Engine;
        return scope == CoreFixtureScope.Engine ? UnresolvedScope.Value : scope;
    }

    public bool NeedsAttempt(string name) => CoreFixtures.NeedsAttempt(name);

    public string Missing(string name, IReadOnlyList<string> available) => $"no fixture is called \"{name}\"";
}
