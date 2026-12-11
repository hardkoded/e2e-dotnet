// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.Json;
using E2E.Engine;

namespace E2E.Tests.AppDeclaration;

/// <summary>
/// <c>describe('app.basicAuth in validate')</c> in upstream's <c>app-declaration.test.ts</c>: <c>validate</c> sees the
/// credential with its password withheld, the resolved declaration keeps the real one for the start, and nothing
/// handed to <c>prepare</c>, <c>start</c>, or <c>doctor</c> carries it.
/// </summary>
public sealed class AppBasicAuthInValidateTests
{
    private const string Password = "hunter2-synthetic";

    private static TargetConfig Target() =>
        new()
        {
            Name = "web",
            Platform = "web",
            App = new AppConfig { Url = "https://app.example.com", BasicAuth = new EngineBasicAuth("ada", Password) },
        };

    /// <summary>.NET-only: upstream's core <c>validateApp</c> refusal, with no upstream <c>it</c> of its own.</summary>
    [Fact]
    public void Refuses_an_empty_appIdentity_returned_from_validate()
    {
        var engine = EngineManifest.DefineEngine(
            new EngineSpec
            {
                Name = "empty-identity",
                Version = "1.0.0",
                SpiVersion = EngineManifest.SpiVersion,
                Platform = "fake",
                ValidateApp = (_, _) => new EngineValidateResult { AppIdentity = "" },
            }
        );
        var error = Assert.Throws<ConfigurationException>(() => TargetApps.CheckTargetApp(Target(), engine));
        Assert.Equal("INVALID_CONFIG", error.Code);
        Assert.Contains(
            "engine \"empty-identity\" validate returned an appIdentity that is not a non-empty string",
            error.Message,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public void Hands_validate_a_placeholder_password_and_keeps_the_real_one_on_the_resolved_declaration()
    {
        var seen = new List<EngineAppDeclaration>();
        var engine = EngineManifest.DefineEngine(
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
        var target = Target();
        TargetApps.CheckTargetApp(target, engine);

        var validated = Assert.Single(seen);
        Assert.Equal("ada", validated.BasicAuth?.Username);
        Assert.Equal("<withheld>", validated.BasicAuth?.Password);

        var resolved = TargetApps.ResolveTargetApp("web", target.App, "/tmp/project");
        Assert.Equal("ada", resolved.BasicAuth?.Username);
        Assert.Equal(Password, resolved.BasicAuth?.Password);
    }

    [Fact]
    public void Hands_prepare_start_and_doctor_the_app_without_basicAuth()
    {
        var resolved = TargetApps.ResolveTargetApp("web", Target().App, "/tmp/project");
        var info = TargetApps.EngineAppInfoOf(resolved);
        Assert.Equal("https://app.example.com", info.Origin);
        Assert.DoesNotContain(Password, JsonSerializer.Serialize(info), StringComparison.Ordinal);
    }

    [Fact]
    public void Never_echoes_the_password_in_the_config_error_an_engine_throws_from_what_validate_saw()
    {
        // An engine that puts the whole declaration in its error, as a careless one might.
        var echoing = EngineManifest.DefineEngine(
            new EngineSpec
            {
                Name = "echoing",
                Version = "1.0.0",
                SpiVersion = EngineManifest.SpiVersion,
                Platform = "fake",
                ValidateApp = (app, _) =>
                {
                    throw new Exception("cannot drive " + JsonSerializer.Serialize(app));
                },
            }
        );
        var message = "";
        try
        {
            TargetApps.CheckTargetApp(Target(), echoing);
        }
        catch (Exception error)
        {
            message = error.Message;
        }

        Assert.Contains("cannot drive", message, StringComparison.Ordinal);
        foreach (
            var form in new[]
            {
                Password,
                Convert.ToBase64String(Encoding.UTF8.GetBytes(Password)),
                Convert.ToBase64String(Encoding.UTF8.GetBytes("ada:" + Password)),
            }
        )
        {
            Assert.DoesNotContain(form, message, StringComparison.Ordinal);
        }
    }
}
