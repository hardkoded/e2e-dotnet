// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Mobile.Tests;

/// <summary>
/// .NET-only test seam: the <see cref="EngineStepFactory"/> a test hands an engine extension. Each member runs as one resource step in
/// <see cref="Screen"/>'s recorder, when it has one, and receives the <see cref="EngineCall"/> the test's <c>call</c> makes.
/// </summary>
internal sealed class TestEngineSteps(Screen? screen = null, Func<EngineCall>? call = null) : EngineStepFactory
{
    private readonly Func<EngineCall> _call = call
        ?? (() => new EngineCall(CancellationToken.None, TimeSpan.FromSeconds(5), OperationOrigin.Test));

    public override Func<Task<TResult>> Step<TResult>(EngineStepOptions options, Func<EngineCall, Task<TResult>> run) =>
        () => Execute(options, [], call => run(call));

    public override Func<T1, Task<TResult>> Step<T1, TResult>(
        EngineStepOptions options,
        Func<EngineCall, T1, Task<TResult>> run
    ) => first => Execute(options, [first], call => run(call, first));

    public override Func<T1, T2, Task<TResult>> Step<T1, T2, TResult>(
        EngineStepOptions options,
        Func<EngineCall, T1, T2, Task<TResult>> run
    ) => (first, second) => Execute(options, [first, second], call => run(call, first, second));

    private Task<TResult> Execute<TResult>(
        EngineStepOptions options,
        object?[] args,
        Func<EngineCall, Task<TResult>> run
    )
    {
        var label = options.Label?.Invoke(args) ?? "";
        var call = _call();
        return screen is null
            ? run(call)
            : screen.RunStepAsync(StepKind.Resource, options.Name, label, () => run(call));
    }
}

/// <summary>.NET-only test seam: the mobile extension and its device members over a running attempt.</summary>
internal static class TestExtension
{
    public static EngineExtension Create(DeviceSession session, Screen screen, Func<EngineCall>? call = null) =>
        MobileExtension.Create(new TestEngineSteps(screen, call), screen, session.Surface, session.Surface.Held);

    public static Device Device(DeviceSession session, Screen screen, Func<EngineCall>? call = null) =>
        (Device)Create(session, screen, call).Context!;
}
