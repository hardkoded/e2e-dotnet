// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Tests.AgentAct;

namespace E2E.Tests.TraceCacheOverlap;

/// <summary>.NET-only helpers for upstream's <c>trace-cache-overlap.test.ts</c>: executors that propose the result checks a recording needs.</summary>
internal static class OverlapExecutors
{
    public static ReplayCheck CounterCheck() =>
        new()
        {
            Role = "status",
            Name = "Count",
            Check = "exact",
            Expected = "1",
        };

    public static ReplayCheck PaidCheck() =>
        new()
        {
            Role = "status",
            Name = "Paid",
            Check = "visible",
        };

    public static IStepExecutor WithVerify(
        IStepExecutor inner,
        Func<StepExecutorContext, IReadOnlyList<ReplayCheck>?> checks
    ) => new CheckedExecutor(inner, checks);

    public static IStepExecutor WithPriming(IStepExecutor inner, Func<bool> priming) =>
        new PrimingExecutor(inner, priming);

    private sealed class CheckedExecutor(
        IStepExecutor inner,
        Func<StepExecutorContext, IReadOnlyList<ReplayCheck>?> checks
    ) : IStepExecutor
    {
        public string Name => inner.Name;

        public string? Version => inner.Version;

        public ExecutorCache Cache => inner.Cache;

        public IAgentModel? Model => inner.Model;

        public IAgentModel? Judge => inner.Judge;

        public bool Vision => inner.Vision;

        public bool Tools => inner.Tools;

        public bool Answers => inner.Answers;

        public Task<ExecutorAnswer> AnswerAsync(ExecutorQuestion question, CancellationToken cancellationToken) =>
            inner.AnswerAsync(question, cancellationToken);

        public IStepExecutor? Extend(ExecutorExtension extension) => inner.Extend(extension);

        public async Task<StepVerdict> RunStepAsync(StepExecutorContext context, CancellationToken cancellationToken)
        {
            var verdict = await inner.RunStepAsync(context, cancellationToken).ConfigureAwait(false);
            var proposed = verdict.Status == StepVerdictStatus.Passed ? checks(context) : null;
            return proposed is not { Count: > 0 } ? verdict : verdict with { Verify = proposed };
        }
    }

    private sealed class PrimingExecutor(IStepExecutor inner, Func<bool> priming) : IStepExecutor
    {
        public string Name => inner.Name;

        public string? Version => inner.Version;

        public ExecutorCache Cache => inner.Cache;

        public IAgentModel? Model => inner.Model;

        public IAgentModel? Judge => inner.Judge;

        public bool Vision => inner.Vision;

        public bool Tools => inner.Tools;

        public bool Answers => inner.Answers;

        public Task<ExecutorAnswer> AnswerAsync(ExecutorQuestion question, CancellationToken cancellationToken) =>
            inner.AnswerAsync(question, cancellationToken);

        public IStepExecutor? Extend(ExecutorExtension extension) => inner.Extend(extension);

        public Task<StepVerdict> RunStepAsync(StepExecutorContext context, CancellationToken cancellationToken) =>
            priming()
                ? Task.FromResult(new StepVerdict(StepVerdictStatus.Passed, "ready"))
                : inner.RunStepAsync(context, cancellationToken);
    }
}
