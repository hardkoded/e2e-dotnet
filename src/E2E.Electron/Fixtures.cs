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

/// <summary>The options of an <c>expect(electron)</c> matcher: how long it polls. Upstream's inline <c>{ timeout }</c> option bag.</summary>
public record ElectronExpectOptions
{
    /// <summary>How long to poll, instead of the assertion timeout. Zero polls until the step's own end.</summary>
    public TimeSpan? Timeout { get; init; }
}

/// <summary>The options of <c>toHaveURL</c>. Upstream's inline <c>{ ignoreCase, timeout }</c> option bag.</summary>
public sealed record ElectronUrlExpectOptions : ElectronExpectOptions
{
    /// <summary>Whether the comparison ignores case.</summary>
    public bool? IgnoreCase { get; init; }
}

/// <summary>
/// What <c>expect(electron)</c> asserts of the active window, each polled until the assertion timeout or <c>Timeout</c>. Upstream's
/// <c>ElectronExpectation</c> in <c>fixtures.ts</c>; the C# name takes the interface prefix.
/// </summary>
public interface IElectronExpectation
{
    /// <summary>The same matchers, negated.</summary>
    IElectronExpectation Not { get; }

    /// <summary>The window's URL: a string is an absolute URL, compared as one; a regular expression is tested against it.</summary>
    Task ToHaveUrlAsync(TextMatch expected, ElectronUrlExpectOptions? options = null);

    /// <summary>The window's title, the document's or else the OS window's.</summary>
    Task ToHaveTitleAsync(TextMatch expected, ElectronExpectOptions? options = null);

    /// <summary>The <c>class</c> attribute of the one node <paramref name="target"/> matches: a string is the whole class list, a regular expression is tested against it.</summary>
    Task ToHaveClassAsync(Locator target, TextMatch expected, ElectronExpectOptions? options = null);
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

/// <summary>What a session on an <see cref="ElectronEngineAdapter"/> holds beside <c>Screen</c> and <c>App</c>: the <see cref="Electron"/> fixture. Upstream's <c>ElectronFixtures</c>.</summary>
public sealed class ElectronFixtures
{
    internal ElectronFixtures(Electron electron) => Electron = electron;

    /// <summary>What a test asks of the Electron app itself: its windows, input, the main process.</summary>
    public Electron Electron { get; }
}
