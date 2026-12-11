// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.Select;

/// <summary>Upstream's <c>describe('consumesSession')</c> (<c>tests/unit/select.test.ts</c>), over the attributes a test and the classes around it carry.</summary>
public sealed class ConsumesSessionTests
{
    private static bool Consumes(Type fixture) =>
        global::E2E.SessionAttributes.ConsumesSession(fixture, fixture.GetMethod("A"));

    [Fact]
    public void Is_true_for_a_session_a_test_names_in_its_own_options_and_false_with_none()
    {
        Assert.False(Consumes(typeof(None)));
        Assert.True(Consumes(typeof(OwnSession)));
        Assert.True(Consumes(typeof(OwnSessions)));
    }

    [Fact]
    public void Is_true_for_a_session_a_group_around_the_test_gives_it_however_deep()
    {
        Assert.True(Consumes(typeof(GroupSessions.Inner)));
        Assert.True(Consumes(typeof(GroupSession)));
    }

    [Fact]
    public void Follows_the_nearest_layer_so_a_test_that_empties_its_groups_sessions_consumes_none()
    {
        Assert.False(Consumes(typeof(EmptiesGroup)));
    }

    private sealed class None
    {
        public void A() { }
    }

    private sealed class OwnSession
    {
        [E2ESession("user")]
        public void A() { }
    }

    private sealed class OwnSessions
    {
        [E2ESessions("user")]
        public void A() { }
    }

    [E2ESessions("user")]
    private sealed class GroupSessions
    {
        public sealed class Inner
        {
            public void A() { }
        }
    }

    [E2ESession("user")]
    private sealed class GroupSession
    {
        public void A() { }
    }

    [E2ESessions("user")]
    private sealed class EmptiesGroup
    {
        [E2ESessions]
        public void A() { }
    }
}
