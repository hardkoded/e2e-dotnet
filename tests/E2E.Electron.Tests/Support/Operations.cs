// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using ElectronBudget = E2E.Electron.Budget;

namespace E2E.Electron.Tests.Support;

/// <summary>The <c>operation(signal)</c> helper of upstream's <c>modifiers.test.ts</c>.</summary>
internal static class Operations
{
    public static OperationContext Of(CancellationToken signal = default) =>
        OperationContext.Test with
        {
            Signal = signal,
            Timeout = TimeSpan.FromMilliseconds(5000),
            RunId = "run",
            AttemptId = "attempt",
        };

    public static ElectronBudget Budget(CancellationToken signal, string label) => new(Of(signal), label);
}
