// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;

namespace E2E.Electron;

/// <summary>
/// What the Electron handle adds over the test's context: the app's members on <c>app</c> (<see cref="ElectronApp"/>), dialogs and downloads on
/// <c>context</c> (<see cref="ElectronContextMembers"/>), its versions in <c>context.metadata</c> (<see cref="ElectronMetadata"/>), and each
/// screen's own members and keyboard. Port of upstream's <c>electronExtension</c> (<c>electron.ts</c>).
/// </summary>
internal static class ElectronExtension
{
    /// <summary>Builds the extension of one handle over <paramref name="step"/>. Upstream's <c>electronExtension</c>.</summary>
    public static EngineExtension Create(
        ElectronSurface surface,
        EngineStepFactory step,
        Screen focused,
        string attemptId
    )
    {
        ArgumentNullException.ThrowIfNull(surface);
        ArgumentNullException.ThrowIfNull(focused);
        ArgumentNullException.ThrowIfNull(step);
        return new EngineExtension
        {
            Context = new ElectronContextMembers(
                WaitingForDownload(surface, step, focused, attemptId),
                HandlingDialogs(surface, step, attemptId)
            ),
            Metadata = new ElectronMetadata(surface.Info),
            App = new ElectronApp(
                surface.DataDirectory,
                new ElectronMenu(
                    ListingItems(surface, step, attemptId),
                    ClickingMenu(surface, step, focused, attemptId)
                ),
                Evaluating(surface, step, attemptId)
            ),
            Screen = (screen, _, screenStep) => ElectronScreenMembers.Create(surface, screen, screenStep),
            Keyboard = (core, _, screenStep) => ElectronKeyboard.Create(core, surface, screenStep),
        };
    }

    /// <summary>
    /// Runs the body of one member's step under the operation its call makes. The phase and the caller end it; the step's own timeout does not, so it
    /// fails the step as a timeout rather than the call as a cancel.
    /// </summary>
    internal static async Task<T> RunAsync<T>(
        EngineCall call,
        CancellationToken cancellationToken,
        Func<OperationContext, Task<T>> body,
        string? attemptId = null
    )
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        using var signal = call.Signal.Register(() =>
        {
            if (!call.TimeoutSignal.IsCancellationRequested)
            {
                linked.Cancel();
            }
        });
        var operation = EngineHandleBridge.Operation(call, null, attemptId) with { Signal = linked.Token };
        return await body(operation).ConfigureAwait(false);
    }

    /// <summary>
    /// The operation of a member that waits: its own timeout (zero is none), else the action timeout. The step declares no budget, so the surface's
    /// own deadline ends the wait and says why, where the step's timer would only say that it ran out.
    /// </summary>
    private static OperationContext Waiting(OperationContext operation, TimeSpan? timeout, Screen focused, string api)
    {
        Time.CheckStepTimeout(timeout, api);
        var budget = timeout == TimeSpan.Zero ? Time.Unbounded : timeout ?? focused.ActionTimeout;
        return operation with { Timeout = budget };
    }

    private static Func<string, object?, CancellationToken, Task<object?>> Evaluating(
        ElectronSurface surface,
        EngineStepFactory step,
        string attemptId
    )
    {
        var run = step.Step<string, (object? Arg, CancellationToken Token), object?>(
            new EngineStepOptions { Name = "app.evaluate" },
            (call, function, bound) =>
                RunAsync(
                    call,
                    bound.Token,
                    operation =>
                    {
                        // A secret handle would reach the main process as its name and purpose, never its value: refused, as every JSON sink refuses one.
                        if (FixtureArguments.HoldsSecret(bound.Arg))
                        {
                            throw new ConfigurationException(
                                "POLICY_DENIED",
                                "app.evaluate cannot take a secret as its argument: resolve the value in the test and pass a string, or keep it out of the main process"
                            );
                        }

                        return surface.EvaluateAsync(function, bound.Arg, operation);
                    },
                    attemptId
                )
        );
        return (function, arg, cancellationToken) => run(function, (arg, cancellationToken));
    }

    private static Func<CancellationToken, Task<IReadOnlyList<ElectronMenuItem>>> ListingItems(
        ElectronSurface surface,
        EngineStepFactory step,
        string attemptId
    )
    {
        var run = step.Step<CancellationToken, IReadOnlyList<ElectronMenuItem>>(
            new EngineStepOptions { Name = "app.menu.items" },
            (call, token) => RunAsync(call, token, surface.MenuItemsAsync, attemptId)
        );
        return cancellationToken => run(cancellationToken);
    }

    private static Func<IReadOnlyList<TextMatch>, TimeSpan?, CancellationToken, Task> ClickingMenu(
        ElectronSurface surface,
        EngineStepFactory step,
        Screen focused,
        string attemptId
    )
    {
        var run = step.Step<IReadOnlyList<TextMatch>, (TimeSpan? Timeout, CancellationToken Token), bool>(
            new EngineStepOptions
            {
                Name = "app.menu.click",
                Label = args =>
                    args[0] is IReadOnlyList<TextMatch> path
                        ? string.Join(" > ", path.Select(level => level is null ? "" : Menu.PatternText(level)))
                        : "",
                Timeout = _ => EngineStepBudget.None,
            },
            (call, path, bound) =>
                RunAsync(
                    call,
                    bound.Token,
                    async operation =>
                    {
                        operation = Waiting(operation, bound.Timeout, focused, "app.menu.click");
                        if (path is null || path.Count == 0 || path.Any(level => level is null))
                        {
                            throw new TestException(
                                "INVALID_ARGUMENT",
                                "app.menu.click() takes the item's path from the menu bar down, a string or a RegExp per level: ['File', 'Save']"
                            );
                        }

                        await surface.ClickMenuAsync(path, operation).ConfigureAwait(false);
                        return true;
                    },
                    attemptId
                )
        );
        return (path, timeout, cancellationToken) => run(path, (timeout, cancellationToken));
    }

    private static Func<Func<Task>, TimeSpan?, CancellationToken, Task<ElectronDownload>> WaitingForDownload(
        ElectronSurface surface,
        EngineStepFactory step,
        Screen focused,
        string attemptId
    )
    {
        var run = step.Step<Func<Task>, (TimeSpan? Timeout, CancellationToken Token), ElectronDownload>(
            new EngineStepOptions { Name = "context.waitForDownload", Timeout = _ => EngineStepBudget.None },
            (call, trigger, bound) =>
                RunAsync(
                    call,
                    bound.Token,
                    async operation =>
                    {
                        operation = Waiting(operation, bound.Timeout, focused, "context.waitForDownload");
                        if (trigger is null)
                        {
                            throw new TestException(
                                "INVALID_ARGUMENT",
                                "context.waitForDownload() takes the function that starts the download"
                            );
                        }

                        var file = await surface.WaitForDownloadAsync(trigger, operation).ConfigureAwait(false);
                        return new ElectronDownload(file.Path, file.Path, file.SuggestedFilename);
                    },
                    attemptId
                )
        );
        return (trigger, timeout, cancellationToken) => run(trigger, (timeout, cancellationToken));
    }

    private static Func<DialogHandler, CancellationToken, Task<Func<Task>>> HandlingDialogs(
        ElectronSurface surface,
        EngineStepFactory step,
        string attemptId
    )
    {
        var run = step.Step<DialogHandler, CancellationToken, Func<Task>>(
            new EngineStepOptions { Name = "context.onDialog" },
            (call, handler, token) =>
                RunAsync(
                    call,
                    token,
                    _ =>
                    {
                        if (handler is null)
                        {
                            throw new TestException(
                                "INVALID_ARGUMENT",
                                "context.onDialog() takes 'accept', 'dismiss', or a function that answers the dialog"
                            );
                        }

                        var off = surface.OnDialog(handler);
                        return Task.FromResult<Func<Task>>(() =>
                        {
                            off();
                            return Task.CompletedTask;
                        });
                    },
                    attemptId
                )
        );
        return (handler, cancellationToken) => run(handler, cancellationToken);
    }
}
