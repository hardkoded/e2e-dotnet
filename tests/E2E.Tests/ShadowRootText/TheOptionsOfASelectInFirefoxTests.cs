// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Engine;
using Microsoft.Playwright;

namespace E2E.Tests.ShadowRootText;

/// <summary>
/// <c>describe.skipIf((await installedExecutable('firefox', process.env, false)) === false)('the options of a select, in Firefox')</c> of
/// upstream's <c>packages/web/tests/integration/shadow-root-text.test.ts</c>. Without Firefox installed the test returns at once, as
/// upstream's <c>skipIf</c> skips it.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class TheOptionsOfASelectInFirefoxTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    private static LocatorExpression ByTestId(string value) => new() { Kind = "testid", Value = value };

    [Fact]
    public async Task Reads_them_inside_a_label_as_Chromium_does_with_and_without_an_open_root_beside_the_select_and_not_when_the_select_is_hidden()
    {
        using var playwright = await Playwright.CreateAsync();
        if (!File.Exists(playwright.Firefox.ExecutablePath))
        {
            return;
        }

        using var site = await FixtureApp.StartAsync();
        await using var session = await WebSemanticsTests.OpenAsync(
            site.Url + "/login",
            new WebEngineOptions { BrowserName = BrowserName.Firefox, Headless = true }
        );
        var page = WebEngineAdapter.SurfaceOf(session)!.Page();
        await page.SetContentAsync(TextAnOpenShadowRootRendersTests.Page);

        async Task<List<string>> TextsAsync(LocatorExpression expression) =>
            (await session.LocateAsync(expression, Timeout, CancellationToken.None))
                .Select(node => Regex.Replace(node.Text ?? "", "\\s+", " ").Trim())
                .ToList();

        Assert.Equal(["Plan Standard $4.00"], await TextsAsync(ByTestId("plan")));
        Assert.Equal(["Plan Standard"], await TextsAsync(ByTestId("plain-plan")));
        Assert.Equal(["Plan $4.00"], await TextsAsync(ByTestId("hidden-plan")));
        Assert.Equal(["Plan"], await TextsAsync(ByTestId("hidden-plain-plan")));
    }
}
