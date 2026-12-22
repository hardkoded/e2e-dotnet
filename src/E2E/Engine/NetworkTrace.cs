// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Engine;

/// <summary>
/// The parts of upstream's <c>web/src/network-trace.ts</c> that <c>context.trackRequests</c> reads. The traced network step events
/// themselves are not ported yet (#4238).
/// </summary>
internal static class NetworkTrace
{
    /// <summary>The statuses that carry no body (upstream's <c>NO_BODY_STATUSES</c>).</summary>
    public static readonly System.Collections.Frozen.FrozenSet<int> NoBodyStatuses =
        System.Collections.Frozen.FrozenSet.Create(204, 205, 304);

    public static bool IsHttpUrl(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var parsed)
        && (parsed.Scheme == Uri.UriSchemeHttp || parsed.Scheme == Uri.UriSchemeHttps);

    public static string? MediaTypeOf(string? contentType)
    {
        var media = contentType?.Split(';', 2)[0].Trim().ToLowerInvariant();
        return string.IsNullOrEmpty(media) ? null : media;
    }

    public static bool IsTextLikeMediaType(string? mediaType) =>
        mediaType is "application/json" or "application/xml" or "application/x-www-form-urlencoded"
        || mediaType?.EndsWith("+json", StringComparison.Ordinal) == true
        || mediaType?.StartsWith("text/", StringComparison.Ordinal) == true
        || mediaType?.EndsWith("+xml", StringComparison.Ordinal) == true;

    public static long? DeclaredContentLength(string? header) =>
        long.TryParse(
            header?.Trim(),
            System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture,
            out var value
        )
            ? value
            : null;

    /// <summary>What <paramref name="work"/> yields by <paramref name="deadline"/>; null when it fails or is still running then. The abandoned work's failure is observed.</summary>
    public static async Task<T?> RaceTimeoutAsync<T>(Task<T> work, DateTimeOffset deadline)
        where T : class
    {
        _ = work.ContinueWith(
            static done => _ = done.Exception,
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default
        );
        var remaining = deadline - DateTimeOffset.UtcNow;
        if (remaining <= TimeSpan.Zero)
        {
            return null;
        }

        using var timer = new CancellationTokenSource();
        var first = await Task.WhenAny(work, Task.Delay(remaining, timer.Token)).ConfigureAwait(false);
        await timer.CancelAsync().ConfigureAwait(false);
        return first == work && work.IsCompletedSuccessfully ? await work.ConfigureAwait(false) : null;
    }
}
