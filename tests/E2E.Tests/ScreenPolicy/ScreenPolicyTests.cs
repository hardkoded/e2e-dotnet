// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.ScreenPolicy;

/// <summary>The <c>it</c> of <c>screen-policy.test.ts</c> outside any <c>describe</c>.</summary>
public sealed class ScreenPolicyTests
{
    [Fact]
    public async Task Keeps_failure_screenshots_when_observe_throws_UNSUPPORTED_CAPABILITY()
    {
        var (run, project) = await ScreenPolicyRun.RunOnAsync(
            observeFailure: new ConfigurationException("UNSUPPORTED_CAPABILITY", "observation refused")
        );
        try
        {
            var failed = run.FirstAttempt("a failure");
            Assert.Contains("failed on purpose", failed.Error!.Message, StringComparison.Ordinal);
            Assert.NotNull(failed.Failure?.Screenshot);
            Assert.Null(failed.Failure?.Screen);
        }
        finally
        {
            project.Cleanup();
        }
    }
}
