// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.MobileExperimental.Core;
using Rect = E2E.MobileExperimental.Core.Rect;

namespace E2E.MobileExperimental;

/// <summary>The pixels of an observation, and the screen they are of. Upstream's <c>ScreenPixels</c>.</summary>
internal sealed record ScreenPixels(int Masked, ObservationPixels? Pixels = null, Screen? Screen = null);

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

    // Upstream's `problem` of a `MaskedShot`.
    private enum Problem
    {
        DensityChanged,
        Moved,
        SizeMismatch,
        Unplaced,
        Unreadable,
    }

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

    /// <summary>The screen as a PNG with its secure fields masked.</summary>
    public async Task<byte[]> Image(Func<Task<Screen>> read, EngineCall operation, InputBudget budget)
    {
        ArgumentNullException.ThrowIfNull(read);
        ArgumentNullException.ThrowIfNull(operation);
        var shot = await Capture(await read().ConfigureAwait(false), read, false, operation, budget)
            .ConfigureAwait(false);
        ThrowIfCancelled(operation);
        return shot.Problem switch
        {
            null => shot.Data!,
            Problem.Unplaced => throw new ConfigurationException(
                "POLICY_DENIED",
                "the screen was read incompletely or a secure field on it has no bounds to mask, so the screenshot is withheld"
            ),
            Problem.Moved => throw Withheld("the secure fields on screen moved while the screenshot was taken"),
            Problem.DensityChanged => throw Withheld(
                "the display density changed between the screen capture and the screenshot, so the secure fields on it can't be placed to mask them"
            ),
            Problem.Unreadable => throw Withheld(
                "the screenshot could not be read to mask the secure fields on screen"
            ),
            _ => throw Withheld(
                "the screenshot's size doesn't match the screen, so the secure fields on it can't be placed to mask them"
            ),
        };
    }

    /// <summary>An observation's pixels; null when the device gave none that could be read.</summary>
    public async Task<ScreenPixels?> Pixels(
        Screen first,
        Func<Task<Screen>> read,
        bool comparable,
        EngineCall operation,
        InputBudget budget
    )
    {
        ArgumentNullException.ThrowIfNull(operation);
        MaskedShot shot;
#pragma warning disable CA1031 // An observation goes on without pixels, as upstream's does.
        try
        {
            shot = await Capture(first, read, comparable, operation, budget).ConfigureAwait(false);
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
        if (shot.Problem == Problem.Unreadable)
        {
            return null;
        }

        if (shot.Problem is not null)
        {
            return new ScreenPixels(0);
        }

        var screen = shot.Screen!;

        // Upstream leaves the scale out on iOS, and core then reads it as the image's width over the viewport's.
        var scale = _isAndroid ? screen.Capture.Raw.Scale : shot.Width / screen.Viewport.Width;
        var pixels = new ObservationPixels(shot.Data!, "image/png", (int)shot.Width, (int)shot.Height, scale);
        return new ScreenPixels(shot.Masked, pixels, screen);
    }

    private static EngineException Withheld(string reason) =>
        new(EngineErrorCodes.EngineFailure, $"{reason}; screenshot withheld", retryable: false);

    private static void ThrowIfCancelled(EngineCall operation)
    {
        if (operation.Signal.IsCancellationRequested)
        {
            throw Errors.Cancelled("screenshot cancelled");
        }
    }

    private async Task<MaskedShot> Capture(
        Screen first,
        Func<Task<Screen>> read,
        bool normalizeStatusBar,
        EngineCall operation,
        InputBudget budget
    )
    {
        var screen = first;
        var parameters = new ScreenshotParams { Format = ImageFormat.Png, NormalizeStatusBar = normalizeStatusBar };
        while (true)
        {
            var secure = Screens.SecureBounds(screen);
            if (secure is null)
            {
                return new MaskedShot(Problem.Unplaced);
            }

            var shot = await Errors
                .RunCommand(
                    "screenshot",
                    () => budget.Read(call => link.RequireDriver().Screenshot(parameters, call)),
                    operation.Signal,
                    link.Where,
                    operation.TimeoutSignal
                )
                .ConfigureAwait(false);
            if (secure.Count > 0 && _isAndroid && shot.Scale != screen.Capture.Raw.Scale)
            {
                return new MaskedShot(Problem.DensityChanged);
            }

            var after = await read().ConfigureAwait(false);
            if (Screens.SameSecureBounds(screen, after))
            {
                return Mask(screen, shot, secure, Screens.SecureBounds(after) ?? []);
            }

            if (screen != first)
            {
                return new MaskedShot(Problem.Moved);
            }

            screen = after;
        }
    }

    private MaskedShot Mask(Screen screen, ScreenshotResult shot, IReadOnlyList<Rect> secure, IReadOnlyList<Rect> after)
    {
        var whole = new MaskedShot(null, shot.Data, 0, screen, shot.Width, shot.Height);
        if (secure.Count == 0)
        {
            return whole;
        }

#pragma warning disable CA1031 // Any failure to read the image withholds it.
        try
        {
            var masked = Png.MaskPng(shot.Data, [.. secure, .. after], MaskScale(screen));
            return masked is null
                ? new MaskedShot(Problem.SizeMismatch)
                : whole with
                {
                    Data = masked,
                    Masked = secure.Count,
                };
        }
        catch (Exception)
        {
            return new MaskedShot(Problem.Unreadable);
        }
#pragma warning restore CA1031
    }

    private PointScale MaskScale(Screen screen) =>
        _isAndroid
            ? new PointScale.Density(screen.Capture.Raw.Scale, screen.Viewport)
            : new PointScale.Points(screen.Viewport.Width, screen.Viewport.Height);

    private sealed record MaskedShot(
        Problem? Problem,
        byte[]? Data = null,
        int Masked = 0,
        Screen? Screen = null,
        uint Width = 0,
        uint Height = 0
    );
}
