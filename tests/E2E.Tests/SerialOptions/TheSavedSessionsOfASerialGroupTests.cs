// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.SerialOptions;

/// <summary>Upstream's <c>describe('the saved sessions of a serial group')</c> (<c>tests/unit/serial-options.test.ts</c>).</summary>
public sealed class TheSavedSessionsOfASerialGroupTests
{
    private static bool IsSerial(Type type) => type.IsDefined(typeof(SerialMarkerAttribute), false);

    private static string? Error(Type fixture) => TestTargetOptions.Of(fixture, fixture.GetMethod("X"), IsSerial).Error;

    // Partial: the port has no per-test `session` option check inside a serial group (the `session` half of the upstream it), so only `sessions` is checked.
    [Fact]
    public void Partial_Belong_to_the_group_a_member_names_neither_the_one_it_starts_from_nor_the_ones_its_contexts_do()
    {
        Assert.Equal(
            "test option \"sessions\" cannot be overridden inside a serial group; it belongs to the unit",
            Error(typeof(MemberWithSessions))
        );
    }

    [Fact]
    public void Are_set_on_the_group_itself()
    {
        Assert.Null(Error(typeof(GroupWithSessions)));
    }

    [AttributeUsage(AttributeTargets.Class)]
    private sealed class SerialMarkerAttribute : Attribute;

    [SerialMarker]
    private sealed class MemberWithSessions
    {
        [E2ESessions("reviewer")]
        public void X() { }
    }

    [SerialMarker]
    [E2ESession("author")]
    [E2ESessions("reviewer")]
    private sealed class GroupWithSessions
    {
        public void X() { }
    }
}
