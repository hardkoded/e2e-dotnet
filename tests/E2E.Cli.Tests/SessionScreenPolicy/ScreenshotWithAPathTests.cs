// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Cli.Tests.Helpers;
using E2E.Engine;

namespace E2E.Cli.Tests.SessionScreenPolicy;

/// <summary>Upstream's <c>describe('screenshot with a path')</c> (<c>session-screen-policy.test.ts</c>).</summary>
public sealed class ScreenshotWithAPathTests
{
    [Fact]
    public async Task Is_refused_and_nothing_captured_for_a_file_app()
    {
        var shots = 0;
        var engine = Engine(() => shots++);
        await using var session = await PolicySession.OpenAsync(engine, fileApp: true);

        var result = await session.CallAsync("screenshot", """{"path":"shots/home.png"}""");

        Assert.Contains("POLICY_DENIED", PolicySession.Text(result), StringComparison.Ordinal);
        Assert.Equal(0, shots);
    }

    [Fact]
    public async Task Reaches_the_engine_for_any_other_app()
    {
        var shots = 0;
        var engine = Engine(() => shots++);
        await using var session = await PolicySession.OpenAsync(engine, fileApp: false);

        await session.CallAsync("screenshot", """{"path":"shots/home.png"}""");

        Assert.Equal(1, shots);
    }

    private static FakeEngine Engine(Action captured) =>
        new()
        {
            Also = EngineCapabilities.Screenshot,
            OnScreenshot = (_, _) =>
            {
                captured();
                return Task.FromResult(Blob.FromBytes([137, 80, 78, 71], "image/png"));
            },
        };
}
