// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Electron;

/// <summary>
/// What the Electron handle adds over the test's context: the app's members on <c>context</c> (<see cref="ElectronContextMembers"/>), its versions in
/// <c>context.metadata</c> (<see cref="ElectronMetadata"/>), the deprecated <c>electron</c> fixture, and each screen's own members. Port of upstream's
/// <c>electronExtension</c> (<c>electron.ts</c>). .NET-only: the members record their calls as steps of the screen they are built over
/// (<see cref="EngineFixtureContext"/>) where upstream's take the <c>EngineStepFactory</c>.
/// </summary>
internal static class ElectronExtension
{
    /// <summary>Builds the extension of one handle: <paramref name="focused"/> is the screen the context's members act on, whichever window it shows.</summary>
    public static EngineExtension Create(
        ElectronSurface surface,
        EngineStepFactory step,
        Screen focused,
        string attemptId
    )
    {
        ArgumentNullException.ThrowIfNull(surface);
        ArgumentNullException.ThrowIfNull(step);
        ArgumentNullException.ThrowIfNull(focused);
        var electron = new Electron(surface, () => Over(focused, null, attemptId), E2EDefaults.ActionTimeout);
        return new EngineExtension
        {
            Context = new ElectronContextMembers(electron),
            Metadata = new ElectronMetadata(surface.Info),
            Aliases = new Dictionary<string, object> { [ElectronEngine.FixtureName] = electron },
            Screen = (screen, info, _) => ElectronScreenMembers.Create(surface, Over(screen, info.Id, attemptId)),
        };
    }

    /// <summary>The context one member call runs in: the screen's steps, with the operation of a fixture call read fresh on each call.</summary>
    private static EngineFixtureContext Over(Screen screen, string? screenId, string attemptId) =>
        new(
            screen,
            () =>
                OperationContext.Test with
                {
                    Timeout = E2EDefaults.ActionTimeout,
                    Screen = screenId,
                    Signal = screen.Steps?.PhaseSignal ?? default,
                },
            attemptId
        );
}
