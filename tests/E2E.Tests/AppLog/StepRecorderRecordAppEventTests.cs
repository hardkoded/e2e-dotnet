// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.StepRecorderKit;

namespace E2E.Tests.AppLog;

/// <summary>
/// Upstream's <c>describe('StepRecorder.recordAppEvent')</c> (<c>tests/unit/app-log.test.ts</c>): what the app logged is checked at the
/// session seam and waits for a step recorder to take it. A log line goes to the attempt's app log with the step that was running,
/// else the last one, redacted and bounded; where the app went is an event of that step.
/// </summary>
public sealed class StepRecorderRecordAppEventTests
{
    private static readonly AppLogEntry Error = new(AppLogSource.Console, AppLogLevel.Error, "boom");

    private static AppEvent Log(AppLogEntry entry) => new AppEvent.Log(entry);

    [Fact]
    public async Task Keeps_a_line_with_the_running_step_a_late_one_with_the_last_step_and_an_early_one_with_none()
    {
        var steps = new StepRecorder("attempt");
        steps.RecordAppEvent(
            Log(new AppLogEntry(AppLogSource.Network, AppLogLevel.Warning, "GET /favicon.ico 404")),
            DateTimeOffset.Parse("2026-01-01T00:00:00.000Z")
        );
        await steps.RunAsync(StepKind.App, "app.open", "/", () =>
        {
            steps.RecordAppEvent(Log(Error));
            return Task.CompletedTask;
        });
        steps.RecordAppEvent(
            Log(new AppLogEntry(AppLogSource.Error, AppLogLevel.Error, "TypeError:   x\n  is undefined"))
        );

        Assert.Equal(
            [
                (AppLogSource.Network, AppLogLevel.Warning, "GET /favicon.ico 404", (int?)null),
                (AppLogSource.Console, AppLogLevel.Error, "boom", 0),
                (AppLogSource.Error, AppLogLevel.Error, "TypeError: x is undefined", 0),
            ],
            steps.AppLog().Select(entry => (entry.Source, entry.Level, entry.Text, entry.Step))
        );
        Assert.Empty(steps.All()[0].Events);
    }

    [Fact]
    public async Task Keeps_a_line_made_inside_a_running_step_with_that_step_though_a_later_one_started_since()
    {
        var steps = new StepRecorder("attempt");
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = steps.RunAsync(StepKind.App, "app.open", "/", async () =>
        {
            await held.Task;
            steps.RecordAppEvent(Log(Error));
        });
        var second = steps.RunAsync(StepKind.Screen, "screen.tap", "Save", () => Task.CompletedTask);
        await second;
        held.SetResult();
        await first;

        Assert.Equal([0], steps.AppLog().Select(entry => entry.Step));
    }

    [Fact]
    public async Task Redacts_a_line_before_cutting_it_to_the_report_bound_and_counts_errors_and_info_apart_against_their_caps()
    {
        var steps = new StepRecorder(
            "attempt",
            new StepRecorderOptions { Redact = text => text.Replace("hunter2", "[secret]", StringComparison.Ordinal) }
        );
        await steps.RunAsync(StepKind.App, "app.open", "/", () =>
        {
            steps.RecordAppEvent(
                Log(new AppLogEntry(AppLogSource.Console, AppLogLevel.Error, new string('x', 295) + "hunter2 and more"))
            );
            for (var index = 0; index < 300; index++)
            {
                steps.RecordAppEvent(Log(Error));
            }

            for (var index = 0; index < 150; index++)
            {
                steps.RecordAppEvent(Log(new AppLogEntry(AppLogSource.Console, AppLogLevel.Info, $"tick {index}")));
            }

            return Task.CompletedTask;
        });

        var logged = steps.AppLog();
        Assert.Equal(200, logged.Count(entry => entry.Level == AppLogLevel.Error));
        Assert.Equal(100, logged.Count(entry => entry.Level == AppLogLevel.Info));
        Assert.Equal(new string('x', 295) + "[sec…", logged[0].Text);
    }

    [Fact]
    public async Task Tells_where_the_app_went_under_the_running_step_and_one_before_the_first_step_under_it()
    {
        var steps = new StepRecorder("attempt");
        steps.RecordAppEvent(new AppEvent.Navigation("navigated to /login"));
        await steps.RunAsync(StepKind.App, "app.open", "/", () =>
        {
            steps.RecordAppEvent(
                new AppEvent.Navigation("the app opened a new tab at /help; the test stays on its page")
            );
            return Task.CompletedTask;
        });

        Assert.Equal(
            [
                (StepEventKind.Navigation, "navigated to /login"),
                (StepEventKind.Navigation, "the app opened a new tab at /help; the test stays on its page"),
            ],
            steps.All()[0].Events.Select(item => (item.Kind, item.Detail))
        );
        Assert.Empty(steps.AppLog());
    }

    [Fact]
    public async Task Holds_no_more_navigations_before_the_first_step_than_a_step_takes_events()
    {
        var steps = new StepRecorder("attempt", new StepRecorderOptions { MaxEventsPerStep = 3 });
        for (var index = 0; index < 10; index++)
        {
            steps.RecordAppEvent(new AppEvent.Navigation($"navigated to /{index}"));
        }

        await steps.RunAsync(StepKind.App, "app.open", "/", () => Task.CompletedTask);

        Assert.Equal(
            ["navigated to /0", "navigated to /1", "navigated to /2"],
            steps.All()[0].Events.Select(item => item.Detail)
        );
    }

    [Fact]
    public async Task Records_2xx_network_events_only_on_the_step_without_bodies_mirrors_4xx_5xx_errors_to_appLog_and_folds_consecutive_identical_calls()
    {
        var steps = new StepRecorder("attempt");
        steps.RecordAppEvent(Net(new AppNetworkEvent("GET", "http://127.0.0.1:4000/early", 200, DurationMs: 4)));
        await steps.RunAsync(StepKind.App, "app.open", "/", () =>
        {
            for (var index = 0; index < 4; index++)
            {
                steps.RecordAppEvent(
                    Net(
                        new AppNetworkEvent(
                            "GET",
                            "http://127.0.0.1:4000/api/poll",
                            200,
                            DurationMs: 10 + index,
                            ResponseBody: "{\"ready\":false}"
                        )
                    )
                );
            }

            steps.RecordAppEvent(
                Net(
                    new AppNetworkEvent(
                        "POST",
                        "http://127.0.0.1:4000/api/orders",
                        500,
                        DurationMs: 42,
                        ResponseBody: "{\"error\":\"boom\"}"
                    )
                )
            );
            steps.RecordAppEvent(
                Net(
                    new AppNetworkEvent(
                        "POST",
                        "http://127.0.0.1:4000/api/orders",
                        500,
                        DurationMs: 44,
                        ResponseBody: "{\"error\":\"other\"}"
                    )
                )
            );
            steps.RecordAppEvent(
                Net(
                    new AppNetworkEvent(
                        "GET",
                        "http://127.0.0.1:4000/api/gone",
                        Error: "net::ERR_CONNECTION_REFUSED",
                        DurationMs: 2
                    )
                )
            );
            return Task.CompletedTask;
        });

        var events = steps.All()[0].Events;
        Assert.Equal(5, events.Count);
        Assert.Equal(
            ("GET", "http://127.0.0.1:4000/early", (int?)200),
            (events[0].Network!.Method, events[0].Network!.Url, events[0].Network!.Status)
        );
        Assert.Equal(
            (StepEventKind.Network, (int?)4, 13L, StepEventStatus.Passed, "http://127.0.0.1:4000/api/poll"),
            (events[1].Kind, events[1].Count, events[1].DurationMs, events[1].Status, events[1].Network!.Url)
        );
        Assert.Null(events[1].Network!.ResponseBody);
        Assert.Equal(
            [
                (
                    StepEventKind.Network,
                    (int?)1,
                    42L,
                    StepEventStatus.Failed,
                    "POST",
                    (int?)500,
                    "{\"error\":\"boom\"}"
                ),
                (StepEventKind.Network, 1, 44L, StepEventStatus.Failed, "POST", 500, "{\"error\":\"other\"}"),
            ],
            events
                .Skip(2)
                .Take(2)
                .Select(item =>
                    (
                        item.Kind,
                        item.Count,
                        item.DurationMs,
                        item.Status,
                        item.Network!.Method,
                        item.Network.Status,
                        item.Network.ResponseBody!
                    )
                )
        );
        Assert.Equal(
            (StepEventKind.Network, (int?)1, 2L, StepEventStatus.Failed, "net::ERR_CONNECTION_REFUSED"),
            (events[4].Kind, events[4].Count, events[4].DurationMs, events[4].Status, events[4].Network!.Error)
        );
        Assert.Equal(
            [
                (AppLogSource.Network, AppLogLevel.Error, "POST http://127.0.0.1:4000/api/orders 500", (int?)0),
                (AppLogSource.Network, AppLogLevel.Error, "POST http://127.0.0.1:4000/api/orders 500", 0),
                (
                    AppLogSource.Network,
                    AppLogLevel.Error,
                    "GET http://127.0.0.1:4000/api/gone net::ERR_CONNECTION_REFUSED",
                    0
                ),
            ],
            steps.AppLog().Select(entry => (entry.Source, entry.Level, entry.Text, entry.Step))
        );
    }

    [Fact]
    public async Task Strips_URL_userinfo_query_and_fragment_once_and_preserves_secret_redacted_hostnames_and_bodies_before_clipping()
    {
        var steps = new StepRecorder(
            "attempt",
            new StepRecorderOptions
            {
                Redact = text => text.Replace("s3cr3t-token", "<secret:tok>", StringComparison.Ordinal),
            }
        );
        await steps.RunAsync(StepKind.App, "app.open", "/", () =>
        {
            steps.RecordAppEvent(
                Net(
                    new AppNetworkEvent(
                        "x-s3cr3t-token",
                        "https://alice:hunter2@s3cr3t-token.app.test/api/login/s3cr3t-token?token=unregistered-query#private-frag",
                        400,
                        ResourceType: "fetch-s3cr3t-token",
                        ContentType: "application/vnd.s3cr3t-token+json",
                        ResponseBody: new string('a', 1020) + "s3cr3t-token-tail"
                    )
                )
            );
            return Task.CompletedTask;
        });

        var net = steps.All()[0].Events[0].Network!;
        Assert.Equal("x-<secret:tok>", net.Method);
        Assert.Equal("https://<secret:tok>.app.test/api/login/<secret:tok>", net.Url);
        Assert.Equal("fetch-<secret:tok>", net.ResourceType);
        Assert.Equal("application/vnd.<secret:tok>+json", net.ContentType);
        Assert.DoesNotContain("s3cr3t", net.ResponseBody!, StringComparison.Ordinal);
        Assert.StartsWith(new string('a', 1020) + "<se", net.ResponseBody, StringComparison.Ordinal);
        Assert.Equal("x-<secret:tok> https://<secret:tok>.app.test/api/login/<secret:tok> 400", steps.AppLog()[0].Text);
    }

    [Fact]
    public async Task Caps_per_step_network_events_while_allowing_errors_to_evict_2xx_entries_and_enforces_the_error_body_budget()
    {
        var steps = new StepRecorder("attempt");
        await steps.RunAsync(StepKind.App, "app.open", "/full", () =>
        {
            for (var index = 0; index < 40; index++)
            {
                steps.RecordAppEvent(Net(new AppNetworkEvent("GET", $"http://127.0.0.1:4000/api/full/{index}", 200)));
            }

            steps.RecordAppEvent(
                Net(
                    new AppNetworkEvent(
                        "POST",
                        "http://127.0.0.1:4000/api/fail",
                        500,
                        ResponseBody: "{\"error\":\"preserved\"}"
                    )
                )
            );
            return Task.CompletedTask;
        });
        var events = steps.All()[0].Events;
        Assert.Equal(30, events.Count);
        Assert.Equal(
            ("POST", (int?)500, "{\"error\":\"preserved\"}"),
            (events[^1].Network!.Method, events[^1].Network!.Status, events[^1].Network!.ResponseBody)
        );

        for (var stepIndex = 0; stepIndex < 2; stepIndex++)
        {
            var step = stepIndex;
            await steps.RunAsync(StepKind.App, "app.open", $"/errors-{step}", () =>
            {
                for (var index = 0; index < 20; index++)
                {
                    steps.RecordAppEvent(
                        Net(
                            new AppNetworkEvent(
                                "POST",
                                $"http://127.0.0.1:4000/api/err/{step}/{index}",
                                500,
                                ResponseBody: new string('x', 1_024)
                            )
                        )
                    );
                }

                return Task.CompletedTask;
            });
        }

        Assert.Null(steps.All()[2].Events[^1].Network!.ResponseBody);
    }

    [Fact]
    public async Task Does_not_fold_network_events_across_an_intervening_event_preserves_early_errors_past_2xx_bursts_and_skips_quota_charges_when_step_events_are_full()
    {
        var steps = new StepRecorder("attempt", new StepRecorderOptions { MaxEventsPerStep = 5 });
        for (var index = 0; index < 70; index++)
        {
            steps.RecordAppEvent(Net(new AppNetworkEvent("GET", $"http://127.0.0.1:4000/early/{index}", 200)));
        }

        steps.RecordAppEvent(Net(new AppNetworkEvent("POST", "http://127.0.0.1:4000/early/fail", 500)));
        await steps.RunAsync(StepKind.App, "app.open", "/", () => Task.CompletedTask);
        Assert.Contains(steps.All()[0].Events, item => item.Network?.Url == "http://127.0.0.1:4000/early/fail");

        await steps.RunAsync(StepKind.Locator, "locator.tap", "Pay", () =>
        {
            steps.RecordAppEvent(Net(new AppNetworkEvent("GET", "http://127.0.0.1:4000/api/cart", 200)));
            steps.RecordAppEvent(new AppEvent.Navigation("navigated to /done"));
            steps.RecordAppEvent(Net(new AppNetworkEvent("GET", "http://127.0.0.1:4000/api/cart", 200)));
            return Task.CompletedTask;
        });
        var second = steps.All()[1].Events.Where(item => item.Kind == StepEventKind.Network).ToArray();
        Assert.Equal(2, second.Length);
        Assert.All(second, item => Assert.Equal(1, item.Count));

        await steps.RunAsync(StepKind.Assertion, "expect.toBeVisible", "Done", () =>
        {
            for (var index = 0; index < 5; index++)
            {
                steps.RecordEvent(
                    new StepEvent
                    {
                        Kind = StepEventKind.Engine,
                        StartedAt = DateTimeOffset.UtcNow,
                        DurationMs = 1,
                        Status = StepEventStatus.Passed,
                        Detail = $"act {index}",
                    }
                );
            }

            steps.RecordAppEvent(
                Net(
                    new AppNetworkEvent(
                        "POST",
                        "http://127.0.0.1:4000/dropped",
                        500,
                        ResponseBody: new string('x', 1024)
                    )
                )
            );
            return Task.CompletedTask;
        });
        Assert.All(steps.All()[2].Events, item => Assert.Equal(StepEventKind.Engine, item.Kind));
    }

    private static AppEvent Net(AppNetworkEvent network) => new AppEvent.Network(network);
}
