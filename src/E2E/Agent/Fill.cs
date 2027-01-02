// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Engine;

namespace E2E;

/// <summary>Upstream's <c>agent/fill.ts</c>.</summary>
internal static partial class Fill
{
    /// <summary>
    /// Upstream's <c>fillWithKeyboardRecovery</c>: runs <paramref name="fill"/>, and when the node is no input and <paramref name="keyboard"/>
    /// is true, taps it so it holds focus and types <paramref name="value"/> through the keyboard.
    /// </summary>
    public static async Task<TypeParamResult> FillWithKeyboardRecoveryAsync(
        Func<Task> fill,
        IExecutorActions actions,
        ExecutorTarget target,
        string value,
        bool keyboard,
        CancellationToken token
    )
    {
        try
        {
            await fill().ConfigureAwait(false);
            return TypeParamResult.Filled;
        }
        catch (E2EException ex) when (keyboard && !StepExecutors.IsRuntimeHardStop(ex) && IsNotFillable(ex))
        {
            // The node is no input: tap it so it holds focus, then type through the keyboard.
            await actions.TapAsync(target, token).ConfigureAwait(false);
            await actions.TypeTextAsync(value, new TypeTextOptions { Replace = false }, token).ConfigureAwait(false);
            return TypeParamResult.Keyboard;
        }
    }

    // An engine's refusal to fill a node that is not a text input. The engine codes it NOT_ACTIONABLE; the harness may hand the executor an
    // ACTION_FAILED wrapping it, so the chain is walked for the code and the message.
    private static bool IsNotFillable(Exception cause)
    {
        for (var current = cause; current is not null; current = current.InnerException)
        {
            if (
                current is E2EException { Code: EngineErrorCodes.NotActionable }
                && NotFillable().IsMatch(current.Message)
                && !current.Message.Contains("it is a <select>", StringComparison.Ordinal)
            )
            {
                return true;
            }
        }

        return false;
    }

    [GeneratedRegex(
        @"not an? <?(input|textarea)|not editable",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    )]
    private static partial Regex NotFillable();
}
