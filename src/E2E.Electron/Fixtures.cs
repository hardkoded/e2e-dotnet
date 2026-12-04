// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Electron;

/// <summary>
/// Which window <c>electron.window</c> finds: the first whose title (the document's or the OS window's) and URL match, a string exactly or
/// a regular expression. Upstream's <c>WindowMatcher</c> in <c>fixtures.ts</c>; upstream's <c>string | RegExp</c> is the port's
/// <see cref="TextMatch"/>, which converts implicitly from both.
/// </summary>
public sealed record WindowMatcher
{
    /// <summary>The title to match.</summary>
    public TextMatch? Title { get; init; }

    /// <summary>The URL to match.</summary>
    public TextMatch? Url { get; init; }
}

/// <summary>What <c>electron.launch</c> adds to the target's own launch arguments and the engine's <c>env</c>. Upstream's <c>ElectronLaunchOptions</c>.</summary>
public sealed record ElectronLaunchOptions
{
    /// <summary>Arguments after the target's <c>app.launchArguments</c>: the app's own switches and Chromium's.</summary>
    public IReadOnlyList<string>? LaunchArguments { get; init; }

    /// <summary>Variables over the engine's <c>env</c>. Never <c>ELECTRON_RUN_AS_NODE</c> or <c>NODE_OPTIONS</c>.</summary>
    public IReadOnlyDictionary<string, string>? Env { get; init; }

    /// <summary>The directory the app's process starts in, over the engine's <c>cwd</c>: absolute, or relative to the project root.</summary>
    public string? Cwd { get; init; }

    /// <summary>How long the launch may take. Default: the test's timeout.</summary>
    public TimeSpan? Timeout { get; init; }
}

/// <summary>What a session on an <see cref="ElectronEngine"/> holds beside <c>Screen</c> and <c>App</c>: the <see cref="Electron"/> fixture. Upstream's <c>ElectronFixtures</c>.</summary>
public sealed class ElectronFixtures
{
    internal ElectronFixtures(Electron electron) => Electron = electron;

    /// <summary>What a test asks of the Electron app itself: its windows, input, the main process.</summary>
    public Electron Electron { get; }
}
