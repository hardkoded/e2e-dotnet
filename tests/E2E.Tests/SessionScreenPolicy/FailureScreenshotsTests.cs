// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;
using Evidence = E2E.FailureEvidence;

namespace E2E.Tests.SessionScreenPolicy;

/// <summary>Upstream's <c>describe('failure screenshots')</c> (<c>session-screen-policy.test.ts</c>).</summary>
public sealed class FailureScreenshotsTests
{
    private const string Shot = "screenshots/001-failure.png";

    [Fact]
    public async Task Takes_no_screenshot_when_observation_is_denied()
    {
        var run = await CaptureAsync(new ConfigurationException("POLICY_DENIED", "outside the app"));
        Assert.Equal(1, run.Observed);
        Assert.Null(run.Evidence);
        Assert.Equal(0, run.Shots);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Takes_no_screenshot_after_an_error_on_a_file_app(bool timedOut)
    {
        var run = await CaptureAsync(Failure(timedOut), fileApp: true);
        Assert.Equal(1, run.Observed);
        Assert.Null(run.Evidence);
        Assert.Equal(0, run.Shots);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Still_captures_a_failure_screenshot_after_an_error_on_any_other_app(bool timedOut)
    {
        var run = await CaptureAsync(Failure(timedOut));
        Assert.NotNull(run.Evidence?.Screenshot);
        Assert.Equal(1, run.Shots);
    }

    /// <summary>Partial: the port's capture always looks first, so a handle without observe is one whose look is unsupported, not one never asked.</summary>
    [Fact]
    public async Task Partial_still_takes_a_failure_screenshot_on_a_handle_without_observe_capability()
    {
        var run = await CaptureAsync(new ConfigurationException("UNSUPPORTED_CAPABILITY", "no observation"));
        Assert.Equal(1, run.Shots);
        Assert.NotNull(run.Evidence?.Screenshot);
    }

    private static Exception Failure(bool timedOut) =>
        timedOut
            ? new EngineException("OPERATION_TIMEOUT", "observation timed out", false)
            : new InvalidOperationException("page crashed");

    private static async Task<(Evidence? Evidence, int Observed, int Shots)> CaptureAsync(
        Exception failure,
        bool fileApp = false
    )
    {
        var observed = 0;
        var shots = 0;
        var directory = Directory.CreateTempSubdirectory("e2e-fail-ev-").FullName;
        try
        {
            var evidence = await Evidence.CaptureAsync(
                new FailureEvidenceOptions
                {
                    Observe = _ =>
                    {
                        observed++;
                        return Task.FromException<Observation>(failure);
                    },
                    Screenshot = _ =>
                    {
                        shots++;
                        var file = Path.Combine(directory, Shot);
                        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                        File.WriteAllBytes(file, [137, 80, 78, 71]);
                        return Task.FromResult(Shot);
                    },
                    Error = new ConfigurationException("ASSERTION_FAILED", "failed"),
                    Redactor = Redactor.For(Array.Empty<(string, string)>()),
                    AppBase = fileApp ? "file:///tmp/site/index.html" : "https://shop.test/",
                    AttemptDir = directory,
                }
            );
            return (evidence, observed, shots);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
