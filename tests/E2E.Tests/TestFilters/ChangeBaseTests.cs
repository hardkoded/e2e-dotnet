// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using Filters = E2E.TestFilters;

namespace E2E.Tests.TestFilters;

/// <summary>Upstream's <c>describe('changeBase')</c> (<c>tests/unit/test-filters.test.ts</c>).</summary>
public sealed class ChangeBaseTests
{
    [Fact]
    public void Resolves_the_options_to_a_ref_or_the_last_run_and_to_nothing_when_they_name_neither()
    {
        Assert.Null(Filters.ChangeBase(null));
        Assert.Null(Filters.ChangeBase(null, sinceLastRun: false));
        Assert.Equal(new ChangeBase("origin/main"), Filters.ChangeBase("origin/main"));
        Assert.Equal(new ChangeBase(), Filters.ChangeBase(null, sinceLastRun: true));
        Assert.True(Filters.ChangeBase(null, sinceLastRun: true)!.IsLastRun);
        Assert.Equal(new ChangeBase("main"), Filters.ChangeBase("main", sinceLastRun: false));
    }

    // A `bool` cannot be anything but a boolean, so upstream's `sinceLastRun: 'yes'` check has no counterpart.
    [Fact]
    public void Partial_Refuses_a_ref_git_cannot_take_and_both_at_once()
    {
        Assert.Equal(
            "INVALID_CHANGED_SINCE",
            Assert.Throws<ConfigurationException>(() => Filters.ChangeBase("--upload-pack")).Code
        );
        Assert.Equal(
            "INVALID_CONFIG",
            Assert.Throws<ConfigurationException>(() => Filters.ChangeBase("main", sinceLastRun: true)).Code
        );
    }
}
