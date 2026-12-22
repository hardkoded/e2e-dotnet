// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using E2E.Engine;

namespace E2E.Tests.AppLog;

/// <summary>Upstream's <c>describe('normalizeNetworkEvent')</c> (<c>tests/unit/app-log.test.ts</c>). Partial: <c>DurationMs</c> is a <c>long</c>, so upstream's <c>12.6</c> rounded to <c>13</c> has no C# form.</summary>
public sealed class NormalizeNetworkEventTests
{
    [Fact]
    public void Partial_Strips_URL_userinfo_query_fragment_and_keeps_responseBody_only_on_4xx_5xx_statuses()
    {
        var started = DateTimeOffset.Parse("2026-01-01T00:00:00Z", CultureInfo.InvariantCulture);
        Assert.Equal(
            new AppNetworkEvent(
                "GET",
                "https://shop.test/api/ok",
                200,
                DurationMs: 13,
                StartedAt: started,
                UrlCut: true
            ),
            AppLogRoute.NormalizeNetworkEvent(
                new EngineEvent.Network("GET", "https://user:pass@shop.test/api/ok?token=1#frag", 200)
                {
                    DurationMs = 13,
                    StartedAt = started,
                    ResponseBody = "{\"token\":\"never\"}",
                }
            )
        );

        Assert.Equal(
            new AppNetworkEvent(
                "GET",
                "//<secret:tenant>.shop.test/cb/https://other",
                200,
                Error: "net::ERR_CONNECTION_RESET",
                UrlCut: true
            ),
            AppLogRoute.NormalizeNetworkEvent(
                new EngineEvent.Network(
                    "GET",
                    "//user:pass@<secret:tenant>.shop.test/cb/https://other?secret=1",
                    200,
                    Error: "net::ERR_CONNECTION_RESET"
                )
                {
                    ResponseBody = "{\"token\":\"never\"}",
                }
            )
        );

        Assert.Equal(
            new AppNetworkEvent("POST", "https://shop.test/api/down", Error: "net::ERR_FAILED"),
            AppLogRoute.NormalizeNetworkEvent(
                new EngineEvent.Network("POST", "https://shop.test/api/down", Error: "net::ERR_FAILED")
                {
                    ResponseBody = "unexpected",
                }
            )
        );

        Assert.Equal(
            new AppNetworkEvent("POST", "https://shop.test/api/orders", 422, ResponseBody: "{\"error\":\"invalid\"}"),
            AppLogRoute.NormalizeNetworkEvent(
                new EngineEvent.Network("POST", "https://shop.test/api/orders", 422)
                {
                    ResponseBody = "{\"error\":\"invalid\"}",
                }
            )
        );
    }
}
