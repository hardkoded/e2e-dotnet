// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.MobileExperimental.Core;

namespace E2E.MobileExperimental;

/// <summary>What opens a target's devices.</summary>
internal sealed record DeviceAccess(MobileOptions Options, IMobileDriver Driver);

/// <summary>Upstream's `connection.ts`.</summary>
internal static class Connection
{
    /// <summary>Upstream's <c>OPEN_DEVICE_MS</c>.</summary>
    public const int OpenDeviceMs = 300_000;

    private const int CloseMs = 10_000;

    public static async Task CloseDevice(IOpenMobileDriver driver)
    {
        using var timeout = new CancellationTokenSource(CloseMs);
        var signal = timeout.Token;
        await Errors
            .RunCommand(
                "close the device session",
                async () => Errors.Answered(await driver.Close(new DriverCall(CloseMs, signal)).ConfigureAwait(false)),
                signal,
                timeoutSignal: signal
            )
            .ConfigureAwait(false);
    }

    /// <remarks>.NET-only <paramref name="timeoutSignal"/>: cancelled when the call's budget ran out, which upstream reads from the abort reason.</remarks>
    public static async Task<IOpenMobileDriver> OpenDevice(
        DeviceAccess access,
        string deviceId,
        DriverCall call,
        CancellationToken timeoutSignal = default
    )
    {
        var (options, driver) = access;
        var config = new DeviceSessionConfig
        {
            Platform = options.Platform,
            DeviceId = deviceId,
            Coordinates = options.Platform == Platform.Android ? options.Coordinates ?? AndroidCoordinates.Dp : null,
        };
        var opening = Open();
        try
        {
            return await Errors
                .RunCommand("open the device", () => opening, call.Signal, timeoutSignal: timeoutSignal)
                .ConfigureAwait(false);
        }
        catch
        {
            if (call.Signal.IsCancellationRequested)
            {
                _ = CloseLate(opening);
            }

            throw;
        }

        async Task<IOpenMobileDriver> Open() =>
            Errors.Answered(await driver.OpenSession(config, call).ConfigureAwait(false));
    }

    // A session that opens after its call was given up on is closed, and nothing is left to report how that went to.
    private static async Task CloseLate(Task<IOpenMobileDriver> opening)
    {
        await ((Task)opening).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        if (opening.IsCompletedSuccessfully)
        {
            await CloseDevice(await opening.ConfigureAwait(false))
                .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }
}
