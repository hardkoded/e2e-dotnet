// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Reports;

namespace E2E.Tests.RunUserOutput;

/// <summary>Test helper: a reporter from two delegates, as upstream's tests write a reporter object in the config.</summary>
internal sealed class ActingReporter(
    string name,
    Action<RunEvent>? onEvent = null,
    Action? onRunFinished = null,
    bool interactive = false
) : Reporter
{
    public override string Name => name;

    public override bool Interactive => interactive;

    public override void OnEvent(RunEvent runEvent) => onEvent?.Invoke(runEvent);

    public override Task<IReadOnlyList<ReporterSummaryRow>?> OnRunFinishedAsync(
        FinishedRun run,
        CancellationToken cancellationToken
    )
    {
        onRunFinished?.Invoke();
        return Task.FromResult<IReadOnlyList<ReporterSummaryRow>?>(null);
    }
}
