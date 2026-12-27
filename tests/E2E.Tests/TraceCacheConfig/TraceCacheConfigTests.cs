// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.TraceCacheConfig;

/// <summary>
/// The <c>it</c> outside any <c>describe</c> in <c>packages/e2e/tests/unit/trace-cache-config.test.ts</c> that covers the replay profile. Its
/// neighbour "rejects non-JSON replay profiles" is not ported: a profile is a <c>JsonObject</c>, so the case cannot be written.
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
    public void Keys_web_replays_by_effective_settings_and_keeps_saved_storage_independent_of_the_profile()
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
        var profile = new WebLaunchOptions
        {
            Viewport = new WebViewport(390, 844),
            Locale = "pl-PL",
            TimezoneId = "Europe/Warsaw",
        };
        string Key(WebEngineAdapter engine, object? overrides = null) =>
            Sessions.ReplayIdentity(target.Name, target.Platform, engine, app, overrides).AppIdentity;

        var key = Key(narrow);
        Assert.Equal(key, Key(web, profile));
        Assert.Equal(Key(web), Key(web, new WebLaunchOptions { DedicatedProcess = true }));
        Assert.Equal(
            key,
            Key(
                new WebEngineAdapter(
                    new WebEngineOptions
                    {
                        Viewport = new WebViewport(390, 844),
                        Locale = "pl-PL",
                        TimezoneId = "Europe/Warsaw",
                        DedicatedProcess = true,
                    }
                )
            )
        );
        Assert.Equal(key, Key(narrow, new WebLaunchOptions()));
        Assert.Equal(Key(web), Key(web, new WebLaunchOptions { Viewport = new WebViewport(1280, 720) }));
        foreach (
            var change in new[]
            {
                new WebLaunchOptions { Viewport = new WebViewport(1280, 844) },
                new WebLaunchOptions { Locale = "de-DE" },
                new WebLaunchOptions { TimezoneId = "UTC" },
            }
        )
        {
            Assert.NotEqual(key, Key(narrow, change));
        }

        Assert.Equal(
            Sessions.TargetIdentity(target.Name, target.Platform, web, app),
            Sessions.TargetIdentity(target.Name, target.Platform, narrow, app)
        );
    }
}
