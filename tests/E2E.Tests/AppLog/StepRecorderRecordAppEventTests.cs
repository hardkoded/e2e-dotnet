// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;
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
    public async Task Masks_a_secret_registered_after_a_network_event_in_both_the_app_log_and_the_recorded_step_event_its_cut_head_too()
    {
        var (steps, register) = LedgerRecorder();
        await steps.RunAsync(StepKind.App, "app.open", "/", () =>
        {
            steps.RecordAppEvent(
                Net(
                    new AppNetworkEvent(
                        "GET",
                        "https://app.test/api/late-token-1234",
                        500,
                        ResponseBody: "{\"token\":\"late-token-1234\"} " + new string('a', 984) + "late-token-1234"
                    )
                )
            );
            return Task.CompletedTask;
        });
        register("late", "late-token-1234");

        var stepEvent = steps.All()[0].Events[0];
        Assert.Equal("GET https://app.test/api/<secret:late> 500", steps.AppLog()[0].Text);
        Assert.Equal("GET https://app.test/api/<secret:late> 500", stepEvent.Detail);
        Assert.Equal("https://app.test/api/<secret:late>", stepEvent.Network!.Url);
        Assert.StartsWith("{\"token\":\"<secret:late>\"}", stepEvent.Network.ResponseBody, StringComparison.Ordinal);
        Assert.EndsWith("<secret:late>…", stepEvent.Network.ResponseBody, StringComparison.Ordinal);
        Assert.DoesNotContain(
            "late-token",
            System.Text.Json.JsonSerializer.Serialize(steps.All(), Unescaped),
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Masks_the_cut_head_of_a_later_secret_whatever_length_the_cut_field_has_now()
    {
        var (steps, register) = LedgerRecorder();
        await steps.RunAsync(StepKind.App, "app.open", "/", () =>
        {
            steps.RecordAppEvent(
                Net(
                    new AppNetworkEvent(
                        "GET",
                        "https://app.test/a",
                        500,
                        ResponseBody: new string('a', 1011) + "late-token-😀1234 tail"
                    )
                )
            );
            steps.RecordAppEvent(
                Net(
                    new AppNetworkEvent(
                        "GET",
                        "https://app.test/b",
                        500,
                        ResponseBody: "first-secret-value-xyz " + new string('b', 989) + "second-token-5678"
                    )
                )
            );
            steps.RecordAppEvent(
                Net(
                    new AppNetworkEvent(
                        "GET",
                        "https://app.test/c",
                        500,
                        ResponseBody: new string('c', 999) + "😀s12345678901234567890123456789"
                    )
                )
            );
            return Task.CompletedTask;
        });
        register("late", "late-token-😀1234");
        register("first", "first-secret-value-xyz");
        Assert.StartsWith("<secret:first> ", steps.All()[0].Events[1].Network!.ResponseBody, StringComparison.Ordinal);
        register("second", "second-token-5678");
        register("long-late-name", "s12345678901234567890123456789");

        var bodies = steps.All()[0].Events.Select(item => item.Network!.ResponseBody!).ToArray();
        Assert.EndsWith("<secret:late>…", bodies[0], StringComparison.Ordinal);
        Assert.EndsWith("<secret:second>…", bodies[1], StringComparison.Ordinal);
        Assert.Equal(new string('c', 999) + "<secret:long-late-name>…", bodies[2]);
        Assert.DoesNotMatch(
            "late-tok|second-tok|s1234567",
            System.Text.Json.JsonSerializer.Serialize(steps.All(), Unescaped)
        );
    }

    [Fact]
    public async Task Masks_the_path_of_a_URL_whose_whole_value_query_included_is_registered_after_the_request()
    {
        var (steps, register, redact) = Ledger();
        var session = SessionRoute.Open(redact: redact, traced: true);
        session.Route.Route((appEvent, at) => steps.RecordAppEvent(appEvent, at));
        await steps.RunAsync(StepKind.App, "app.open", "/", () =>
        {
            session.Emit(new EngineEvent.Network("POST", "https://hooks.example.com/private/abc123def?sig=xyz", 500));
            return Task.CompletedTask;
        });
        register("hook", "https://hooks.example.com/private/abc123def?sig=xyz");

        var stepEvent = steps.All()[0].Events[0];
        Assert.Equal("<secret:hook>", stepEvent.Network!.Url);
        Assert.Equal("POST <secret:hook> 500", stepEvent.Detail);
        Assert.Equal(["POST <secret:hook> 500"], steps.AppLog().Select(entry => entry.Text));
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

    [Fact]
    public async Task Attributes_delayed_network_events_to_the_step_active_when_the_request_started()
    {
        var steps = new StepRecorder("attempt");
        var requestStartedAt = default(DateTimeOffset);
        await steps.RunAsync(StepKind.Locator, "locator.tap", "Login", async () =>
        {
            await Task.Delay(20);
            requestStartedAt = DateTimeOffset.UtcNow;
            await Task.Delay(20);
        });
        await steps.RunAsync(StepKind.Assertion, "expect.toBeVisible", "Dashboard", async () =>
        {
            await Task.Delay(20);
            steps.RecordAppEvent(
                Net(
                    new AppNetworkEvent(
                        "POST",
                        "https://app.test/api/login",
                        503,
                        "Service Unavailable",
                        StartedAt: requestStartedAt,
                        DurationMs: 25
                    )
                )
            );
        });

        var (tapStep, expectStep) = (steps.All()[0], steps.All()[1]);
        Assert.Single(tapStep.Events, item => item.Kind == StepEventKind.Network);
        Assert.DoesNotContain(expectStep.Events, item => item.Kind == StepEventKind.Network);
        var line = Assert.Single(steps.AppLog());
        Assert.Equal(
            (AppLogSource.Network, (int?)tapStep.Index, "POST https://app.test/api/login 503 Service Unavailable"),
            (line.Source, line.Step, line.Text)
        );
    }

    [Fact]
    public async Task Prefers_the_enclosing_active_non_group_step_over_an_already_finished_sibling_step_or_test_step_group()
    {
        var steps = new StepRecorder("attempt");
        await steps.GroupAsync("Checkout", async () =>
        {
            var outerDone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var outer = steps.RunAsync(StepKind.Locator, "locator.tap", "Pay", () => outerDone.Task);
            await Task.Delay(20);
            await steps.RunAsync(StepKind.Screen, "screen.evaluate", "read", () => Task.Delay(20));
            await Task.Delay(30);
            steps.RecordAppEvent(
                Net(
                    new AppNetworkEvent(
                        "POST",
                        "https://app.test/api/pay",
                        502,
                        StartedAt: DateTimeOffset.UtcNow,
                        DurationMs: 5
                    )
                )
            );
            outerDone.SetResult();
            await outer;
        });

        var all = steps.All();
        var (groupStep, outerStep, shortStep) = (all[0], all[1], all[2]);
        Assert.DoesNotContain(groupStep.Events, item => item.Kind == StepEventKind.Network);
        Assert.Single(outerStep.Events, item => item.Kind == StepEventKind.Network);
        Assert.DoesNotContain(shortStep.Events, item => item.Kind == StepEventKind.Network);
        var line = Assert.Single(steps.AppLog());
        Assert.Equal((AppLogSource.Network, (int?)outerStep.Index), (line.Source, line.Step));
    }

    [Fact]
    public async Task Refunds_info_count_quota_when_an_error_evicts_an_info_event_on_a_full_step()
    {
        var steps = new StepRecorder("attempt");
        await steps.RunAsync(StepKind.App, "app.open", "/fill", () =>
        {
            for (var i = 0; i < 30; i++)
            {
                steps.RecordAppEvent(Net(new AppNetworkEvent("GET", $"https://app.test/api/fill/{i}", 200)));
            }

            for (var i = 0; i < 30; i++)
            {
                steps.RecordAppEvent(Net(new AppNetworkEvent("GET", $"https://app.test/api/err/{i}", 500)));
            }

            return Task.CompletedTask;
        });
        for (var stepIdx = 0; stepIdx < 5; stepIdx++)
        {
            var step = stepIdx;
            await steps.RunAsync(StepKind.App, "app.open", $"/more/{step}", () =>
            {
                for (var i = 0; i < 30; i++)
                {
                    steps.RecordAppEvent(
                        Net(new AppNetworkEvent("GET", $"https://app.test/api/after/{step}/{i}", 200))
                    );
                }

                return Task.CompletedTask;
            });
        }

        var keptInfo = steps
            .All()
            .SelectMany(step => step.Events)
            .Count(item => item.Kind == StepEventKind.Network && item.Network?.Status == 200);
        Assert.Equal(150, keptInfo);
    }

    private static readonly System.Text.Json.JsonSerializerOptions Unescaped = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static AppEvent Net(AppNetworkEvent network) => new AppEvent.Network(network);

    // Upstream's `new SecretLedger()`: a recorder redacting with the values registered so far.
    private static (StepRecorder Steps, Action<string, string> Register, Func<string, string> Redact) Ledger()
    {
        var secrets = new List<(string Name, string Value)>();
        Func<string, string> redact = text => Redactor.For(secrets).Redact(text);
        var steps = new StepRecorder(
            "attempt",
            new StepRecorderOptions { Redact = redact, RedactCut = text => Redactor.For(secrets).RedactCut(text) }
        );
        return (steps, (name, value) => secrets.Add((name, value)), redact);
    }

    private static (StepRecorder Steps, Action<string, string> Register) LedgerRecorder()
    {
        var (steps, register, _) = Ledger();
        return (steps, register);
    }
}
