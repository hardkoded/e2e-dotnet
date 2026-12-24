// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.CdpConnect;

/// <summary>
/// What <c>connect.reconnectEndpoint</c> declares and refuses. The recovery
/// itself, against a live Chrome, is in <see cref="CdpRecovery.CdpSessionRecoveryTests"/>.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class WebConnectTests
{
    [Fact]
    public async Task Declares_persistent_recovery_without_context_replacement_capabilities_and_names_why_a_reset_is_refused()
    {
        using var app = await FixtureApp.StartAsync();
        await using var remote = await RemoteChrome.LaunchAsync();
        var engine = new WebEngineAdapter(
            new WebEngineOptions
            {
                Connect = new WebConnectOptions
                {
                    CdpEndpoint = _ => Task.FromResult<CdpTarget>(remote.Endpoint),
                    ReconnectEndpoint = _ => Task.FromResult<CdpTarget>(remote.Endpoint),
                },
            }
        );
        await using var session = await engine.StartAsync(
            new EngineStartOptions { BaseUrl = app.Url },
            CancellationToken.None
        );
        var error = await Assert.ThrowsAsync<EngineException>(() => session.ClearStateAsync(CancellationToken.None));
        Assert.Equal("UNSUPPORTED_CAPABILITY", error.Code);
        Assert.Equal(
            "context.storage.clear() is unavailable with connect.reconnectEndpoint: it replaces the browser context, and the context rides one persistent context",
            error.Message
        );
        await session.RestartAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Refuses_launch_overrides_requiring_a_new_context_before_requesting_a_persistent_endpoint()
    {
        var requested = 0;
        Task<CdpTarget> Endpoint(CancellationToken _)
        {
            Interlocked.Increment(ref requested);
            return Task.FromResult<CdpTarget>("ws://localhost:0");
        }

        var engine = new WebEngineAdapter(
            new WebEngineOptions
            {
                Connect = new WebConnectOptions { CdpEndpoint = Endpoint, ReconnectEndpoint = Endpoint },
            }
        );
        foreach (
            var overrides in new[]
            {
                new WebLaunchOptions { Locale = "de-DE" },
                new WebLaunchOptions { TimezoneId = "Europe/Berlin" },
            }
        )
        {
            var refused = await Assert.ThrowsAsync<TestException>(() =>
                engine.StartAsync(
                    new EngineStartOptions { BaseUrl = "https://app.test", Overrides = overrides },
                    CancellationToken.None
                )
            );
            Assert.Contains("persistent context", refused.Message, StringComparison.Ordinal);
        }

        var dedicated = await Assert.ThrowsAsync<TestException>(() =>
            engine.StartAsync(
                new EngineStartOptions
                {
                    BaseUrl = "https://app.test",
                    Overrides = new WebLaunchOptions { DedicatedProcess = true },
                },
                CancellationToken.None
            )
        );
        Assert.Contains("requires a local browser", dedicated.Message, StringComparison.Ordinal);
        Assert.Equal(0, requested);
    }

    [Fact]
    public void Rejects_creation_time_credentials_headers_user_agent_locale_and_time_zone_with_persistent_recovery()
    {
        var connect = new WebConnectOptions
        {
            CdpEndpoint = _ => Task.FromResult<CdpTarget>("ws://localhost:0"),
            ReconnectEndpoint = _ => Task.FromResult<CdpTarget>("ws://localhost:0"),
        };
        Assert.Contains(
            "persistent context",
            Refused(
                new WebEngineOptions
                {
                    Connect = connect,
                    Headers = new Dictionary<string, string> { ["x-preview"] = "synthetic" },
                }
            ),
            StringComparison.Ordinal
        );
        var credentials = Assert.Throws<ConfigurationException>(() =>
            ((IEngine)new WebEngineAdapter(new WebEngineOptions { Connect = connect })).Validate(
                new EngineAppDeclaration
                {
                    Url = "https://app.test",
                    BasicAuth = new EngineBasicAuth("user", "synthetic"),
                },
                new EngineValidateOptions()
            )
        );
        Assert.Contains("persistent context; app.basicAuth requires", credentials.Message, StringComparison.Ordinal);
        Assert.Contains(
            "persistent context",
            Refused(new WebEngineOptions { Connect = connect, UserAgent = "synthetic playwright" }),
            StringComparison.Ordinal
        );
        Assert.Contains(
            "persistent context; locale requires",
            Refused(new WebEngineOptions { Connect = connect, Locale = "de-DE" }),
            StringComparison.Ordinal
        );
        Assert.Contains(
            "persistent context; timezoneId requires",
            Refused(new WebEngineOptions { Connect = connect, TimezoneId = "Europe/Berlin" }),
            StringComparison.Ordinal
        );
        Assert.Contains(
            "persistent context; deviceScaleFactor requires",
            Refused(new WebEngineOptions { Connect = connect, DeviceScaleFactor = 2 }),
            StringComparison.Ordinal
        );
        Assert.Contains(
            "persistent context; touchscreen requires",
            Refused(new WebEngineOptions { Connect = connect, Touchscreen = true }),
            StringComparison.Ordinal
        );
        _ = new WebEngineAdapter(new WebEngineOptions { Connect = connect, Touchscreen = false });
    }

    [Fact]
    public void Rejects_connect_with_a_non_chromium_browser_as_INVALID_CONFIG()
    {
        foreach (var browser in new[] { BrowserName.Firefox, BrowserName.Webkit })
        {
            var connect = new WebConnectOptions { CdpEndpoint = _ => Task.FromResult<CdpTarget>("ws://x") };
            Assert.Contains(
                "chromium-only",
                Refused(new WebEngineOptions { BrowserName = browser, Connect = connect }),
                StringComparison.Ordinal
            );
        }
    }

    private static string Refused(WebEngineOptions options)
    {
        var error = Assert.Throws<EngineException>(() => new WebEngineAdapter(options));
        Assert.Equal("INVALID_CONFIG", error.Code);
        return error.Message;
    }
}
