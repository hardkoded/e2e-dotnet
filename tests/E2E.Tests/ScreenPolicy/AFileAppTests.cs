// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.ScreenPolicy;

/// <summary>Upstream's <c>describe('a file app')</c> (<c>screen-policy.test.ts</c>).</summary>
public sealed class AFileAppTests : IAsyncLifetime
{
    private ScreenPolicyRun _run = null!;
    private FixtureProject _project = null!;

    public async Task InitializeAsync() =>
        (_run, _project) = await ScreenPolicyRun.RunOnAsync(
            new Uri(Path.Combine(Path.GetTempPath(), "e2e-screen-policy", "index.html")).AbsoluteUri,
            unaskedPixels: true
        );

    public Task DisposeAsync()
    {
        _project.Cleanup();
        return Task.CompletedTask;
    }

    [Fact]
    public void Sends_the_model_no_pixels_asked_for_or_captured_unasked()
    {
        var acted = _run.FirstAttempt("the agent acts");
        Assert.True(acted.Status == E2E.Reports.AttemptStatus.Passed, acted.Error?.Message);
        Assert.NotEmpty(_run.ImageParts);
        Assert.All(_run.ImageParts, count => Assert.Equal(0, count));
    }

    [Fact]
    public void Keeps_the_screen_text_of_a_failure_and_no_screenshot()
    {
        var failed = _run.FirstAttempt("a failure");
        Assert.Contains("failed on purpose", failed.Error!.Message, StringComparison.Ordinal);
        Assert.NotNull(failed.Failure?.Screen);
        Assert.Null(failed.Failure!.Screenshot);
        Assert.Empty(_run.Screenshots());
    }

    [Fact]
    public void Still_lets_locators_read_and_act()
    {
        var read = _run.FirstAttempt("a locator reads the screen");
        Assert.True(read.Status == E2E.Reports.AttemptStatus.Passed, read.Error?.Message);
    }
}
