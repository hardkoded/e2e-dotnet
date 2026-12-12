// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Bidi.Install;
using WebDriverBiDi;
using WebDriverBiDi.Network;
using WebDriverBiDi.Storage;

namespace E2E.Bidi;

/// <summary>A cookie, as the fixture reads and writes it. Upstream's <c>BrowserCookie</c> in <c>cookie-store.ts</c>.</summary>
/// <param name="Name">The cookie's name.</param>
/// <param name="Value">The cookie's value.</param>
/// <param name="Domain">The cookie's domain.</param>
/// <param name="Path">The cookie's path.</param>
/// <param name="Expires">Seconds since the epoch; null for a session cookie.</param>
/// <param name="HttpOnly">The HttpOnly flag.</param>
/// <param name="Secure">The Secure flag.</param>
/// <param name="SameSite"><c>Strict</c>, <c>Lax</c>, or <c>None</c>.</param>
internal sealed record BrowserCookie(
    string Name,
    string Value,
    string Domain,
    string? Path = null,
    double? Expires = null,
    bool? HttpOnly = null,
    bool? Secure = null,
    string? SameSite = null
);

/// <summary>
/// The cookies of one user context, read and written through the browser's storage. Port of upstream's <c>packages/bidi/src/cookie-store.ts</c>.
/// .NET-only holder name: C# has no free functions.
/// </summary>
internal static class CookieStore
{
    /// <summary>The cookies the browser stores for a user context. Upstream's <c>storedCookies</c>.</summary>
    public static async Task<IReadOnlyList<BrowserCookie>> StoredCookiesAsync(
        BiDiDriver driver,
        string userContext,
        BrowserName browser,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(driver);
        var result = await driver
            .Storage.GetCookiesAsync(
                new GetCookiesCommandParameters { Partition = Partition(userContext) },
                null,
                cancellationToken
            )
            .ConfigureAwait(false);
        return
        [
            .. result.Cookies.Select(cookie => new BrowserCookie(
                cookie.Name,
                cookie.Value.Type == BytesValueType.String
                    ? cookie.Value.Value
                    : System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(cookie.Value.Value)),
                cookie.Domain,
                cookie.Path,
                cookie.EpochExpires is { } expiry ? expiry : null,
                cookie.HttpOnly,
                cookie.Secure,
                Cookies.SameSiteOf(SameSiteName(cookie.SameSite), browser)
            )),
        ];
    }

    /// <summary>Sets cookies in a user context, each one through the budget. Upstream's <c>storeCookies</c>.</summary>
    public static async Task StoreCookiesAsync(
        BiDiDriver driver,
        string userContext,
        IReadOnlyList<BrowserCookie> cookies,
        Budget budget
    )
    {
        ArgumentNullException.ThrowIfNull(driver);
        ArgumentNullException.ThrowIfNull(cookies);
        ArgumentNullException.ThrowIfNull(budget);
        foreach (var cookie in cookies)
        {
            var partial = new PartialCookie(cookie.Name, BytesValue.FromString(cookie.Value), cookie.Domain)
            {
                Path = cookie.Path,
                HttpOnly = cookie.HttpOnly,
                Secure = cookie.Secure,
                SameSite = cookie.SameSite switch
                {
                    null => null,
                    "Strict" => CookieSameSiteValue.Strict,
                    "Lax" => CookieSameSiteValue.Lax,
                    _ => CookieSameSiteValue.None,
                },
            };
            if (cookie.Expires is { } expires)
            {
                partial.Expires = DateTimeOffset
                    .FromUnixTimeSeconds((long)Math.Round(expires, MidpointRounding.AwayFromZero))
                    .UtcDateTime;
            }

            await budget
                .SendAsync(() =>
                    driver.Storage.SetCookieAsync(
                        new SetCookieCommandParameters(partial) { Partition = Partition(userContext) },
                        null,
                        budget.Call.Signal
                    )
                )
                .ConfigureAwait(false);
        }
    }

    /// <summary>Deletes cookies of a user context: every one, or those listed. Upstream's <c>deleteCookies</c>.</summary>
    public static async Task DeleteCookiesAsync(
        BiDiDriver driver,
        string userContext,
        IReadOnlyList<BrowserCookie>? only,
        Budget budget
    )
    {
        ArgumentNullException.ThrowIfNull(driver);
        ArgumentNullException.ThrowIfNull(budget);
        if (only is null)
        {
            await budget
                .SendAsync(() =>
                    driver.Storage.DeleteCookiesAsync(
                        new DeleteCookiesCommandParameters { Partition = Partition(userContext) },
                        null,
                        budget.Call.Signal
                    )
                )
                .ConfigureAwait(false);
            return;
        }

        foreach (var cookie in only)
        {
            await budget
                .SendAsync(() =>
                    driver.Storage.DeleteCookiesAsync(
                        new DeleteCookiesCommandParameters
                        {
                            Partition = Partition(userContext),
                            Filter = new CookieFilter
                            {
                                Name = cookie.Name,
                                Domain = cookie.Domain,
                                Path = cookie.Path,
                            },
                        },
                        null,
                        budget.Call.Signal
                    )
                )
                .ConfigureAwait(false);
        }
    }

    private static StorageKeyPartitionDescriptor Partition(string userContext) => new() { UserContextId = userContext };

    private static string? SameSiteName(CookieSameSiteValue? sameSite) =>
        sameSite switch
        {
            CookieSameSiteValue.Strict => "strict",
            CookieSameSiteValue.Lax => "lax",
            CookieSameSiteValue.None => "none",
            CookieSameSiteValue.Default => "default",
            _ => null,
        };
}
