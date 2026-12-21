// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.SetCookies;

/// <summary>
/// Upstream's <c>describe('context.setCookies')</c> of <c>packages/web/tests/integration/set-cookies.test.ts</c>. Partial: this file
/// ports the <c>it</c> that upstream 20b4d3562 added for the RFC 6265 default path; the rest of the describe is tracked in #4227.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class ContextSetCookiesTests
{
    [Fact]
    public async Task Scopes_a_URL_form_cookie_to_the_RFC_6265_default_path_of_its_URL()
    {
        var artifactsDir = Directory.CreateTempSubdirectory("e2e-set-cookies-").FullName;
        try
        {
            await using var session = await new WebEngine(headless: true).StartAsync(
                new EngineStartOptions { ArtifactsDir = artifactsDir, ActionTimeout = TimeSpan.FromSeconds(10) },
                CancellationToken.None
            );
            var origin = "http://127.0.0.1:4010";
            var browser = new Browser(
                E2E.Engine.EngineSession.Unwrap(session) as IBrowserSession,
                "web",
                origin + "/",
                Directory.GetCurrentDirectory(),
                TimeSpan.FromSeconds(10),
                TimeSpan.FromSeconds(5),
                () => CancellationToken.None,
                () => { },
                new SoftFailures()
            );
            await browser.SetCookiesAsync([
                new BrowserCookie
                {
                    Name = "nested",
                    Value = "1",
                    Url = origin + "/api/login",
                },
                new BrowserCookie
                {
                    Name = "trailing",
                    Value = "1",
                    Url = origin + "/api/",
                },
                new BrowserCookie
                {
                    Name = "top",
                    Value = "1",
                    Url = origin + "/login",
                },
            ]);

            var paths = (await browser.CookiesAsync()).ToDictionary(cookie => cookie.Name, cookie => cookie.Path);
            Assert.Equal(
                new Dictionary<string, string?>
                {
                    ["nested"] = "/api",
                    ["trailing"] = "/api",
                    ["top"] = "/",
                },
                paths
            );
        }
        finally
        {
            Directory.Delete(artifactsDir, recursive: true);
        }
    }
}
