// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using WebDriverBiDi;

namespace E2E.Bidi.Tests.Tab;

/// <summary>Ported from <c>describe('Tab.focused')</c> in upstream's <c>packages/bidi/tests/unit/tab.test.ts</c>.</summary>
public sealed class TabFocusedTests
{
    private static Dictionary<string, string> Focus(params (string Context, string Frame)[] pairs) =>
        pairs.ToDictionary(pair => pair.Context, pair => pair.Frame);

    [Fact]
    public async Task Runs_in_the_document_of_the_tab_when_focus_is_there()
    {
        await using var framed = await FramedTab.StartAsync(Focus());
        Assert.True(await framed.Subject.FocusedAsync<bool?>("takesText", []));
        Assert.Equal(["top"], framed.Ran);
    }

    [Fact]
    public async Task Runs_in_the_frame_that_holds_focus_through_the_iframes_on_the_way()
    {
        await using var framed = await FramedTab.StartAsync(Focus(("top", "outer"), ("outer", "inner")));
        await framed.Subject.FocusedAsync<bool?>("selectAll", []);
        Assert.Equal(["inner"], framed.Ran);
    }

    [Fact]
    public async Task Follows_no_window_the_browser_never_reported_as_a_frame_of_the_tab()
    {
        await using var framed = await FramedTab.StartAsync(Focus(("top", "elsewhere")));
        await framed.Subject.FocusedAsync<bool?>("selectAll", []);
        Assert.Equal(["top"], framed.Ran);
    }

    [Fact]
    public async Task Stops_following_frames_at_the_depth_a_read_enters()
    {
        await using var framed = await FramedTab.StartAsync(
            Focus(("top", "f1"), ("f1", "f2"), ("f2", "f3"), ("f3", "f4"), ("f4", "f5"))
        );
        await framed.Subject.FocusedAsync<bool?>("takesText", []);
        Assert.Equal(["f4"], framed.Ran);
    }

    [Fact]
    public async Task Answers_that_nothing_holds_focus_when_the_frame_that_held_it_went_away()
    {
        await using var framed = await FramedTab.StartAsync(Focus(("top", "gone")));
        Assert.Null(await framed.Subject.FocusedAsync<bool?>("takesText", []));
    }

    [Fact]
    public async Task Fails_when_the_tab_itself_is_gone()
    {
        await using var framed = await FramedTab.StartAsync(Focus());
        var closed = new E2E.Bidi.Tab(framed.Driver, "gone");
        var failure = await Assert.ThrowsAnyAsync<WebDriverBiDiErrorResponseException>(() =>
            closed.FocusedAsync<bool?>("takesText", [])
        );
        Assert.Equal(ErrorCode.NoSuchFrame, failure.ErrorCode);
    }
}
