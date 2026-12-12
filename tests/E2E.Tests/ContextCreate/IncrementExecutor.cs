// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Tests.AgentAct;

namespace E2E.Tests.ContextCreate;

/// <summary>How many times an executor ran (upstream's <c>calls</c>).</summary>
internal sealed class ExecutorCalls
{
    public int Count;
}

/// <summary>Upstream's <c>incrementExecutor</c> (<c>context-create.test.ts</c>): taps Increment once, unless a replay already did.</summary>
internal static class IncrementExecutor
{
    public static IStepExecutor Create(ExecutorCalls calls) =>
        new TestExecutor("increment-executor", async (context, cancellationToken) =>
        {
            Interlocked.Increment(ref calls.Count);
            if ((context.ReplayedPrefix?.ReplayedActions.Count ?? 0) == 0)
            {
                var observation = await context.ObserveAsync(cancellationToken: cancellationToken);
                await context.Actions.TapAsync(
                    ExecutorKit.TargetFor(observation.Text, "button \"Increment\""),
                    cancellationToken
                );
            }

            return ExecutorKit.Passed("incremented");
        }) { Version = "test" };
}
