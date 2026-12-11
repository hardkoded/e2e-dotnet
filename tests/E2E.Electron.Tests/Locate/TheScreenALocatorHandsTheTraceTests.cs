// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using ElectronLocate = E2E.Electron.Locate;

namespace E2E.Electron.Tests.Locate;

/// <summary>Ported from <c>describe('the screen a locator hands the trace')</c> in upstream's <c>packages/electron/tests/integration/locate.test.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class TheScreenALocatorHandsTheTraceTests(LocateWindow fixture) : IClassFixture<LocateWindow>
{
    [Fact]
    public async Task Is_the_observation_links_by_origin_and_path_and_nothing_hidden()
    {
        await fixture.Opened.SetContentAsync(
            """<a href="https://example.com/confirm?code=SECRET#part">Confirm</a><p style="display:none">Unseen</p>"""
        );
        var expression = LocateWindow.Css("a");
        var (nodes, screen) = await ElectronLocate.LocateInAsync(
            fixture.DevTools,
            fixture.Window,
            expression,
            fixture.Context,
            true
        );
        // The locator itself reads the attribute whole, as `toHaveAttribute` needs it.
        Assert.Equal("https://example.com/confirm?code=SECRET#part", nodes[0].Attributes?["href"]);
        Assert.Equal(E2E.Electron.Windows.RootId, screen?.Root.Ref.Id);
        var shown = JsonSerializer.Serialize(screen?.Root);
        Assert.Contains("https://example.com/confirm", shown, StringComparison.Ordinal);
        Assert.DoesNotContain("SECRET", shown, StringComparison.Ordinal);
        Assert.DoesNotContain("Unseen", shown, StringComparison.Ordinal);
        // The same element under the same id, so a trace's screens line up with what a step acted on.
        var link = screen?.Root.Children?.FirstOrDefault(child => child.Role == "link");
        Assert.Equal(nodes[0].Ref.Id, link?.Ref.Id);
        Assert.Null(
            (await ElectronLocate.LocateInAsync(fixture.DevTools, fixture.Window, expression, fixture.Context)).Screen
        );
    }
}
