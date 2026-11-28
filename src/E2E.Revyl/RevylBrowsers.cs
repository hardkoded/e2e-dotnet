// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Revyl;

/// <summary>
/// Revyl browsers for <see cref="WebEngineOptions.Browser"/> (upstream <c>revylBrowsers()</c>): a fresh Revyl web session per
/// test attempt, started when the attempt starts and stopped when it ends. The scope is always
/// <see cref="BrowserProviderScope.Attempt"/>: a Revyl session has one browser context and refuses
/// <c>Target.createBrowserContext</c>, which a shared per-worker browser needs to keep tests apart. Each lease's
/// <see cref="BrowserLease.CdpEndpoint"/> is a single-use URL that expires about a minute after the session is ready, so a
/// dropped connection is not reattached and fails the attempt. An attempt that records video gets the session's own recording.
/// When the run ends, <see cref="SweepAsync"/> stops the sessions of workers that died before they could, and Revyl ends any
/// session the run itself left after <see cref="RevylBrowsersOptions.IdleTimeoutSeconds"/>. <c>REVYL_API_KEY</c> comes from the
/// run's environment, and <c>REVYL_API_URL</c> when set.
/// </summary>
public sealed class RevylBrowsers : IBrowserProvider
{
    private const string AppUrl = "https://app.revyl.ai";

    private const string RecordingFile = "recording.mp4";

    private static readonly HttpClient SharedHttp = new() { Timeout = Timeout.InfiniteTimeSpan };

    private readonly string _app;

    private readonly string _url;

    private readonly WebViewport? _viewport;

    private readonly int _idleTimeoutSeconds;

    private readonly HttpClient _http;

    public RevylBrowsers(RevylBrowsersOptions options)
        : this(options, SharedHttp) { }

    internal RevylBrowsers(RevylBrowsersOptions options, HttpClient http)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (string.IsNullOrWhiteSpace(options.App))
        {
            throw Invalid("`App` is required, as the id of a Revyl web app");
        }

        if (!IsHttpUrl(options.Url))
        {
            throw Invalid("`Url` must be an http(s) URL, without credentials, that Revyl can open");
        }

        if (
            options.Viewport is { } viewport
            && !(viewport.Width is >= 320 and <= 3840 && viewport.Height is >= 240 and <= 2160)
        )
        {
            throw Invalid("`Viewport` must be whole CSS pixels, width 320 to 3840 and height 240 to 2160");
        }

        _idleTimeoutSeconds = options.IdleTimeoutSeconds ?? 600;
        if (_idleTimeoutSeconds < 60)
        {
            throw Invalid("`IdleTimeoutSeconds` must be a whole number of seconds, at least 60");
        }

        _app = options.App.Trim();
        _url = options.Url;
        _viewport = options.Viewport;
        _http = http;
    }

    public string Name => "revyl";

    public BrowserProviderScope Scope => BrowserProviderScope.Attempt;

    public async Task<BrowserLease> AcquireAsync(BrowserRequest request, CancellationToken cancellationToken)
    {
        var credentials = RevylCredentials.From(request.Env);
        var client = new RevylWebClient(_http, credentials);
        var buildId = await client.RegisterUrlBuildAsync(_app, _url, cancellationToken).ConfigureAwait(false);
        var sessionId = Guid.NewGuid().ToString();

        // Recorded before Revyl hears of the session, so a worker that dies from here on leaves it to the sweep.
        await RevylLedger.RememberAsync(request.RunId, request.TargetName, sessionId).ConfigureAwait(false);
        string cdpEndpoint;
        try
        {
            var workflowRunId = await client
                .StartSessionAsync(
                    new RevylSessionRequest(sessionId, _app, buildId, _viewport, _idleTimeoutSeconds),
                    cancellationToken
                )
                .ConfigureAwait(false);
            cdpEndpoint = await client.CdpUrlAsync(workflowRunId, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
        }
        catch (Exception cause)
        {
            // The session id was ours from the start, so a start that failed at any point leaves nothing running.
            string outcome;
            using (var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10)))
            {
                try
                {
                    await client.StopSessionAsync(sessionId, deadline.Token).ConfigureAwait(false);
                    await RevylLedger.ForgetAsync(request.RunId, request.TargetName, sessionId).ConfigureAwait(false);
                    outcome = "stopped";
                }
                catch (Exception stop)
                {
                    outcome =
                        $"stopping it failed, so the run's sweep or Revyl's {_idleTimeoutSeconds} s idle timeout ends it: {stop.Message}";
                }
            }

            throw new InvalidOperationException($"Revyl web session {sessionId} did not start ({outcome})", cause);
        }

        // The viewer needs a Revyl sign-in, so it is safe in a public CI log; another backend's viewer is unknown.
        request.Log(
            (credentials.ApiUrl ?? RevylWebClient.DefaultApiUrl) == RevylWebClient.DefaultApiUrl
                ? $"session {sessionId}, watch at {AppUrl}/sessions/{sessionId}"
                : $"session {sessionId}"
        );
        return new BrowserLease { Id = sessionId, CdpEndpoint = cdpEndpoint };
    }

    public async Task ReleaseAsync(
        BrowserLease lease,
        BrowserReleaseContext context,
        CancellationToken cancellationToken
    )
    {
        await new RevylWebClient(_http, RevylCredentials.From(context.Env))
            .StopSessionAsync(lease.Id, cancellationToken)
            .ConfigureAwait(false);
        await RevylLedger.ForgetAsync(context.RunId, context.TargetName, lease.Id).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<string>> SweepAsync(
        BrowserReleaseContext context,
        CancellationToken cancellationToken
    )
    {
        var open = await RevylLedger.RememberedAsync(context.RunId, context.TargetName).ConfigureAwait(false);
        if (open.Count == 0)
        {
            await RevylLedger.PruneAsync(context.RunId, context.TargetName).ConfigureAwait(false);
            return [];
        }

        var client = new RevylWebClient(_http, RevylCredentials.From(context.Env));
        var outcome = await Sweep
            .ReleaseEachAsync(open, id => client.StopSessionAsync(id, cancellationToken), cancellationToken)
            .ConfigureAwait(false);
        var unstopped = outcome.Failed.Select(failure => failure.Id).ToHashSet();

        // A marker goes only once Revyl confirmed the stop; the marker of a failed stop stays.
        foreach (var id in open.Where(id => !unstopped.Contains(id)))
        {
            await RevylLedger.ForgetAsync(context.RunId, context.TargetName, id).ConfigureAwait(false);
        }

        await RevylLedger.PruneAsync(context.RunId, context.TargetName).ConfigureAwait(false);
        if (outcome.Failed.Count > 0)
        {
            var notStopped = string.Join(", ", outcome.Failed.Select(failure => $"{failure.Id} ({failure.Reason})"));
            throw new InvalidOperationException(
                $"stopped {(outcome.Released.Count == 0 ? "none" : string.Join(", ", outcome.Released))}; could not stop {notStopped}, so Revyl ends each after {_idleTimeoutSeconds} s idle"
            );
        }

        return outcome.Released;
    }

    /// <summary>
    /// Revyl records every web session from its start. Stopping the recording stops the session, since Revyl publishes the
    /// recording only then, and saves it as the attempt's <c>recording.mp4</c>.
    /// </summary>
    public async Task<ProviderRecording?> RecordAsync(
        BrowserLease lease,
        ProviderRecordContext context,
        CancellationToken cancellationToken
    )
    {
        var client = new RevylWebClient(_http, RevylCredentials.From(context.Env));
        var startedAt = await client.StartedAtAsync(lease.Id, cancellationToken).ConfigureAwait(false);
        return new RevylRecording(client, lease.Id, startedAt);
    }

    private static ConfigurationException Invalid(string message) => new("INVALID_CONFIG", $"RevylBrowsers: {message}");

    /// <summary>An <c>http(s)</c> URL without credentials in it.</summary>
    private static bool IsHttpUrl(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var url)
        && url.Scheme is "https" or "http"
        && url.UserInfo.Length == 0;

    private sealed class RevylRecording(RevylWebClient client, string sessionId, DateTimeOffset startedAt)
        : ProviderRecording
    {
        public override DateTimeOffset StartedAt => startedAt;

        public override async Task<ProviderRecordingResult> StopAsync(
            ProviderRecordingStopContext context,
            CancellationToken cancellationToken
        )
        {
            await client.StopSessionAsync(sessionId, cancellationToken).ConfigureAwait(false);
            await client
                .DownloadRecordingAsync(sessionId, Path.Combine(context.Dir, RecordingFile), cancellationToken)
                .ConfigureAwait(false);
            return new ProviderRecordingResult { File = RecordingFile };
        }
    }
}
