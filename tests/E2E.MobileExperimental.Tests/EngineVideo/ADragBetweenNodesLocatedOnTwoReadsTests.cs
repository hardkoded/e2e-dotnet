// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E;
using E2E.Engine;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Tests.Helpers;
using static E2E.MobileExperimental.Tests.Helpers.ScreenHelpers;
using Rect = E2E.MobileExperimental.Core.Rect;

namespace E2E.MobileExperimental.Tests.EngineVideo;

/// <summary>
/// Upstream's <c>describe('a drag between nodes located on two reads')</c> of
/// <c>packages/mobile-experimental/tests/unit/engine-video.test.ts</c>.
/// </summary>
public sealed class ADragBetweenNodesLocatedOnTwoReadsTests : HarnessTestBase
{
    private static readonly Node Twin = new("Cell")
    {
        Depth = 1,
        Label = "About",
        Identifier = "ABOUT",
        Rect = new Rect(0, 600, 390, 44),
    };

    private static async Task<SemanticNode> Located(Harness h, string testId) =>
        (await h.Handle.Locate!(EngineHelpers.TestIdQuery(testId), Harness.TestCall()))[0];

    [Fact]
    public async Task Goes_from_one_to_the_other_as_the_newest_read_shows_them()
    {
        var h = NewHarness(new HarnessOptions { Transition = 0 });
        await h.OpenHandleAsync();
        var source = await Located(h, "ABOUT");
        var target = await Located(h, "BackButton");
        await h.Handle.Perform!(source.Ref, new LocatorAction.DragTo(target.Ref), Harness.TestCall());
        var drag = Assert.IsType<DragParams>(h.Fake.LastArgs("drag")![0]);
        Assert.Equal(195, drag.From.X, 6);
        Assert.Equal(142, drag.From.Y, 6);
        Assert.Equal(195, drag.To.X, 6);
        Assert.Equal(69, drag.To.Y, 6);
    }

    [Fact]
    public async Task Is_refused_before_it_is_sent_when_the_newest_read_lists_its_source_nowhere_it_was()
    {
        var h = NewHarness(new HarnessOptions { Transition = 0 });
        await h.OpenHandleAsync();
        h.Fake.Respond("snapshot", () => new ScreenFixture { Nodes = [.. SettingsNodes, Twin] });
        var source = await Located(h, "ABOUT");
        h.Fake.Respond("snapshot", () =>
            new ScreenFixture { Nodes = [.. SettingsNodes.Where(node => node.Label != "About"), Twin] }
        );
        var target = await Located(h, "BackButton");
        var stale = await Assert.ThrowsAnyAsync<E2EException>(() =>
            h.Handle.Perform!(source.Ref, new LocatorAction.DragTo(target.Ref), Harness.TestCall())
        );
        Assert.Equal("NODE_STALE", stale.Code);
        Assert.True(Assert.IsType<EngineException>(stale).Retryable);
        Assert.DoesNotContain("drag", h.Fake.Methods());
    }
}
