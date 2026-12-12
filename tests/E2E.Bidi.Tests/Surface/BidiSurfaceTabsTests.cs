// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using Fake = E2E.Bidi.Tests.FakeBrowserSession;

namespace E2E.Bidi.Tests.Surface;

/// <summary>Ported from <c>describe('BidiSurface tabs')</c> in upstream's <c>packages/bidi/tests/unit/surface.test.ts</c>.</summary>
public sealed class BidiSurfaceTabsTests
{
    [Fact]
    public async Task Keeps_the_shown_tab_when_the_one_being_shown_closes()
    {
        var fake = await Fake.StartAsync();
        var surface = await fake.StartedAsync();
        await surface.OpenTabAsync(Fake.Operation());
        var activated = new TaskCompletionSource<FakeAnswer>(TaskCreationOptions.RunContinuationsAsynchronously);
        fake.Stall("browsingContext.activate", activated);
        var first = surface.OpenTabs()[0];
        var switching = surface.ShowTabAsync(first, Fake.Operation());
        await Fake.WaitForAsync(() => fake.Calls("browsingContext.activate").Count == 1);
        fake.Emit("browsingContext.contextDestroyed", Fake.TopLevel("tab2", "uc1"));
        await Fake.WaitForAsync(() => first.Closed);
        activated.SetResult(FakeAnswer.Error("no such frame"));
        var failure = await Assert.ThrowsAsync<TestException>(() => switching);
        Assert.Equal("ACTION_FAILED", failure.Code);
        Assert.Equal("tab3", surface.ShownTab()!.Context);
    }
}
