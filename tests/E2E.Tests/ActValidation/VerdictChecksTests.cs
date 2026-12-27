// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.ActValidation;

/// <summary>
/// Upstream's <c>describe('verdict checks')</c> of <c>act-validation.test.ts</c>, over <c>Agent.ValidateVerdict</c>.
/// <c>ReplayCheck</c> is a closed C# record, so an unknown field such as upstream's <c>selector</c> has no form to pass here, and a
/// record has no getters that could run while its fields are read.
/// </summary>
public sealed class VerdictChecksTests
{
    private static readonly ReplayCheck Saved = new()
    {
        TestId = "status",
        Check = "exact",
        Expected = "Saved",
    };

    private static string Redact(string text) => text.Replace("hunter2", "<secret:pw>", StringComparison.Ordinal);

    [Fact]
    public void Keeps_an_executors_checks_only_on_a_pass_whose_every_check_is_valid()
    {
        var passed = global::E2E.Agent.ValidateVerdict(
            new StepVerdict(StepVerdictStatus.Passed, "saved", Verify: [Saved]),
            "custom",
            Redact
        );
        Assert.Equal([Saved], passed.Verify!);

        var failed = global::E2E.Agent.ValidateVerdict(
            new StepVerdict(StepVerdictStatus.Failed, "no", "ACTION_FAILED", [Saved]),
            "custom",
            Redact
        );
        Assert.Null(failed.Verify);

        ReplayCheck[][] invalid =
        [
            [Saved, new ReplayCheck { Text = "hunter2", Check = "visible" }],
            [Saved, Saved with { Check = "visible" }],
        ];
        foreach (var verify in invalid)
        {
            var verdict = global::E2E.Agent.ValidateVerdict(
                new StepVerdict(StepVerdictStatus.Passed, "saved", Verify: verify),
                "custom",
                Redact
            );
            Assert.Equal(new StepVerdict(StepVerdictStatus.Passed, "saved"), verdict);
        }
    }
}
