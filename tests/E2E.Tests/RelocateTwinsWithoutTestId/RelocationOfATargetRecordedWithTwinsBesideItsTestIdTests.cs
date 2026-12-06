// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;
using static E2E.Tests.RelocateTwinsWithoutTestId.HasTwinsWithoutTestIdTests;

namespace E2E.Tests.RelocateTwinsWithoutTestId;

/// <summary>Ports the <c>relocation of a target recorded with twins beside its test id</c> describe of upstream's <c>relocate-twins-without-test-id.test.ts</c>.</summary>
public sealed class RelocationOfATargetRecordedWithTwinsBesideItsTestIdTests
{
    private static RecordedTarget Twinned() =>
        new()
        {
            Role = "button",
            Name = "Set up",
            TestId = "setup-primary",
            TwinsWithoutTestId = true,
        };

    [Fact]
    public void Diverges_as_ambiguous_when_the_test_id_is_gone_and_one_twin_is_left()
    {
        var result = Relocate.RelocateDescriptor(Twinned(), Screen(Button("b", "setup-secondary")), Redactor.None);

        Assert.Equal(
            new RelocationResult.Failed(RelocationFailure.TargetAmbiguous, ["b"], true),
            result,
            new FailedComparer()
        );
    }

    [Fact]
    public void Still_finds_the_recorded_test_id_while_it_is_on_screen_its_twins_gone_or_not()
    {
        Assert.Equal(
            new RelocationResult.Found("a"),
            Relocate.RelocateDescriptor(Twinned(), Screen(Button("a", "setup-primary")), Redactor.None)
        );
        Assert.Equal(
            new RelocationResult.Found("a"),
            Relocate.RelocateDescriptor(
                Twinned(),
                Screen(Button("b", "setup-secondary"), Button("a", "setup-primary")),
                Redactor.None
            )
        );
    }

    private static SemanticNode TextButton(string id, string text, string testId) =>
        new(new NodeRef(id, "r"), Role: "button", Text: text, TestId: testId);

    private static RecordedTarget Preview() =>
        new()
        {
            Role = "button",
            Text = "Preview",
            TestId = "dup",
            Position = new TracePosition { Index = 0, Of = 2 },
        };

    [Fact]
    public void Still_re_finds_by_text_a_control_counted_among_a_shared_test_id_once_the_ids_change_as_main_does()
    {
        // Recorded as the first of two buttons sharing test id `dup`; their text told them apart all along.
        var result = Relocate.RelocateDescriptor(
            Preview(),
            Screen(TextButton("a", "Preview", "new-1"), TextButton("b", "Publish", "new-2")),
            Redactor.None
        );

        Assert.Equal(new RelocationResult.Found("a"), result);
    }

    [Fact]
    public void Finds_the_one_left_of_two_controls_sharing_a_test_id_when_it_shows_the_recorded_text_and_stops_on_the_other()
    {
        // Recorded as the first of two buttons sharing test id `dup`, told apart only by their text.
        Assert.Equal(
            new RelocationResult.Found("a"),
            Relocate.RelocateDescriptor(Preview(), Screen(TextButton("a", "Preview", "dup")), Redactor.None)
        );
        Assert.Equal(
            new RelocationResult.Failed(RelocationFailure.TargetAmbiguous, ["b"], true),
            Relocate.RelocateDescriptor(Preview(), Screen(TextButton("b", "Publish", "dup")), Redactor.None),
            new FailedComparer()
        );
        // Two with the recorded text too: the text tells nothing apart.
        var twinned = Preview();
        twinned.TwinsWithoutTestId = true;
        var both = Relocate.RelocateDescriptor(twinned, Screen(TextButton("a", "Preview", "dup")), Redactor.None);
        var failed = Assert.IsType<RelocationResult.Failed>(both);
        Assert.True(failed.TwinLeft);
    }

    [Fact]
    public void Still_forgives_a_changed_test_id_on_a_control_recorded_without_twins()
    {
        var result = Relocate.RelocateDescriptor(
            new RecordedTarget
            {
                Role = "button",
                Name = "Set up",
                TestId = "setup-primary",
            },
            Screen(Button("b", "setup-renamed")),
            Redactor.None
        );

        Assert.Equal(new RelocationResult.Found("b"), result);
    }

    /// <summary>Compares two failures by their candidates' contents, which a record compares by reference.</summary>
    private sealed class FailedComparer : IEqualityComparer<RelocationResult>
    {
        public bool Equals(RelocationResult? x, RelocationResult? y) =>
            x is RelocationResult.Failed a
            && y is RelocationResult.Failed b
            && a.Failure == b.Failure
            && a.TwinLeft == b.TwinLeft
            && (a.Candidates ?? []).SequenceEqual(b.Candidates ?? []);

        public int GetHashCode(RelocationResult obj) => 0;
    }
}
