// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Mobile;

/// <summary>
/// One open handle on a mobile target: an app on one device, as the worker's <c>Open</c> returns it. Upstream's <c>mobile/src/handle.ts</c>.
/// .NET-only holder name: C# has no free functions.
/// </summary>
internal static class MobileHandle
{
    /// <summary>
    /// The handle of attempt <paramref name="attemptId"/> on <paramref name="scope"/>: once that attempt ends, or a later one took the device,
    /// every call fails with <c>INVALID_STATE</c> (upstream's <c>RevocableHandle</c>). Upstream's <c>sessionHandle</c>.
    /// </summary>
    internal static EngineSessionHandle SessionHandle(MobileWorkerScope scope, string runId, string attemptId)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(attemptId);
        MobileSurface Surface() => scope.RequireFor(attemptId);

        // The surface of an action: the inputs that name no budget of their own run under the call's (upstream's `operation.timeoutMs`).
        MobileSurface Acting(EngineCall call)
        {
            var surface = Surface();
            surface.ActionTimeout = call.Timeout;
            return surface;
        }

        OperationContext Operation(EngineCall call) => EngineHandleBridge.Operation(call, runId, attemptId);
        var storage = new EngineStorage
        {
            Get = call => Surface().CaptureStateAsync(Operation(call)),
            Set = (saved, call) => Surface().RestoreStateAsync(saved, Operation(call)),
        };
        return new EngineSessionHandle
        {
            Observe = async (options, call) =>
                EngineHandleAdapter.ToSnapshot(
                    await Surface().ObserveAsync(options, call.Timeout, call.Signal).ConfigureAwait(false),
                    node => node.Ref.Id
                ),
            Locate = (expression, call) => Surface().LocateAsync(expression, call.Timeout, call.Signal),
            MeasureViewportIntersection = (reference, call) =>
                Surface().ViewportIntersectionAsync(Surface().Resolve(reference).Node, Operation(call), call.Signal),
            Perform = (reference, action, call) => Perform(Acting(call), reference, action, Operation(call)),
            Actions = new EngineActions { Kinds = [.. DeviceActions.NodeActionKinds] },
            PerformAt = (point, action, call) =>
                Acting(call).PerformAtAsync(point, action, Operation(call), call.Signal),
            PointerActions = new EnginePointerActions { Kinds = [.. DeviceActions.PointerActionKinds] },
            Navigate = (navigate, call) =>
                Acting(call)
                    .NavigateAsync(
                        navigate.Url,
                        MobileLaunchOptionChecks.NavigateOptions(navigate.Options),
                        Operation(call),
                        call.Signal
                    ),
            // A pinned-app engine opens no URL: its restart launches the app, and its navigate opens links.
            OpenApp = (options, call) => Acting(call).OpenRequestedAppAsync(options, Operation(call), call.Signal),
            LaunchesPinnedApp = true,
            OpensLinks = true,
            Back = call => Acting(call).BackAsync(Operation(call), call.Signal),
            Restart = call => Acting(call).RestartAsync(Operation(call), call.Signal),
            Reset = call => Acting(call).ClearStateAsync(call.Signal),
            CloseApp = call => Acting(call).CloseAppAsync(call.Signal),
            Keyboard = new EngineKeyboard
            {
                Type = (options, call) => Acting(call).TypeTextAsync(options.Text, options.Replace, call.Signal),
                Press = (options, call) =>
                    Acting(call)
                        .PressAsync(
                            options.Modifiers is { Count: > 0 } modifiers
                                ? string.Join(
                                    '+',
                                    modifiers.Select(modifier => modifier.ToString()).Append(options.Key)
                                )
                                : options.Key,
                            call.Signal
                        ),
                Dismiss = call =>
                {
                    var surface = Acting(call);
                    return surface.DismissKeyboardAsync(
                        call.Signal,
                        surface.InputBudget("keyboard dismiss", call.Signal, call.TimeoutSignal)
                    );
                },
            },
            Artifacts = new EngineArtifacts
            {
                Screenshot = (options, call) =>
                    options is null
                        ? Surface().ScreenshotArtifactAsync(call.Timeout, call.Signal)
                        : Task.FromException<Blob>(
                            new EngineException(
                                "UNSUPPORTED_CAPABILITY",
                                "full-page screenshots are not supported by this engine."
                            )
                        ),
                StartVideo = call => Surface().StartVideoAsync(call.Signal),
                StopVideo = call => Surface().StopVideoAsync(call.Signal),
            },
            // A handle declares storage when its worker's device keeps some (upstream's `supportsStorage`).
            Storage = scope.Current?.SupportsStorage == true ? storage : null,
            // The device's members on `context` and as the deprecated `device` alias, the metadata, the app's builds, the screen's viewport
            // and selector, and the keyboard's isShown, as upstream's handle extend adds them.
            Extend = (step, screen) =>
            {
                var surface = Surface();
                return MobileExtension.Create(step, screen, surface, surface.Held);
            },
            Dispose = options =>
                scope.EndAttemptAsync(
                    new EngineCleanupContext(options.Signal, options.Timeout ?? E2E.Internal.Time.Unbounded)
                    {
                        AttemptId = attemptId,
                    }
                ),
        };
    }

    /// <summary>
    /// Performs one action on the surface: the screen root takes a swipe or a scrollTo of the whole viewport, every
    /// other ref is the surface's own, resolved against its newest observation or its located nodes. Upstream's
    /// <c>perform</c> on <c>AgentDeviceSurface</c> (<c>surface.ts</c>), root branch included.
    /// </summary>
    private static Task Perform(
        MobileSurface surface,
        NodeRef reference,
        LocatorAction action,
        OperationContext operation
    )
    {
        ArgumentNullException.ThrowIfNull(surface);
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(action);
        if (reference.Id == SnapshotProjection.RootId)
        {
            return action switch
            {
                LocatorAction.ScrollTo scrollTo => surface.ScrollToAsync(scrollTo.Edge, operation, operation.Signal),
                LocatorAction.Swipe swipe => surface.SwipeAsync(swipe, operation, operation.Signal),
                _ => throw new EngineException("NODE_STALE", "the screen root takes only a swipe or a scrollTo."),
            };
        }

        return surface.PerformAsync(surface.Resolve(reference).Node, action, operation, operation.Signal);
    }
}
