// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.MobileExperimental;

/// <summary>Upstream's <c>surface-checked.ts</c>.</summary>
internal static class SurfaceChecked
{
    /// <summary>Upstream's <c>CHECKED_POLL_MS</c>.</summary>
    private const double CheckedPollMs = 100;

    /// <summary>Upstream's <c>CHECKED_MARGIN_MS</c>.</summary>
    private const double CheckedMarginMs = 50;

    /// <summary>Waits for a check or uncheck tap to show its new state. Upstream's <c>confirmChecked</c>.</summary>
    public static async Task ConfirmChecked(
        ReadScreen readScreen,
        NodeBinding entry,
        bool wanted,
        Screen? pressed,
        EngineCall operation,
        InputBudget budget,
        TimeProvider? time = null
    )
    {
        ArgumentNullException.ThrowIfNull(readScreen);
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(budget);
        var verb = wanted ? "check" : "uncheck";
        var before = pressed?.Index ?? [];
        if (!Screens.StandsAlone(entry, before))
        {
            return;
        }

        var seenUnchanged = false;
        while (true)
        {
            ProjectedNode? found = null;
            var truncated = false;
            Exception? unreadable = null;
            try
            {
                var screen = await readScreen(operation, budget).ConfigureAwait(false);
                truncated = !screen.Read.Complete;
                found = Screens.FindTapped(entry, screen.Index, before);
            }
            catch (Exception cause)
            {
                if (
                    operation.Signal.IsCancellationRequested
                    || cause is EngineException { Code: EngineErrorCodes.Cancelled }
                )
                {
                    throw;
                }

                if (!Errors.IsUnreadableScreen(cause))
                {
                    if (!seenUnchanged)
                    {
                        throw Unconfirmed(cause);
                    }

                    if (
                        cause is EngineException
                        {
                            Code: EngineErrorCodes.ActionMayHaveCommitted or EngineErrorCodes.OperationTimeout
                        }
                    )
                    {
                        throw Unchanged(" before the device answered the last read", cause);
                    }

                    throw;
                }

                unreadable = cause;
                truncated = true;
            }

            var remainingMs = budget.RemainingMs;
            if (found is null && !truncated)
            {
                return;
            }

            var pressedChecked = found?.Node.States?.Checked;
            if (pressedChecked == wanted)
            {
                return;
            }

            if (pressedChecked is not null)
            {
                seenUnchanged = true;
            }

            if (remainingMs <= CheckedMarginMs)
            {
                throw seenUnchanged ? Unchanged("", unreadable) : Unconfirmed(unreadable);
            }

            await Support
                .Sleep(Math.Min(CheckedPollMs, remainingMs - CheckedMarginMs), operation.Signal, time)
                .ConfigureAwait(false);
            if (operation.Signal.IsCancellationRequested)
            {
                throw Errors.Cancelled($"{verb} cancelled");
            }
        }

        EngineException Unchanged(string detail = "", Exception? cause = null)
        {
            var error = Support.NotActionable(
                $"{verb} tapped node {entry.Id} but its checked state did not change{detail}"
            );
            return cause is null ? error : new EngineException(error.Code, error.Message, retryable: false, cause);
        }

        EngineException Unconfirmed(Exception? cause = null) =>
            new(
                EngineErrorCodes.ActionMayHaveCommitted,
                $"{verb} tapped node {entry.Id} but no read after the tap showed its checked state; the tap may have changed it",
                retryable: false,
                cause
            );
    }
}
