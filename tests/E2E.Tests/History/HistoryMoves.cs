// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;
using Microsoft.Playwright;

namespace E2E.Tests.History;

/// <summary>
/// The helpers of upstream's <c>describe('history moves')</c> (<c>packages/web/tests/integration/history.test.ts</c>): each test runs in a
/// fresh attempt, as upstream's <c>attempt</c> opens and closes a handle.
/// </summary>
internal static class HistoryMoves
{
    /// <summary>Upstream's <c>operation()</c>: a test step with a 30-second budget.</summary>
    public static readonly OperationContext Operation = OperationContext.Test with
    {
        Timeout = TimeSpan.FromSeconds(30),
    };

    private static readonly CancellationToken None = CancellationToken.None;

    public static async Task WithAttemptAsync(Func<TinySite, Browser, IEngineSession, Task> body)
    {
        using var app = await FixtureApp.StartAsync();
        await WithAttemptAsync(app, body);
    }

    /// <summary>A fresh attempt in <paramref name="name"/>; a browser that is not installed runs nothing, as the other Firefox tests do.</summary>
    public static async Task WithAttemptAsync(BrowserName name, Func<TinySite, Browser, IEngineSession, Task> body)
    {
        using var playwright = await Playwright.CreateAsync();
        var browserType = name switch
        {
            BrowserName.Firefox => playwright.Firefox,
            BrowserName.Webkit => playwright.Webkit,
            _ => null,
        };
        if (browserType is not null && !File.Exists(browserType.ExecutablePath))
        {
            return;
        }

        using var app = await FixtureApp.StartAsync();
        await WithAttemptAsync(app, body, name);
    }

    public static async Task WithAttemptAsync(
        TinySite app,
        Func<TinySite, Browser, IEngineSession, Task> body,
        BrowserName name = BrowserName.Chromium
    )
    {
        await using var session = await new WebEngineAdapter(
            new WebEngineOptions { Headless = true, BrowserName = name }
        ).StartAsync(new EngineStartOptions { BaseUrl = app.Url, ActionTimeout = TimeSpan.FromSeconds(30) }, None);
        var browser = new Browser(
            E2E.Engine.EngineSession.Unwrap(session) as IBrowserSession,
            "web",
            app.Url,
            Directory.GetCurrentDirectory(),
            TimeSpan.FromSeconds(30),
            TimeSpan.FromSeconds(5),
            () => None,
            () => { },
            new SoftFailures()
        );
        await body(app, browser, session);
    }

    /// <summary>Upstream's <c>inPage</c>: runs <paramref name="script"/> in the shown page as an expression that returns null.</summary>
    public static async Task InPageAsync(Browser browser, string script)
    {
        await browser.EvaluateAsync<JsonElement?>($"() => {{ {script}; return null; }}");
    }

    /// <summary>Upstream's <c>atFirstEntry</c>: goes to <c>/</c>, walks back when a fresh tab keeps <c>about:blank</c>, and returns the URL.</summary>
    public static async Task<string> AtFirstEntryAsync(Browser browser)
    {
        await browser.GotoAsync("/");
        if (await browser.EvaluateAsync<int>("() => history.length") > 1)
        {
            await browser.BackAsync();
        }
        return await browser.UrlAsync();
    }

    public static Task KeepReplacingStateAsync(Browser browser) =>
        InPageAsync(browser, "setInterval(() => history.replaceState(history.state, ''), 16)");

    /// <summary>Polls <paramref name="read"/> until it returns <paramref name="expected"/>, for up to five seconds, and returns the last read (upstream's <c>expect.poll</c>).</summary>
    public static async Task<string> PollAsync(Func<Task<string>> read, string expected)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
        var value = await read();
        while (value != expected && DateTime.UtcNow < deadline)
        {
            await Task.Delay(50);
            value = await read();
        }
        return value;
    }

    /// <summary>Upstream's <c>focusOpened</c>: runs <paramref name="trigger"/> and makes the tab it opened the shown one.</summary>
    public static async Task FocusOpenedAsync(IEngineSession session, Func<Task> trigger)
    {
        var before = (await session.ScreensAsync(OperationContext.Test, None))
            .Select(screen => screen.Id)
            .ToHashSet(StringComparer.Ordinal);
        await trigger();
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (true)
        {
            var opened = (await session.ScreensAsync(OperationContext.Test, None)).FirstOrDefault(screen =>
                !before.Contains(screen.Id)
            );
            if (opened is not null)
            {
                await session.ActivateScreenAsync(opened.Id, OperationContext.Test, None);
                return;
            }
            if (DateTime.UtcNow > deadline)
            {
                throw new Xunit.Sdk.XunitException("no tab opened");
            }
            await Task.Delay(50);
        }
    }

    /// <summary>The failure of a call upstream asserts with <c>rejects</c>.</summary>
    public static async Task<E2EException> FailureOfAsync(Func<Task> call)
    {
        try
        {
            await call();
        }
        catch (E2EException error)
        {
            return error;
        }
        throw new Xunit.Sdk.XunitException("expected the call to fail");
    }

    /// <summary>Upstream's <c>NO_PAGE_BEFORE</c> / <c>NO_PAGE_AFTER</c>.</summary>
    public static void AssertNoPage(E2EException error, string direction)
    {
        Assert.Equal("NOT_ACTIONABLE", error.Code);
        Assert.Equal($"the tab has no page to go {direction} to", error.Message);
    }
}
