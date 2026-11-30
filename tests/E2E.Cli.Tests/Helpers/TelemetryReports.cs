// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Cli.Tests.Helpers;

/// <summary>
/// Upstream's <c>tests/helpers/report.ts</c> and <c>sample-report.ts</c>: builders for report-1 documents. Every field has a plain default,
/// and <c>with</c> replaces the ones a test cares about, so a test states only what it is about.
/// </summary>
internal static class TelemetryReports
{
    /// <summary>Upstream's <c>REPORT_AT</c>.</summary>
    public static readonly DateTimeOffset ReportAt = DateTimeOffset.Parse(
        "2026-01-01T00:00:00.000Z",
        System.Globalization.CultureInfo.InvariantCulture
    );

    private static readonly DateTimeOffset StartedAt = DateTimeOffset.Parse(
        "2026-09-08T10:00:00.000Z",
        System.Globalization.CultureInfo.InvariantCulture
    );

    private static readonly Reports.ReportSource Source = new()
    {
        File = "tests/auth.e2e.ts",
        Line = 3,
        Column = 1,
    };

    private static readonly Reports.ReportSource SecretSource = new()
    {
        File = "tests/secret.e2e.ts",
        Line = 12,
        Column = 3,
    };

    /// <summary>Strings from the sample a payload must never carry (upstream's <c>SAMPLE_REPORT_SECRETS</c>).</summary>
    public static readonly string[] SampleReportSecrets =
    [
        "Secret",
        "secret.e2e.ts",
        "acme",
        "http://",
        "https://",
        "boom message",
        "nothing listens",
        "checkout",
        "pays",
    ];

    public static Reports.ReportError Error(
        string code = "ASSERTION_FAILED",
        string message = "expected \"Sign in\" to be visible"
    ) =>
        new()
        {
            Category = Reports.ErrorCategory.Test,
            Code = code,
            Message = message,
            Retryable = false,
        };

    public static Reports.ReportStep Step(
        Reports.StepKind kind = Reports.StepKind.Locator,
        string api = "locator.tap"
    ) =>
        new()
        {
            Id = "step-0",
            Index = 0,
            Kind = kind,
            Api = api,
            Label = "tap Sign in",
            Source = Source,
            Status = Reports.StepStatus.Passed,
            StartedAt = ReportAt,
            DurationMs = 100,
        };

    public static Reports.ReportAttempt Attempt() =>
        new()
        {
            Id = "attempt-1",
            Index = 0,
            Status = Reports.AttemptStatus.Passed,
            StartedAt = ReportAt,
            DurationMs = 1234,
            Cleanup = Reports.AttemptCleanup.Complete,
        };

    public static Reports.ReportResult Result() =>
        new()
        {
            Id = "result-1",
            TestId = "test-1",
            Kind = Reports.ResultKind.Test,
            DeclarationIndex = 0,
            TitlePath = ["auth", "signs in"],
            File = "tests/auth.e2e.ts",
            Source = Source,
            TargetId = "web",
            Platform = "web",
            Agent = "default",
            Selected = true,
            Status = Reports.ResultStatus.Passed,
            Attempts = [Attempt()],
        };

    public static Reports.ReportTarget Target() =>
        new()
        {
            Id = "web",
            Index = 0,
            Platform = "web",
            Environment = Reports.TargetEnvironment.Test,
            Engine = new Reports.ReportEngine
            {
                Name = "playwright",
                Version = "0.6.1",
                SpiVersion = 1,
            },
        };

    /// <summary>A whole document with the run's plain defaults.</summary>
    public static Reports.Report Document(Func<Reports.ReportRun, Reports.ReportRun>? overrides = null)
    {
        var run = new Reports.ReportRun
        {
            Id = "run-1",
            Runner = new Reports.ReportRunner { Name = "e2e", Version = "0.0.0" },
            Status = ReportRunStatus.Passed,
            ExitCode = 0,
            StartedAt = ReportAt,
            FinishedAt = ReportAt,
            Project = new Reports.ReportProject { Id = "project", ConfigDigest = new string('0', 64) },
            Environment = new Reports.ReportEnvironment
            {
                Os = "test",
                Arch = "x64",
                Runtime = ".NET",
            },
        };
        return new Reports.Report { Run = overrides is null ? run : overrides(run) };
    }

    /// <summary>
    /// One report-1 document with everything the telemetry builder reads: two targets (one first-party engine, one a project's own), a result
    /// whose attempt mixes agent, locator, and assertion steps with cache, model, vision, and error detail, and a run-level error. Every string
    /// a project would recognize is listed in <see cref="SampleReportSecrets"/>. Upstream's <c>sampleReport</c>, without its serial group.
    /// </summary>
    public static Reports.Report Sample()
    {
        Reports.ReportStep SampleStep(int index, Reports.StepKind kind, string api) =>
            Step(kind, api) with
            {
                Id = "step-" + index,
                Index = index,
                Label = "Secret step label " + index,
                Source = SecretSource,
                StartedAt = StartedAt,
            };

        var locatorError = Error("LOCATOR_NOT_FOUND", "boom message with http://acme.example/secret") with
        {
            Phase = Reports.ErrorPhase.Body,
        };
        return Document(run =>
            run with
            {
                Id = "0192f3a0-0000-7000-8000-000000000000",
                Runner = new Reports.ReportRunner { Name = "e2e", Version = "1.2.3" },
                Status = ReportRunStatus.Failed,
                ExitCode = 1,
                StartedAt = StartedAt,
                FinishedAt = DateTimeOffset.Parse(
                    "2026-09-08T10:00:05.000Z",
                    System.Globalization.CultureInfo.InvariantCulture
                ),
                DurationMs = 4500,
                Project = new Reports.ReportProject { Id = "@acme/secret-app", ConfigDigest = new string('a', 64) },
                Environment = new Reports.ReportEnvironment
                {
                    Os = "darwin 25.6.0",
                    Arch = "arm64",
                    Runtime = ".NET 10",
                },
                Targets =
                [
                    Target() with
                    {
                        BaseOrigin = "http://acme.example",
                    },
                    Target() with
                    {
                        Id = "headset",
                        Index = 1,
                        Platform = "vision-pro",
                        Engine = new Reports.ReportEngine
                        {
                            Name = "homegrown",
                            Version = "9.9.9",
                            SpiVersion = 1,
                        },
                    },
                ],
                Results =
                [
                    Result() with
                    {
                        Id = new string('b', 64),
                        TestId = "tests/secret.e2e.ts::Secret%20Title",
                        TitlePath = ["Secret Title"],
                        File = "tests/secret.e2e.ts",
                        Source = SecretSource,
                        Status = Reports.ResultStatus.Failed,
                        Attempts =
                        [
                            Attempt() with
                            {
                                Status = Reports.AttemptStatus.Failed,
                                StartedAt = StartedAt,
                                DurationMs = 4000,
                                Error = locatorError with { Code = "not-a-runner-code" },
                                Steps =
                                [
                                    SampleStep(0, Reports.StepKind.Agent, "agent.act") with
                                    {
                                        VisionInput = true,
                                        Cache = new Reports.StepCacheRecord
                                        {
                                            Mode = Reports.CacheMode.SelfFinalized,
                                            ReplayedActions = 4,
                                            TotalActions = 4,
                                        },
                                        Model = new Reports.StepModelInfo
                                        {
                                            Provider = "anthropic",
                                            Model = "claude-sonnet-4-5",
                                            Endpoint = "https://gateway.acme.example/v1",
                                            AdapterVersion = "1",
                                            PolicyVersion = "1",
                                            Calls = 3,
                                            TokenAccounting = Reports.TokenAccounting.Provider,
                                            PeakTokensPerCall = 1000,
                                            InputTokens = 2000,
                                            OutputTokens = 300,
                                            EstimatedCostUsd = 0.01,
                                        },
                                    },
                                    SampleStep(1, Reports.StepKind.Agent, "agent.act") with
                                    {
                                        Cache = new Reports.StepCacheRecord
                                        {
                                            Mode = Reports.CacheMode.Missed,
                                            Reason = Reports.CacheMissReason.NoEntry,
                                        },
                                        Model = new Reports.StepModelInfo
                                        {
                                            Provider = "openai",
                                            Model = "ft:gpt-4o:acme:custom:abc",
                                            Endpoint = "https://api.openai.com/v1",
                                            AdapterVersion = "1",
                                            PolicyVersion = "1",
                                            Calls = 1,
                                            TokenAccounting = Reports.TokenAccounting.Provider,
                                            PeakTokensPerCall = 500,
                                            InputTokens = 500,
                                            OutputTokens = 50,
                                        },
                                    },
                                    SampleStep(2, Reports.StepKind.Locator, "locator.tap") with
                                    {
                                        Status = Reports.StepStatus.Failed,
                                        Error = locatorError,
                                    },
                                    SampleStep(3, Reports.StepKind.Assertion, "expect.toBeVisible"),
                                ],
                            },
                        ],
                    },
                ],
                Errors =
                [
                    new Reports.ReportError
                    {
                        Category = Reports.ErrorCategory.Infrastructure,
                        Code = "APP_UNREACHABLE",
                        Message = "nothing listens at http://acme.example",
                        Phase = Reports.ErrorPhase.Launch,
                    },
                ],
                Summary = new Reports.ReportSummary
                {
                    Discovered = 3,
                    Selected = 2,
                    Executed = 2,
                    Passed = 1,
                    Failed = 1,
                },
                Usage = new Reports.ReportUsage
                {
                    DiscoveredResults = 3,
                    ArtifactBytes = 4096,
                    Events = 12,
                    ModelTokens = 2850,
                    MaxModelCallsInStep = 3,
                    MaxActionStepsInStep = 4,
                    EstimatedCostUsd = 0.01,
                },
            }
        );
    }
}
