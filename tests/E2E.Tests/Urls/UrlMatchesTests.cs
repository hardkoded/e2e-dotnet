// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;

namespace E2E.Tests.Urls;

/// <summary>
/// The browser-level cases of upstream's <c>urlMatches</c>: they run <see cref="ScreenExpect.ToHaveURLAsync(string, bool?, TimeSpan?, CancellationToken)"/>
/// against the URL a real browser reports. The function itself is <c>Urls.UrlMatches</c>, tested in <see cref="UrlMatchesFunctionTests"/>.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class UrlMatchesTests
{
    private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(200);

    [Fact]
    public Task Resolves_relative_expected_strings_against_the_base_URL() =>
        AtAsync("/billing", async (screen, baseUrl) =>
        {
            await Expect.That(screen).ToHaveURLAsync("/billing", timeout: Short);
        });

    [Fact]
    public Task Compares_exactly_after_WHATWG_serialization() => AtAsync("/a", async (screen, baseUrl) =>
        {
            await Expect.That(screen).ToHaveURLAsync(baseUrl + "a/../a", timeout: Short);
            await Expect.That(screen).ToHaveURLAsync("/a/../a", timeout: Short);
            await screen.NavigateAsync("/a?x=1");
            await Expect.That(screen).Not.ToHaveURLAsync("/a", timeout: Short);
            await Expect.That(screen).ToHaveURLAsync("/a?x=1", timeout: Short);

            // The browser keeps what Uri would rewrite: the tilde it decoded, a space, and a non-ASCII letter encoded.
            await screen.NavigateAsync("/a%7Eb c/café");
            await Expect.That(screen).ToHaveURLAsync("/a~b c/café", timeout: Short);
            // WHATWG keeps an already percent-encoded unreserved character as written, so the encoded tilde is not the browser's URL.
            await Expect.That(screen).Not.ToHaveURLAsync("/a%7Eb%20c/caf%C3%A9", timeout: Short);
        });

    [Fact]
    public Task Tests_regexps_against_the_complete_serialized_URL() => AtAsync("/beta/board", async (screen, baseUrl) =>
        {
            await Expect.That(screen).ToHaveURLAsync(new Regex("beta"), timeout: Short);
            await Expect
                .That(screen)
                .ToHaveURLAsync(new Regex("^http://127\\.0\\.0\\.1:\\d+/beta/board$"), timeout: Short);
            await Expect.That(screen).Not.ToHaveURLAsync(new Regex("alpha"), timeout: Short);
        });

    [Fact]
    public Task IgnoreCase_folds_a_string_comparison_and_sets_or_clears_the_i_flag_of_a_regexp() =>
        AtAsync("/Billing", async (screen, baseUrl) =>
        {
            await Expect.That(screen).Not.ToHaveURLAsync("/billing", timeout: Short);
            await Expect.That(screen).ToHaveURLAsync("/billing", ignoreCase: true, timeout: Short);
            await Expect.That(screen).Not.ToHaveURLAsync("/billing", ignoreCase: false, timeout: Short);
            await Expect.That(screen).ToHaveURLAsync(new Regex("billing$"), ignoreCase: true, timeout: Short);
            await Expect.That(screen).ToHaveURLAsync(new Regex("billing$", RegexOptions.IgnoreCase), timeout: Short);
            await Expect
                .That(screen)
                .Not.ToHaveURLAsync(new Regex("billing$", RegexOptions.IgnoreCase), ignoreCase: false, timeout: Short);
        });

    private static async Task AtAsync(string path, Func<WindowScreen, string, Task> body)
    {
        using var site = await TinySite.StartAsync(
            "<!DOCTYPE html><html><head><title>Page</title></head><body></body></html>"
        );
        var session = await WebEngineTests.StartAsync(
            site,
            new ScriptedModel(_ => ModelResponses.Done("passed", "unused")),
            cache: null
        );
        await WebEngineTests.RunAsync(session, async () =>
        {
            await session.Screen.NavigateAsync(path);
            await body((WindowScreen)session.Screen, site.Url);
        });
    }
}
