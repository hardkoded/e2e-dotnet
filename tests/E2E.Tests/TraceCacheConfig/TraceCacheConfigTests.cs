// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.TraceCacheConfig;

/// <summary>
/// The <c>it</c>s outside any <c>describe</c> in <c>packages/e2e/tests/unit/trace-cache-config.test.ts</c> that cover the replay profile.
/// Both are partial: the port has no per-launch <c>overrides</c>, so the <c>replayIdentity(target, overrides)</c> assertions are not
/// written, and a profile is a <c>JsonObject</c>, so the "non-JSON replay profile" case cannot be written.
/// </summary>
public sealed class TraceCacheConfigTests
{
    private const string Root = "/tmp/e2e-trace-cache-config";

    private static (TargetConfig Target, ResolvedApp App) Resolve()
    {
        var target = E2EConfig
            .Parse(
                """{ "targets": [{ "name": "web", "platform": "web", "app": { "url": "https://shop.test" } }] }""",
                Root
            )
            .Target;
        var resolved = TargetApps.ResolveTargetApp(target.Name, target.App, appIdentity: "https://shop.test/");
        return (target, resolved);
    }

    [Fact]
    public void Partial_keys_web_replays_by_effective_settings_and_keeps_saved_storage_independent_of_the_profile()
    {
        var (target, app) = Resolve();
        var web = new WebEngineAdapter();
        var narrow = new WebEngineAdapter(
            new WebEngineOptions
            {
                Viewport = new WebViewport(390, 844),
                Locale = "pl-PL",
                TimezoneId = "Europe/Warsaw",
            }
        );
        string Key(WebEngineAdapter engine) =>
            Sessions.ReplayIdentity(target.Name, target.Platform, engine, app).AppIdentity;

        var key = Key(narrow);
        Assert.NotEqual(Key(web), key);
        Assert.Equal(Key(web), Sessions.ReplayIdentity(target.Name, target.Platform, web, app).AppIdentity);
        foreach (
            var change in new[]
            {
                new WebEngineOptions
                {
                    Viewport = new WebViewport(1280, 844),
                    Locale = "pl-PL",
                    TimezoneId = "Europe/Warsaw",
                },
                new WebEngineOptions
                {
                    Viewport = new WebViewport(390, 844),
                    Locale = "de-DE",
                    TimezoneId = "Europe/Warsaw",
                },
                new WebEngineOptions
                {
                    Viewport = new WebViewport(390, 844),
                    Locale = "pl-PL",
                    TimezoneId = "UTC",
                },
            }
        )
        {
            Assert.NotEqual(key, Key(new WebEngineAdapter(change)));
        }

        Assert.Equal(
            Sessions.TargetIdentity(target.Name, target.Platform, web, app),
            Sessions.TargetIdentity(target.Name, target.Platform, narrow, app)
        );
    }
}
