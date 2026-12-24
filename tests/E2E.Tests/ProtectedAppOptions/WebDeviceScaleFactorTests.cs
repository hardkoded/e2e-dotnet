// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.ProtectedAppOptions;

public sealed class WebDeviceScaleFactorTests
{
    /// <summary>Partial: the factor is a typed <c>double?</c>, so a string cannot be written; 0 and infinity are checked.</summary>
    [Fact]
    public void Rejects_a_factor_that_is_not_a_number_above_0_PARTIAL_a_typed_factor_cannot_be_a_string()
    {
        foreach (var factor in new[] { 0, double.PositiveInfinity, double.NaN, -1 })
        {
            var error = Assert.Throws<EngineException>(() =>
                new WebEngineAdapter(new WebEngineOptions { DeviceScaleFactor = factor })
            );
            Assert.Equal("INVALID_CONFIG", error.Code);
            Assert.Equal("web({ deviceScaleFactor }) must be a number above 0", error.Message);
        }
    }

    [Fact]
    public void Needs_a_viewport_size()
    {
        var error = Assert.Throws<EngineException>(() =>
            new WebEngineAdapter(new WebEngineOptions { Viewport = null, DeviceScaleFactor = 2 })
        );
        Assert.Equal("INVALID_CONFIG", error.Code);
        Assert.Equal(
            "web({ deviceScaleFactor }) needs a viewport size; viewport: null leaves the window at its own scale",
            error.Message
        );
    }

    [Fact]
    public void Takes_a_whole_or_fractional_factor_with_the_default_viewport_or_a_size()
    {
        _ = new WebEngineAdapter(new WebEngineOptions { DeviceScaleFactor = 2 });
        _ = new WebEngineAdapter(
            new WebEngineOptions { DeviceScaleFactor = 1.5, Viewport = new WebViewport(390, 844) }
        );
    }
}
