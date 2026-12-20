// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using Microsoft.Playwright;
using static E2E.Tests.ConsoleMessages.ConsoleMessagesAndUncaughtErrorsTests;

namespace E2E.Tests.ConsoleMessages;

/// <summary>
/// Upstream's <c>describe.each(extraBrowsers)('console messages and uncaught errors in $name')</c>
/// (<c>packages/web/tests/integration/console-messages.test.ts</c>): Firefox and WebKit run where Playwright's builds are installed; without one the
/// test returns at once, as upstream's <c>it.skipIf(!installed)</c> skips it.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class ConsoleMessagesAndUncaughtErrorsInTests
{
    private static async Task<bool> InstalledAsync(BrowserName name)
    {
        using var playwright = await Playwright.CreateAsync();
        return name switch
        {
            BrowserName.Firefox => File.Exists(playwright.Firefox.ExecutablePath),
            BrowserName.Webkit => File.Exists(playwright.Webkit.ExecutablePath),
            _ => true,
        };
    }

    [Theory]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public async Task Reports_each_console_message_with_its_level_and_location_and_each_thrown_error_and_rejection(
        BrowserName name
    )
    {
        if (!await InstalledAsync(name))
        {
            return;
        }

        await using var opened = await StartAsync(browser: name);
        await opened.GotoAsync("/console");
        await opened.GotoAsync("/page-errors");
        var first = (await opened.ScreensAsync())[0];

        await PollAsync(() => opened.Errors.Count >= 2);

        var console = opened.Console.Select(entry => (entry.Level, entry.Text)).ToArray();
        foreach (
            var expected in new (AppLogLevel Level, string Text)[]
            {
                (AppLogLevel.Info, "ready"),
                (AppLogLevel.Warning, "slow"),
                (AppLogLevel.Error, "broken 42"),
                (AppLogLevel.Debug, "details"),
            }
        )
        {
            Assert.Contains(expected, console);
        }

        var ready = Assert.Single(opened.Console, entry => entry.Text == "ready");
        Assert.Equal($"{opened.Url}/console", ready.Location!.Url);
        Assert.Equal(5, ready.Location!.Line);

        var errors = opened
            .Errors.Select(entry => (Name: entry.Error?.Name ?? "", Message: entry.Error?.Message ?? ""))
            .OrderBy(pair => pair.Name, StringComparer.Ordinal)
            .ThenBy(pair => pair.Message, StringComparer.Ordinal)
            .ToArray();
        (string Name, string Message)[] expectedErrors =
            name == BrowserName.Webkit
                ? [("TypeError", "thrown"), ("Unhandled Promise Rejection", "Error: rejected")]
                : [("Error", "rejected"), ("TypeError", "thrown")];
        Assert.Equal(expectedErrors, errors);

        Assert.All(opened.Entries, entry =>
        {
            Assert.Equal(first.Id, entry.ScreenId);
            Assert.True(entry.FirstScreen);
        });
    }

    [Theory]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public async Task Reports_a_thrown_string_with_a_colon_as_its_whole_text(BrowserName name)
    {
        if (!await InstalledAsync(name))
        {
            return;
        }

        await using var opened = await StartAsync(browser: name);
        await opened.GotoAsync("/thrown-values");

        await PollAsync(() => Messages(opened.Errors).Contains("token:hunter2"));
        Assert.Contains("token:hunter2", Messages(opened.Errors));
    }
}
