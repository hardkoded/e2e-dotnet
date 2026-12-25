// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Text.Json;
using E2E.Engine;

namespace E2E.Tests.ChromiumFoundation;

/// <summary>Upstream's tests outside any <c>describe</c> in <c>packages/web/tests/unit/chromium-foundation.test.ts</c>.</summary>
[Collection(BrowserCollection.Name)]
public sealed class ChromiumFoundationTests
{
    [Fact]
    public async Task Reports_history_changes_during_script_startup_after_the_engine_navigation_committed()
    {
        using var site = await TinySite.StartAsync(async context =>
        {
            if (context.Request.Url!.AbsolutePath == "/script.js")
            {
                context.Response.ContentType = "text/javascript";
                context.Response.ContentLength64 = 0;
                context.Response.Close();
                return;
            }

            await TinySite.RespondAsync(
                context,
                """
                <script async src="/script.js"></script>
                      <script>window.onload = () => history.replaceState({}, '', '/ready');</script>
                """
            );
        });
        var origin = site.Url.TrimEnd('/');
        var events = new ConcurrentQueue<string>();
        await using var session = await new WebEngineAdapter(headless: true).StartAsync(
            new EngineStartOptions { BaseUrl = site.Url, Navigation = events.Enqueue },
            CancellationToken.None
        );
        await session.OpenAsync(origin, CancellationToken.None);
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (events.IsEmpty && DateTime.UtcNow < deadline)
        {
            await Task.Delay(25);
        }

        Assert.Equal([$"navigated to {origin}/ready"], events);
    }

    [Fact]
    public void Formats_special_console_values_and_separates_exception_stacks_from_their_message()
    {
        var args = JsonSerializer.SerializeToElement(
            new object[]
            {
                new { type = "number", unserializableValue = "-0" },
                new { type = "undefined" },
                new { type = "object", subtype = "null" },
            }
        );
        Assert.Equal("-0 undefined null", ConsoleTexts.ConsoleText(args.EnumerateArray()));

        const string stack = "TypeError: boom\n    at fn (app.js:1:2)";
        var entry = ConsoleTexts.ExceptionEvent(
            JsonSerializer.SerializeToElement(
                new
                {
                    exceptionId = 1,
                    text = "Uncaught",
                    lineNumber = 0,
                    columnNumber = 1,
                    exception = new
                    {
                        type = "object",
                        subtype = "error",
                        description = stack,
                    },
                }
            )
        );
        Assert.Equal(AppLogSource.Error, entry.Source);
        Assert.Equal(new ErrorParts("TypeError", "boom", stack), entry.Error);
    }
}
