// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using static E2E.Electron.Tests.IntegrationLaunch.LaunchTestHelpers;

namespace E2E.Electron.Tests.IntegrationLaunch;

/// <summary>Ported from the tests outside any <c>describe</c> in upstream's <c>packages/electron/tests/integration/global-setup.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
[Collection("Electron apps")]
public sealed class IntegrationLaunchTests : IAsyncDisposable
{
    private readonly LaunchApp _apps = new();

    public ValueTask DisposeAsync() => _apps.DisposeAsync();

    [Fact]
    public async Task Reads_and_acts_on_the_document_a_javascript_link_returns()
    {
        const string replacement = "<title>Replacement</title><label><input type=checkbox>After</label>";
        var on = await SurfaceOnPage.OpenAsync(_apps, $"<a href=\"javascript:'{replacement}'\">Replace</a>");
        var page = on.Windows.Require().Page;
        var link = await on.NamedAsync("link", "Replace");
        await on.PerformAsync(link, new LocatorAction.Tap());
        await PollAsync(page.TitleAsync, "Replacement");

        var checkbox = await on.NamedAsync("checkbox", "After");
        Assert.Equal("Replacement", (await on.Surface.ObserveAsync(on.Operation, null)).Root.Name);
        await on.RejectsAsync(link, new LocatorAction.Tap(), "NODE_STALE", ".*");
        await on.PerformAsync(checkbox, new LocatorAction.Check());
        Assert.True((await on.NamedAsync("checkbox", "After")).States?.Checked);
    }
}
