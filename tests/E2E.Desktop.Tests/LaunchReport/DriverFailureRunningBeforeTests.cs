// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;

namespace E2E.Desktop.Tests.LaunchReport;

/// <summary>Ported from <c>describe('DriverFailure.runningBefore')</c> in upstream's <c>packages/desktop/tests/unit/launch-report.test.ts</c>.</summary>
public sealed class DriverFailureRunningBeforeTests
{
    private static DriverFailure Failure(string code, string message, Dictionary<string, object?>? details = null) =>
        new(new DriverError(code, message, null, details));

    [Fact]
    public void Keeps_the_process_ids_of_a_failure_and_drops_anything_else()
    {
        Assert.Equal(
            [3, 5],
            Failure(
                "TIMEOUT",
                "unclaimed",
                new() { ["running_before"] = new object?[] { 3, "4", null, 5 } }
            ).RunningBefore
        );
        // As the driver's JSON answer carries them.
        Assert.Equal(
            [3, 5],
            Failure(
                "TIMEOUT",
                "unclaimed",
                new() { ["running_before"] = JsonSerializer.Deserialize<JsonElement>("""[3, "4", null, 5]""") }
            ).RunningBefore
        );
        Assert.Empty(Failure("TIMEOUT", "unclaimed", new() { ["running_before"] = "none" }).RunningBefore);
        Assert.Empty(Failure("TIMEOUT", "unclaimed").RunningBefore);
    }
}
