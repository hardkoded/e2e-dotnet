// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Mobile.Tests;

internal static class SurfaceExtensions
{
    /// <summary>The screenshot the handle's <c>artifacts.screenshot</c> returns, within the call's budget.</summary>
    public static async Task<Blob?> ScreenshotBlobAsync(
        this MobileSurface surface,
        EngineScreenshotOptions? options,
        OperationContext context,
        CancellationToken cancellationToken
    ) =>
        await surface
            .ScreenshotArtifactAsync(context.Timeout ?? Timeout.InfiniteTimeSpan, cancellationToken)
            .ConfigureAwait(true);
}
