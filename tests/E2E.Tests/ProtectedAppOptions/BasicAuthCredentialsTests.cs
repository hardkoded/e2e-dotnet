// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using Microsoft.Playwright;
using EngineProtectedApp = E2E.Engine.ProtectedApp;

namespace E2E.Tests.ProtectedAppOptions;

/// <summary>
/// <c>describe('basic-auth credentials')</c>: the resolved credentials a context answers a challenge with, one scoped
/// entry per origin. Core resolves <c>app.basicAuth</c> and registers it for redaction; the engine only scopes it.
/// Not ported: "registers the Authorization credential a secret password becomes, padded and not, for redaction" —
/// upstream removed it with the resolution's move to core, which the engine-secrets tests cover end to end.
/// </summary>
public sealed class BasicAuthCredentialsTests
{
    private const string App = "http://127.0.0.1:3000";

    private static bool SameCredential(HttpCredentials actual, string username, string password, string? origin) =>
        actual.Username == username && actual.Password == password && actual.Origin == origin;

    [Fact]
    public void Scopes_one_entry_to_each_origin_the_apps_then_the_extras_normalized()
    {
        var origins = EngineProtectedApp.CredentialOrigins(
            App,
            ["https://API.example.com:443/", "http://127.0.0.1:3000"]
        );
        var credentials = WebEngineAdapter.HttpCredentials(
            new EngineBasicAuth("ada", "plain-value"),
            origins,
            BrowserName.Chromium
        );

        Assert.Collection(
            credentials,
            first => Assert.True(SameCredential(first, "ada", "plain-value", App)),
            second => Assert.True(SameCredential(second, "ada", "plain-value", "https://api.example.com"))
        );
    }

    [Fact]
    public void Sends_nothing_on_any_browser_for_an_app_with_no_origin_and_no_extra_listed()
    {
        var none = EngineProtectedApp.CredentialOrigins(null, null);
        foreach (var browser in new[] { BrowserName.Chromium, BrowserName.Firefox, BrowserName.Webkit })
        {
            Assert.Empty(WebEngineAdapter.HttpCredentials(new EngineBasicAuth("ada", "plain-value"), none, browser));
        }
    }

    [Fact]
    public void Goes_unscoped_on_WebKit_when_an_origin_is_on_a_default_port_or_an_IPv6_host_which_WebKit_cannot_match()
    {
        var plain = new EngineBasicAuth("ada", "plain-value");
        foreach (var extra in new[] { "https://api.example.com", "http://[::1]:3000" })
        {
            var unscoped = WebEngineAdapter.HttpCredentials(
                plain,
                EngineProtectedApp.CredentialOrigins(App, [extra]),
                BrowserName.Webkit
            );
            Assert.True(SameCredential(Assert.Single(unscoped), "ada", "plain-value", null));
        }

        var scoped = WebEngineAdapter.HttpCredentials(
            plain,
            EngineProtectedApp.CredentialOrigins(App, ["http://localhost:4000"]),
            BrowserName.Webkit
        );
        Assert.Collection(
            scoped,
            first => Assert.True(SameCredential(first, "ada", "plain-value", App)),
            second => Assert.True(SameCredential(second, "ada", "plain-value", "http://localhost:4000"))
        );

        var firefox = WebEngineAdapter.HttpCredentials(
            plain,
            EngineProtectedApp.CredentialOrigins("https://example.com", null),
            BrowserName.Firefox
        );
        Assert.True(SameCredential(Assert.Single(firefox), "ada", "plain-value", "https://example.com"));
    }
}
