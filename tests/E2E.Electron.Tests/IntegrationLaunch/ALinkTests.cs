// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Electron.Tests.Support;
using ElectronLocate = E2E.Electron.Locate;

namespace E2E.Electron.Tests.IntegrationLaunch;

/// <summary>Ported from <c>describe('a link')</c> in upstream's <c>packages/electron/tests/integration/dom-reads.test.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
[Collection("Electron apps")]
public sealed class ALinkTests : IAsyncLifetime
{
    private readonly LaunchApp _apps = new();

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await _apps.DisposeAsync();

    [Fact]
    public async Task Reads_as_the_page_resolves_it_against_its_base_href()
    {
        var page = "<head><base href=\"https://example.com/help/\"></head><body><a href=\"faq\">FAQ</a></body>";
        var launched = _apps.AppWith(Reading.HiddenWindow(page));
        await launched.LaunchAsync();
        var window = launched.Windows.Require();
        var tree = JsonSerializer.Serialize(
            (await ElectronLocate.ReadWindowAsync(new DevTools(), window, ReadMode.Tree, Reading.Context(window))).Root
        );
        Assert.Contains("https://example.com/help/faq", tree);
    }
}
