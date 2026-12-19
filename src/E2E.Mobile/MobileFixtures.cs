// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Mobile;

/// <summary>
/// What a context on a <see cref="MobileEngineAdapter"/> holds beside <c>App</c>: its <see cref="Context"/> (the app on the device, with the device's
/// members flat on it) and its <see cref="Screen"/>. Read it from <c>context.Members&lt;MobileFixtures&gt;()</c> after a typed
/// <see cref="Launch.LaunchAsync{TFixtures}(E2E.Engine.IEngine{TFixtures}, LaunchOptions, CancellationToken)"/>. Upstream's <c>MobileFixtures</c> (<c>mobile/fixtures.ts</c>); the deprecated <c>device</c> alias is not
/// exposed, since <c>Device</c> is internal here and <see cref="MobileContext"/> carries every member.
/// </summary>
public sealed class MobileFixtures
{
    internal MobileFixtures(MobileContext context, Screen screen)
    {
        Context = context;
        Screen = screen;
    }

    /// <summary>The app on the device, with the device management flat on it: <c>Context.SetLocaleAsync(...)</c>.</summary>
    public MobileContext Context { get; }

    /// <summary>The app's one screen: the same object as the context's <c>Screen</c>.</summary>
    public Screen Screen { get; }
}

/// <summary>
/// What <c>Screen.NavigateAsync(url, options)</c> takes on a device. Upstream's <c>MobileNavigateOptions</c> (<c>mobile/fixtures.ts</c>).
/// </summary>
public sealed class MobileNavigateOptions : ActionOptions
{
    /// <summary>The app the link opens into, by bundle id, package, or display name; default the pinned app. On Android without one, the OS routes the link.</summary>
    public string? App { get; init; }
}
