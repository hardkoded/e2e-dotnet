// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;

namespace E2E.Electron.Tests.Support;

/// <summary>
/// The step builder a test hands an engine extension: it resolves each step's declared budget and runs the body under an <see cref="EngineCall"/> of
/// it. Upstream's <c>testSteps</c> in <c>tests/unit/helpers/steps.ts</c>.
/// </summary>
internal sealed class TestSteps(
    TimeSpan action,
    TimeSpan? test = null,
    string? screenId = null,
    Action<string, EngineStepBudget?>? declared = null
) : EngineStepFactory
{
    private readonly TimeSpan _test = test ?? TimeSpan.FromSeconds(30);

    /// <summary>A screen for members whose calls read nothing off it (upstream's <c>{} as Screen</c>).</summary>
    public static E2E.Screen Screen()
    {
        var engine = new LocatorEngine(
            new LocatorEngineOptions
            {
                Observe = _ => throw new NotSupportedException(),
                Locate = (_, _, _) => throw new NotSupportedException(),
                Perform = (_, _, _, _) => throw new NotSupportedException(),
                Cancellation = () => CancellationToken.None,
                ActionTimeout = TimeSpan.FromSeconds(5),
                AssertionTimeout = TimeSpan.FromSeconds(5),
            }
        );
        return new E2E.Screen(engine, () => { });
    }

    public override Func<Task<TResult>> Step<TResult>(EngineStepOptions options, Func<EngineCall, Task<TResult>> run) =>
        () => Run(options, [], call => run(call));

    public override Func<T1, Task<TResult>> Step<T1, TResult>(
        EngineStepOptions options,
        Func<EngineCall, T1, Task<TResult>> run
    ) => first => Run(options, [first], call => run(call, first));

    public override Func<T1, T2, Task<TResult>> Step<T1, T2, TResult>(
        EngineStepOptions options,
        Func<EngineCall, T1, T2, Task<TResult>> run
    ) => (first, second) => Run(options, [first, second], call => run(call, first, second));

    private Task<TResult> Run<TResult>(EngineStepOptions options, object?[] args, Func<EngineCall, Task<TResult>> run)
    {
        var budget = options.Timeout?.Invoke(args);
        declared?.Invoke(options.Name, budget);
        TimeSpan? timeout = budget switch
        {
            null => action,
            EngineStepBudget.HarnessBudget { Name: "action" or "assertion" } => action,
            EngineStepBudget.HarnessBudget { Name: "none" } => null,
            EngineStepBudget.FixedBudget own => own.Timeout,
            _ => _test,
        };
        return run(
            new EngineCall(CancellationToken.None, timeout ?? _test, OperationOrigin.Test) { ScreenId = screenId }
        );
    }
}
