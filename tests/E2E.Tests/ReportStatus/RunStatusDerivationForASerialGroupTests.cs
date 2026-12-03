// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using static E2E.Tests.ReportStatus.ReportStatusBuilders;

namespace E2E.Tests.ReportStatus;

/// <summary>Upstream's <c>describe('run status derivation for a serial group')</c> (<c>tests/unit/report-status.test.ts</c>).</summary>
public sealed class RunStatusDerivationForASerialGroupTests
{
    private static Report1Document BuildGroup(params ReportError[] errors)
    {
        var (results, serialGroups) = FailedSerialGroup(errors);
        return Build(results, serialGroups: serialGroups);
    }

    [Fact]
    public void Serializes_the_runner_cut_retry_decision()
    {
        var (results, serialGroups) = FailedSerialGroup(ProductFailure, ProductFailure);
        var group = serialGroups[0] with
        {
            Attempts = [serialGroups[0].Attempts[0], serialGroups[0].Attempts[1] with { CutRetry = true }],
        };
        var document = Build(results, serialGroups: [group]);

        var wire = ReportWire.Document(document, "results");
        var attempts = wire["run"]!["serialGroups"]![0]!["attempts"]!.AsArray();

        Assert.Equal([false, true], attempts.Select(attempt => attempt!["cutRetry"]!.GetValue<bool>()));
    }

    [Fact]
    public void Is_blocked_when_the_failing_member_of_the_last_attempt_carries_a_blockable_code()
    {
        Assert.Equal(ReportRunStatus.Blocked, BuildGroup(Blocked).Run.Status);
    }

    [Fact]
    public void Stays_failed_when_the_failing_member_of_the_last_attempt_failed_on_the_product()
    {
        Assert.Equal(ReportRunStatus.Failed, BuildGroup(ProductFailure).Run.Status);
    }

    [Fact]
    public void Reads_the_last_attempt_not_an_earlier_blocked_one()
    {
        Assert.Equal(ReportRunStatus.Failed, BuildGroup(Blocked, ProductFailure).Run.Status);
        Assert.Equal(ReportRunStatus.Blocked, BuildGroup(ProductFailure, Blocked).Run.Status);
    }
}
