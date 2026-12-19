// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Mobile;

/// <summary>
/// The extension a mobile handle adds over an attempt (upstream's <c>extend</c> in <c>mobile/src/handle.ts</c>): the app's builds, the screen's viewport and
/// agent-device selector, and the keyboard's <c>IsShownAsync</c>. .NET-only holder name: C# has no free function.
/// </summary>
internal static class MobileExtension
{
    /// <summary>
    /// Builds the mobile extension over <paramref name="surface"/>, whose attempt <paramref name="held"/> revokes when the handle closes. The surface is read
    /// per call, so a member kept past the attempt fails with <c>INVALID_STATE</c> as upstream's <c>held.value</c> does.
    /// </summary>
    internal static EngineExtension Create(
        EngineStepFactory step,
        Screen screen,
        MobileSurface surface,
        RevocableHandle<MobileSurface>? held
    )
    {
        ArgumentNullException.ThrowIfNull(step);
        ArgumentNullException.ThrowIfNull(screen);
        ArgumentNullException.ThrowIfNull(surface);
        MobileSurface Live() => held?.Value ?? surface;
        MobileSurface? Current() => held?.Current ?? surface;
        return new EngineExtension
        {
            App = MobileApp.Create(step, Live, Current),
            Screen = (own, _, screenStep) => MobileScreenMembers.Create(own, screenStep, Live),
            Keyboard = (core, _, screenStep) => MobileKeyboard.Create(core, screenStep, Live),
        };
    }
}
