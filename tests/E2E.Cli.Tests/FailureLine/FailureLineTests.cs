// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Cli.Report;
using E2E.Internal;

namespace E2E.Cli.Tests.FailureLine;

/// <summary>Upstream: packages/e2e/tests/unit/failure-line.test.ts, describe('failureLine').</summary>
public sealed class FailureLineTests
{
    [Fact]
    public void Redacts_a_key_that_stripping_a_terminal_escape_out_of_its_middle_would_reassemble()
    {
        const string key = "sk-failure-line-4c8e1a9b7d2f6035";
        Secrecy.RegisterProviderKey("failure-line.key", key);
        var split = key[..12] + "\u001b[31m" + key[12..];

        var line = Format.FailureLine("CONFIG_INVALID", $"rejected {split}");

        Assert.Equal("CONFIG_INVALID: rejected <secret:failure-line.key>\n", line);
    }
}
