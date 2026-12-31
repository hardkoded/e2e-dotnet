// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.MobileExperimental.Core;

namespace E2E.MobileExperimental;

/// <summary>Upstream's <c>surface-screenshots.ts</c>.</summary>
internal sealed class SurfaceScreenshots(MobileOptions options, DriverLink link)
{
    /// <summary>Upstream's <c>UNANSWERED</c>.</summary>
    private static readonly HashSet<string> s_unanswered =
    [
        EngineErrorCodes.OperationTimeout,
        EngineErrorCodes.Cancelled,
        EngineErrorCodes.InvalidState,
    ];

    private readonly bool _isAndroid = options.Platform == Platform.Android;

    public static void RejectPartialScreenshot(EngineScreenshotOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (options.FullPage)
        {
            throw Support.Unsupported("a device screenshot captures the screen; there is no page beyond it to capture");
        }

        if (options.Clip is not null)
        {
            throw Support.Unsupported("a device screenshot captures the whole screen; it takes no clip");
        }
    }

    /// <summary>The screen as a PNG.</summary>
    public async Task<byte[]> Image(EngineCall operation, InputBudget budget)
    {
        ArgumentNullException.ThrowIfNull(operation);
        var shot = await Capture(false, operation, budget).ConfigureAwait(false);
        ThrowIfCancelled(operation);
        return shot.Data;
    }

    /// <summary>An observation's pixels; null when the device gave none.</summary>
    public async Task<ObservationPixels?> Pixels(
        Screen screen,
        bool comparable,
        EngineCall operation,
        InputBudget budget
    )
    {
        ArgumentNullException.ThrowIfNull(screen);
        ArgumentNullException.ThrowIfNull(operation);
        ScreenshotResult shot;
#pragma warning disable CA1031 // An observation goes on without pixels, as upstream's does.
        try
        {
            shot = await Capture(comparable, operation, budget).ConfigureAwait(false);
        }
        catch (Exception cause)
        {
            ThrowIfCancelled(operation);
            if (cause is EngineException engine && s_unanswered.Contains(engine.Code))
            {
                throw;
            }

            return null;
        }
#pragma warning restore CA1031

        ThrowIfCancelled(operation);

        // Upstream leaves the scale out on iOS, and core then reads it as the image's width over the viewport's.
        var scale = _isAndroid ? screen.Capture.Raw.Scale : shot.Width / screen.Viewport.Width;
        return new ObservationPixels(shot.Data, "image/png", (int)shot.Width, (int)shot.Height, scale);
    }

    private static void ThrowIfCancelled(EngineCall operation)
    {
        if (operation.Signal.IsCancellationRequested)
        {
            throw Errors.Cancelled("screenshot cancelled");
        }
    }

    private async Task<ScreenshotResult> Capture(bool normalizeStatusBar, EngineCall operation, InputBudget budget)
    {
        var parameters = new ScreenshotParams { Format = ImageFormat.Png, NormalizeStatusBar = normalizeStatusBar };
        return await Errors
            .RunCommand(
                "screenshot",
                () => budget.Read(call => link.RequireDriver().Screenshot(parameters, call)),
                operation.Signal,
                link.Where,
                operation.TimeoutSignal
            )
            .ConfigureAwait(false);
    }
}
