// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Bidi.Install;

namespace E2E.Bidi;

/// <summary>
/// What <c>context.metadata</c> reads on a bidi target. Upstream's <c>BidiMetadata</c> in <c>packages/bidi/src/fixtures.ts</c>.
/// </summary>
/// <param name="Browser">The browser the engine launched: the <c>bidi({ browser })</c> value.</param>
/// <param name="Version">The version the running browser reports.</param>
internal sealed record BidiMetadata(BrowserName Browser, string Version);

/// <summary>The options of an <c>expect(context)</c> matcher: how long it polls. Upstream's inline <c>{ timeout }</c> option bag.</summary>
internal record BidiExpectOptions
{
    /// <summary>How long to poll, instead of the assertion timeout.</summary>
    public TimeSpan? Timeout { get; init; }
}

/// <summary>The options of <c>toHaveURL</c>. Upstream's inline <c>{ ignoreCase, timeout }</c> option bag.</summary>
internal sealed record BidiUrlExpectOptions : BidiExpectOptions
{
    /// <summary>Compares a string case-insensitively and adds the <c>i</c> flag to a regular expression; <c>false</c> removes it.</summary>
    public bool? IgnoreCase { get; init; }
}

/// <summary>
/// The <c>expect(context)</c> matchers. Upstream's <c>BidiBrowserExpectation</c> in <c>fixtures.ts</c>; the C# name takes the interface prefix.
/// </summary>
internal interface IBidiBrowserExpectation
{
    /// <summary>Inverts the matcher.</summary>
    IBidiBrowserExpectation Not { get; }

    /// <summary>Waits for the current URL to match.</summary>
    Task ToHaveUrlAsync(TextMatch expected, BidiUrlExpectOptions? options = null);

    /// <summary>Waits for the current title to match.</summary>
    Task ToHaveTitleAsync(TextMatch expected, BidiExpectOptions? options = null);

    /// <summary>Waits for the target's <c>class</c> attribute to match: a string is the whole normalized class list, a regular expression is tested against it.</summary>
    Task ToHaveClassAsync(Locator target, TextMatch expected, BidiExpectOptions? options = null);
}
