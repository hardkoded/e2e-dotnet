// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Internal;

namespace E2E;

/// <summary>
/// The step builder an engine's <see cref="EngineSessionHandle.Extend"/> receives (upstream's <c>run/engine-steps.ts</c>): each function it builds
/// opens a step before any engine code runs, resolves the step's budget, and hands the engine's code an <see cref="EngineCall"/> bounded by it.
/// .NET-only holder name: C# has no free functions.
/// </summary>
internal static class EngineSteps
{
    /// <summary>Step names: a dotted path of lower-camel identifiers, such as <c>screen.navigate</c>. Upstream's <c>STEP_NAME_PATTERN</c>.</summary>
    private static readonly Regex s_stepName = new(
        @"\A[a-z][A-Za-z0-9]*(\.[a-z][A-Za-z0-9]*)*\z",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1)
    );

    /// <summary>
    /// The step builder over one locator engine: the attempt's own, or one screen's (<see cref="LocatorEngine.OnScreen"/>), whose calls then name that
    /// screen. Timeouts are read per call, so the defaults <c>launch({ timeout })</c> sets apply to every member. <paramref name="lifecycleFallback"/>
    /// bounds a lifecycle step no program default bounds (upstream's <c>config.timeout</c>). Upstream's <c>engineStepFactory</c>.
    /// </summary>
    public static EngineStepFactory Factory(StepRecorder steps, LocatorEngine engine, TimeSpan lifecycleFallback) =>
        new Factory_(steps, engine, lifecycleFallback);

    /// <summary>Copies only the fields a report can carry. Optional metadata must not change the step's outcome. Upstream's <c>snapshotViewport</c>.</summary>
    internal static StepViewport? SnapshotViewport(EngineStepOptions options, object?[] args)
    {
        try
        {
            if (options.Viewport?.Invoke(args) is not { } viewport)
            {
                return null;
            }

            return viewport.Width < 1 || viewport.Height < 1 || !double.IsFinite(viewport.Scale) || viewport.Scale <= 0
                ? null
                : new StepViewport(viewport.Width, viewport.Height, viewport.Scale);
        }
#pragma warning disable CA1031 // The engine still gets to validate the arguments and report its own error.
        catch (Exception)
#pragma warning restore CA1031
        {
            return null;
        }
    }

    private sealed class Factory_(StepRecorder steps, LocatorEngine engine, TimeSpan lifecycleFallback)
        : EngineStepFactory
    {
        public override Func<Task<TResult>> Step<TResult>(
            EngineStepOptions options,
            Func<EngineCall, Task<TResult>> run
        )
        {
            ArgumentNullException.ThrowIfNull(run);
            var step = Build(options, async (call, _) => await run(call).ConfigureAwait(false));
            return async () => (TResult)(await step([]).ConfigureAwait(false))!;
        }

        public override Func<T1, Task<TResult>> Step<T1, TResult>(
            EngineStepOptions options,
            Func<EngineCall, T1, Task<TResult>> run
        )
        {
            ArgumentNullException.ThrowIfNull(run);
            var step = Build(options, async (call, args) => await run(call, (T1)args[0]!).ConfigureAwait(false));
            return async first => (TResult)(await step([first]).ConfigureAwait(false))!;
        }

        public override Func<T1, T2, Task<TResult>> Step<T1, T2, TResult>(
            EngineStepOptions options,
            Func<EngineCall, T1, T2, Task<TResult>> run
        )
        {
            ArgumentNullException.ThrowIfNull(run);
            var step = Build(options, async (call, args) =>
                await run(call, (T1)args[0]!, (T2)args[1]!).ConfigureAwait(false)
            );
            return async (first, second) => (TResult)(await step([first, second]).ConfigureAwait(false))!;
        }

        private Func<object?[], Task<object?>> Build(
            EngineStepOptions options,
            Func<EngineCall, object?[], Task<object?>> run
        )
        {
            ArgumentNullException.ThrowIfNull(options);
            var name = options.Name;
            if (name is null || !s_stepName.IsMatch(name))
            {
                throw new ConfigurationException(
                    "INVALID_CONFIG",
                    $"step names an API as dotted lower-camel identifiers, such as browser.goto; got {System.Text.Json.JsonSerializer.Serialize(name)}"
                );
            }

            var kind = options.Assertion ? StepKind.Assertion : StepKind.Resource;
            return (args) =>
            {
                var label = options.Label?.Invoke(args) ?? "";
                var viewport = SnapshotViewport(options, args);
                return steps.RunAsync(
                    kind,
                    name,
                    label,
                    () =>
                        FixtureRecording.Translated<object?>(name, label, () =>
                            BodyAsync(options, name, run, args, viewport)
                        ),
                    new StepRunOptions { Verifies = options.Verifies ?? options.Assertion }
                );
            };
        }

        private async Task<object?> BodyAsync(
            EngineStepOptions options,
            string name,
            Func<EngineCall, object?[], Task<object?>> run,
            object?[] args,
            StepViewport? viewport
        )
        {
            var timeout = ResolvedBudget(options.Timeout?.Invoke(args), name);
            var operation = timeout is { } bounded
                ? engine.OperationWithin(engine.DeadlineFor(bounded))
                : engine.OperationWithin(engine.BudgetDeadline ?? new Deadline(Time.Never));
            var phase = engine.Token(default);
            using var expiry = new CancellationTokenSource();
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(phase, expiry.Token);
            var callTimeout = operation.Timeout ?? Time.Unbounded;
            if (callTimeout <= TimeSpan.Zero)
            {
                await expiry.CancelAsync().ConfigureAwait(false);
            }
            else if (callTimeout < Time.Unbounded)
            {
                expiry.CancelAfter(callTimeout);
            }

            var call = new EngineCall(linked.Token, callTimeout, operation.Origin)
            {
                ScreenId = operation.Screen,
                TimeoutSignal = expiry.Token,
            };
            Task<object?> running;
            try
            {
                running = run(call, args);
            }
#pragma warning disable CA1031 // A body that throws before its first await fails the step as one that throws after it.
            catch (Exception cause)
#pragma warning restore CA1031
            {
                running = Task.FromException<object?>(cause);
            }

            object? result;
            try
            {
                result = await AbortedBy(
                        timeout is { } limit
                            ? Time.WithTimeout(running, limit, () =>
                                new TestException(
                                    "ACTION_FAILED",
                                    $"{name} exceeded its timeout of {(long)limit.TotalMilliseconds}ms"
                                )
                            )
                            : running,
                        phase,
                        name
                    )
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException)
                when (timeout is not null && expiry.IsCancellationRequested && !phase.IsCancellationRequested)
            {
                // The call's own budget ran out, as `WithTimeout` would say when it won the race: one error, whichever of the two fires first.
                throw new TestException(
                    "ACTION_FAILED",
                    $"{name} exceeded its timeout of {(long)timeout.Value.TotalMilliseconds}ms"
                );
            }

            if (viewport is not null)
            {
                steps.AttachViewport(viewport);
            }

            return result;
        }

        /// <summary>Stops waiting for <paramref name="work"/> when the running phase is cancelled. Upstream's <c>withAbort</c>.</summary>
        private static async Task<T> AbortedBy<T>(Task<T> work, CancellationToken phase, string name)
        {
            if (!phase.CanBeCanceled)
            {
                return await work.ConfigureAwait(false);
            }

            var cancelled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var registration = phase.Register(() => cancelled.TrySetResult(true));
            if (await Task.WhenAny(work, cancelled.Task).ConfigureAwait(false) == work)
            {
                return await work.ConfigureAwait(false);
            }

            // What the work throws once it stops is not this wait's to report.
            _ = work.ContinueWith(
                static task => _ = task.Exception,
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default
            );
            throw new TestException(ErrorSerializer.Cancelled, $"{name} cancelled");
        }

        /// <summary>The budget a step's <c>Timeout</c> names, or null for a step that owns its deadline. Upstream's <c>resolvedBudget</c>.</summary>
        private TimeSpan? ResolvedBudget(EngineStepBudget? declared, string name)
        {
            switch (declared)
            {
                case null:
                    return engine.ActionTimeout;
                case EngineStepBudget.HarnessBudget { Name: "action" }:
                    return engine.ActionTimeout;
                case EngineStepBudget.HarnessBudget { Name: "assertion" }:
                    return engine.AssertionTimeout;
                case EngineStepBudget.HarnessBudget { Name: "none" }:
                    return null;
                case EngineStepBudget.HarnessBudget { Name: "test" }:
                    // A session with no deadline, such as one launch() opened, would let a wait with no timeout of its own run for weeks.
                    return engine.BudgetDeadline is null ? engine.ActionTimeout : Remaining();
                case EngineStepBudget.HarnessBudget { Name: "lifecycle" or "navigation" }:
                    return TimeSpan.FromTicks(
                        Math.Min((engine.LifecycleTimeout ?? lifecycleFallback).Ticks, Remaining().Ticks)
                    );
                case EngineStepBudget.FixedBudget fixedBudget:
                    // Upstream's stepTimeout: zero is no limit of the step's own, the test's deadline alone.
                    Time.CheckStepTimeout(fixedBudget.Timeout, name);
                    return fixedBudget.Timeout == TimeSpan.Zero ? Remaining() : fixedBudget.Timeout;
                default:
                    return engine.ActionTimeout;
            }
        }

        private TimeSpan Remaining() =>
            engine.BudgetDeadline is { } deadline ? deadline.Remaining(engine.Clock.GetUtcNow()) : Time.Unbounded;
    }
}
