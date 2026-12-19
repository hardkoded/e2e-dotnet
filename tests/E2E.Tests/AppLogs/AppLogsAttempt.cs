// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.AppLogs;

/// <summary>
/// Upstream's <c>attempt</c> helper of <c>tests/unit/app-logs.test.ts</c>: an attempt on a fake engine that declares <c>logs</c> and <c>errors</c>
/// unless told otherwise, with what a test reads back. <see cref="Report"/> is upstream's <c>report</c>.
/// </summary>
internal sealed class AppLogsAttempt
{
    public static readonly DateTimeOffset At = DateTimeOffset.Parse(
        "2026-01-01T00:00:00.000Z",
        System.Globalization.CultureInfo.InvariantCulture
    );

    private AppLogsAttempt(StepRecorder steps, App app)
    {
        Steps = steps;
        App = app;
    }

    public StepRecorder Steps { get; }

    public App App { get; }

    public static AppLogsAttempt Open(bool logs = true, bool errors = true, Func<string, string>? redact = null)
    {
        var session = EngineSessionFactory.CreateEngineSession(
            new EngineSessionOptions
            {
                Engine = new EngineSessionHandle
                {
                    Logs = logs,
                    Errors = errors,
                    Dispose = _ => Task.CompletedTask,
                },
                EngineName = "toy",
                TargetName = "toy",
                ArtifactsDir = Path.Combine(Path.GetTempPath(), "e2e-app-logs-" + Guid.NewGuid().ToString("N")),
            }
        );
        var steps = new StepRecorder("attempt", new StepRecorderOptions { Redact = redact });
        return new AppLogsAttempt(steps, new App(session, null, () => CancellationToken.None, steps, false, "toy"));
    }

    public void Report(AppLogEntry entry, DateTimeOffset? at = null) =>
        Steps.RecordAppEvent(new AppEvent.Log(entry), at ?? At);

    /// <summary>Replaces each secret in <paramref name="known"/> with <c>[secret]</c>, whatever it holds when it is called.</summary>
    public static Func<string, string> Redactor(ISet<string> known) =>
        text =>
            known
                .ToArray()
                .Aggregate(text, (each, secret) => each.Replace(secret, "[secret]", StringComparison.Ordinal));

    public static IReadOnlyList<string> Texts(IEnumerable<LogEntry> entries) =>
        [.. entries.Select(entry => entry.Text)];

    public static IReadOnlyList<string> Messages(IEnumerable<AppError> errors) =>
        [.. errors.Select(error => error.Message)];
}
