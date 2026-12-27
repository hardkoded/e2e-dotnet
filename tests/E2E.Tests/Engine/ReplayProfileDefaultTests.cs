// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.Engine;

/// <summary>
/// .NET-only (#4587): an engine that declares no <c>replayProfile</c> keys its recordings on the launch's overrides, as upstream's
/// <c>replayIdentity</c> does. No upstream <c>it</c> covers that fallback.
/// </summary>
public sealed class ReplayProfileDefaultTests
{
    [Fact]
    public void Keys_an_engine_that_declares_no_replay_profile_on_the_launch_overrides()
    {
        var target = E2EConfig
            .Parse(
                """{ "targets": [{ "name": "web", "platform": "web", "app": { "url": "https://shop.test" } }] }""",
                "/tmp/e2e-replay-profile-default"
            )
            .Target;
        var app = TargetApps.ResolveTargetApp(target.Name, target.App, appIdentity: "https://shop.test/");
        var plain = EngineManifest.DefineEngine(
            new EngineSpec
            {
                Name = "plain",
                Version = "1.0.0",
                Platform = "web",
                AppIdentity = (_, _) => "test-app",
            }
        );
        string Key(object? overrides) =>
            Sessions.ReplayIdentity(target.Name, target.Platform, plain, app, overrides).AppIdentity;

        var bare = Sessions.TargetIdentity(target.Name, target.Platform, plain, app).AppIdentity;

        Assert.Equal(bare, Key(null));
        Assert.Equal(bare, Key(new Settings(null)));
        Assert.NotEqual(bare, Key(new Settings("de-DE")));
        Assert.NotEqual(Key(new Settings("de-DE")), Key(new Settings("pl-PL")));
        Assert.Equal(Key(new Settings("de-DE")), Key(new Dictionary<string, object?> { ["Locale"] = "de-DE" }));

        // A member declared as a base type keeps what the value holds at run time.
        Assert.NotEqual(Key(new Nested(new Derived("a"))), Key(new Nested(new Derived("b"))));
    }

    private sealed record Settings(string? Locale);

    private sealed record Nested(Base Value);

    private abstract record Base;

    private sealed record Derived(string Name) : Base;
}
