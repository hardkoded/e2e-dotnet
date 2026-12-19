// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using static E2E.Tests.Select.SelectKit;

namespace E2E.Tests.Select;

/// <summary>
/// Part of upstream's <c>describe('select')</c> (<c>tests/unit/select.test.ts</c>): <c>failOnAppError</c> resolves innermost first, and each member
/// of a serial group keeps its own. The port's layers are <see cref="FailOnAppErrorAttribute"/> on classes and methods, since it has no collector.
/// </summary>
public sealed class FailOnAppErrorSelectTests
{
    private sealed class Plain
    {
        public void Test() { }
    }

    [FailOnAppError]
    private class OnClass
    {
        public void Inherits() { }

        [FailOnAppError(false)]
        public void OptsOut() { }
    }

    private class Outer
    {
        [FailOnAppError(false)]
        public class Inner
        {
            public void Inherits() { }

            [FailOnAppError(true)]
            public void TurnsOn() { }
        }
    }

    private static bool? Resolved(Type type, string method) =>
        TestTargetOptions.Of(type, type.GetMethod(method), _ => false).FailOnAppError;

    [Fact]
    public void Partial_Resolves_a_tests_failOnAppError_innermost_first_and_leaves_an_unset_test_to_its_target()
    {
        Assert.Null(Resolved(typeof(Plain), nameof(Plain.Test)));
        Assert.True(Resolved(typeof(OnClass), nameof(OnClass.Inherits)));
        Assert.False(Resolved(typeof(OnClass), nameof(OnClass.OptsOut)));
        Assert.False(Resolved(typeof(Outer.Inner), nameof(Outer.Inner.Inherits)));
        Assert.True(Resolved(typeof(Outer.Inner), nameof(Outer.Inner.TurnsOn)));
    }

    [Fact]
    public void Partial_Keeps_each_serial_members_own_failOnAppError_in_the_selected_pair()
    {
        var col = CollectionOf(
            "tests/a.e2e.ts",
            new Decl("inherits") { Serial = "wizard", FailOnAppError = true },
            new Decl("opts out of app error") { Serial = "wizard", FailOnAppError = false }
        );
        // A serial group's resolution is the port's per-member options (the absence of a collector leaves the layers in each attribute).
        var inherits = TestTargetOptions.Of(typeof(OnClass), typeof(OnClass).GetMethod(nameof(OnClass.Inherits)), _ =>
            true
        );
        var optsOut = TestTargetOptions.Of(typeof(OnClass), typeof(OnClass).GetMethod(nameof(OnClass.OptsOut)), _ =>
            true
        );
        Assert.True(inherits.FailOnAppError);
        Assert.False(optsOut.FailOnAppError);
        var selection = Selector.Select(col, ConfigOf(), new SelectionFilters());
        Assert.Equal(
            [("inherits", true), ("opts out of app error", false)],
            selection.Pairs.Select(pair => (pair.Test.Title, pair.Options.FailOnAppError))
        );
    }
}
