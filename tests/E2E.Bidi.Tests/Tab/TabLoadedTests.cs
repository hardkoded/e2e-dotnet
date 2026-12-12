// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Bidi.Tests.Tab;

/// <summary>Ported from <c>describe('Tab.loaded')</c> in upstream's <c>packages/bidi/tests/unit/tab.test.ts</c>.</summary>
public sealed class TabLoadedTests
{
    private static E2E.Bidi.Tab Tab() => new(SilentDriver.Create(), "top");

    [Fact]
    public void Tells_a_load_the_app_made_at_a_place()
    {
        var subject = Tab();
        Assert.True(subject.Loaded("nav-1", "http://localhost/next"));
        Assert.False(subject.Loaded("nav-2", "about:blank"));
        Assert.False(subject.Loaded(null, "data:text/html,hi"));
    }

    [Fact]
    public async Task Leaves_a_navigation_the_engine_made_to_its_step_even_when_its_load_comes_after_the_command_answered()
    {
        var subject = Tab();
        await subject.NavigatingAsync(() =>
        {
            subject.NavigationStarted("own");
            Assert.False(subject.Loaded(null, "http://localhost/during"));
            return Task.FromResult(true);
        });
        Assert.False(subject.Loaded("own", "http://localhost/own"));
        Assert.True(subject.Loaded("app", "http://localhost/app"));
    }
}
