// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;

namespace E2E.Desktop;

/// <summary>.NET-only holder name: upstream's <c>launchArgumentList</c> in <c>launch-arguments.ts</c>.</summary>
public static class DesktopLaunchArguments
{
    /// <summary>The process arguments of a macOS launch: upstream's <c>launchArgumentList(app, 'macos')</c>. .NET-only overload, kept for callers that drive a Mac.</summary>
    public static IReadOnlyList<string> LaunchArgumentList(EngineAppInfo app) => LaunchArgumentList(app, "macos");

    /// <summary>
    /// The process arguments of a launch on <paramref name="platform"/>: the target's list as it is, and on macOS its object spelled as Apple
    /// user defaults (<c>-name value</c>), as <c>NSUserDefaults</c> reads them. An object on Windows is <c>INVALID_CONFIG</c>, which has no such
    /// reader. Upstream's <c>launchArgumentList</c>.
    /// </summary>
    public static IReadOnlyList<string> LaunchArgumentList(EngineAppInfo app, string platform)
    {
        ArgumentNullException.ThrowIfNull(app);
        if (app.LaunchArgumentValues is { } values)
        {
            if (platform != "macos")
            {
                throw new ConfigurationException(
                    "INVALID_CONFIG",
                    "app.launchArguments is an object, which only a macOS app reads; a Windows desktop() target takes a list of command-line arguments"
                );
            }

            return LaunchArgumentRules.AppleUserDefaults(ResolvedLaunchArguments.Of(values));
        }

        return app.LaunchArguments is { } list
            ? LaunchArgumentRules.AppleUserDefaults(ResolvedLaunchArguments.Of(list))
            : [];
    }
}
