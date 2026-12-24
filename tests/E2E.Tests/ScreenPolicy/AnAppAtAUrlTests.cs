// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.ScreenPolicy;

/// <summary>Upstream's <c>describe('an app at a URL')</c> (<c>screen-policy.test.ts</c>).</summary>
public sealed class AnAppAtAUrlTests : IAsyncLifetime
{
    private ScreenPolicyRun _run = null!;
    private FixtureProject _project = null!;

    public async Task InitializeAsync() => (_run, _project) = await ScreenPolicyRun.RunOnAsync();

    public Task DisposeAsync()
    {
        _project.Cleanup();
        return Task.CompletedTask;
    }

    [Fact]
    public void Sends_the_model_the_screenshot_it_asked_for_keeps_a_screenshot_of_the_failure_and_traces_the_screen()
    {
        var acted = _run.FirstAttempt("the agent acts");
        Assert.True(acted.Status == E2E.Reports.AttemptStatus.Passed, acted.Error?.Message);
        Assert.Contains(_run.ImageParts, count => count > 0);
        var failed = _run.FirstAttempt("a failure");
        Assert.NotNull(failed.Failure?.Screen);
        Assert.NotNull(failed.Failure?.Screenshot);
        Assert.Contains(acted.Steps, step => step.Screen is not null);
    }
}
