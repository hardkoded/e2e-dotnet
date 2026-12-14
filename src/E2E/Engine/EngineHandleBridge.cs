// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Reports;

namespace E2E.Engine;

/// <summary>
/// .NET-only, temporary (#3459): expresses an <see cref="EngineHandle"/>, which <see cref="EngineManifest.DefineEngine"/> built over an
/// <see cref="IEngine"/>, as the <see cref="EngineSessionHandle"/> contract v2 opens (upstream's <c>EngineWorker.open</c>, <c>engine/index.ts</c>), so
/// core can open an in-tree engine the way it opens a v2 engine while the engines move to <see cref="Engine{TWorkerData}"/> one per PR. It is removed
/// with <see cref="IEngine"/> and <see cref="EngineHandle"/>. Every member maps one to one; the differences are named where they are bridged:
/// <list type="bullet">
/// <item><description>One <see cref="EngineCall"/> replaces the <see cref="OperationContext"/>: its <see cref="EngineCall.ScreenId"/> is the context's <see cref="OperationContext.Screen"/>.</description></item>
/// <item><description><see cref="EngineSessionHandle.Navigate"/> is the engine's <c>Open</c>, or its <c>OpenLink</c> when it opens no URL (a device engine).</description></item>
/// <item><description><see cref="EngineSessionHandle.Flush"/> settles the attempt and <see cref="EngineSessionHandle.Dispose"/> ends it, as <c>SettleAttempt</c> and <c>EndAttempt</c> do.</description></item>
/// <item><description><see cref="EngineSessionHandle.Storage"/> is the engine's <c>State</c>; the viewport intersection, keyboard, screens and artifacts keep their shape.</description></item>
/// <item><description><c>SwitchTab</c> and <c>CloseTab</c> are not bridged: contract v2 has no tab index, its screens are addressed by id (<see cref="EngineScreens"/>).</description></item>
/// </list>
/// </summary>
public static class EngineHandleBridge
{
    /// <summary>
    /// Builds the handle <paramref name="engine"/> opens: what it declares is what the handle declares. <paramref name="runId"/> and
    /// <paramref name="attemptId"/> name the attempt the handle serves in every call the engine hears (.NET-only: upstream names it once, in
    /// <c>EngineOpenOptions.attemptId</c>, and the port's hooks read it from the call).
    /// </summary>
    public static EngineSessionHandle ToSessionHandle(
        EngineHandle engine,
        string? runId = null,
        string? attemptId = null
    )
    {
        ArgumentNullException.ThrowIfNull(engine);
        OperationContext Operation(EngineCall call) => EngineHandleBridge.Operation(call, runId, attemptId);
        var session = engine.Session;
        var navigate = session?.Open is not null ? session.Open : session?.OpenLink;
        var handle = new EngineSessionHandle
        {
            Observe = engine.Observe is { } observe ? (options, call) => observe(Operation(call), options) : null,
            Locate = engine.Locate is { } locate ? (expression, call) => locate(expression, Operation(call)) : null,
            Perform = engine.Perform is { } perform
                ? (node, action, call) => perform(node, action, Operation(call))
                : null,
            Actions =
                engine.Perform is null || engine.Actions is not { Count: > 0 } kinds
                    ? null
                    : new EngineActions { Kinds = kinds, Modifiers = engine.TapModifiers },
            PerformAt = engine.PerformAt is { } performAt
                ? (point, action, call) => performAt(point, action, Operation(call))
                : null,
            PointerActions =
                engine.PerformAt is null || engine.PointerActions is not { Count: > 0 } pointer
                    ? null
                    : new EnginePointerActions { Kinds = pointer },
            ReadStyle = engine.ReadStyle is { } readStyle
                ? (node, properties, call) => readStyle(node, properties, Operation(call))
                : null,
            MeasureViewportIntersection = engine.ViewportIntersection is { } intersect
                ? (node, call) => intersect(node, Operation(call))
                : null,
            Navigate = navigate is null ? null : (options, call) => navigate(options.Url, Operation(call)),
            Back = session?.Back is { } back ? call => back(Operation(call)) : null,
            Resize = session?.Resize is { } resize ? (size, call) => resize(size, Operation(call)) : null,
            Restart = session?.Restart is { } restart ? call => restart(Operation(call)) : null,
            Reset = session?.Reset is { } reset ? call => reset(Operation(call)) : null,
            Flush = engine.SettleAttempt is { } settle ? call => settle(Cleanup(call, attemptId)) : null,
            Keyboard = engine.Keyboard is { } keyboard ? Keyboard(keyboard, Operation) : null,
            Screens = engine.Screens is { } screens ? Screens(screens, Operation) : null,
            Storage = engine.State is { } state ? Storage(state, Operation) : null,
            Artifacts = engine.Artifacts is { } artifacts ? Artifacts(artifacts, Operation) : null,
            Dispose = options =>
                engine.EndAttempt is { } end
                    ? end(
                        new EngineCleanupContext(options.Signal, options.Timeout ?? Internal.Time.Unbounded)
                        {
                            AttemptId = attemptId,
                        }
                    )
                    : Task.CompletedTask,
        };
        Sources.AddOrUpdate(handle, engine);
        return handle;
    }

    // The handle each session handle was built over, so the worker can tell that closing a session already ended the engine's attempt.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<
        EngineSessionHandle,
        EngineHandle
    > Sources = new();

    /// <summary>The <see cref="EngineHandle"/> <paramref name="handle"/> was built over by <see cref="ToSessionHandle"/>, or null.</summary>
    internal static EngineHandle? SourceOf(EngineSessionHandle handle) =>
        Sources.TryGetValue(handle, out var source) ? source : null;

    /// <summary>The context of a call the engine's hooks read: upstream's <c>EngineCall</c> as the port's engines took it before the contract (<c>OperationContext</c>).</summary>
    internal static OperationContext Operation(EngineCall call, string? runId = null, string? attemptId = null) =>
        new(call.Origin)
        {
            RunId = runId ?? "",
            AttemptId = attemptId ?? "",
            Signal = call.Signal,
            TimeoutSignal = call.TimeoutSignal,
            // A call built from an operation with no budget carries the unbounded one; the engine's hook sees no budget, as it did before the contract.
            Timeout = call.Timeout >= Internal.Time.Unbounded ? null : call.Timeout,
            Screen = call.ScreenId,
        };

    private static EngineCleanupContext Cleanup(EngineCall call, string? attemptId) =>
        new(call.Signal, call.Timeout) { AttemptId = attemptId };

    private static EngineKeyboard Keyboard(EngineKeyboardSpec keyboard, Func<EngineCall, OperationContext> Operation) =>
        new()
        {
            Type = keyboard.Type is { } type
                ? (options, call) => type(options.Text, options.Replace, Operation(call))
                : null,
            // Contract v2 splits the key from its held modifiers; the port's engines read one key in the contract's grammar.
            Press = keyboard.Press is { } press
                ? (options, call) =>
                    press(
                        options.Modifiers is { Count: > 0 } modifiers
                            ? string.Join('+', modifiers.Select(modifier => modifier.ToString()).Append(options.Key))
                            : options.Key,
                        Operation(call)
                    )
                : null,
            Dismiss = keyboard.Dismiss is { } dismiss ? call => dismiss(Operation(call)) : null,
        };

    private static EngineScreens Screens(EngineScreensSpec screens, Func<EngineCall, OperationContext> Operation) =>
        new()
        {
            List = screens.List is { } list ? call => list(Operation(call)) : null,
            Focus = screens.Activate is { } activate ? (target, call) => activate(target.Id, Operation(call)) : null,
            Close = screens.Close is { } close ? (target, call) => close(target.Id, Operation(call)) : null,
            Open = screens.Open is { } open ? call => open(Operation(call)) : null,
        };

    private static EngineStorage Storage(EngineStateSpec state, Func<EngineCall, OperationContext> Operation) =>
        new()
        {
            Get = state.Capture is { } capture ? call => capture(Operation(call)) : null,
            Set = state.Restore is { } restore ? (data, call) => restore(data, Operation(call)) : null,
        };

    private static EngineArtifacts Artifacts(
        EngineArtifactsSpec artifacts,
        Func<EngineCall, OperationContext> Operation
    ) =>
        new()
        {
            Screenshot = artifacts.Screenshot is { } screenshot
                ? (options, call) => screenshot(options, Operation(call))
                : null,
            StartVideo = artifacts.StartVideo is { } start ? call => start(Operation(call)) : null,
            StopVideo = artifacts.StopVideo is { } stop ? call => stop(Operation(call)) : null,
        };
}
