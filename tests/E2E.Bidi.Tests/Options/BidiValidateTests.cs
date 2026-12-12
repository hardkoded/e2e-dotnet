// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Bidi.Tests.Options;

/// <summary>
/// Ported from <c>describe('bidi().validate')</c> in upstream's <c>packages/bidi/tests/unit/options.test.ts</c>. Not ported: upstream's
/// <c>identity</c> and <c>environment</c> keys and its unknown-key refusal (<c>app has unknown key "ulr"</c>), since
/// <see cref="EngineAppDeclaration"/> is a type with no key to misspell, and the harness checks <c>identity</c> and <c>environment</c> before
/// <c>validate</c> sees the app.
/// </summary>
public sealed class BidiValidateTests
{
    private const string Url = "http://localhost:3000";

    private static readonly EngineHandle Engine = BidiEngine.Create();

    private static ConfigurationException Refused(EngineAppDeclaration app, bool fileApp = false) =>
        Assert.Throws<ConfigurationException>(() =>
            Engine.Validate!(app, new EngineValidateOptions { FileApp = fileApp })
        );

    [Fact]
    public void Partial_Takes_an_http_s_app_url_and_refuses_an_app_it_cannot_open_as_declared()
    {
        Engine.Validate!(new EngineAppDeclaration { Url = Url }, new EngineValidateOptions());
        Assert.Matches("needs app\\.url", RefusedMessage(new EngineAppDeclaration()));
        Assert.Matches(
            "declares app\\.bundleId",
            RefusedMessage(new EngineAppDeclaration { Url = Url, BundleId = "com.example" })
        );
        Assert.Matches(
            "app\\.permissions",
            RefusedMessage(
                new EngineAppDeclaration
                {
                    Url = Url,
                    Permissions = new Dictionary<string, AppPermissionState>
                    {
                        ["geolocation"] = AppPermissionState.Grant,
                    },
                }
            )
        );
        Assert.Matches("app\\.linkBase", RefusedMessage(new EngineAppDeclaration { Url = Url, LinkBase = "myapp://" }));
    }

    [Fact]
    public void Refuses_a_file_app_and_basic_auth_credentials_rather_than_open_the_one_or_drop_the_other()
    {
        Assert.Matches(
            "names a file for app\\.url",
            RefusedMessage(new EngineAppDeclaration { Url = "file:///tmp/site/index.html" }, fileApp: true)
        );
        Assert.Matches(
            "app\\.basicAuth",
            RefusedMessage(new EngineAppDeclaration { Url = Url, BasicAuth = new EngineBasicAuth("ada", "synthetic") })
        );
    }

    private static string RefusedMessage(EngineAppDeclaration app, bool fileApp = false)
    {
        var refused = Refused(app, fileApp);
        Assert.Equal("INVALID_CONFIG", refused.Code);
        return refused.Message;
    }
}
