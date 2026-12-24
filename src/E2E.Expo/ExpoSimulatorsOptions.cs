// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Expo;

/// <summary>What <see cref="ExpoSimulators"/> takes: the Expo project, the app each simulator starts with, and the simulator itself.</summary>
public sealed record ExpoSimulatorsOptions
{
    /// <summary>
    /// The Expo project the sessions belong to: its id, not its slug. Absent, <c>extra.eas.projectId</c> of the app
    /// config in the project root, the id <c>eas init</c> writes: <c>app.json</c> or <c>app.config.json</c> as written,
    /// a dynamic <c>app.config.ts</c> or <c>.js</c> as the project's <c>expo config</c> evaluates it.
    /// </summary>
    public string? ProjectId { get; init; }

    /// <summary>
    /// A build from Expo Build that Expo installs and launches on every simulator before the session is ready: a simulator build
    /// (<c>ios.simulator: true</c>) or an APK. Pair it with the target's bundle id and leave its build path out.
    /// </summary>
    public string? BuildId { get; init; }

    /// <summary>URL of an app archive Expo downloads and installs in place of a build from Expo Build; excludes <see cref="BuildId"/>.</summary>
    public string? ApplicationArchiveUrl { get; init; }

    /// <summary>Simulator to start: an iOS device name or UDID (<c>iPhone 17 Pro</c>), or an Android AVD hardware profile (<c>pixel_9</c>). Absent, Expo picks.</summary>
    public string? Device { get; init; }

    /// <summary>
    /// Android system image package the emulator boots, as <c>sdkmanager</c> names it
    /// (<c>system-images;android-36;google_apis;x86_64</c>). Android only: a lease for an iOS target fails. Absent, Expo picks.
    /// </summary>
    public string? SystemImage { get; init; }

    /// <summary>
    /// Minutes without an agent-device command after which Expo stops the session. A non-negative integer; zero omits the idle limit. Defaults to 10, or one less than
    /// <see cref="MaxDurationMinutes"/> when that is shorter, since Expo wants it below the duration. A session still
    /// queued once another session of the run has been ready for that one's limit fails the lease: Expo is stopping that one.
    /// </summary>
    public int? MaxIdleTimeMinutes { get; init; }

    /// <summary>Non-negative integer minutes a session may run once ready before Expo stops it. Absent, the account's cap: 40, or 115 on a high-priority plan.</summary>
    public int? MaxDurationMinutes { get; init; }

    /// <summary>
    /// The agent-device version Expo starts the session's daemon at. Defaults to the one this engine pins, so the remote
    /// daemon answers as the engine's client expects; Expo otherwise starts the latest.
    /// </summary>
    public string? AgentDeviceVersion { get; init; }

    /// <summary>Tags on every session, beside the run's own; Expo stores them lowercased.</summary>
    public IReadOnlyList<string> Tags { get; init; } = [];
}
