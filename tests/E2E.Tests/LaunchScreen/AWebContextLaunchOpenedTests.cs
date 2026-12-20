// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Net;
using E2E.Engine;
using Microsoft.Playwright;

namespace E2E.Tests.LaunchScreen;

/// <summary>
/// A web context a launch opened. Ported from upstream <c>launch-screen.test.ts</c>: only the navigations without a document; the port has
/// no <c>launch()</c>, so the screen opens on a test session of the web engine.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class AWebContextLaunchOpenedTests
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

    // Firefox and WebKit run where Playwright's builds are installed; without one the test returns at once, as upstream's
    // `it.runIf(available)` skips it.
    [Theory]
    [InlineData(BrowserName.Chromium)]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public async Task Reports_navigations_without_a_document_as_test_failures_in(BrowserName browser)
    {
        if (!await InstalledAsync(browser))
        {
            return;
        }

        using var site = await TinySite.StartAsync(async context =>
        {
            switch (context.Request.Url!.AbsolutePath)
            {
                case "/empty":
                    context.Response.StatusCode = 204;
                    context.Response.Close();
                    break;
                case "/download":
                    context.Response.AddHeader("Content-Disposition", "attachment; filename=\"report.csv\"");
                    await TinySite.RespondAsync(context, "a,b");
                    break;
                default:
                    await TinySite.RespondAsync(context, "<!DOCTYPE html><html><body>home</body></html>");
                    break;
            }
        });
        await using var session = await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                EngineHandle = EngineHandleAdapter.ToHandle(
                    new WebEngine(new WebEngineOptions { Headless = true, BrowserName = browser })
                ),
                Model = new ScriptedModel(_ => throw new InvalidOperationException("no model call expected")),
                BaseUrl = site.Url,
                TestTitle = "a web context launch() opened",
            }
        );
        await session.Screen.NavigateAsync("/");
        var empty = await Assert.ThrowsAsync<TestException>(() => session.Screen.NavigateAsync("/empty"));
        Assert.Equal("ACTION_FAILED", empty.Code);
        var download = await Assert.ThrowsAsync<TestException>(() => session.Screen.NavigateAsync("/download"));
        Assert.Equal("ACTION_FAILED", download.Code);
        session.Complete(null);
    }
}
