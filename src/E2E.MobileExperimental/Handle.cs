// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.CompilerServices;
using E2E.Engine;

namespace E2E.MobileExperimental;

/// <summary>
/// The revocable handle a mobile worker hands one attempt, with the options its dispose carries. Upstream's
/// <c>RevocableHandle&lt;NativeMobileSurface&gt;</c>; the wrapper keeps the dispose options for the close callback.
/// </summary>
internal sealed class HeldSurface
{
    private readonly RevocableHandle<NativeMobileSurface> _held;
    private EngineDisposeOptions? _closing;

    public HeldSurface(NativeMobileSurface surface, Func<EngineDisposeOptions, Task> close, string? attemptId = null)
    {
        ArgumentNullException.ThrowIfNull(surface);
        ArgumentNullException.ThrowIfNull(close);
        _held = new RevocableHandle<NativeMobileSurface>(
            surface,
            () => close(_closing ?? new EngineDisposeOptions()),
            "mobile handle",
            attemptId
        );
    }

    public NativeMobileSurface Value => _held.Value;

    public NativeMobileSurface? Current => _held.Current;

    public Task DisposeAsync(EngineDisposeOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _closing ??= options;
        return _held.DisposeAsync();
    }
}

/// <summary>Upstream's <c>handle.ts</c>: one open handle on a mobile target, an app on one device, as the worker opens it.</summary>
internal static class Handle
{
    private static readonly ConditionalWeakTable<EngineSessionHandle, HeldSurface> Surfaces = new();

    /// <summary>The surface an open handle drives, or null once it is disposed. Upstream's <c>surfaceOf</c>.</summary>
    public static NativeMobileSurface? SurfaceOf(EngineSessionHandle handle)
    {
        ArgumentNullException.ThrowIfNull(handle);
        return Surfaces.TryGetValue(handle, out var held) ? held.Current : null;
    }

    private static async Task<T> Operate<T>(
        HeldSurface held,
        string label,
        EngineCall call,
        Func<NativeMobileSurface, InputBudget, Task<T>> run,
        bool mutates = false
    )
    {
        ArgumentNullException.ThrowIfNull(held);
        ArgumentNullException.ThrowIfNull(call);
        ArgumentNullException.ThrowIfNull(run);
        var surface = held.Value;
        var budget = surface.InputBudget(label, call);
        try
        {
            return await run(surface, budget).ConfigureAwait(false);
        }
        catch (Exception cause)
        {
            throw budget.Settle(cause, mutates);
        }
    }

    private static Task<T> Operate<T>(
        HeldSurface held,
        string label,
        EngineCall call,
        Func<NativeMobileSurface, Task<T>> run,
        bool mutates = false
    ) => Operate(held, label, call, (surface, _) => run(surface), mutates);

    private static Task OperateVoid(
        HeldSurface held,
        string label,
        EngineCall call,
        Func<NativeMobileSurface, InputBudget, Task> run,
        bool mutates = false
    ) =>
        Operate<bool>(
            held,
            label,
            call,
            async (surface, budget) =>
            {
                await run(surface, budget).ConfigureAwait(false);
                return true;
            },
            mutates
        );

    private static Task OperateVoid(
        HeldSurface held,
        string label,
        EngineCall call,
        Func<NativeMobileSurface, Task> run,
        bool mutates = false
    ) => OperateVoid(held, label, call, (surface, _) => run(surface), mutates);

    /// <summary>Upstream's <c>sessionHandle</c>: the handle over <paramref name="held"/>.</summary>
    public static EngineSessionHandle SessionHandle(HeldSurface held)
    {
        ArgumentNullException.ThrowIfNull(held);
        var handle = new EngineSessionHandle
        {
            Observe = (options, call) =>
                Operate(held, "observe", call, (surface, budget) => surface.Observe(call, options, budget)),
            Locate = (expression, call) =>
                Operate(held, "locate", call, (surface, budget) => surface.Locate(expression, call, budget)),
            MeasureViewportIntersection = (reference, call) =>
                Operate(held, "viewport intersection", call, surface => surface.ViewportIntersection(reference)),
            Perform = (reference, action, call) =>
                OperateVoid(held, EngineActionKinds.Of(action), call, (surface, budget) =>
                    surface.Perform(reference, action, call, budget)
                ),
            Actions = new EngineActions { Kinds = Actions.DeviceActions },
            PerformAt = (point, action, call) =>
                OperateVoid(held, EngineActionKinds.Of(action), call, (surface, budget) =>
                    surface.PerformAt(point, action, call, budget)
                ),
            PointerActions = new EnginePointerActions { Kinds = Actions.DevicePointerActions },
            Info = _ => Task.FromResult(held.Value.Info()),
            Navigate = async (navigate, call) =>
            {
                ArgumentNullException.ThrowIfNull(navigate);
                var app = LaunchOptions.NavigateOptions(navigate.Options);
                if (call.Origin == OperationOrigin.Agent)
                {
                    await OperateVoid(held, "open link", call, (surface, budget) =>
                            surface.Navigate(Links.NavigationLink(navigate.Url, surface.LinkBase), app, call, budget)
                        )
                        .ConfigureAwait(false);
                    return;
                }

                await OperateVoid(held, "screen.navigate", call, (surface, budget) =>
                        surface.Navigate(Links.ScreenLink(navigate.Url, surface.LinkBase), app, call, budget)
                    )
                    .ConfigureAwait(false);
            },
            Back = call => OperateVoid(held, "back", call, (surface, budget) => surface.Back(call, budget)),
            OpenApp = (options, call) =>
                OperateVoid(
                    held,
                    "app.open",
                    call,
                    surface => surface.OpenRequestedApp(LaunchOptions.OpenOptions(options), call),
                    mutates: true
                ),
            Reset = call => OperateVoid(held, "reset", call, surface => surface.Reset(call), mutates: true),
            CloseApp = call => OperateVoid(held, "close", call, surface => surface.CloseApp(call), mutates: true),
            Keyboard = new EngineKeyboard
            {
                Type = (options, call) =>
                    OperateVoid(held, "type", call, (surface, budget) =>
                        surface.TypeText(options.Text, options.Replace, call, budget)
                    ),
                Press = (press, call) =>
                    OperateVoid(held, "press", call, (surface, budget) =>
                        surface.PressFocusedKey(
                            press.Modifiers is { Count: > 0 } modifiers
                                ? string.Join('+', modifiers.Select(modifier => modifier.ToString()).Append(press.Key))
                                : press.Key,
                            call,
                            budget
                        )
                    ),
                Dismiss = call =>
                    OperateVoid(held, "keyboard dismiss", call, (surface, budget) =>
                        surface.DismissKeyboard(call, budget)
                    ),
            },
            Artifacts = new EngineArtifacts
            {
                Screenshot = (options, call) =>
                    Operate(held, "screenshot", call, (surface, budget) =>
                        surface.Screenshot(options ?? new EngineScreenshotOptions(), call, budget)
                    ),
                StartVideo = call => OperateVoid(held, "start video", call, surface => surface.StartVideo(call)),
                StopVideo = call => Operate(held, "stop video", call, surface => surface.StopVideo(call)),
            },
            Storage =
                held.Current?.SupportsStorage == true
                    ? new EngineStorage
                    {
                        Get = call => Operate(held, "storage read", call, surface => surface.CaptureState(call)),
                        Set = (storage, call) =>
                            OperateVoid(
                                held,
                                "storage write",
                                call,
                                surface => surface.RestoreState(storage, call),
                                mutates: true
                            ),
                    }
                    : null,
            Extend = (step, screen) =>
            {
                _ = screen;
                NativeMobileSurface Live() => held.Value;
                NativeMobileSurface? Current() => held.Current;
                return new EngineExtension
                {
                    Context = Device.ContextMembers(held, step),
                    Metadata = Device.DeviceMetadata(held),
                    App = MobileApp.Create(step, Live, Current),
                    Screen = (own, _, screenStep) => MobileScreenMembers.Create(own, screenStep, Live),
                    Keyboard = (core, _, screenStep) => MobileKeyboard.Create(core, screenStep, Live),
                };
            },
            Dispose = held.DisposeAsync,
        };
        Surfaces.AddOrUpdate(handle, held);
        return handle;
    }
}
