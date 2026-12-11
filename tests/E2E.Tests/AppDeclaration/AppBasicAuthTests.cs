// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.AppDeclaration;

/// <summary>
/// <c>describe('app.basicAuth')</c> in upstream's <c>app-declaration.test.ts</c>: core checks the target's
/// <c>app.basicAuth</c> before any engine validates the app. The username and origin refusals have no upstream
/// <c>it</c> since the move (they were <c>web({ basicAuth })</c>'s, in <c>protected-app-options.test.ts</c>); they are
/// .NET-only here, over the same check.
/// </summary>
public sealed class AppBasicAuthTests
{
    private static EngineHandle RecordingEngine(List<EngineAppDeclaration> seen) =>
        EngineManifest.DefineEngine(
            new EngineSpec
            {
                Name = "recording",
                Version = "1.0.0",
                SpiVersion = EngineManifest.SpiVersion,
                Platform = "fake",
                ValidateApp = (app, _) =>
                {
                    seen.Add(app);
                    return null;
                },
            }
        );

    private static TargetConfig Target(EngineBasicAuth? basicAuth, string? url = "https://app.example.com") =>
        new()
        {
            Name = "web",
            Platform = "web",
            App = new AppConfig { Url = url, BasicAuth = basicAuth },
        };

    [Fact]
    public void Names_only_the_type_of_a_non_object_basicAuth_never_the_value()
    {
        var cases = new (string Json, string Type)[]
        {
            ("\"user:hunter2\"", "string"),
            ("1234", "number"),
            ("null", "null"),
            ("[\"user\", \"hunter2\"]", "an array"),
        };
        foreach (var (json, type) in cases)
        {
            var error = Assert.Throws<ConfigurationException>(() =>
                E2EConfig.Parse(
                    "{\"targets\":[{\"name\":\"web\",\"platform\":\"web\",\"app\":{\"url\":\"https://app.example.com\",\"basicAuth\":"
                        + json
                        + "}}]}",
                    "/tmp/project",
                    _ => null
                )
            );
            Assert.Equal("INVALID_CONFIG", error.Code);
            Assert.Equal(
                "target \"web\" app.basicAuth must be an object of { username, password }, got " + type,
                error.Message
            );
            Assert.DoesNotContain("hunter2", error.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("1234", error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Refuses_a_plain_password_too_short_to_redact_which_would_rewrite_ordinary_text()
    {
        var error = Assert.Throws<ConfigurationException>(() =>
            TargetApps.CheckTargetApp(Target(new EngineBasicAuth("ada", "test")), RecordingEngine([]))
        );
        Assert.Equal("INVALID_CONFIG", error.Code);
        Assert.Matches(
            @"^target ""web"" app\.basicAuth\.password must be at least 6 characters .*; or use secrets\.get\(name\)$",
            error.Message
        );
        TargetApps.CheckTargetApp(Target(new EngineBasicAuth("ada", "test12")), RecordingEngine([]));
    }

    /// <summary>.NET-only: upstream's username checks moved here from <c>web({ basicAuth })</c> with no <c>it</c>.</summary>
    [Fact]
    public void Rejects_a_missing_or_colon_bearing_username()
    {
        var missing = Assert.Throws<ConfigurationException>(() =>
            TargetApps.CheckTargetApp(Target(new EngineBasicAuth("", "x12345")), RecordingEngine([]))
        );
        Assert.Equal("INVALID_CONFIG", missing.Code);
        Assert.Contains(".username must be a non-empty string", missing.Message, StringComparison.Ordinal);

        var colon = Assert.Throws<ConfigurationException>(() =>
            TargetApps.CheckTargetApp(Target(new EngineBasicAuth("ada:x", "x12345")), RecordingEngine([]))
        );
        Assert.Equal("INVALID_CONFIG", colon.Code);
        Assert.Contains("must not contain \":\"", colon.Message, StringComparison.Ordinal);
    }

    /// <summary>.NET-only: the origin a credential goes to is core's to require; upstream states the rule with no <c>it</c>.</summary>
    [Fact]
    public void Refuses_basicAuth_without_an_origin_to_send_it_to()
    {
        var noUrl = Assert.Throws<ConfigurationException>(() =>
            TargetApps.CheckTargetApp(
                Target(new EngineBasicAuth("ada", "hunter2-synthetic"), url: null),
                RecordingEngine([])
            )
        );
        Assert.Contains(
            "app.basicAuth goes to the origin of app.url, and the target declares no url",
            noUrl.Message,
            StringComparison.Ordinal
        );

        var file = Assert.Throws<ConfigurationException>(() =>
            TargetApps.CheckTargetApp(
                Target(new EngineBasicAuth("ada", "hunter2-synthetic"), url: "file:///tmp/site/index.html"),
                RecordingEngine([])
            )
        );
        Assert.Contains("a file url has none", file.Message, StringComparison.Ordinal);
    }
}
