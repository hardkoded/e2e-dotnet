// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Desktop.Tests.LaunchReport;

/// <summary>Ported from <c>describe('handOffClause')</c> in upstream's <c>packages/desktop/tests/unit/launch-report.test.ts</c>.</summary>
public sealed class HandOffClauseTests : SurfaceTestBase
{
    [Fact]
    public void Names_one_running_copy_and_several_as_several()
    {
        var (first, second) = (StandIn(), StandIn());
        Assert.Equal(
            $": a copy of it was already running (process {first}), and an app that runs one copy at a time hands the launch to that copy and exits. If this app does, quit the running copy first, or work in it from an e2e mcp session with desktop({{ attach: true }}): otherwise the engine drives only a copy it launched",
            E2E.Desktop.LaunchReport.HandOffClause(": ", [first])
        );
        Assert.Equal(
            $"; copies of it were already running (processes {first}, {second}), and an app that runs one copy at a time hands the launch to a running copy and exits. If this app does, quit the running copies first, or work in one from an e2e mcp session with desktop({{ attach: true }}): otherwise the engine drives only a copy it launched",
            E2E.Desktop.LaunchReport.HandOffClause("; ", [first, second])
        );
        Assert.Equal("", E2E.Desktop.LaunchReport.HandOffClause(": ", []));
    }
}
