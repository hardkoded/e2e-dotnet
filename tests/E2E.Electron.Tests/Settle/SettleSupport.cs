// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Electron.Tests.Settle;

/// <summary>.NET-only: the helpers of upstream's <c>settle.test.ts</c> (<c>openDialog</c>, <c>operation</c>) and the surface its tests build.</summary>
internal static class SettleSupport
{
    /// <summary>A surface over parts of its own, as upstream's <c>new ElectronSurface(resolveOptions({}))</c> holds them.</summary>
    public static (ElectronSurface Surface, DialogRouter Dialogs) NewSurface() => NewSurface(out _);

    public static (ElectronSurface Surface, DialogRouter Dialogs) NewSurface(out AppProcess app)
    {
        var options = ElectronOptionsResolver.Resolve(null);
        var windows = new E2E.Electron.Windows();
        var dialogs = new DialogRouter();
        app = new AppProcess(options, windows, dialogs);
        return (new ElectronSurface(options, app, windows, dialogs), dialogs);
    }

    /// <summary>A dialog the app opens, as the engine's dialog handler hands it to the router.</summary>
    public static void OpenDialog(DialogRouter dialogs, string message) =>
        dialogs.Dispatch(
            new OpenDialog
            {
                Type = DialogType.Confirm,
                Message = message,
                Answer = _ => Task.CompletedTask,
            }
        );

    public static OperationContext Operation(int timeoutMs, CancellationToken signal = default) =>
        new(OperationOrigin.Test)
        {
            Signal = signal,
            Timeout = TimeSpan.FromMilliseconds(timeoutMs),
            RunId = "run",
            AttemptId = "attempt",
        };
}
