// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;

namespace E2E.OAuth;

/// <summary>
/// The handler a subscription model's <see cref="HttpClient"/> sends through. Per request it reads the stored
/// credentials, refreshes them ahead of expiry, replaces any API key header with the bearer token, and lets the
/// provider adjust the request. On a 401 it refreshes once and retries, or, with nothing to refresh, reports that
/// the user signs in again. One refresh serves every model and every concurrent call over the same store,
/// because vendors that rotate refresh tokens reject the second concurrent refresh.
/// </summary>
public sealed class OAuthHandler : DelegatingHandler
{
    /// <summary>Refresh this long before expiry, so a call never starts on a token about to lapse.</summary>
    private const long RefreshSkewMs = 120_000;

    private static readonly TimeSpan RotationWait = TimeSpan.FromMilliseconds(500);
    private const int RotationAttempts = 4;

    private static readonly string[] KeyHeaders = ["x-api-key", "x-goog-api-key", "api-key"];

    private static readonly ConcurrentDictionary<string, SharedState> ByKey = new(StringComparer.Ordinal);
    private static readonly ConditionalWeakTable<ICredentialStore, SharedState> ByStore = new();

    private readonly IOAuthProvider _provider;
    private readonly ICredentialStore _store;
    private readonly string _remedy;
    private readonly SharedState _shared;

    public OAuthHandler(
        IOAuthProvider provider,
        ICredentialStore store,
        string? loginHint = null,
        HttpMessageHandler? inner = null
    )
        : base(inner ?? new HttpClientHandler())
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(store);
        _provider = provider;
        _store = store;
        _remedy = loginHint ?? "run `e2e login " + provider.Id + "`";
        _shared = store.SharedKey is { } key
            ? ByKey.GetOrAdd(key, _ => new SharedState())
            : ByStore.GetValue(store, _ => new SharedState());
    }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        // Captured once so the request can be sent again after a refresh.
        var body = request.Content is null
            ? null
            : await request.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
        var contentHeaders = request.Content?.Headers.ToList();

        var credentials = await CurrentAsync(cancellationToken).ConfigureAwait(false);
        if (Expiring(credentials))
        {
            credentials = await RefreshAsync(credentials, cancellationToken).ConfigureAwait(false);
        }

        var response = await AttemptAsync(request, body, contentHeaders, credentials, cancellationToken)
            .ConfigureAwait(false);
        if (response.StatusCode != HttpStatusCode.Unauthorized)
        {
            return response;
        }

        // Nothing to refresh (Copilot's GitHub token) means the token is revoked for good.
        if (credentials.Refresh.Length == 0)
        {
            var detail = await TokenEndpoint.DescribeAsync(response, cancellationToken).ConfigureAwait(false);
            response.Dispose();
            throw new OAuthException(
                OAuthException.LoginRequired,
                _provider.Name + " rejected the stored token (" + detail + "); " + _remedy
            );
        }

        response.Dispose();
        credentials = await RefreshAsync(credentials, cancellationToken).ConfigureAwait(false);
        return await AttemptAsync(request, body, contentHeaders, credentials, cancellationToken).ConfigureAwait(false);
    }

    private async Task<HttpResponseMessage> AttemptAsync(
        HttpRequestMessage original,
        byte[]? body,
        List<KeyValuePair<string, IEnumerable<string>>>? contentHeaders,
        OAuthCredentials credentials,
        CancellationToken cancellationToken
    )
    {
        using var request = new HttpRequestMessage(original.Method, original.RequestUri) { Version = original.Version };
        foreach (var header in original.Headers)
        {
            request.Headers.TryAddWithoutValidation(header.Key, header.Value);
        }

        if (body is not null)
        {
            request.Content = new ByteArrayContent(body);
            foreach (var header in contentHeaders ?? [])
            {
                request.Content.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }
        }

        foreach (var name in KeyHeaders)
        {
            request.Headers.Remove(name);
        }

        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", credentials.Access);
        request.Headers.Remove("User-Agent");
        request.Headers.TryAddWithoutValidation("User-Agent", Internal.ModelHttp.UserAgent);
        await _provider.PrepareAsync(request, credentials, cancellationToken).ConfigureAwait(false);
        return await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
    }

    private async Task<OAuthCredentials> CurrentAsync(CancellationToken cancellationToken)
    {
        var before = _shared.Renewed.TryGetValue(_provider.Id, out var noted) ? noted : null;
        var stored = await _store.GetAsync(_provider.Id, cancellationToken).ConfigureAwait(false);
        var kept = _shared.Renewed.TryGetValue(_provider.Id, out var heldRenewed) ? heldRenewed : null;
        // A login renewed while the store answered can't be weighed against that answer, which may be older or newer: read again.
        while (!ReferenceEquals(kept, before))
        {
            before = kept;
            stored = await _store.GetAsync(_provider.Id, cancellationToken).ConfigureAwait(false);
            kept = _shared.Renewed.TryGetValue(_provider.Id, out heldRenewed) ? heldRenewed : null;
        }

        // What this process renewed wins while the source still holds the login it stands in for; a login or logout meanwhile wins over it.
        if (kept is not null)
        {
            if (CredentialStores.SameLogin(stored, kept.Over))
            {
                return Known(kept.Credentials);
            }

            // Only the renewal this read validated: a newer one installed meanwhile stands.
            ((System.Collections.Generic.ICollection<KeyValuePair<string, Renewed>>)_shared.Renewed).Remove(
                new KeyValuePair<string, Renewed>(_provider.Id, kept)
            );
        }

        if (stored is null)
        {
            throw new OAuthException(
                OAuthException.NotLoggedIn,
                "no " + _provider.Name + " login is stored; " + _remedy
            );
        }

        // The store holds this provider's own shape.
        return Known(stored);
    }

    /// <summary>
    /// <paramref name="credentials"/>, once the run redacts them like a provider key: before a token is sent anywhere, to the vendor's API or
    /// its token endpoint, an answer that quotes it back is covered. Upstream's <c>known</c>.
    /// </summary>
    private OAuthCredentials Known(OAuthCredentials credentials)
    {
        Secrecy.RegisterProviderKey(_provider.Id + ".access-token", credentials.Access);
        Secrecy.RegisterProviderKey(_provider.Id + ".refresh-token", credentials.Refresh);
        return credentials;
    }

    private Task<OAuthCredentials> RefreshAsync(OAuthCredentials stale, CancellationToken cancellationToken)
    {
        lock (_shared)
        {
            if (_shared.Refreshing.TryGetValue(_provider.Id, out var pending))
            {
                return pending.WaitAsync(cancellationToken);
            }

            // Not tied to one caller's token: a caller that gives up must not fail the others waiting on it.
            pending = RefreshOnceAsync(stale, CancellationToken.None);
            _shared.Refreshing[_provider.Id] = pending;
            _ = pending.ContinueWith(
                _ =>
                {
                    lock (_shared)
                    {
                        _shared.Refreshing.Remove(_provider.Id);
                    }
                },
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default
            );
            return pending.WaitAsync(cancellationToken);
        }
    }

    private async Task<OAuthCredentials> RefreshOnceAsync(OAuthCredentials stale, CancellationToken cancellationToken)
    {
        var outcome = await _store
            .ExclusiveAsync(
                _provider.Id,
                async () =>
                {
                    // Another process may have refreshed already: prefer what the store holds now.
                    var latest = await CurrentAsync(cancellationToken).ConfigureAwait(false);
                    if (latest.Access != stale.Access && !Expiring(latest))
                    {
                        return new RefreshOutcome(latest, null, null);
                    }

                    try
                    {
                        // No deadline: the vendor may rotate the token before a late answer, and dropping that answer loses the login.
                        var renewed = Known(
                            await _provider.RefreshAsync(latest, cancellationToken).ConfigureAwait(false)
                        );
                        await PersistAsync(latest, renewed, cancellationToken).ConfigureAwait(false);
                        return new RefreshOutcome(renewed, null, null);
                    }
                    catch (OAuthException ex) when (ex.Code == OAuthException.LoginRequired)
                    {
                        return new RefreshOutcome(null, ex, latest);
                    }
                },
                cancellationToken
            )
            .ConfigureAwait(false);
        if (outcome.Renewed is not null)
        {
            return outcome.Renewed;
        }

        // After the lock, so waiters on a revoked login do not wait out each other's poll.
        var rotated = await RotatedElsewhereAsync(outcome.Sent!, cancellationToken).ConfigureAwait(false);
        if (rotated is not null)
        {
            return rotated;
        }

        var rejected = outcome.Rejected!;
        throw new OAuthException(OAuthException.LoginRequired, rejected.Message + "; " + _remedy, rejected);
    }

    /// <summary>After a rejected refresh token: the credentials another process stored meanwhile, if any.</summary>
    private async Task<OAuthCredentials?> RotatedElsewhereAsync(
        OAuthCredentials rejected,
        CancellationToken cancellationToken
    )
    {
        for (var attempt = 0; attempt < RotationAttempts; attempt++)
        {
            var latest = await CurrentAsync(cancellationToken).ConfigureAwait(false);
            if (latest.Refresh != rejected.Refresh)
            {
                return latest;
            }

            await Task.Delay(RotationWait, cancellationToken).ConfigureAwait(false);
        }

        return null;
    }

    /// <summary>
    /// Stores what <paramref name="sent"/> was renewed to, unless a login or logout replaced the stored login meanwhile. The vendor has already
    /// rotated <paramref name="sent"/>, so when the store cannot take <paramref name="renewed"/>, this process keeps it rather than lose the login;
    /// a failed write still fails the call, since every other process reads the rotated token from the file.
    /// </summary>
    private async Task PersistAsync(
        OAuthCredentials sent,
        OAuthCredentials renewed,
        CancellationToken cancellationToken
    )
    {
        var kept = _shared.Renewed.TryGetValue(_provider.Id, out var held) ? held : null;
        // When `sent` was itself kept in memory, the store still holds the login it stood in for.
        var stored = kept is not null && CredentialStores.SameLogin(sent, kept.Credentials) ? kept.Over : sent;
        try
        {
            await _store.ReplaceAsync(_provider.Id, stored, renewed, cancellationToken).ConfigureAwait(false);
            if (kept is not null)
            {
                // Only the kept login this renewal stood in for: a newer one installed meanwhile stands.
                ((System.Collections.Generic.ICollection<KeyValuePair<string, Renewed>>)_shared.Renewed).Remove(
                    new KeyValuePair<string, Renewed>(_provider.Id, kept)
                );
            }
        }
        catch (Exception cause)
        {
            _shared.Renewed[_provider.Id] = new Renewed(renewed, stored);
            if (cause is OAuthException { Code: OAuthException.Misconfigured })
            {
                // A read-only store (the environment) keeps the renewal for this process.
                return;
            }

            throw new OAuthException(
                OAuthException.FlowFailed,
                "the renewed "
                    + _provider.Name
                    + " login could not be saved ("
                    + cause.Message
                    + "); this process keeps using it, other processes have to "
                    + _remedy,
                cause
            );
        }
    }

    private static bool Expiring(OAuthCredentials credentials)
    {
        return credentials.Expires != 0
            && credentials.Expires - RefreshSkewMs <= DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    }

    private sealed record RefreshOutcome(OAuthCredentials? Renewed, OAuthException? Rejected, OAuthCredentials? Sent);

    /// <summary>Credentials renewed for this process that the source does not hold, and the stored login they stand in for. Upstream's <c>Renewed</c>.</summary>
    private sealed record Renewed(OAuthCredentials Credentials, OAuthCredentials Over);

    private sealed class SharedState
    {
        public Dictionary<string, Task<OAuthCredentials>> Refreshing { get; } = new(StringComparer.Ordinal);

        public ConcurrentDictionary<string, Renewed> Renewed { get; } = new(StringComparer.Ordinal);
    }
}
