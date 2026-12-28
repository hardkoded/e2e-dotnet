// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.MobileExperimental.Core;

namespace E2E.MobileExperimental;

/// <summary>An app with its launch arguments resolved. Upstream's <c>MobileAppDeclaration</c>.</summary>
internal record MobileAppDeclaration
{
    public string? BundleId { get; init; }

    public string? AppPath { get; init; }

    public ResolvedLaunchArguments? LaunchArguments { get; init; }

    public LaunchPermissions? Permissions { get; init; }

    public string? LinkBase { get; init; }
}

/// <summary>
/// A declaration that names an app: <see cref="MobileAppDeclaration.BundleId"/> or <see cref="MobileAppDeclaration.AppPath"/> is
/// set. Upstream's <c>NamedMobileApp</c>.
/// </summary>
internal sealed record NamedMobileApp : MobileAppDeclaration;

/// <summary>
/// Upstream's <c>app.ts</c>. Its checks of keys a typed <see cref="MobileAppOptions"/> cannot hold (<c>url</c>,
/// <c>identity</c>, <c>environment</c>, <c>command</c>, <c>readyUrl</c>, and unknown ones) have no counterpart.
/// </summary>
internal static class App
{
    public static NamedMobileApp ValidateApp(MobileAppOptions? declared, Platform platform)
    {
        if (declared is null)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "mobile() needs app.bundleId or app.appPath in its options, such as mobile({ platform: 'ios', app: { bundleId: 'com.example.app' } }). If app is set in the target, move it into mobile()."
            );
        }

        NonBlank(declared.BundleId, "bundleId");
        NonBlank(declared.AppPath, "appPath");
        var launchArguments = MobileExperimental.LaunchArguments.CheckLaunchArguments(
            "app.launchArguments",
            declared.LaunchArguments,
            declared.LaunchArgumentValues
        );
        if (declared.BundleId is not null && Links.IsLink(declared.BundleId))
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "app.bundleId names an app by bundle id, package, or display name, not a link; a test opens a deep link or web link with screen.navigate"
            );
        }

        Links.CheckLinkBase(declared.LinkBase);
        MobileExperimental.LaunchArguments.AssertLaunchArgumentsFor(platform, "app.launchArguments", launchArguments);
        var permissions = declared.Permissions;
        if (permissions is not null)
        {
            MobileExperimental.Permissions.AssertPermissions("app.permissions", permissions, "INVALID_CONFIG");
            if (permissions.Named is { } named)
            {
                permissions = LaunchPermissions.Of(named.ToDictionary());
            }
        }

        if (declared.BundleId is null && declared.AppPath is null)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "mobile() needs app.bundleId or app.appPath: it launches an installed app, such as app: { bundleId: 'com.example.app' }"
            );
        }

        return new NamedMobileApp
        {
            BundleId = declared.BundleId,
            AppPath = declared.AppPath,
            LinkBase = declared.LinkBase,
            LaunchArguments = launchArguments,
            Permissions = permissions,
        };
    }

    private static void NonBlank(string? value, string field)
    {
        if (value is not null && string.IsNullOrWhiteSpace(value))
        {
            throw new ConfigurationException("INVALID_CONFIG", $"app.{field} must be a non-empty string");
        }
    }
}
