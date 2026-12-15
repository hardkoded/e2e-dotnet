// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using BidiTestbed.E2ETests.Fixtures;

namespace BidiTestbed.E2ETests.Console;

/// <summary>Upstream's <c>describe('console output of the page')</c> of the testbed's <c>console.e2e.ts</c> (<c>apps/testbed/tests/console.e2e.ts</c>), which its bidi config runs.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Bidi")]
public sealed class ConsoleOutputOfThePageTests : TestbedTest
{
    /// <summary>The testbed's <c>content(html)</c>: a path that serves <paramref name="html"/>.</summary>
    private static string Content(string html) =>
        "/content?html="
        + Convert.ToBase64String(Encoding.UTF8.GetBytes(html)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static readonly string Logger = Content(
        """
        <title>Console</title>
        <button onclick="console.log('state', { a: 1 }); console.log('%cstack', 'color: red', 'extra'); console.log('https://example.com/%d0%bf'); document.getElementById('status').textContent = 'Logged'; throw new Error('page boom')">Log</button>
        <p id="status" role="status">Idle</p>
        """
    );

    [Fact]
    public async Task Keeps_the_browser_open_after_console_calls_with_more_or_fewer_arguments_than_format_specifiers()
    {
        await BidiContext.GotoAsync(Logger);
        await Screen.GetByRole("button", "Log").TapAsync();
        await Expect.That(Screen.GetByRole("status")).ToHaveTextAsync("Logged");

        await BidiContext.GotoAsync(Logger);
        await Expect.That(Screen.GetByRole("status")).ToHaveTextAsync("Idle");
    }
}
