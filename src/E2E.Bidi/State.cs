// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using WebDriverBiDi;
using WebDriverBiDi.BrowsingContext;
using WebDriverBiDi.Network;
using WebDriverBiDi.Script;
using WebDriverBiDi.Session;
using WebDriverBiDi.Storage;

namespace E2E.Bidi;

/// <summary>Bytes as the protocol names them: a <c>string</c> or <c>base64</c> value. Upstream's <c>Network.BytesValue</c> inside a stored cookie.</summary>
/// <param name="Type"><c>string</c> or <c>base64</c>.</param>
/// <param name="Value">The text, or its base 64.</param>
internal sealed record StoredBytes(string Type, string Value);

/// <summary>A cookie of the snapshot, as the protocol's <c>Storage.PartialCookie</c> carries it. Upstream's inline cookie type of <c>StoredState</c>.</summary>
/// <param name="Name">The cookie's name.</param>
/// <param name="Value">The cookie's value.</param>
/// <param name="Domain">The cookie's domain.</param>
/// <param name="Path">The cookie's path.</param>
/// <param name="HttpOnly">The HttpOnly flag.</param>
/// <param name="Secure">The Secure flag.</param>
/// <param name="SameSite"><c>strict</c>, <c>lax</c>, <c>none</c>, or <c>default</c>.</param>
/// <param name="Expiry">Seconds since the epoch; null for a session cookie.</param>
internal sealed record StoredCookie(
    string Name,
    StoredBytes Value,
    string Domain,
    string? Path = null,
    bool? HttpOnly = null,
    bool? Secure = null,
    string? SameSite = null,
    long? Expiry = null
);

/// <summary>One origin of the snapshot with its <c>localStorage</c> entries, each a key and a value. Upstream's inline origin type of <c>StoredState</c>.</summary>
/// <param name="Origin">The http(s) origin.</param>
/// <param name="LocalStorage">The key and value pairs, in the order the page held them.</param>
internal sealed record StoredOrigin(string Origin, IReadOnlyList<KeyValuePair<string, string>> LocalStorage);

/// <summary>The snapshot's data. Upstream's <c>StoredState</c>.</summary>
/// <param name="Cookies">The user context's cookies.</param>
/// <param name="Origins">The origins with their <c>localStorage</c>.</param>
internal sealed record StoredState(IReadOnlyList<StoredCookie> Cookies, IReadOnlyList<StoredOrigin> Origins);

/// <summary>
/// What the browser needs to seed one origin's storage: a tab of the user context to load it in, and a way to close that tab. Upstream's
/// <c>SeedTabs</c>; the C# name takes the interface prefix.
/// </summary>
internal interface ISeedTabs
{
    /// <summary>Opens a tab of the user context and answers its browsing context.</summary>
    Task<string> OpenAsync();

    /// <summary>Closes the tab <paramref name="context"/>.</summary>
    Task CloseAsync(string context);
}

/// <summary>
/// Saved sessions: what a setup test's <c>session.save</c> keeps of a handle and an ordinary test's restore puts back. The snapshot holds the
/// user context's cookies, <c>httpOnly</c> ones included, and the <c>localStorage</c> of every origin an open tab shows, as JSON. Restoring
/// replaces the handle's whole user context, never merges into it. The harness owns the bytes once <c>storage.get</c> returns; nothing here
/// keeps, logs, or prints them. Port of upstream's <c>packages/bidi/src/state.ts</c>. .NET-only holder name: C# has no free functions.
/// </summary>
internal static partial class State
{
    private const string StateFormat = "e2e-bidi-storage";
    private const int StateVersion = 1;

    private const string ReadFunction = """
        () => { if (!/^https?:\/\//.test(location.origin)) return [location.origin, []]; const entries = []; for (let index = 0; index < localStorage.length; index += 1) { const key = localStorage.key(index); entries.push([key, localStorage.getItem(key) ?? ""]); } return [location.origin, entries]; }
        """;

    private const string WriteFunction = """
        (origin, entries) => { if (location.origin !== origin) return false; localStorage.clear(); for (const [key, value] of entries) localStorage.setItem(key, value); return true; }
        """;

    /// <summary>Captures the user context's cookies and the <c>localStorage</c> of each origin the <paramref name="contexts"/> show. Upstream's <c>captureState</c>.</summary>
    public static async Task<EngineStorageData> CaptureStateAsync(
        BiDiDriver driver,
        string userContext,
        IReadOnlyList<string> contexts,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(driver);
        ArgumentNullException.ThrowIfNull(contexts);
        var stored = await driver
            .Storage.GetCookiesAsync(
                new GetCookiesCommandParameters { Partition = Partition(userContext) },
                null,
                cancellationToken
            )
            .ConfigureAwait(false);
        var origins = new List<StoredOrigin>();
        foreach (var context in contexts)
        {
            // A read that fails throws, since a snapshot missing a tab's storage would restore a session the setup test never saved; a
            // tab that closed meanwhile shows nothing to save.
            StoredOrigin? read;
            try
            {
                read = await ReadLocalStorageAsync(driver, context, cancellationToken).ConfigureAwait(false);
            }
            catch (WebDriverBiDiErrorResponseException error) when (error.ErrorCode == ErrorCode.NoSuchFrame)
            {
                continue;
            }

            // An opaque origin (about:blank, data:) keeps no storage a restore could put back.
            if (!HttpOrigin().IsMatch(read.Origin) || origins.Any(origin => origin.Origin == read.Origin))
            {
                continue;
            }

            origins.Add(read);
        }

        var data = new StoredState(
            [
                .. stored.Cookies.Select(cookie => new StoredCookie(
                    cookie.Name,
                    cookie.Value.Type == BytesValueType.String
                        ? new StoredBytes("string", cookie.Value.Value)
                        : new StoredBytes("base64", cookie.Value.Value),
                    cookie.Domain,
                    cookie.Path,
                    cookie.HttpOnly,
                    cookie.Secure,
                    SameSiteName(cookie.SameSite),
                    cookie.EpochExpires is { } expiry ? (long)expiry : null
                )),
            ],
            origins
        );
        return new EngineStorageData(Encode(data));
    }

    /// <summary>
    /// The data of the snapshot bytes this engine wrote, or <c>SESSION_INVALID</c> for any other, without echoing its contents. Upstream's
    /// <c>readState</c>.
    /// </summary>
    public static StoredState ReadState(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(new UTF8Encoding(false, true).GetString(bytes));
        }
        catch (Exception cause) when (cause is JsonException or ArgumentException)
        {
            throw new ConfigurationException("SESSION_INVALID", "the saved session is not a bidi storage snapshot");
        }

        using (document)
        {
            var envelope = document.RootElement;
            JsonElement format = default;
            JsonElement version = default;
            JsonElement data = default;
            if (envelope.ValueKind == JsonValueKind.Object)
            {
                envelope.TryGetProperty("format", out format);
                envelope.TryGetProperty("version", out version);
                envelope.TryGetProperty("data", out data);
            }

            if (
                format.ValueKind != JsonValueKind.String
                || format.GetString() != StateFormat
                || version.ValueKind != JsonValueKind.Number
                || version.GetDouble() != StateVersion
            )
            {
                var formatText = format.ValueKind == JsonValueKind.String ? format.GetString() : "unknown";
                var versionText =
                    version.ValueKind == JsonValueKind.Number
                        ? version.GetDouble().ToString("R", CultureInfo.InvariantCulture)
                        : "unknown";
                throw new ConfigurationException(
                    "SESSION_INVALID",
                    $"unsupported state format {formatText}@{versionText}"
                );
            }

            return StoredStateOf(data)
                ?? throw new ConfigurationException(
                    "SESSION_INVALID",
                    "the saved session is not a bidi storage snapshot"
                );
        }
    }

    /// <summary>
    /// Puts a snapshot into a fresh user context: its cookies, then each origin's <c>localStorage</c>, written from a page of that origin in
    /// a tab opened for it. The engine answers that page's request itself with an empty document, so the app's server never sees it; a
    /// browser that cannot intercept loads the origin's root from the app instead. Upstream's <c>restoreState</c>.
    /// </summary>
    public static async Task RestoreStateAsync(
        BiDiDriver driver,
        string userContext,
        StoredState data,
        ISeedTabs tabs,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(driver);
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(tabs);
        foreach (var cookie in data.Cookies)
        {
            await driver
                .Storage.SetCookieAsync(
                    new SetCookieCommandParameters(PartialCookieOf(cookie)) { Partition = Partition(userContext) },
                    null,
                    cancellationToken
                )
                .ConfigureAwait(false);
        }

        foreach (var (origin, localStorage) in data.Origins.Select(entry => (entry.Origin, entry.LocalStorage)))
        {
            if (localStorage.Count == 0)
            {
                continue;
            }

            var context = await tabs.OpenAsync().ConfigureAwait(false);
            try
            {
                await LoadBlankAsync(driver, context, $"{origin}/", cancellationToken).ConfigureAwait(false);

                // Writes only into the saved origin: loaded from the app's server, the page can have redirected elsewhere.
                var parameters = new CallFunctionCommandParameters(WriteFunction, new ContextTarget(context), false)
                {
                    ResultOwnership = ResultOwnership.None,
                };
                parameters.Arguments.Add(LocalValue.String(origin));
                parameters.Arguments.Add(
                    LocalValue.Array([
                        .. localStorage.Select(pair =>
                            LocalValue.Array([LocalValue.String(pair.Key), LocalValue.String(pair.Value)])
                        ),
                    ])
                );
                var answer = await driver
                    .Script.CallFunctionAsync(parameters, null, cancellationToken)
                    .ConfigureAwait(false);
                if (answer is EvaluateResultException)
                {
                    throw new EngineException(
                        EngineErrorCodes.InvalidState,
                        $"the saved session's storage could not be written for {origin}",
                        retryable: false
                    );
                }

                if (answer is not EvaluateResultSuccess { Result: BooleanRemoteValue { Value: true } })
                {
                    throw new EngineException(
                        EngineErrorCodes.InvalidState,
                        $"the saved session's storage was not written for {origin}: loading {origin}/ ended on another origin",
                        retryable: false
                    );
                }
            }
            finally
            {
                await tabs.CloseAsync(context).ConfigureAwait(false);
            }
        }
    }

    /// <summary>Loads <paramref name="url"/> in <paramref name="context"/> as an empty document the engine serves, or from the network when interception is not available.</summary>
    private static async Task LoadBlankAsync(
        BiDiDriver driver,
        string context,
        string url,
        CancellationToken cancellationToken
    )
    {
        string? intercept = null;
        string? subscription = null;
        var observer = driver.Network.OnBeforeRequestSent.AddObserver(
            @event =>
            {
                if (@event.BrowsingContextId != context || !@event.IsBlocked)
                {
                    return;
                }

                _ = ProvideBlankAsync(driver, @event.Request.RequestId);
            },
            ObservableEventHandlerOptions.RunHandlerAsynchronously
        );
        try
        {
            try
            {
                var subscribed = await driver
                    .Session.SubscribeAsync(
                        new SubscribeCommandParameters(["network.beforeRequestSent"], [context]),
                        null,
                        cancellationToken
                    )
                    .ConfigureAwait(false);
                subscription = subscribed.SubscriptionId;
                var pattern = new AddInterceptCommandParameters(InterceptPhase.BeforeRequestSent);
                pattern.Contexts.Add(context);
                pattern.UrlPatterns.Add(new UrlPatternString(url));
                var added = await driver
                    .Network.AddInterceptAsync(pattern, null, cancellationToken)
                    .ConfigureAwait(false);
                intercept = added.InterceptId;
            }
            catch (Exception cause) when (cause is WebDriverBiDiException)
            {
                // No interception here: the page comes from the app's server.
            }

            await driver
                .BrowsingContext.NavigateAsync(
                    new NavigateCommandParameters(context, url) { Wait = ReadinessState.Complete },
                    null,
                    cancellationToken
                )
                .ConfigureAwait(false);
        }
        finally
        {
            observer.Unobserve();
            if (intercept is not null)
            {
                await QuietlyAsync(() =>
                        driver.Network.RemoveInterceptAsync(new RemoveInterceptCommandParameters(intercept))
                    )
                    .ConfigureAwait(false);
            }

            if (subscription is not null)
            {
                await QuietlyAsync(() =>
                        driver.Session.UnsubscribeAsync(new UnsubscribeByIdsCommandParameters(subscription))
                    )
                    .ConfigureAwait(false);
            }
        }
    }

    /// <summary>Answers a blocked request with an empty document; failed, the request ends the navigation with an error.</summary>
    private static async Task ProvideBlankAsync(BiDiDriver driver, string request)
    {
        try
        {
            var response = new ProvideResponseCommandParameters(request)
            {
                StatusCode = 200,
                ReasonPhrase = "OK",
                Body = BytesValue.FromString("<!doctype html><title></title>"),
            };
            response.Headers = [new Header("content-type", "text/html; charset=utf-8")];
            await driver.Network.ProvideResponseAsync(response).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // A request left blocked would keep the navigation waiting for good; failed, it ends the navigation with an error.
        catch (Exception)
        {
            await QuietlyAsync(() => driver.Network.FailRequestAsync(new FailRequestCommandParameters(request)))
                .ConfigureAwait(false);
        }
#pragma warning restore CA1031
    }

    /// <summary>Runs a cleanup command and ignores its failure. Upstream's <c>.catch(() =&gt; undefined)</c>.</summary>
    private static async Task QuietlyAsync(Func<Task> command)
    {
        try
        {
            await command().ConfigureAwait(false);
        }
#pragma warning disable CA1031 // A cleanup that fails leaves nothing to do: the browser closed, or took the command back.
        catch (Exception)
#pragma warning restore CA1031
        { }
    }

    /// <summary>The origin a context shows and its <c>localStorage</c> entries, none for a page outside http(s), whose storage the page cannot read. Upstream's <c>readLocalStorage</c>.</summary>
    private static async Task<StoredOrigin> ReadLocalStorageAsync(
        BiDiDriver driver,
        string context,
        CancellationToken cancellationToken
    )
    {
        var parameters = new CallFunctionCommandParameters(ReadFunction, new ContextTarget(context), false)
        {
            ResultOwnership = ResultOwnership.None,
        };
        var answer = await driver.Script.CallFunctionAsync(parameters, null, cancellationToken).ConfigureAwait(false);
        var unreadable = new EngineException(
            EngineErrorCodes.EngineFailure,
            "a tab's localStorage could not be read for the saved session",
            retryable: false
        );
        if (answer is not EvaluateResultSuccess { Result: CollectionRemoteValue { Value: { } outer } })
        {
            throw unreadable;
        }

        if (
            outer.Count < 2
            || outer[0] is not StringRemoteValue { Value: { } origin }
            || outer[1] is not CollectionRemoteValue { Value: { } entries }
        )
        {
            throw unreadable;
        }

        var pairs = new List<KeyValuePair<string, string>>();
        foreach (var entry in entries)
        {
            if (
                entry is CollectionRemoteValue { Value: { } pair }
                && pair.Count >= 2
                && pair[0] is StringRemoteValue { Value: { } key }
                && pair[1] is StringRemoteValue { Value: { } value }
            )
            {
                pairs.Add(new KeyValuePair<string, string>(key, value));
            }
        }

        return new StoredOrigin(origin, pairs);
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

    private static PartialCookie PartialCookieOf(StoredCookie cookie)
    {
        var partial = new PartialCookie(
            cookie.Name,
            cookie.Value.Type == "base64"
                ? BytesValue.FromBase64String(cookie.Value.Value)
                : BytesValue.FromString(cookie.Value.Value),
            cookie.Domain
        )
        {
            Path = cookie.Path,
            HttpOnly = cookie.HttpOnly,
            Secure = cookie.Secure,
            SameSite = cookie.SameSite switch
            {
                "strict" => CookieSameSiteValue.Strict,
                "lax" => CookieSameSiteValue.Lax,
                "none" => CookieSameSiteValue.None,
                "default" => CookieSameSiteValue.Default,
                _ => null,
            },
        };
        if (cookie.Expiry is { } expiry)
        {
            partial.Expires = DateTimeOffset.FromUnixTimeSeconds(expiry).UtcDateTime;
        }

        return partial;
    }

    /// <summary>The snapshot as JSON: its format and version, and its data. Upstream's <c>StoredEnvelope</c> through <c>JSON.stringify</c>.</summary>
    private static byte[] Encode(StoredState data)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("format", StateFormat);
            writer.WriteNumber("version", StateVersion);
            writer.WriteStartObject("data");
            writer.WriteStartArray("cookies");
            foreach (var cookie in data.Cookies)
            {
                writer.WriteStartObject();
                writer.WriteString("name", cookie.Name);
                writer.WriteStartObject("value");
                writer.WriteString("type", cookie.Value.Type);
                writer.WriteString("value", cookie.Value.Value);
                writer.WriteEndObject();
                writer.WriteString("domain", cookie.Domain);
                if (cookie.Path is not null)
                {
                    writer.WriteString("path", cookie.Path);
                }

                if (cookie.HttpOnly is { } httpOnly)
                {
                    writer.WriteBoolean("httpOnly", httpOnly);
                }

                if (cookie.Secure is { } secure)
                {
                    writer.WriteBoolean("secure", secure);
                }

                if (cookie.SameSite is not null)
                {
                    writer.WriteString("sameSite", cookie.SameSite);
                }

                if (cookie.Expiry is { } expiry)
                {
                    writer.WriteNumber("expiry", expiry);
                }

                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteStartArray("origins");
            foreach (var origin in data.Origins)
            {
                writer.WriteStartObject();
                writer.WriteString("origin", origin.Origin);
                writer.WriteStartArray("localStorage");
                foreach (var pair in origin.LocalStorage)
                {
                    writer.WriteStartArray();
                    writer.WriteStringValue(pair.Key);
                    writer.WriteStringValue(pair.Value);
                    writer.WriteEndArray();
                }

                writer.WriteEndArray();
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        return stream.ToArray();
    }

    /// <summary>The snapshot's data when <paramref name="value"/> is one this engine wrote, else null. Upstream's <c>isStoredState</c>.</summary>
    private static StoredState? StoredStateOf(JsonElement value)
    {
        if (
            value.ValueKind != JsonValueKind.Object
            || !value.TryGetProperty("cookies", out var cookies)
            || cookies.ValueKind != JsonValueKind.Array
            || !value.TryGetProperty("origins", out var origins)
            || origins.ValueKind != JsonValueKind.Array
        )
        {
            return null;
        }

        var storedCookies = new List<StoredCookie>();
        foreach (var cookie in cookies.EnumerateArray())
        {
            if (StoredCookieOf(cookie) is not { } stored)
            {
                return null;
            }

            storedCookies.Add(stored);
        }

        var storedOrigins = new List<StoredOrigin>();
        foreach (var entry in origins.EnumerateArray())
        {
            if (StoredOriginOf(entry) is not { } stored)
            {
                return null;
            }

            storedOrigins.Add(stored);
        }

        return new StoredState(storedCookies, storedOrigins);
    }

    private static StoredCookie? StoredCookieOf(JsonElement cookie)
    {
        if (
            cookie.ValueKind != JsonValueKind.Object
            || StringOf(cookie, "name") is not { } name
            || StringOf(cookie, "domain") is not { } domain
            || !cookie.TryGetProperty("value", out var bytes)
            || bytes.ValueKind != JsonValueKind.Object
            || StringOf(bytes, "type") is not { } type
            || type is not ("string" or "base64")
            || StringOf(bytes, "value") is not { } text
        )
        {
            return null;
        }

        if (
            !Optional(cookie, "path", JsonValueKind.String, out var path)
            || !OptionalBoolean(cookie, "httpOnly", out var httpOnly)
            || !OptionalBoolean(cookie, "secure", out var secure)
        )
        {
            return null;
        }

        string? sameSite = null;
        if (cookie.TryGetProperty("sameSite", out var sameSiteValue))
        {
            sameSite = sameSiteValue.ValueKind == JsonValueKind.String ? sameSiteValue.GetString() : null;
            if (sameSite is not ("strict" or "lax" or "none" or "default"))
            {
                return null;
            }
        }

        long? expiry = null;
        if (cookie.TryGetProperty("expiry", out var expiryValue))
        {
            // Number.isSafeInteger and at least 0.
            if (expiryValue.ValueKind != JsonValueKind.Number)
            {
                return null;
            }

            var number = expiryValue.GetDouble();
            if (number < 0 || Math.Floor(number) != number || number > 9007199254740991)
            {
                return null;
            }

            expiry = (long)number;
        }

        return new StoredCookie(
            name,
            new StoredBytes(type, text),
            domain,
            path?.GetString(),
            httpOnly,
            secure,
            sameSite,
            expiry
        );
    }

    private static StoredOrigin? StoredOriginOf(JsonElement entry)
    {
        if (
            entry.ValueKind != JsonValueKind.Object
            || StringOf(entry, "origin") is not { } origin
            || !IsOrigin(origin)
            || !entry.TryGetProperty("localStorage", out var storage)
            || storage.ValueKind != JsonValueKind.Array
        )
        {
            return null;
        }

        var pairs = new List<KeyValuePair<string, string>>();
        foreach (var pair in storage.EnumerateArray())
        {
            if (
                pair.ValueKind != JsonValueKind.Array
                || pair.GetArrayLength() != 2
                || pair[0].ValueKind != JsonValueKind.String
                || pair[1].ValueKind != JsonValueKind.String
            )
            {
                return null;
            }

            pairs.Add(new KeyValuePair<string, string>(pair[0].GetString()!, pair[1].GetString()!));
        }

        return new StoredOrigin(origin, pairs);
    }

    private static string? StringOf(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    /// <summary>Whether <paramref name="name"/> is absent or a value of <paramref name="kind"/>; a JSON null is neither.</summary>
    private static bool Optional(JsonElement element, string name, JsonValueKind kind, out JsonElement? value)
    {
        if (!element.TryGetProperty(name, out var found))
        {
            value = null;
            return true;
        }

        value = found;
        return found.ValueKind == kind;
    }

    private static bool OptionalBoolean(JsonElement element, string name, out bool? value)
    {
        value = null;
        if (!element.TryGetProperty(name, out var found))
        {
            return true;
        }

        if (found.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            return false;
        }

        value = found.GetBoolean();
        return true;
    }

    /// <summary>True for an http(s) origin as the browser writes one (<c>http://localhost:3000</c>), which a restore can load. Upstream's <c>isOrigin</c>.</summary>
    private static bool IsOrigin(string origin) =>
        HttpOrigin().IsMatch(origin)
        && Uri.TryCreate(origin, UriKind.Absolute, out var url)
        && url.GetLeftPart(UriPartial.Authority) == origin
        && url.UserInfo == "";

    [GeneratedRegex(@"^https?://", RegexOptions.CultureInvariant, 2000)]
    private static partial Regex HttpOrigin();
}
