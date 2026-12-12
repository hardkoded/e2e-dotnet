// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.RegularExpressions;
using E2E.Bidi.Install;
using E2E.Reports;

namespace E2E.Bidi;

/// <summary>
/// What the BiDi engine is given: its options, checked once at config load. The app under test is the target's <c>app</c> (<c>url</c>);
/// these options only say which browser the engine launches and how it reads pages. Port of upstream's <c>BidiOptions</c> in
/// <c>packages/bidi/src/options.ts</c>. Every optional value is null when left out, which stands for upstream's <c>undefined</c>.
/// </summary>
internal sealed record BidiOptions
{
    /// <summary>The browser to launch: Chromium (Chrome for Testing, through the chromium-bidi mapper) or Firefox. Default Chromium.</summary>
    public BrowserName? Browser { get; init; }

    /// <summary>
    /// The browser executable to launch instead of the pinned build the engine downloads: absolute, or relative to the project root.
    /// </summary>
    public string? ExecutablePath { get; init; }

    /// <summary>Extra command-line arguments for the browser.</summary>
    public IReadOnlyList<string>? Args { get; init; }

    /// <summary>The viewport of every attempt's tabs, in CSS pixels. Default 1280 by 720.</summary>
    public ViewportSize? Viewport { get; init; }

    /// <summary>The attribute <c>getByTestId</c> reads. Default <c>data-testid</c>.</summary>
    public string? TestIdAttribute { get; init; }

    /// <summary>
    /// How long the engine waits after an action the agent took before the agent observes again, in milliseconds. A test's own steps never
    /// wait: <c>expect</c> polls their outcome. Default 100. Upstream's <c>settle</c>, whose <c>false</c> is <see cref="Settle"/>.
    /// </summary>
    public int? SettleMilliseconds { get; init; }

    /// <summary>False skips the wait (upstream's <c>settle: false</c>). .NET-only split of the <c>number | false</c> union.</summary>
    public bool Settle { get; init; } = true;
}

/// <summary>The options with defaults applied. Upstream's <c>ResolvedBidiOptions</c>.</summary>
/// <param name="Browser">The browser to launch.</param>
/// <param name="ExecutablePath">The browser executable, or null for the pinned build.</param>
/// <param name="Args">Extra command-line arguments for the browser.</param>
/// <param name="Viewport">The viewport of every attempt's tabs.</param>
/// <param name="TestIdAttribute">The attribute <c>getByTestId</c> reads.</param>
/// <param name="SettleMs">The settle wait in milliseconds; 0 for none.</param>
internal sealed record ResolvedBidiOptions(
    BrowserName Browser,
    string? ExecutablePath,
    IReadOnlyList<string> Args,
    ViewportSize Viewport,
    string TestIdAttribute,
    int SettleMs
);

/// <summary>.NET-only holder name (C# has no free functions): the functions and constants of upstream's <c>options.ts</c>.</summary>
internal static partial class BidiOptionsResolver
{
    private const int DefaultSettleMs = 100;

    private static readonly ViewportSize s_defaultViewport = new() { Width = 1280, Height = 720 };

    /// <summary>The white space and line terminators ECMAScript's <c>trim</c> removes (U+0085 is not one).</summary>
    private static readonly char[] s_jsWhiteSpace =
    [
        '\t',
        '\n',
        '\v',
        '\f',
        '\r',
        ' ',
        '\u00A0',
        '\u1680',
        '\u2000',
        '\u2001',
        '\u2002',
        '\u2003',
        '\u2004',
        '\u2005',
        '\u2006',
        '\u2007',
        '\u2008',
        '\u2009',
        '\u200A',
        '\u2028',
        '\u2029',
        '\u202F',
        '\u205F',
        '\u3000',
        '\uFEFF',
    ];

    /// <summary>
    /// Checks the options and applies the defaults. Upstream's <c>resolveOptions</c>; <paramref name="windows"/> stands for
    /// <c>process.platform === 'win32'</c> (.NET-only: there is no platform to stub), and the host's when null.
    /// </summary>
    public static ResolvedBidiOptions ResolveOptions(BidiOptions? options, bool? windows = null)
    {
        var bag = options ?? new BidiOptions();

        // Only a missing value defaults: the type holds the 'chromium' or 'firefox' of upstream's union.
        var browser = bag.Browser ?? BrowserName.Chromium;
        if (!Enum.IsDefined(browser))
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"bidi({{ browser }}) is 'chromium' or 'firefox', not \"{((int)browser).ToString(CultureInfo.InvariantCulture)}\""
            );
        }

        if (bag.ExecutablePath is { } executablePath && TrimJs(executablePath) == "")
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "bidi({ executablePath }) takes the path of a browser executable"
            );
        }

        var args = bag.Args ?? [];
        if (args.Any(argument => argument is null))
        {
            throw new ConfigurationException("INVALID_CONFIG", "bidi({ args }) takes an array of strings");
        }

        var owned = args.Select(argument => OwnedArgument(argument, windows))
            .FirstOrDefault(reason => reason is not null);
        if (owned is not null)
        {
            throw new ConfigurationException("INVALID_CONFIG", $"bidi({{ args }}) {owned}");
        }

        var viewport = bag.Viewport ?? s_defaultViewport;
        if (!IsSize(viewport))
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "bidi({ viewport }) takes { width, height }, whole CSS pixels above 0"
            );
        }

        var testIdAttribute = bag.TestIdAttribute ?? "data-testid";
        if (!AttributeName().IsMatch(testIdAttribute))
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "bidi({ testIdAttribute }) takes an attribute name, such as \"data-testid\""
            );
        }

        if (bag.SettleMilliseconds is < 0)
        {
            throw new ConfigurationException("INVALID_CONFIG", "bidi({ settle }) takes milliseconds, or false");
        }

        return new ResolvedBidiOptions(
            browser,
            bag.ExecutablePath,
            [.. args],
            new ViewportSize { Width = viewport.Width, Height = viewport.Height },
            testIdAttribute,
            bag.Settle ? bag.SettleMilliseconds ?? DefaultSettleMs : 0
        );
    }

    /// <summary>Whether a value is a size of whole CSS pixels above 0. Upstream's <c>isSize</c>.</summary>
    public static bool IsSize(ViewportSize? value) => value is { Width: > 0, Height: > 0 };

    /// <summary>
    /// Why the engine refuses an argument it owns, or null: the profile every launch gets fresh, the endpoint it drives the browser
    /// through, and headless mode. Both browsers read a switch after one dash or two, Firefox in any case; on Windows Chromium also reads
    /// <c>/</c> as the prefix and folds the case, and trims U+0085 (NEXT LINE), which <c>trim()</c> keeps. Upstream's <c>ownedArgument</c>.
    /// </summary>
    private static string? OwnedArgument(string argument, bool? windows)
    {
        var trimmed = windows ?? OperatingSystem.IsWindows() ? WindowsTrim(argument) : TrimJs(argument);
        if (trimmed.StartsWith('/') && (windows ?? OperatingSystem.IsWindows()))
        {
            trimmed = "-" + trimmed[1..];
        }

        if (ProfileSwitch().IsMatch(trimmed))
        {
            return $"must not set {argument}: the engine launches every browser on a fresh profile of its own";
        }

        if (EndpointSwitch().IsMatch(trimmed))
        {
            return $"must not set {argument}: the engine opens the endpoint it drives the browser through itself";
        }

        return HeadlessSwitch().IsMatch(trimmed)
            ? $"must not set {argument}: run with --headed to see the browser"
            : null;
    }

    private static string TrimJs(string value) => value.Trim(s_jsWhiteSpace);

    /// <summary>
    /// Trims white space and U+0085 from both ends, by index: a regex with an end anchor retries from every position of a long run inside
    /// the argument. Upstream's <c>windowsTrim</c>.
    /// </summary>
    private static string WindowsTrim(string argument)
    {
        var start = 0;
        var end = argument.Length;
        while (start < end && IsBlank(argument[start]))
        {
            start += 1;
        }

        while (end > start && IsBlank(argument[end - 1]))
        {
            end -= 1;
        }

        return argument[start..end];
    }

    private static bool IsBlank(char character) =>
        character == '\u0085' || Array.IndexOf(s_jsWhiteSpace, character) >= 0;

    [GeneratedRegex(
        @"^--?(user-data-dir|profile)(=|\z)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        2000
    )]
    private static partial Regex ProfileSwitch();

    [GeneratedRegex(
        @"^--?remote-debugging-(port|pipe)(=|\z)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        2000
    )]
    private static partial Regex EndpointSwitch();

    [GeneratedRegex(@"^--?(headless|no-headless)(=|\z)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 2000)]
    private static partial Regex HeadlessSwitch();

    [GeneratedRegex(@"^[A-Za-z_:][-A-Za-z0-9_:.]*\z", RegexOptions.CultureInvariant, 2000)]
    private static partial Regex AttributeName();
}
