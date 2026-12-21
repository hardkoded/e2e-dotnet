// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using Microsoft.Playwright;
using static E2E.Tests.ClosingPopup.ClosingPopupPage;

namespace E2E.Tests.ClosingPopup;

/// <summary>
/// Upstream's <c>describe('a browser that goes away while a check waits for its box')</c> (Chromium, over a Chrome the test hosts) and its
/// <c>describe.each</c> over Firefox and WebKit (<c>a $name browser that goes away while a check waits for its box</c>, which kills the browser's own
/// processes), in one theory. A row of a browser that is not installed returns at once, as upstream's <c>skipIf</c> skips it.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class ABrowserThatGoesAwayWhileACheckWaitsForItsBoxTests
{
    private const string Page =
        """<!doctype html><label><input type="checkbox" onclick="event.preventDefault(); fetch('/gone')">Gone</label>""";

    [Theory]
    [InlineData(BrowserName.Chromium)]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public async Task Fails_a_check_with_the_error_of_the_lost_browser_not_as_a_box_that_did_not_change(
        BrowserName browser
    )
    {
        if (!await InstalledAsync(browser) || OperatingSystem.IsWindows())
        {
            return;
        }

        var killed = 0;
        RemoteChrome? chrome = null;
        using var playwright = await Playwright.CreateAsync();
        var directory = Path.GetDirectoryName(
            browser == BrowserName.Firefox ? playwright.Firefox.ExecutablePath : playwright.Webkit.ExecutablePath
        )!;
        try
        {
            if (browser == BrowserName.Chromium)
            {
                chrome = await RemoteChrome.LaunchAsync();
            }

            using var site = await TinySite.StartAsync(async context =>
            {
                if (context.Request.Url!.AbsolutePath == "/gone")
                {
                    if (chrome is not null)
                    {
                        _ = chrome.DisposeAsync().AsTask();
                    }
                    else
                    {
                        killed += KillOwnBrowser(directory);
                    }
                }

                await TinySite.RespondAsync(context, Page);
            });
            await using var session = await StartSessionAsync(
                site,
                chrome is null
                    ? null
                    : new WebConnectOptions { CdpEndpoint = _ => Task.FromResult<CdpTarget>(chrome.Endpoint) },
                browser
            );
            await session.Screen.NavigateAsync("/");
            var error = await Assert.ThrowsAnyAsync<E2EException>(() =>
                session.Screen.GetByRole("checkbox", "Gone").CheckAsync()
            );
            Assert.Equal("ENGINE_FAILURE", error.Code);
            Assert.Contains("Target page, context or browser has been closed", error.Message, StringComparison.Ordinal);
            if (chrome is null)
            {
                Assert.True(killed > 0);
            }
        }
        finally
        {
            if (chrome is not null)
            {
                await chrome.DisposeAsync();
            }
        }
    }

    /// <summary>Kills the processes of this test's own process tree that run from <paramref name="home"/>; answers how many it killed.</summary>
    private static int KillOwnBrowser(string home)
    {
        var info = new System.Diagnostics.ProcessStartInfo("ps")
        {
            RedirectStandardOutput = true,
            UseShellExecute = false,
        };
        info.ArgumentList.Add("-axo");
        info.ArgumentList.Add("pid=,ppid=,command=");
        using var ps = System.Diagnostics.Process.Start(info)!;
        var output = ps.StandardOutput.ReadToEnd();
        ps.WaitForExit();
        var rows = new List<(int Pid, int Parent, string Command)>();
        foreach (var line in output.Split('\n'))
        {
            var match = System.Text.RegularExpressions.Regex.Match(line, @"^\s*(\d+)\s+(\d+)\s+(.*)$");
            if (match.Success)
            {
                rows.Add((int.Parse(match.Groups[1].Value), int.Parse(match.Groups[2].Value), match.Groups[3].Value));
            }
        }

        var homes = new List<string> { home };
        var resolved = Directory.ResolveLinkTarget(home, returnFinalTarget: true)?.FullName;
        if (resolved is not null)
        {
            homes.Add(resolved);
        }

        var ours = new HashSet<int> { Environment.ProcessId };
        for (var grown = true; grown; )
        {
            grown = false;
            foreach (var (pid, parent, _) in rows)
            {
                if (ours.Contains(parent) && ours.Add(pid))
                {
                    grown = true;
                }
            }
        }

        var killed = 0;
        foreach (var (pid, _, command) in rows)
        {
            if (!ours.Contains(pid) || !homes.Any(h => command.StartsWith(h, StringComparison.Ordinal)))
            {
                continue;
            }

            try
            {
                System.Diagnostics.Process.GetProcessById(pid).Kill();
                killed++;
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
            {
                // The process already exited.
                continue;
            }
        }

        return killed;
    }
}
