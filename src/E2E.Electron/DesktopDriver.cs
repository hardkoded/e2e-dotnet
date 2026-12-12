// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.InteropServices;
using System.Text.Json;
using E2E.Desktop;

namespace E2E.Electron;

/// <summary>
/// What one native driver call is given: its input id, when the call sends input so the operation's signal can cancel it before
/// it sends anything, and the budget that is left. .NET-only: upstream passes one object with those two fields.
/// </summary>
internal sealed record DriverCallOptions(uint? InputId, int TimeoutMs);

/// <summary>
/// The desktop engine's native driver (<see cref="MacOsDriver"/> in <c>E2E.Desktop</c>), which this engine uses for what the
/// DevTools protocol cannot reach: the app's menu bar, and keys that go through the operating system, so the app's menu and
/// <c>before-input-event</c> see them. It runs on macOS only. Port of upstream's <c>desktop-driver.ts</c>, whose <c>driverCall</c>,
/// <c>requireAccessibility</c> and <c>driverError</c> are static members here (.NET-only holder name: C# has no free functions).
/// The loader differs from upstream's in one .NET-only way: the driver is managed code in a referenced assembly, so there is no
/// platform package or checkout addon build to load from or fall through to; off macOS the refusal is upstream's, word for word
/// in what it names. Each call resolves with an envelope, <c>{ ok, data }</c> or <c>{ ok, error }</c>; <see cref="DriverCallAsync{T}"/>
/// bounds it by the operation's budget and translates a failure.
/// </summary>
internal static class DesktopDriverCalls
{
    private static readonly Lock s_gate = new();

    private static IDesktopDriver? s_loaded;

    /// <summary>The codes of a driver failure the driver refuses outright.</summary>
    private static readonly HashSet<string> UnsupportedCodes = ["ACTION_NOT_SUPPORTED", "POLICY_DENIED"];

    /// <summary>
    /// The driver built for this machine, loaded once. <c>UNSUPPORTED_CAPABILITY</c> on any OS but macOS, for <paramref name="what"/>
    /// the caller asked. Upstream's <c>desktopDriver</c>.
    /// </summary>
    public static IDesktopDriver Load(string what)
    {
        lock (s_gate)
        {
            if (s_loaded is not null)
            {
                return s_loaded;
            }
        }

        if (!OperatingSystem.IsMacOS())
        {
            throw ElectronErrors.Unsupported(
                $"{what} runs on macOS only, through the desktop engine's native driver, which has no build for {NodePlatform.Current} on {ProcessArch()}"
            );
        }

        var driver = new MacOsDriver();
        lock (s_gate)
        {
            s_loaded ??= driver;
            return s_loaded;
        }
    }

    /// <summary>The host's CPU architecture as Node's <c>process.arch</c> names it (<c>arm64</c>, <c>x64</c>). .NET-only: .NET has no <c>process.arch</c>.</summary>
    private static string ProcessArch() =>
        RuntimeInformation.ProcessArchitecture switch
        {
            Architecture.Arm64 => "arm64",
            Architecture.X64 => "x64",
            Architecture.X86 => "ia32",
            Architecture.Arm => "arm",
            var other => other.ToString().ToLowerInvariant(),
        };

    /// <summary>
    /// Refuses unless this process may use the accessibility API: without it the driver reads no menu, and macOS drops the keys
    /// it posts without a word. Upstream's <c>requireAccessibility</c>.
    /// </summary>
    public static void RequireAccessibility(IDesktopDriver driver, string what)
    {
        ArgumentNullException.ThrowIfNull(driver);
        if (driver.Status().Accessibility)
        {
            return;
        }

        throw new EngineException(
            EngineErrorCodes.EngineFailure,
            $"{what} needs Accessibility permission for the app that starts e2e, such as your terminal: grant it in System Settings > Privacy & Security > Accessibility, then run again",
            retryable: false
        );
    }

    /// <summary>
    /// Runs one driver call within the budget and returns its <c>data</c>. With <paramref name="input"/>, the call is an input: it
    /// goes through the budget's check, and the operation's signal cancels it before it sends anything. A failure the driver says
    /// sent nothing is <c>NOT_ACTIONABLE</c> (<c>UNSUPPORTED_CAPABILITY</c> for one the driver refuses outright); one that may have
    /// reached the app is <c>ACTION_MAY_HAVE_COMMITTED</c>. Upstream's <c>driverCall</c>.
    /// </summary>
    public static async Task<T> DriverCallAsync<T>(
        IDesktopDriver driver,
        Budget budget,
        bool input,
        Func<DriverCallOptions, Task<Envelope<T>>> start
    )
    {
        ArgumentNullException.ThrowIfNull(driver);
        ArgumentNullException.ThrowIfNull(budget);
        ArgumentNullException.ThrowIfNull(start);
        uint? inputId = input ? driver.InputId() : null;
        var registration = budget.Operation.Signal.Register(() =>
        {
            if (inputId is not null)
            {
                driver.CancelInput(inputId.Value);
            }
        });
        Envelope<T> outcome;
        try
        {
            var milliseconds = budget.Deadline.Remaining(budget.Clock.GetUtcNow()).TotalMilliseconds;
            var timeoutMs = milliseconds >= int.MaxValue ? int.MaxValue : Math.Max(1, (int)milliseconds);
            var call = new DriverCallOptions(inputId, timeoutMs);
            outcome = input
                ? await budget
                    .SendUnlessRefusedAsync(
                        () => start(call),
                        answer => !answer.Ok && answer.Error?.Disposition?.Delivery == "not_delivered"
                    )
                    .ConfigureAwait(false)
                : await start(call).ConfigureAwait(false);
        }
        finally
        {
            registration.Dispose();
        }

        if (outcome.Ok)
        {
            return outcome.Data!;
        }

        throw Translate(outcome.Error!, budget.Label, input);
    }

    /// <summary>
    /// Why the driver refused a native press to an app in the background, told with what an Electron test can do about it: the
    /// driver's own text names the desktop engine's options, which an Electron target has none of. Upstream's
    /// <c>backgroundRefusal</c>, with <c>electron.evaluate</c> for <c>context.evaluate</c>.
    /// </summary>
    private static string BackgroundRefusal(object? menuItem)
    {
        var titles = menuItem switch
        {
            IReadOnlyList<string> list => list,
            IEnumerable<string> items => [.. items],
            JsonElement { ValueKind: JsonValueKind.Array } array
                when array.EnumerateArray().All(item => item.ValueKind == JsonValueKind.String) => array
                .EnumerateArray()
                .Select(item => item.GetString()!)
                .ToList(),
            _ => null,
        };
        var item = titles is not null ? "\"" + string.Join(" › ", titles) + "\"" : "of the shortcut";
        return "the menu item "
            + item
            + " is disabled while the app is in the background, so the key would do nothing; nothing was sent. Bring the app to the front, as electron.evaluate(({ app }) => app.focus({ steal: true })) does, and press again";
    }

    /// <summary>The engine error for a failure the driver reported. Upstream's <c>driverError</c>.</summary>
    private static Exception Translate(DriverError error, string label, bool input)
    {
        var text = $"{label}: {error.Message}";
        if (input && error.Disposition?.Delivery != "not_delivered")
        {
            return new EngineException(
                EngineErrorCodes.ActionMayHaveCommitted,
                $"{text} (the input may have reached the app)",
                retryable: false
            );
        }

        if (UnsupportedCodes.Contains(error.Code))
        {
            return new EngineException(EngineErrorCodes.UnsupportedCapability, text, retryable: false);
        }

        if (error.Code == "TIMEOUT" && !input)
        {
            return new EngineException(EngineErrorCodes.OperationTimeout, text, retryable: false);
        }

        if (error.Code == "PERM_DENIED")
        {
            return new EngineException(
                EngineErrorCodes.EngineFailure,
                $"{text}. Grant Accessibility to the app that starts e2e, such as your terminal, then run again",
                retryable: false
            );
        }

        if (error.Code == "APP_NOT_FOUND")
        {
            return new EngineException(
                EngineErrorCodes.InvalidState,
                $"{label}: the app quit ({error.Message})",
                retryable: false
            );
        }

        if (error.Code == "INTERNAL")
        {
            return new EngineException(EngineErrorCodes.EngineFailure, text, retryable: false);
        }

        if (error.Details?.GetValueOrDefault("cause") as string == "menu_item_disabled_in_background")
        {
            return new EngineException(
                EngineErrorCodes.NotActionable,
                $"{label}: {BackgroundRefusal(error.Details.GetValueOrDefault("menuItem"))}",
                retryable: false
            );
        }

        // The OS lists no hidden or minimized window, and the app may not show one at all.
        if (error.Code == "WINDOW_NOT_FOUND")
        {
            return new EngineException(
                EngineErrorCodes.NotActionable,
                $"{text}: the window is not on screen, and a native key goes to a shown window",
                retryable: false
            );
        }

        return new EngineException(EngineErrorCodes.NotActionable, text, retryable: false);
    }
}
