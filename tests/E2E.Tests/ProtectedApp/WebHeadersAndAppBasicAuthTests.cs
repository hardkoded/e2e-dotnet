// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Net;
using E2E.Engine;
using static E2E.Tests.ProtectedApp.ProtectedAppFixture;

namespace E2E.Tests.ProtectedApp;

/// <summary>
/// <c>describe('web({ headers }) and app.basicAuth')</c>: reaching an app behind a gate — configured request
/// headers ride requests that start at the app's origin, on every context the attempt opens, and the app's
/// basic-auth credentials (resolved, as the harness hands them to the start) answer only its challenge. A request
/// that starts at another origin gets neither unless <c>CredentialOrigins</c> lists it; a redirect carries the
/// configured headers only on the hops that land on an allowed origin. A second fixture instance stands in for
/// another origin, on the same host under another port, and as <c>localhost</c> rather than <c>127.0.0.1</c> for
/// a third-party site. Partial: a second
/// context opened beside the first on one worker (upstream's) has no port here — one attempt opens one context —
/// and the secret-password <c>it</c> moved to the engine-secrets tests, where core resolves the handle.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class WebHeadersAndAppBasicAuthTests
{
    [Fact]
    public async Task Sends_the_headers_to_the_apps_origin_only_on_every_context_of_the_attempt()
    {
        using var app = await StartAsync();
        using var otherPort = await StartAsync();
        using var otherSite = await StartAsync("localhost");
        await using var session = await StartSessionAsync(
            app,
            new WebEngineOptions
            {
                Headless = true,
                Headers = new Dictionary<string, string>
                {
                    ["X-Fixture-Header"] = "let-me-in",
                    ["Sec-GPC"] = "1",
                    ["DNT"] = "1",
                },
            }
        );

        Assert.Equal("let-me-in", await HeadingAtAsync(session, app.Url + "headers"));
        Assert.Equal("1", await HeadingAtAsync(session, app.Url + "headers?name=sec-gpc"));
        Assert.Equal("1", await HeadingAtAsync(session, app.Url + "headers?name=dnt"));
        // Another port on the same host, and a third-party site, get the request without them.
        Assert.Equal("none", await HeadingAtAsync(session, otherPort.Url + "headers"));
        Assert.Equal("none", await HeadingAtAsync(session, otherSite.Url + "headers?name=sec-gpc"));
        Assert.Equal("none", await HeadingAtAsync(session, otherSite.Url + "headers"));
        // A state reset replaces the context; the headers come along.
        await session.ClearStateAsync(CancellationToken.None);
        Assert.Equal("let-me-in", await HeadingAtAsync(session, app.Url + "headers"));
    }

    [Fact]
    public async Task Sends_the_headers_to_an_origin_credentialOrigins_lists_and_no_other()
    {
        using var app = await StartAsync();
        using var otherPort = await StartAsync();
        using var otherSite = await StartAsync("localhost");
        await using var session = await StartSessionAsync(
            app,
            new WebEngineOptions
            {
                Headless = true,
                Headers = new Dictionary<string, string> { ["x-fixture-header"] = "listed" },
                CredentialOrigins = [otherPort.Url],
            }
        );

        Assert.Equal("listed", await HeadingAtAsync(session, otherPort.Url + "headers"));
        Assert.Equal("none", await HeadingAtAsync(session, otherSite.Url + "headers"));
    }

    [Fact]
    public async Task Partial_Sends_the_headers_on_the_redirect_hops_that_land_on_an_allowed_origin_and_no_other()
    {
        using var app = await StartAsync();
        using var otherPort = await StartAsync();
        using var otherSite = await StartAsync("localhost");
        await using var session = await StartSessionAsync(
            app,
            new WebEngineOptions
            {
                Headless = true,
                Headers = new Dictionary<string, string> { ["x-fixture-header"] = "per-hop" },
                CredentialOrigins = [otherPort.Url],
            }
        );

        // The hops: to the app's origin (allowed), to an origin CredentialOrigins lists (allowed), to a third-party
        // origin (not allowed), and chains that leave the allowed origins for two hops.
        app.Redirects["/to-app"] = app.Url + "headers";
        app.Redirects["/to-listed"] = otherPort.Url + "headers";
        app.Redirects["/to-unlisted"] = otherSite.Url + "headers";
        app.Redirects["/away-and-back"] = otherSite.Url + "to-app";
        app.Redirects["/away-back-and-away"] = otherSite.Url + "to-app-and-away";
        otherSite.Redirects["/to-app"] = app.Url + "headers";
        otherSite.Redirects["/to-app-and-away"] = app.Url + "to-unlisted";
        Assert.Equal("per-hop", await HeadingAtAsync(session, app.Url + "to-app"));
        Assert.Equal("per-hop", await HeadingAtAsync(session, app.Url + "to-listed"));
        Assert.Equal("none", await HeadingAtAsync(session, app.Url + "to-unlisted"));
        Assert.Equal("per-hop", await HeadingAtAsync(session, app.Url + "away-and-back"));
        Assert.Equal("none", await HeadingAtAsync(session, app.Url + "away-back-and-away"));
        Assert.Equal("per-hop", await HeadingAtAsync(session, otherSite.Url + "to-app"));
    }

    [Fact]
    public async Task Keeps_the_headers_on_a_request_an_attempt_route_lets_through()
    {
        using var app = await StartAsync();
        await using var session = await StartSessionAsync(
            app,
            new WebEngineOptions
            {
                Headless = true,
                Headers = new Dictionary<string, string> { ["x-fixture-header"] = "through-the-route" },
            }
        );
        var routed = 0;
        // Registered after the header route, so it runs first, as a browser route handler does.
        await ((IBrowserSession)session).RouteAsync(
            global::E2E.Internal.UrlGlob.UrlPattern("**/headers", () => "http://x.test/").Matches,
            route =>
            {
                routed++;
                return route.FallbackAsync();
            },
            CancellationToken.None
        );

        Assert.Equal("through-the-route", await HeadingAtAsync(session, app.Url + "headers"));
        Assert.Equal(1, routed);
    }

    [Fact]
    public async Task Blocks_service_workers_under_headers_since_routing_never_sees_a_workers_requests()
    {
        using var app = await StartAsync();
        // Registers the fixture's worker and counts what the browser now holds:
        // a blocked registration resolves like a real one but registers nothing.
        const string Registrations = """
            async () => {
              await navigator.serviceWorker.register('/sw.js').catch(() => undefined);
              return (await navigator.serviceWorker.getRegistrations()).length;
            }
            """;
        await using (var plain = await StartSessionAsync(app, new WebEngineOptions { Headless = true }))
        {
            await HeadingAtAsync(plain, app.Url);
            // The fixture itself can register one: 127.0.0.1 is a secure context.
            Assert.Equal(1, await WebEngineAdapter.SurfaceOf(plain)!.Page().EvaluateAsync<int>(Registrations));
        }

        await using var session = await StartSessionAsync(
            app,
            new WebEngineOptions
            {
                Headless = true,
                Headers = new Dictionary<string, string> { ["x-fixture-header"] = "no-workers" },
            }
        );
        await HeadingAtAsync(session, app.Url);
        Assert.Equal(0, await WebEngineAdapter.SurfaceOf(session)!.Page().EvaluateAsync<int>(Registrations));
    }

    [Fact]
    public async Task Answers_a_basic_auth_challenge_from_the_apps_origin_only()
    {
        using var app = await StartAsync();
        using var otherPort = await StartAsync();
        using var otherSite = await StartAsync("localhost");
        await using (var unauthenticated = await StartSessionAsync(app, new WebEngineOptions { Headless = true }))
        {
            Assert.Equal("Unauthorized", await HeadingAtAsync(unauthenticated, app.Url + "protected"));
        }

        await using var session = await StartSessionAsync(
            app,
            new WebEngineOptions { Headless = true },
            new EngineBasicAuth(Username, Password)
        );
        Assert.Equal("Protected", await HeadingAtAsync(session, app.Url + "protected"));
        Assert.Equal("Unauthorized", await HeadingAtAsync(session, otherPort.Url + "protected"));
        Assert.Equal("Unauthorized", await HeadingAtAsync(session, otherSite.Url + "protected"));
        // The challenge comes from the origin a redirect lands on, so redirects do not carry the credential.
        app.Redirects["/to-other-protected"] = otherPort.Url + "protected";
        Assert.Equal("Unauthorized", await HeadingAtAsync(session, app.Url + "to-other-protected"));
    }

    [Fact]
    public async Task Keeps_the_challenges_cookie_when_route_fetch_answers_it_so_the_retry_carries_the_cookie()
    {
        using var app = await StartAsync();
        await using var session = await StartSessionAsync(
            app,
            new WebEngineOptions { Headless = true },
            new EngineBasicAuth(Username, Password)
        );
        var browser = new Browser(
            E2E.Engine.EngineSession.Unwrap(session) as IBrowserSession,
            "web",
            app.Url,
            Directory.GetCurrentDirectory(),
            TimeSpan.FromSeconds(10),
            TimeSpan.FromSeconds(1),
            () => CancellationToken.None,
            () => { },
            new SoftFailures()
        );
        string? retried = null;
        await browser.RouteAsync("**/protected", async route =>
        {
            var upstream = await route.FetchAsync();
            upstream.Headers.TryGetValue("x-fixture-cookie", out retried);
            await route.FulfillAsync(
                new RouteFulfillResponse
                {
                    Status = upstream.Status,
                    Headers = new Dictionary<string, string> { ["content-type"] = "text/html" },
                    BodyBytes = await upstream.BodyAsync(),
                }
            );
        });
        Assert.Equal("Protected", await HeadingAtAsync(session, app.Url + "protected"));
        Assert.Equal("affinity=blue", retried);
        Assert.Equal(
            ["affinity=blue"],
            (await browser.CookiesAsync()).Select(cookie => $"{cookie.Name}={cookie.Value}")
        );
    }

    [Fact]
    public async Task Answers_a_challenge_from_an_origin_credentialOrigins_lists_and_no_other()
    {
        using var app = await StartAsync();
        using var otherPort = await StartAsync();
        using var otherSite = await StartAsync("localhost");
        await using var session = await StartSessionAsync(
            app,
            new WebEngineOptions { Headless = true, CredentialOrigins = [otherPort.Url] },
            new EngineBasicAuth(Username, Password)
        );

        Assert.Equal("Protected", await HeadingAtAsync(session, app.Url + "protected"));
        Assert.Equal("Protected", await HeadingAtAsync(session, otherPort.Url + "protected"));
        Assert.Equal("Unauthorized", await HeadingAtAsync(session, otherSite.Url + "protected"));
    }

    [Fact]
    public async Task Turns_the_HTTP_cache_off_under_basicAuth_so_a_fresh_entry_does_not_answer_a_later_fetch()
    {
        using var app = await StartAsync();
        await using var session = await StartSessionAsync(
            app,
            new WebEngineOptions { Headless = true },
            new EngineBasicAuth(Username, Password)
        );
        await session.OpenAsync(app.Url, CancellationToken.None);
        var page = WebEngineAdapter.SurfaceOf(session)!.Page();
        Task<bool> AnsweredAsync() =>
            page.EvaluateAsync<bool>("() => fetch('/fresh').then((response) => response.ok, () => false)");
        Assert.True(await AnsweredAsync());
        await ((IBrowserSession)session).SetOfflineAsync(true, CancellationToken.None);
        Assert.False(await AnsweredAsync());
    }

    [Fact]
    public async Task Reports_the_configured_user_agent_to_the_page_after_a_context_reset_too()
    {
        using var app = await StartAsync();
        await using var session = await StartSessionAsync(
            app,
            new WebEngineOptions { Headless = true, UserAgent = "Mozilla/5.0 e2e-probe playwright" }
        );
        async Task<string?> UserAgent() =>
            (
                await ((IBrowserSession)session).EvaluateAsync(
                    "() => navigator.userAgent",
                    null,
                    false,
                    CancellationToken.None
                )
            )?.GetString();

        await session.OpenAsync(app.Url, CancellationToken.None);
        Assert.Equal("Mozilla/5.0 e2e-probe playwright", await UserAgent());
        await session.ClearStateAsync(CancellationToken.None);
        await session.OpenAsync(app.Url, CancellationToken.None);
        Assert.Equal("Mozilla/5.0 e2e-probe playwright", await UserAgent());
    }

    [Fact]
    public async Task Runs_the_page_in_the_configured_locale_and_time_zone_after_a_context_reset_too()
    {
        using var site = await TinySite.StartAsync(context =>
            TinySite.RespondAsync(context, "<!DOCTYPE html><html><body></body></html>")
        );
        await using var session = (IBrowserSession)
            await WebSemanticsTests.OpenAsync(
                site.Url,
                new WebEngineOptions
                {
                    Headless = true,
                    Locale = "de-DE",
                    TimezoneId = "Asia/Tokyo",
                }
            );
        const string Read =
            "() => [navigator.language, Intl.DateTimeFormat().resolvedOptions().timeZone, new Date('2026-01-01T00:00:00Z').getTimezoneOffset()].join(' ')";
        const string Expected = "de-DE Asia/Tokyo -540";

        Assert.Equal(Expected, (await session.EvaluateAsync(Read, null, false, CancellationToken.None))?.GetString());
        await session.ClearStateAsync(CancellationToken.None);
        await session.OpenAsync(site.Url, CancellationToken.None);
        Assert.Equal(Expected, (await session.EvaluateAsync(Read, null, false, CancellationToken.None))?.GetString());
    }

    private static Task<IEngineSession> StartSessionAsync(
        ProtectedFixtureApp app,
        WebEngineOptions options,
        EngineBasicAuth? basicAuth = null
    ) =>
        new WebEngineAdapter(options).StartAsync(
            new EngineStartOptions
            {
                BaseUrl = app.Url,
                BasicAuth = basicAuth,
                ActionTimeout = TimeSpan.FromSeconds(10),
            },
            CancellationToken.None
        );

    /// <summary>Navigates and reads the page's one heading.</summary>
    private static async Task<string?> HeadingAtAsync(IEngineSession session, string url)
    {
        await session.OpenAsync(url, CancellationToken.None);
        return WebSemanticsTests
            .Flatten((await session.ObserveAsync(CancellationToken.None)).Roots)
            .First(node => node.Role == "heading")
            .Name;
    }
}
