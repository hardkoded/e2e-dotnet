// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;

namespace E2E;

/// <summary>One checked <c>Screen.ScreenshotAsync()</c> call. Upstream's <c>AppScreenshotCall</c> (<c>run/app-screenshot.ts</c>).</summary>
internal sealed record AppScreenshotCall(string? Label, ScreenshotRegion Region);

/// <summary><c>Screen.ScreenshotAsync()</c>: the engine's screenshot of the viewport or the whole page, cut to a clip when the call gives one. Upstream's <c>run/app-screenshot.ts</c>.</summary>
internal static class AppScreenshots
{
    private const string Api = "screen.screenshot()";

    /// <summary>Checks the arguments of <c>Screen.ScreenshotAsync(label, options)</c>; <c>INVALID_ARGUMENT</c> before anything is captured. Upstream's <c>parseAppScreenshotCall</c>.</summary>
    public static AppScreenshotCall ParseAppScreenshotCall(string? label, AppScreenshotOptions? options) =>
        new(label, ScreenshotRegions.ParseScreenshotRegion(Api, options?.FullPage, options?.Clip));

    /// <summary>The step label of a call: its label, then what part of the screen it keeps when that is not the viewport. Upstream's <c>describeAppScreenshot</c>.</summary>
    public static string DescribeAppScreenshot(AppScreenshotCall call)
    {
        var parts = new List<string>();
        if (call.Label is not null)
        {
            parts.Add(call.Label);
        }

        if (call.Region.FullPage)
        {
            parts.Add("full page");
        }

        if (call.Region.Clip is { } clip)
        {
            parts.Add("clip " + ScreenshotRegions.DescribeClip(clip));
        }

        return string.Join(", ", parts);
    }

    /// <summary>
    /// Captures one <c>Screen.ScreenshotAsync()</c> call and returns the file's path relative to <paramref name="artifactsDir"/>, as the engine
    /// named it. A full page, clipped or not, is the engine's to capture. A clip of the viewport is cut here from the engine's screenshot, at
    /// the screenshot's own pixel density, so it works on every engine; the file never outlives a call that failed to cut it. Upstream's
    /// <c>captureAppScreenshot</c>. <paramref name="operation"/> gives each engine call the budget a plain screenshot has.
    /// </summary>
    public static async Task<string> CaptureAppScreenshotAsync(
        ITargetSession session,
        string artifactsDir,
        AppScreenshotCall call,
        Func<OperationContext> operation,
        CancellationToken cancellationToken
    )
    {
        var (label, (fullPage, clip)) = call;
        if (fullPage)
        {
            return await session
                .Artifacts.ScreenshotAsync(
                    label,
                    operation() with
                    {
                        Signal = cancellationToken,
                    },
                    new EngineScreenshotOptions(true, clip)
                )
                .ConfigureAwait(false);
        }

        if (clip is not { } box)
        {
            return await session
                .Artifacts.ScreenshotAsync(label, operation() with { Signal = cancellationToken })
                .ConfigureAwait(false);
        }

        // The viewport read and the capture each get the budget a plain screenshot has, so a slow read on a heavy page does not starve the capture.
        var observation = await session
            .ObserveAsync(operation() with { Signal = cancellationToken })
            .ConfigureAwait(false);
        var viewport = observation.Viewport is { Width: > 0, Height: > 0 } reported
            ? reported
            : throw new ConfigurationException(
                "UNSUPPORTED_CAPABILITY",
                $"{Api} with a clip measures it against the viewport, and this engine does not report one"
            );
        if (!OverlapsViewport(box, viewport.Width, viewport.Height))
        {
            throw ScreenshotRegions.ClipOutsideViewport(Api, box, viewport.Width, viewport.Height);
        }

        var relative = await session
            .Artifacts.ScreenshotAsync(label, operation() with { Signal = cancellationToken })
            .ConfigureAwait(false);
        var file = ArtifactPaths.ArtifactFile(artifactsDir, relative);
        var kept = false;
        try
        {
            if (!ScreenshotRegions.CutScreenshotFile(file, viewport.Width, box, Api + " with a clip"))
            {
                throw new TestException(
                    "INVALID_ARGUMENT",
                    $"{Api} clip {ScreenshotRegions.DescribeClip(box)} covers less than one pixel of the screenshot; give it a larger width and height"
                );
            }

            kept = true;
            return relative;
        }
        finally
        {
            if (!kept)
            {
                File.Delete(file);
            }
        }
    }

    /// <summary>Whether any of <paramref name="clip"/> lies inside a viewport of the given size.</summary>
    private static bool OverlapsViewport(BoundingBox clip, double width, double height) =>
        clip.X < width && clip.Y < height && clip.X + clip.Width > 0 && clip.Y + clip.Height > 0;
}
