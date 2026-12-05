// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;

namespace E2E.Tests.RelocateTwinsWithoutTestId;

/// <summary>
/// Ports the <c>hasTwinsWithoutTestId</c> describe of upstream's <c>relocate-twins-without-test-id.test.ts</c>: a target its test id tells apart
/// from same-named twins. The port's <see cref="Relocate.HasTwinsWithoutTestId"/> takes the observation and the redactor in place of upstream's
/// map of redacted nodes.
/// </summary>
public sealed class HasTwinsWithoutTestIdTests
{
    internal static SemanticNode Button(string id, string? testId = null, string name = "Set up") =>
        new(new NodeRef(id, "r"), Role: "button", Name: name, TestId: testId);

    /// <summary>A named row holding one node: the container key (<c>within</c>) is its label.</summary>
    internal static SemanticNode Row(string id, string label, SemanticNode node) =>
        new(
            new NodeRef(id, "r"),
            Role: "row",
            Children: [new SemanticNode(new NodeRef($"{id}-label", "r"), Text: label), node]
        );

    internal static PreparedObservation Screen(params SemanticNode[] roots) =>
        global::E2E.Tests.TraceReplay.TestHost.Prepare(
            new Observation { Route = "/", Roots = [.. roots] },
            Redactor.None
        );

    [Fact]
    public void Is_true_when_the_fields_beside_the_test_id_match_another_control()
    {
        var a = Button("a", "setup-primary");
        var both = Screen(a, Button("b", "setup-secondary"));
        Assert.True(Relocate.HasTwinsWithoutTestId(a, null, both, Redactor.None));
        var a2 = Button("a", "setup-primary");
        var unlabeled = Screen(a2, Button("b"));
        Assert.True(Relocate.HasTwinsWithoutTestId(a2, null, unlabeled, Redactor.None));
    }

    [Fact]
    public void Is_false_for_a_control_alone_in_its_fields_one_with_no_test_id_or_one_whose_twin_sits_in_another_container()
    {
        var a = Button("a", "setup-primary");
        var alone = Screen(a, Button("s", "save", "Save"));
        Assert.False(Relocate.HasTwinsWithoutTestId(a, null, alone, Redactor.None));
        var a2 = Button("a");
        var noIds = Screen(a2, Button("b"));
        Assert.False(Relocate.HasTwinsWithoutTestId(a2, null, noIds, Redactor.None));
        var a3 = Button("a", "setup-slack");
        var rows = Screen(Row("r1", "Slack", a3), Row("r2", "Linear", Button("b", "setup-linear")));
        Assert.False(Relocate.HasTwinsWithoutTestId(a3, "Slack", rows, Redactor.None));
        Assert.True(Relocate.HasTwinsWithoutTestId(a3, null, rows, Redactor.None));
    }

    [Fact]
    public void Is_false_for_a_test_id_with_nothing_else_to_name_the_control_which_has_no_semantic_tier()
    {
        var a = new SemanticNode(new NodeRef("a", "r"), Role: "box", TestId: "one");
        var boxes = Screen(a, new SemanticNode(new NodeRef("b", "r"), Role: "box", TestId: "two"));
        Assert.False(Relocate.HasTwinsWithoutTestId(a, null, boxes, Redactor.None));
    }
}
