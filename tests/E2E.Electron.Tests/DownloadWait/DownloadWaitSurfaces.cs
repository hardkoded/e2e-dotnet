// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Electron.Tests.DownloadWait;

/// <summary>Upstream's <c>surfaceWith</c> and <c>call</c> of <c>download-wait.test.ts</c>.</summary>
internal static class DownloadWaitSurfaces
{
    /// <summary>A surface mid-attempt whose app lists its downloads through <paramref name="downloads"/>.</summary>
    public static ElectronSurface SurfaceWith(
        Func<Task<IReadOnlyList<AppDownload>>> downloads,
        Func<EngineDownload, Task>? download = null
    )
    {
        var options = ElectronOptionsResolver.Resolve(null);
        var windows = new E2E.Electron.Windows();
        var dialogs = new DialogRouter();
        var app = new AppProcess(options, windows, dialogs) { DownloadsHook = downloads };
        return new ElectronSurface(options, app, windows, dialogs)
        {
            AttemptForTest = new EngineAttemptContext
            {
                AttemptId = "attempt",
                ArtifactsDir = "/nonexistent",
                Download = download,
                ResolveSecret = (_, _) => throw new InvalidOperationException(),
                AppLog = _ => { },
                Navigation = _ => { },
                Environment = _ => { },
            },
        };
    }

    public static OperationContext Operation(int timeoutMs, CancellationToken signal = default) =>
        new(OperationOrigin.Test) { Timeout = TimeSpan.FromMilliseconds(timeoutMs), Signal = signal };
}
