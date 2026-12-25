// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Mobile;

/// <summary>
/// The extension a mobile handle adds over an attempt (upstream's <c>extend</c> in <c>mobile/src/handle.ts</c>): the device members on <c>context</c>
/// and as the deprecated <c>device</c> alias, the facts <c>context.metadata</c> names, the app's builds, the screen's viewport and agent-device
/// selector, and the keyboard's <c>IsShownAsync</c>. .NET-only holder name: C# has no free function.
/// </summary>
internal static class MobileExtension
{
    /// <summary>
    /// Builds the mobile extension over <paramref name="surface"/>, whose attempt <paramref name="held"/> revokes when the handle closes. The surface is read
    /// per call, so a member kept past the attempt fails with <c>INVALID_STATE</c> as upstream's <c>held.value</c> does. The context members and the
    /// <c>device</c> alias are one <see cref="Device"/> over <paramref name="step"/> and <paramref name="screen"/>.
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
        var device = new Device(surface, held, step, screen);
        var bound = Live().BoundDevice;
        return new EngineExtension
        {
            Context = device,
            Metadata = new MobileMetadata(bound.DeviceId, bound.DeviceName, bound.Session),
            App = MobileApp.Create(step, Live, Current),
            Screen = (own, _, screenStep) => MobileScreenMembers.Create(own, screenStep, Live),
            Keyboard = (core, _, screenStep) => MobileKeyboard.Create(core, screenStep, Live),
            Aliases = new Dictionary<string, object> { [MobileEngine.FixtureName] = device },
        };
    }
}
