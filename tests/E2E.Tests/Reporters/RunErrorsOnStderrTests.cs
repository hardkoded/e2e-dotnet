// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Reports;
using E2E.Tests.ScreenTree;

namespace E2E.Tests.Reporters;

/// <summary>.NET-only (no upstream <c>it</c> covers it; upstream prints in <c>runner.ts</c>): the run prints its errors to stderr when no reporter shows the run.</summary>
[Collection(nameof(ConsoleCollection))]
public sealed class RunErrorsOnStderrTests
{
    private static FinishedRun RunWithError() =>
        new(
            new Report
            {
                Run = new E2E.Reports.ReportRun
                {
                    Errors = [new E2E.Reports.ReportError { Code = "INVALID_CONFIG", Message = "the filter is wrong" }],
                },
            },
            ReportRunStatus.Error,
            1,
            "/p",
            "/p/report.json",
            "/p/results"
        );

    private static string Print(bool viewing)
    {
        var stderr = new StringWriter();
        var original = Console.Error;
        Console.SetError(stderr);
        try
        {
            using var listening = viewing
                ? E2E.RunEvents.Subscribe(new RunEventSubscriber("viewer", _ => { }) { Viewer = true })
                : null;
            HostRun.PrintRunErrors(RunWithError());
        }
        finally
        {
            Console.SetError(original);
        }

        return stderr.ToString();
    }

    [Fact]
    public void Prints_a_run_error_as_code_and_message_when_no_reporter_shows_the_run() =>
        Assert.Equal("INVALID_CONFIG: the filter is wrong\n", Print(viewing: false));

    [Fact]
    public void Leaves_the_run_error_to_a_viewer_that_shows_the_run() => Assert.Equal("", Print(viewing: true));

    [Fact]
    public void Prints_the_run_error_once_the_viewer_that_would_show_it_broke()
    {
        var stderr = new StringWriter();
        var original = Console.Error;
        Console.SetError(stderr);
        try
        {
            using var listening = E2E.RunEvents.Subscribe(
                new RunEventSubscriber("viewer", _ => throw new InvalidOperationException("boom")) { Viewer = true }
            );
            E2E.RunEvents.Emit(new RunErrorEvent(new E2E.Reports.ReportError { Code = "X", Message = "m" }));
            HostRun.PrintRunErrors(RunWithError());
        }
        finally
        {
            Console.SetError(original);
        }

        Assert.Contains("INVALID_CONFIG: the filter is wrong\n", stderr.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Prints_the_error_Failed_emitted_when_no_report_file_exists()
    {
        var stderr = new StringWriter();
        var original = Console.Error;
        Console.SetError(stderr);
        try
        {
            var config = E2EConfig.Default(Path.GetTempPath());
            HostRun.Failed(config, new InvalidOperationException("no report here"));
            HostRun.PrintFailedErrors();
            HostRun.PrintFailedErrors();
        }
        finally
        {
            Console.SetError(original);
        }

        Assert.Contains("no report here", stderr.ToString(), StringComparison.Ordinal);
        Assert.Single(stderr.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries));
    }

    private sealed class Hiding : Reporter
    {
        public override string Name => "hiding";

        public override bool Interactive => true;

        public new void OnEvent(RunEvent runEvent) { }
    }

    private sealed class Overriding : Reporter
    {
        public override string Name => "overriding";

        public override bool Interactive => true;

        public override void OnEvent(RunEvent runEvent) { }
    }

    private static bool Shows(Reporter reporter)
    {
        using var run = HostRun.Begin([reporter]);
        return E2E.RunEvents.ShowsRun;
    }

    [Fact]
    public void Counts_an_interactive_reporter_as_a_viewer_only_when_it_overrides_OnEvent()
    {
        Assert.True(Shows(new Overriding()));
        Assert.False(Shows(new Hiding()));
    }
}
