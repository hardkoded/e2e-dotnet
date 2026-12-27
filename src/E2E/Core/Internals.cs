// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E;

/// <summary>
/// Watches a session's steps for the agent steps that failed. A test ends at its failure; a program may catch one and go on. So each failure
/// settles only the recordings it found unconfirmed, as a run's failure does: dropped, unless only a missing model explains it. Recordings made
/// after it are confirmed by the checks that pass after them. Upstream's <c>FailureWatch</c> (<c>core/internals.ts</c>).
/// </summary>
internal sealed class FailureWatch
{
    private readonly List<SurvivedFailure> _failures = [];
    private StepRecorder? _steps;

    /// <summary>The <c>onProgress</c> hook the session's attempt reports its steps to.</summary>
    public void OnProgress(StepProgress progress)
    {
        // Only an agent or verifying step's failure implicates recordings: a program catches a locator's timeout on purpose, to branch.
        if (
            progress.Phase != StepProgressPhase.End
            || progress.Status is null or StepStatus.Passed
            || _steps is null
            || (progress.Kind is not (StepKind.Agent or StepKind.Assertion) && !progress.Verifies)
        )
        {
            return;
        }

        var code = progress.Error?.Code;
        lock (_failures)
        {
            _failures.Add(
                new SurvivedFailure(
                    _steps.LastVerifiedStepIndex,
                    _steps.CompletedAgentSteps,
                    progress.Identity?.StepIndex ?? int.MaxValue,
                    code is null || !AgentError.ModelUnreachableCodes.Contains(code)
                )
            );
        }
    }

    public void Watch(StepRecorder steps) => _steps = steps;

    /// <summary>
    /// How the session's recordings settle when it closes. A close is not a verdict: a program may end, or be interrupted, between a replay and
    /// the check after it, so what no check confirmed is left as it was, neither written nor evicted. <paramref name="soft"/> are the
    /// session's kept soft assertions (.NET-only: a launched session has them, upstream's <c>launch()</c> has no <c>expect.soft</c>).
    /// </summary>
    public AttemptSettlement Settlement(StepRecorder steps, IReadOnlyList<SurvivedFailure> soft)
    {
        lock (_failures)
        {
            return new AttemptSettlement(steps.LastVerifiedStepIndex, false, [.. _failures, .. soft], Passed: true);
        }
    }
}
