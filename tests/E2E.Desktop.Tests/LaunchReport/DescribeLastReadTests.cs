// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Desktop.Tests.LaunchReport;

/// <summary>Ported from <c>describe('describeLastRead')</c> in upstream's <c>packages/desktop/tests/unit/launch-report.test.ts</c>.</summary>
public sealed class DescribeLastReadTests
{
    private static DriverFailure Failure(string code, string message) =>
        new(new DriverError(code, message, null, null));

    private static RawWindow Window(string id, bool? accessible = null, bool? system = null) =>
        new()
        {
            Id = id,
            Pid = 1,
            Accessible = accessible,
            System = system,
        };

    [Fact]
    public void Says_no_read_finished_when_the_wait_has_none_to_describe()
    {
        Assert.Equal("no read of its windows finished", E2E.Desktop.LaunchReport.DescribeLastRead(null, null));
        Assert.Equal("no read of its windows finished", E2E.Desktop.LaunchReport.DescribeLastRead(null, null, true));
    }

    [Fact]
    public void Names_the_read_as_the_last_one_that_finished_when_a_later_read_was_cut_off()
    {
        var read = new WindowsRead([Window("w-1", accessible: false)], 0, []);
        Assert.Equal(
            "the last read listed 1 window, 1 unreadable",
            E2E.Desktop.LaunchReport.DescribeLastRead(read, null)
        );
        Assert.Equal(
            "the last read that finished listed 1 window, 1 unreadable",
            E2E.Desktop.LaunchReport.DescribeLastRead(read, null, true)
        );
        var failed = Failure("APP_NOT_FOUND", "no app has that process id.");
        Assert.Equal(
            "the last read failed with APP_NOT_FOUND (no app has that process id)",
            E2E.Desktop.LaunchReport.DescribeLastRead(null, failed)
        );
        Assert.Equal(
            "the last read that finished failed with APP_NOT_FOUND (no app has that process id)",
            E2E.Desktop.LaunchReport.DescribeLastRead(null, failed, true)
        );
    }

    [Fact]
    public void Counts_each_unreadable_window_once_and_reports_the_failure_of_the_last_one()
    {
        var read = new WindowsRead(
            [Window("w-1"), Window("w-2"), Window("w-3", accessible: false)],
            2,
            [
                Failure("WINDOW_NOT_FOUND", "window w-1 has no accessibility element."),
                Failure("APP_UNRESPONSIVE", "window w-2 did not answer."),
            ]
        );
        Assert.Equal(
            "the last read listed 3 windows, 3 unreadable; the last read failed with APP_UNRESPONSIVE (window w-2 did not answer)",
            E2E.Desktop.LaunchReport.DescribeLastRead(read, null)
        );
    }

    [Fact]
    public void Counts_the_system_dialogs_among_the_windows()
    {
        var one = new WindowsRead([Window("w-1", accessible: false), Window("w-siri", system: true)], 0, []);
        Assert.Equal(
            "the last read listed 2 windows, 1 unreadable, 1 a system dialog",
            E2E.Desktop.LaunchReport.DescribeLastRead(one, null)
        );
        var two = one with { Windows = [.. one.Windows, Window("w-orb", system: true)] };
        Assert.Equal(
            "the last read listed 3 windows, 1 unreadable, 2 system dialogs",
            E2E.Desktop.LaunchReport.DescribeLastRead(two, null)
        );
    }
}
