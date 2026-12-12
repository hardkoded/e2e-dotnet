// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Mobile;

/// <summary>
/// What a session on a <see cref="MobileEngineAdapter"/> holds beside <c>Screen</c> and <c>App</c>: the <see cref="Device"/> fixture. Read it from
/// <see cref="Session{TFixtures}.Fixtures"/> on a host launched through <see cref="Launch.LaunchAsync{TFixtures}"/>. Upstream's <c>MobileFixtures</c>
/// (<c>mobile/fixtures.ts</c>).
/// </summary>
public sealed class MobileFixtures
{
    internal MobileFixtures(Device device)
    {
#pragma warning disable CS0618 // The fixture holds the deprecated alias for the tests that still read it.
        Device = device;
#pragma warning restore CS0618
    }

    /// <summary>The deprecated <c>device</c> fixture: deterministic device management for the session. Use the context, which has the same members flat on it.</summary>
    [Obsolete("Use the context, which has the same members flat on it.")]
    public Device Device { get; }
}
