// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using static E2E.Tests.ReportCtrf.CtrfKit;
using P = E2E.Reports;

namespace E2E.Tests.ReportCtrf;

/// <summary>
/// Upstream's <c>describe('outcome')</c> (<c>tests/unit/report-ctrf.test.ts</c>), without its first <c>it</c>, which reads a serial member's artifacts: the port
/// has no serial groups.
/// </summary>
public sealed class OutcomeTests
{
    [Fact]
    public void Lists_a_result_in_a_CI_file_when_the_run_selected_it_or_a_test_filter_left_it_out()
    {
        Assert.True(P.Outcome.ListedInCi(Result()));
        Assert.True(
            P.Outcome.ListedInCi(
                Result(
                    selected: false,
                    skip: new P.SkipInfo
                    {
                        Cause = P.SkipCause.Filtered,
                        Reason = "r",
                        Filter = "jev",
                    }
                )
            )
        );
        Assert.False(
            P.Outcome.ListedInCi(
                Result(selected: false, skip: new P.SkipInfo { Cause = P.SkipCause.Filtered, Reason = "r" })
            )
        );
    }
}
