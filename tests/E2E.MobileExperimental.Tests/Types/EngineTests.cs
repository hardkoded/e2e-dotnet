// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Reflection;
using E2E.Engine;
using E2E.MobileExperimental.Core;

namespace E2E.MobileExperimental.Tests.Types;

/// <summary>
/// Upstream's <c>tests/types/engine.ts</c>, the compile-time assertions for the engine, its context members and its fixtures. Upstream checks
/// them with the type checker; here the accepted calls are compiled and the refused ones are reflection checks of the public API.
/// </summary>
public sealed class EngineTests
{
    // Never called: it compiles only while every accepted call below is accepted.
    private static async Task Accepted(
        Device context,
        MobileApp app,
        MobileScreenMembers screen,
        MobileKeyboard keyboard,
        MobileMetadata metadata
    )
    {
        Engine<MobileResource> engine = MobileEngine.Create(
            new MobileOptions
            {
                Platform = Platform.Ios,
                App = new MobileAppOptions { BundleId = "shop", AppPath = "Shop.app" },
            }
        );
        ViewportSize viewport = await screen.ViewportAsync();
        _ = (engine, viewport.Width, viewport.Height, (string)metadata.DeviceId);
        Locator about = screen.Locator("id=ABOUT");
        _ = (about, (bool)await keyboard.IsShownAsync());
        await keyboard.DismissAsync();
        await keyboard.TypeAsync("jane@example.com");
        await keyboard.PressAsync("Backspace");
        await context.PressRemoteAsync(RemoteKey.Menu);
        await context.PressRemoteAsync(RemoteKey.PlayPause);
        await context.PressButtonAsync(HardwareButton.VolumeUp);
        await context.SetLocaleAsync("pl-PL");
        await context.LockAsync();
        await context.UnlockAsync();
        bool locked = await context.IsLockedAsync();
        _ = locked;
        InstalledApp installed = await app.InstallAsync("./build/App.app", new InstallAppOptions { Reinstall = true });
        bool present = await app.IsInstalledAsync("dev.example");
        bool removed = await app.UninstallAsync();
        _ = (installed, present, removed);
        AppOpenOptions open = new MobileAppOpenOptions
        {
            App = "Settings",
            Restart = true,
            LaunchArguments = ["-flag"],
            Permissions = LaunchPermissions.All,
        };
        ActionOptions navigate = new MobileNavigateOptions { App = "dev.example" };
        _ = (open, navigate);
    }

    private static bool Declares(Type type, string member) =>
        type.GetMember(member, BindingFlags.Public | BindingFlags.Instance).Length > 0;

    [Fact]
    public void Requires_the_app_and_the_platform_of_the_target()
    {
        foreach (var name in new[] { nameof(MobileOptions.App), nameof(MobileOptions.Platform) })
        {
            var property = typeof(MobileOptions).GetProperty(name)!;
            Assert.NotNull(property.GetCustomAttribute<System.Runtime.CompilerServices.RequiredMemberAttribute>());
        }

        // Identity belongs to the target or launch.
        Assert.False(Declares(typeof(MobileAppOptions), "Identity"));
    }

    [Fact]
    public void Keeps_the_viewport_on_the_screen_and_the_app_and_link_calls_off_the_context()
    {
        Assert.False(Declares(typeof(Device), "ViewportAsync"));
        Assert.Empty(typeof(MobileScreenMembers).GetMethod(nameof(MobileScreenMembers.ViewportAsync))!.GetParameters());
        foreach (
            var moved in new[]
            {
                "Keyboard",
                "IsKeyboardShownAsync",
                "Locator",
                "OpenAppAsync",
                "DeliverLinkAsync",
                "CloseAppAsync",
                "InstallAppAsync",
                "BackAsync",
                "RestartAsync",
            }
        )
        {
            Assert.False(Declares(typeof(Device), moved), moved);
        }
    }

    [Fact]
    public void Takes_closed_lists_of_remote_keys_and_buttons_and_no_arguments_for_the_lock()
    {
        Assert.Equal(
            [HardwareButton.VolumeUp, HardwareButton.VolumeDown, HardwareButton.Power],
            Enum.GetValues<HardwareButton>()
        );
        Assert.Equal(typeof(RemoteKey), Parameter(nameof(Device.PressRemoteAsync)));
        Assert.Equal(typeof(HardwareButton), Parameter(nameof(Device.PressButtonAsync)));
        Assert.Empty(typeof(Device).GetMethod(nameof(Device.LockAsync))!.GetParameters());
        Assert.Empty(typeof(Device).GetMethod(nameof(Device.IsLockedAsync))!.GetParameters());
    }

    private static Type Parameter(string method) =>
        Assert.Single(typeof(Device).GetMethod(method)!.GetParameters()).ParameterType;
}
