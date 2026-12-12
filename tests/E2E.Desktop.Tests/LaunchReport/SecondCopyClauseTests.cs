// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Desktop.Tests.LaunchReport;

/// <summary>
/// Ported from <c>describe('secondCopyClause')</c> in upstream's <c>packages/desktop/tests/unit/launch-report.test.ts</c>. Partial in the
/// wording of the hint, as for <c>handOffClause</c>: the port says <c>desktop({ attach: true })</c> where upstream says to work in the copy
/// from an <c>e2e mcp</c> session, since a test run attaches too.
/// </summary>
public sealed class SecondCopyClauseTests : SurfaceTestBase
{
    [Fact]
    public void Partial_Names_the_copy_that_runs_and_says_to_attach_to_it_and_nothing_once_none_runs()
    {
        var (first, second) = (StandIn(), StandIn());
        Assert.Equal(
            $"; a copy of it is already running (process {first}), and an app that always runs, such as Finder, starts no second copy. If this app does, work in the running copy with desktop({{ attach: true }})",
            E2E.Desktop.LaunchReport.SecondCopyClause("; ", [first], false)
        );
        Assert.Equal(
            $"; copies of it are already running (processes {first}, {second}), and an app that always runs, such as Finder, starts no second copy. If this app does, work in the running one with desktop({{ attach: true }})",
            E2E.Desktop.LaunchReport.SecondCopyClause("; ", [first, second], false)
        );
        Assert.Equal("", E2E.Desktop.LaunchReport.SecondCopyClause("; ", [], false));
    }

    [Fact]
    public void Partial_Tells_a_target_with_launch_arguments_to_drop_them_since_attaching_gives_a_running_copy_none()
    {
        var first = StandIn();
        Assert.Equal(
            $"; a copy of it is already running (process {first}), and an app that always runs, such as Finder, starts no second copy. If this app does, remove the target's launchArguments, which no running copy can be given, and work in the running copy with desktop({{ attach: true }})",
            E2E.Desktop.LaunchReport.SecondCopyClause("; ", [first], true)
        );
    }
}
