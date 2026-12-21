// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;

namespace E2E.Mobile;

/// <summary>
/// Engine-specific settings of one mobile client, as upstream's <c>MobileLaunchOptions</c> (<c>engine.ts</c>): the
/// <c>overrides</c> of a context or launch, or a launch's settings.
/// </summary>
public sealed record MobileLaunchOptions
{
    /// <summary>
    /// Select one local device by name, simulator UDID or Android serial for this launch. Omitted, the launch uses the
    /// target's pool. Upstream's <c>MobileLaunchOptions.device</c>.
    /// </summary>
    public required string Device { get; init; }
}

/// <summary>Upstream's <c>launch-options.ts</c> of the mobile engine: the options of a call that opens an app or a link.</summary>
internal static class MobileLaunchOptionChecks
{
    /// <summary>
    /// <c>Screen.NavigateAsync()</c>'s options without its timeout, which the step spends: the <c>app</c> the link opens into, or null for the
    /// pinned app. Refuses an options object of another type (<c>INVALID_ARGUMENT</c>) and an empty <c>app</c>. Upstream's <c>navigateOptions</c>.
    /// </summary>
    internal static string? NavigateOptions(object? options)
    {
        if (options is not MobileNavigateOptions mobile)
        {
            Options.RejectUnknownOptions("screen.navigate", options);
            return null;
        }

        if (mobile.App is { } app && string.IsNullOrWhiteSpace(app))
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                "screen.navigate(url, { app }) takes a bundle id, package, or display name"
            );
        }

        return mobile.App;
    }
}
