// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.ProtectedAppOptions;

public sealed class WebColorSchemeReducedMotionTests
{
    [Fact]
    public void Accepts_every_value_the_browser_emulates_on_a_persistent_context_too()
    {
        foreach (var colorScheme in Enum.GetValues<WebColorScheme>())
        {
            _ = WebEngine.Create(new WebEngineOptions { ColorScheme = colorScheme });
        }

        foreach (var reducedMotion in Enum.GetValues<WebReducedMotion>())
        {
            _ = WebEngine.Create(new WebEngineOptions { ReducedMotion = reducedMotion });
        }

        var connect = new WebConnectOptions
        {
            CdpEndpoint = _ => Task.FromResult<CdpTarget>("ws://127.0.0.1:9222"),
            ReconnectEndpoint = _ => Task.FromResult<CdpTarget>("ws://127.0.0.1:9222"),
        };
        _ = WebEngine.Create(
            new WebEngineOptions
            {
                Connect = connect,
                ColorScheme = WebColorScheme.Dark,
                ReducedMotion = WebReducedMotion.Reduce,
            }
        );
    }

    [Fact]
    public void Includes_colorScheme_and_reducedMotion_in_ReplayProfile_when_set()
    {
        var profile = WebEngine.Create(new WebEngineOptions { ColorScheme = WebColorScheme.Dark }).ReplayProfile!(null);
        Assert.NotNull(profile);
        Assert.Equal("dark", (string?)profile["colorScheme"]);

        profile = WebEngine
            .Create(new WebEngineOptions { ReducedMotion = WebReducedMotion.Reduce })
            .ReplayProfile!(null);
        Assert.NotNull(profile);
        Assert.Equal("reduce", (string?)profile["reducedMotion"]);

        profile = WebEngine
            .Create(
                new WebEngineOptions
                {
                    ColorScheme = WebColorScheme.NoPreference,
                    ReducedMotion = WebReducedMotion.NoPreference,
                }
            )
            .ReplayProfile!(null);
        Assert.NotNull(profile);
        Assert.Equal("no-preference", (string?)profile["colorScheme"]);
        Assert.Equal("no-preference", (string?)profile["reducedMotion"]);
    }

    /// <summary>Partial: a .NET enum takes only its members, so a value outside them is a cast number, where upstream's is any string or other type.</summary>
    [Fact]
    public void Rejects_a_value_outside_the_ones_it_takes_as_INVALID_CONFIG_listing_the_ones_it_takes()
    {
        var scheme = Assert.Throws<EngineException>(() =>
            WebEngine.Create(new WebEngineOptions { ColorScheme = (WebColorScheme)42 })
        );
        Assert.Equal("INVALID_CONFIG", scheme.Code);
        Assert.Equal("web({ ColorScheme }) must be Light, Dark, or NoPreference, got 42", scheme.Message);
        var motion = Assert.Throws<EngineException>(() =>
            WebEngine.Create(new WebEngineOptions { ReducedMotion = (WebReducedMotion)(-1) })
        );
        Assert.Equal("INVALID_CONFIG", motion.Code);
        Assert.Equal("web({ ReducedMotion }) must be Reduce or NoPreference, got -1", motion.Message);
    }
}
