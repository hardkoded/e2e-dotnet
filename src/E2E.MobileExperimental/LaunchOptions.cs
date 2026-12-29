// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;

namespace E2E.MobileExperimental;

/// <summary>Upstream's <c>launch-options.ts</c>: the options of a call that opens an app or a link.</summary>
internal static class LaunchOptions
{
    /// <summary>
    /// The options of <c>app.open()</c>: an engine options object, a plain <see cref="AppOpenOptions"/>, or none. Upstream's
    /// <c>openOptions</c>; a typed C# object holds no unknown keys, so the unknown-key check only refuses another engine's object.
    /// </summary>
    public static AppLaunchOptions OpenOptions(object? given)
    {
        AppLaunchOptions options;
        switch (given)
        {
            case null:
                options = new AppLaunchOptions();
                break;
            case MobileAppOpenOptions mobile:
                Options.RejectUnknownOptions("app.open", mobile, typeof(MobileAppOpenOptions));
                options = new AppLaunchOptions
                {
                    App = mobile.App,
                    Restart = mobile.Restart,
                    LaunchArguments = mobile.LaunchArguments,
                    LaunchArgumentValues = mobile.LaunchArgumentValues,
                    Permissions = mobile.Permissions,
                };
                break;
            case AppLaunchOptions launch:
                options = launch;
                break;
            case AppOpenOptions core:
                Options.RejectUnknownOptions("app.open", core, typeof(AppOpenOptions));
                options = new AppLaunchOptions { Restart = core.Restart };
                break;
            default:
                Options.RejectUnknownOptions("app.open", given);
                throw new TestException("INVALID_ARGUMENT", "app.open() takes an options object");
        }

        if (options.App is not null && string.IsNullOrWhiteSpace(options.App))
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                "app.open({ app }) takes a bundle id, package, or display name"
            );
        }

        return options;
    }

    /// <summary>
    /// The <c>app</c> of <c>screen.navigate()</c>'s options, or null for the pinned app. Refuses an options object of another engine
    /// (<c>INVALID_ARGUMENT</c>) and a blank <c>app</c>. Upstream's <c>navigateOptions</c>; the caller checks the timeout.
    /// </summary>
    public static string? NavigateOptions(object? options)
    {
        if (options is null)
        {
            return null;
        }

        Options.RejectUnknownOptions("screen.navigate", options, typeof(MobileNavigateOptions));
        if (options is not MobileNavigateOptions mobile)
        {
            if (options is E2E.ActionOptions)
            {
                return null;
            }

            throw new TestException("INVALID_ARGUMENT", "screen.navigate() takes an options object");
        }

        if (mobile.App is not null && string.IsNullOrWhiteSpace(mobile.App))
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                "screen.navigate(url, { app }) takes a bundle id, package, or display name"
            );
        }

        return mobile.App;
    }
}
