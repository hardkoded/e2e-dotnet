// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Reports;
using E2E.Tests.RunUserOutput;
using E2E.Tests.ScreenTree;

namespace E2E.Tests.Reporters;

/// <summary>
/// .NET-only, with no upstream <c>it</c>: the runner prints the summary rows itself, where upstream's <c>list</c> reporter does, and it bounds the
/// wait for <c>OnSummaryAsync</c>, where upstream's process stays alive on a promise.
/// </summary>
[Collection(nameof(ConsoleCollection))]
public sealed class ReporterSummaryTests : IDisposable
{
    private readonly ReporterRunKit _kit = new();

    public void Dispose()
    {
        _kit.Dispose();
        GC.SuppressFinalize(this);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Leaves_the_rows_to_an_interactive_reporter_that_has_an_onSummary(bool interactive)
    {
        var view = new ActingReporter(
            "view",
            _ => { },
            interactive: interactive,
            rows: () => Task.FromResult<IReadOnlyList<ReporterSummaryRow>?>([new("Results", "https://example.test")]),
            onSummary: (_, _) => Task.CompletedTask
        );
        var (standard, stdout) = (Console.Out, new StringWriter());
        Console.SetOut(stdout);
        try
        {
            await _kit.RunAsync([view]);
        }
        finally
        {
            Console.SetOut(standard);
        }

        Assert.Equal(
            !interactive,
            stdout.ToString().Contains("Results  https://example.test", StringComparison.Ordinal)
        );
    }

    [Fact]
    public async Task Redacts_a_secret_in_the_line_of_an_onSummary_that_throws()
    {
        const string token = "summary-token-1234";
        var broken = new ActingReporter("broken", onSummary: (_, _) =>
            throw new InvalidOperationException("cannot upload with " + token)
        );

        var (_, _, stderr) = await ReportedRun.RunAsync([broken], token, _ => Task.CompletedTask);

        Assert.Contains(
            "e2e: reporter \"broken\" threw in onSummary: cannot upload with <secret:apiToken>",
            stderr,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain(token, stderr, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Gives_up_on_an_onSummary_that_blocks_and_still_calls_the_next()
    {
        using var release = new ManualResetEventSlim();
        var blocking = new ActingReporter("blocking", onSummary: (_, _) =>
        {
            release.Wait(TimeSpan.FromSeconds(30));
            return Task.CompletedTask;
        });
        var next = 0;
        var after = new ActingReporter("after", onSummary: (_, _) =>
        {
            Interlocked.Increment(ref next);
            return Task.CompletedTask;
        });

        var (_, stderr) = await _kit.RunAsync([blocking, after], TimeSpan.FromMilliseconds(200));
        release.Set();

        Assert.Contains("e2e: reporter \"blocking\" did not finish within 200ms", stderr, StringComparison.Ordinal);
        Assert.DoesNotContain("\"after\"", stderr, StringComparison.Ordinal);
        Assert.True(Volatile.Read(ref next) > 0);
    }

    [Fact]
    public async Task Gives_up_on_an_onSummary_that_does_not_finish()
    {
        var stuck = new ActingReporter("stuck", onSummary: (_, _) => new TaskCompletionSource().Task);

        var (_, stderr) = await _kit.RunAsync([stuck], TimeSpan.FromMilliseconds(200));

        Assert.Contains("e2e: reporter \"stuck\" did not finish within 200ms", stderr, StringComparison.Ordinal);
    }
}
