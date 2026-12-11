// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Cli.Report;

namespace E2E.Cli.Tests.FormatTokens;

/// <summary>Upstream: packages/e2e/tests/unit/format-tokens.test.ts, describe('formatTime').</summary>
public sealed class FormatTimeTests
{
    [Fact]
    public void Rounds_before_choosing_the_unit_so_the_value_carries_over()
    {
        Assert.Equal("250ms", Format.FormatTime(TimeSpan.FromMilliseconds(250)));
        Assert.Equal("999ms", Format.FormatTime(TimeSpan.FromMilliseconds(999.4)));
        Assert.Equal("1.00s", Format.FormatTime(TimeSpan.FromMilliseconds(999.6)));
        Assert.Equal("1.00s", Format.FormatTime(TimeSpan.FromMilliseconds(1_000)));
        Assert.Equal("1.00s", Format.FormatTime(TimeSpan.FromMilliseconds(1_000.4)));
        Assert.Equal("12.34s", Format.FormatTime(TimeSpan.FromMilliseconds(12_340)));
    }
}
