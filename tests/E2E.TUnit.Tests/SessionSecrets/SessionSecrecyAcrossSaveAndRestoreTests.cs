// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.TUnit.Tests.EngineContract;

namespace E2E.TUnit.Tests.SessionSecrets;

/// <summary>
/// <c>describe('session secrecy across save and restore')</c> of upstream's <c>session-secrets.test.ts</c>: a restored session redacts what the
/// session that saved it learned. Both <c>it</c>s are partial: they run through TUnit with the web engine and a cookie that stores the secret, and
/// look at the failure message only; there is no report, failure screen, or probing executor to read. The upstream <c>provider</c> case is a
/// <c>Secret.Create</c> secret (the port has no provider-resolved secrets) and <c>static</c> is a config secret. Each test runs its fixture in a
/// test process of its own.
/// </summary>
public sealed class SessionSecrecyAcrossSaveAndRestoreTests
{
    internal const string Sentinel = "synthetic-session-token-3141";

    [Test]
    public async Task Partial_Redacts_a_provider_secret_the_restored_state_echoes_back_in_the_failure()
    {
        var (results, _) = await NestedSessionRun.RunAsync(typeof(CreatedSecretFixture));

        var failure = results["Meets_the_stored_token_again"];
        await Assert.That(failure.Result).IsEqualTo("Failed");
        await Assert.That(failure.Message).Contains("<secret:token>");
        await Assert.That(failure.Message).DoesNotContain(Sentinel);
    }

    [Test]
    public async Task Partial_Redacts_a_static_secret_the_restored_state_echoes_back_in_the_failure()
    {
        var (results, _) = await NestedSessionRun.RunAsync(typeof(ConfigSecretFixture));

        var failure = results["Meets_the_stored_token_again"];
        await Assert.That(failure.Result).IsEqualTo("Failed");
        await Assert.That(failure.Message).Contains("<secret:token>");
        await Assert.That(failure.Message).DoesNotContain(Sentinel);
    }
}

/// <summary>Stores a secret filled through a locator in a cookie, and meets it again after the session restores.</summary>
public abstract class StoredSecretFixture : SessionFixtureBase
{
    private static readonly StateSpyEngine Engine = new(new WebEngineAdapter(new WebEngineOptions()));

    internal override StateSpyEngine Spy => Engine;

    protected async Task StoreAsync(Secret secret)
    {
        await Screen.NavigateAsync("/browser");
        await BrowserCore.EvaluateAsync<string?>(
            "() => { document.body.innerHTML = '<input type=text aria-label=Token>'; return null; }"
        );
        await Screen.GetByLabel("Token").FillAsync(secret);
        await BrowserCore.SetCookiesAsync([
            new BrowserCookie
            {
                Name = "stored",
                Value = SessionSecrecyAcrossSaveAndRestoreTests.Sentinel,
                Url = await BrowserCore.UrlAsync(),
            },
        ]);
        await SaveSessionAsync("acct");
    }

    protected async Task MeetAgainAsync()
    {
        await Screen.NavigateAsync("/browser");
        var stored = (await BrowserCore.CookiesAsync()).First(cookie => cookie.Name == "stored").Value;
        await BrowserCore.EvaluateAsync<string?>(
            "v => { document.body.innerHTML = '<p aria-label=Echo></p>'; document.querySelector('p').textContent = v; return null; }",
            stored
        );
        // Upstream reaches the echo after an agent step; the first locate of the page is cold, so the read below must not carry it.
        await Expect.That(Screen.GetByLabel("Echo")).ToBeVisibleAsync();
        await Expect
            .That(Screen.GetByLabel("Echo"))
            // .NET-only figure: upstream uses 200 ms, which a loaded runner can spend waiting for the warmed read; the matcher still times out.
            .ToHaveTextAsync("nothing stored", timeout: TimeSpan.FromSeconds(2));
    }
}

public sealed class CreatedSecretFixture : StoredSecretFixture
{
    [Test, Explicit, E2ESetup("stores the created token", Saves = ["acct"])]
    public Task Store() => StoreAsync(Secret.Create("token", SessionSecrecyAcrossSaveAndRestoreTests.Sentinel));

    [Test, Explicit]
    [E2ESession("acct")]
    public Task Meets_the_stored_token_again() => MeetAgainAsync();
}

public sealed class ConfigSecretFixture : StoredSecretFixture
{
    private static readonly E2EConfig WithSecret = E2EConfig.Parse(
        $$"""{ "cache": { "mode": "off" }, "secrets": { "token": "{{SessionSecrecyAcrossSaveAndRestoreTests.Sentinel}}" } }""",
        AppContext.BaseDirectory,
        _ => null
    );

    protected override E2EConfig Config => WithSecret;

    [Test, Explicit, E2ESetup("stores the config token", Saves = ["acct"])]
    public Task Store() => StoreAsync(Secrets.Get("token"));

    [Test, Explicit]
    [E2ESession("acct")]
    public Task Meets_the_stored_token_again() => MeetAgainAsync();
}
