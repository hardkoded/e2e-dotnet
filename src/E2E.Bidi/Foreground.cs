// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;
using WebDriverBiDi.BrowsingContext;
using WebDriverBiDi.Script;

namespace E2E.Bidi;

/// <summary>
/// Which tab is in front of the browser's window while input goes to one. The engine names a tab by its browsing context, and Chromium sends
/// input to that tab wherever it is (measured on the headless shell and on a headed Chrome). Firefox sends a pointer action to the tab in
/// front, whichever context the command names: a tap on a tab behind another one lands in the other one. So on Firefox a tab that is hidden
/// comes to the front before its gesture, and the shown tab takes the front back when the gesture ends: a document left hidden paints no frame
/// and runs no animation frame, so a wait for it to settle, and every call that names no screen, would read a page that stands still. Port of
/// upstream's <c>packages/bidi/src/foreground.ts</c>.
/// </summary>
/// <param name="frontTakesInput">The browser sends a pointer action to the tab in front, as Firefox does.</param>
/// <param name="alwaysResetPointer">
/// Physical mouse moves can move the pointer outside the engine (headed Firefox), so every new foreground tab resets it.
/// </param>
internal sealed class Foreground(bool frontTakesInput = false, bool alwaysResetPointer = false)
{
    /// <summary>The sandbox the visibility read runs in, where the page cannot have replaced <c>document.visibilityState</c>. Upstream's <c>SANDBOX</c>.</summary>
    private const string Sandbox = "e2e-foreground";

    private readonly Lock _gate = new();
    private Task _turn = Task.CompletedTask;

    /// <summary>.NET-only test seam: told with the forward task a hold starts, which a timeout abandons: upstream's tests reach it through the surface's promises, and a ported test awaits it to know the released path has run.</summary>
    internal Action<Task>? ForwardStartedForTest { get; set; }

    /// <summary>Whether Firefox's shared window pointer is known to sit at <c>(0, 0)</c>.</summary>
    private volatile bool _pointerAtOrigin;

    /// <summary>Whether a newly opened foreground tab must reset the window pointer to <c>(0, 0)</c>. Upstream's <c>needsPointerReset</c>.</summary>
    public bool NeedsPointerReset() => frontTakesInput && (alwaysResetPointer || !_pointerAtOrigin);

    /// <summary>Records whether a pointer move left the window pointer at <c>(0, 0)</c>. Upstream's <c>notePointer</c>.</summary>
    public void NotePointer(bool atOrigin) => _pointerAtOrigin = atOrigin;

    /// <summary>Marks the window pointer position unknown after launching or relaunching the browser. Upstream's <c>resetPointer</c>.</summary>
    public void ResetPointer() => _pointerAtOrigin = false;

    /// <summary>
    /// Runs <paramref name="work"/> once everything that took a turn before it has ended, however it ended. A gesture that moves the front and
    /// a call that shows another tab each take one, so neither moves the front under the other. Upstream's <c>inTurn</c>.
    /// </summary>
    public Task<T> InTurnAsync<T>(Func<Task<T>> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        lock (_gate)
        {
            var run = _turn
                .ContinueWith(_ => work(), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default)
                .Unwrap();
            _turn = run.ContinueWith(
                static _ => { },
                CancellationToken.None,
                TaskContinuationOptions.None,
                TaskScheduler.Default
            );
            return run;
        }
    }

    /// <summary>
    /// Runs <paramref name="work"/>, which may move the front, in turn where the front takes the input (Firefox), so it moves nothing under
    /// a gesture; else at once. Upstream's <c>inInputTurn</c>.
    /// </summary>
    public Task<T> InInputTurnAsync<T>(Func<Task<T>> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        return frontTakesInput ? InTurnAsync(work) : work();
    }

    /// <summary>
    /// Runs a gesture on <paramref name="tab"/>. Where the front takes the input (Firefox) the gesture takes its turn after every earlier one,
    /// and <paramref name="shared"/> decides there, once the tabs opening before it have opened: with more than one tab open across the
    /// worker's handles, whose user contexts share the window, its tab comes to the front first. A tab the gesture took the front for gives it
    /// back to the tab <paramref name="shown"/> answers. The gesture's result is its caller's as the gesture ends: giving the front back is the
    /// turn's, not the step's, and the next turn starts once the browser answered it. A browser still moving one tab forward sends the next
    /// gesture's input there. Elsewhere (Chromium) the gesture runs at once. Upstream's <c>hold</c>.
    /// </summary>
    public Task<T> HoldAsync<T>(Tab tab, Func<bool> shared, Budget budget, Func<Tab?> shown, Func<Task<T>> gesture)
    {
        ArgumentNullException.ThrowIfNull(tab);
        ArgumentNullException.ThrowIfNull(shared);
        ArgumentNullException.ThrowIfNull(budget);
        ArgumentNullException.ThrowIfNull(shown);
        ArgumentNullException.ThrowIfNull(gesture);
        if (!frontTakesInput)
        {
            return gesture();
        }

        Task? fronting = null;
        var run = InTurnAsync(async () =>
        {
            // A gesture whose step ended while it waited its turn takes the front from no one.
            budget.Check();
            if (!shared())
            {
                return await gesture().ConfigureAwait(false);
            }

            // A timer can fire a millisecond before the clock reaches the deadline: once the step's or this wait's fired, the step has ended.
            var late = false;
            bool Sendable() => !late && budget.Live();
            async Task<bool> ForwardAsync()
            {
                if (!await HiddenAsync(tab).ConfigureAwait(false) || !Sendable())
                {
                    return false;
                }

                fronting = ToFrontAsync(tab, Sendable);
                await fronting.ConfigureAwait(false);
                return true;
            }

            var left = budget.Deadline.Remaining(budget.Clock.GetUtcNow());
            var forward = ForwardAsync();
            ForwardStartedForTest?.Invoke(forward);
            await Time.WithTimeout(
                    forward,
                    left < TimeSpan.FromMilliseconds(1) ? TimeSpan.FromMilliseconds(1) : left,
                    () =>
                    {
                        late = true;
                        return new EngineException(
                            EngineErrorCodes.OperationTimeout,
                            $"{budget.Label} timed out before its tab came to the front",
                            false
                        );
                    }
                )
                .ConfigureAwait(false);
            budget.Check();
            return await gesture().ConfigureAwait(false);
        });
        lock (_gate)
        {
            _turn = _turn
                .ContinueWith(
                    async _ =>
                    {
                        if (fronting is null)
                        {
                            return;
                        }

                        // A step that ended before its tab came forward left the browser moving it: the front goes back once that is answered.
                        await QuietlyAsync(fronting).ConfigureAwait(false);
                        var back = shown();

                        // The gesture's outcome stands whether or not the browser gives the front back: the next gesture on that tab asks again.
                        if (back is not null && back != tab && !back.Closed)
                        {
                            await QuietlyAsync(ToFrontAsync(back, () => !back.Closed)).ConfigureAwait(false);
                        }
                    },
                    CancellationToken.None,
                    TaskContinuationOptions.None,
                    TaskScheduler.Default
                )
                .Unwrap();
        }

        return run;
    }

    /// <summary>
    /// Puts a tab in front, with its pointer where <see cref="Mouse"/> says it is: the window's pointer was last moved in another tab. The
    /// pointer is placed while <paramref name="sendable"/> only: once the caller stopped waiting, another tab may be in front, and Firefox
    /// would move the pointer there. Upstream's <c>toFront</c>.
    /// </summary>
    private static async Task ToFrontAsync(Tab tab, Func<bool> sendable)
    {
        await tab
            .Driver.BrowsingContext.ActivateAsync(new ActivateCommandParameters(tab.Context))
            .ConfigureAwait(false);
        if (!sendable())
        {
            return;
        }

        var at = tab.Mouse.Position;
        await tab.Mouse.MoveAsync(at.X, at.Y).ConfigureAwait(false);
    }

    /// <summary>
    /// Whether a tab's document is hidden. One that cannot say (a navigation is replacing it) counts as hidden: bringing a tab forward twice
    /// changes nothing. Upstream's <c>hidden</c>.
    /// </summary>
    private static async Task<bool> HiddenAsync(Tab tab)
    {
        try
        {
            var answer = await tab
                .Driver.Script.EvaluateAsync(
                    new EvaluateCommandParameters(
                        "document.visibilityState",
                        new ContextTarget(tab.Context) { Sandbox = Sandbox },
                        false
                    )
                    {
                        ResultOwnership = ResultOwnership.None,
                    }
                )
                .ConfigureAwait(false);
            return answer is not EvaluateResultSuccess { Result: StringRemoteValue { Value: "visible" } };
        }
#pragma warning disable CA1031 // Upstream's catch takes any failure: a document that cannot say counts as hidden.
        catch (Exception)
#pragma warning restore CA1031
        {
            return true;
        }
    }

    /// <summary>Waits for a task and drops its failure: upstream's <c>.catch(() =&gt; undefined)</c> on the front moves, whose outcome the gesture does not depend on.</summary>
    private static async Task QuietlyAsync(Task work)
    {
        try
        {
            await work.ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Upstream's catch takes any failure.
        catch (Exception)
#pragma warning restore CA1031
        {
            // Nothing awaits this move's outcome.
        }
    }
}
