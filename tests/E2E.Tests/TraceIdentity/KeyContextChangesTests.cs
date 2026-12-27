// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.TraceIdentity;

/// <summary>Upstream's <c>describe('keyContextChanges')</c> in <c>trace-identity.test.ts</c>.</summary>
public sealed class KeyContextChangesTests
{
    private static readonly TraceKeyContext Context = new(
        "trace-2",
        "conservative/6",
        new string('p', 64),
        "web",
        "web",
        new string('a', 64),
        new string('c', 64)
    );

    [Fact]
    public void Names_what_changed_since_the_recording_with_the_values_a_reader_can_act_on()
    {
        var recorded = Context with { EngineName = "mobile", AppIdentity = new string('b', 64) };
        Assert.Equal(
            ["the engine (mobile -> web)", "the app identity (the target's, else the engine's) or environment"],
            Identity.KeyContextChanges(recorded, Context)
        );
    }

    [Fact]
    public void Says_nothing_for_an_entry_that_recorded_no_context_or_the_same_one()
    {
        Assert.Empty(Identity.KeyContextChanges((TraceKeyContext?)null, Context));
        Assert.Empty(Identity.KeyContextChanges(Context, Context));
    }
}
