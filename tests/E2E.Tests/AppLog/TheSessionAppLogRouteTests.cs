// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.AppLog;

/// <summary>
/// Upstream's <c>describe('the session app log route')</c> (<c>tests/unit/app-log.test.ts</c>). The tests build the port's
/// <see cref="AppLogRoute"/> directly: the port has no <c>createEngineSession</c> adapter.
/// </summary>
public sealed class TheSessionAppLogRouteTests
{
    private static readonly AppLogEntry Error = new(AppLogSource.Console, AppLogLevel.Error, "boom");

    // The engine hands the port a typed event, so upstream's event of no known type has no counterpart; a blank method is the request with none.
    [Fact]
    public void Holds_lines_navigations_and_network_events_until_a_sink_is_routed_drops_malformed_ones_and_sends_later_ones_straight_through()
    {
        var session = SessionRoute.Open(traced: true);
        session.Emit(new EngineEvent.Console(AppLogLevel.Error, "boom"));
        session.Emit(new EngineEvent.Navigation("navigated to /login"));
        session.Emit(new EngineEvent.Network("", "/no-method"));
        session.Emit(new EngineEvent.Console(AppLogLevel.Error, "   "));
        session.Emit(new EngineEvent.Navigation("  "));
        var heard = new List<string>();
        session.Route.Route(
            (appEvent, _) =>
                heard.Add(
                    appEvent switch
                    {
                        AppEvent.Log log => log.Entry.Text,
                        AppEvent.Navigation navigation => $"to: {navigation.Line}",
                        AppEvent.Network { Request: var request } =>
                            $"net: {request.Method} {request.Url} {request.Status?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? request.Error}".Trim(),
                        _ => "?",
                    }
                )
        );
        session.Emit(new EngineEvent.Network("GET", "/late", 404));

        Assert.Equal(["boom", "to: navigated to /login", "net: GET /late 404"], heard);
    }

    [Fact]
    public void Keeps_network_events_on_the_legacy_app_log_path_when_untraced_and_structured_when_traced()
    {
        var untraced = SessionRoute.Open();
        var untracedHeard = new List<AppEvent>();
        untraced.Route.Route((appEvent, _) => untracedHeard.Add(appEvent));
        untraced.Emit(new EngineEvent.Network("POST", "/broken", 503));
        untraced.Emit(new EngineEvent.Network("GET", "/gone", Error: "net::ERR_FAILED"));
        Assert.Equal(
            [
                (AppLogSource.Network, AppLogLevel.Error, "POST /broken 503"),
                (AppLogSource.Network, AppLogLevel.Error, "GET /gone net::ERR_FAILED"),
            ],
            untracedHeard.Select(each => ((AppEvent.Log)each).Entry).Select(e => (e.Source, e.Level, e.Text))
        );

        var session = SessionRoute.Open(
            text => text.Replace("topsecret", "<secret:k>", StringComparison.Ordinal),
            traced: true
        );
        var heard = new List<AppEvent>();
        session.Route.Route((appEvent, _) => heard.Add(appEvent));
        session.Emit(new EngineEvent.Console(AppLogLevel.Warning, "deprecated"));
        session.Emit(new EngineEvent.PageError("TypeError: x is undefined"));
        session.Emit(new EngineEvent.System(AppLogLevel.Info, "app moved to the background"));
        session.Emit(
            new EngineEvent.Network("GET", "/ok", 200)
            {
                DurationMs = 12,
                StartedAt = DateTimeOffset.Parse(
                    "2026-01-01T00:00:00Z",
                    System.Globalization.CultureInfo.InvariantCulture
                ),
            }
        );
        var plusOne = DateTimeOffset.Parse(
            "2026-01-01T01:00:00+01:00",
            System.Globalization.CultureInfo.InvariantCulture
        );
        session.Emit(
            new EngineEvent.Network("POST-topsecret", "/broken/topsecret?k=topsecret", 503)
            {
                ResourceType = "fetch-topsecret",
                ContentType = "application/vnd.topsecret+json",
                StartedAt = plusOne,
                ResponseBody = "{\"err\":\"topsecret\"}",
            }
        );
        session.Emit(new EngineEvent.Network("GET", "/gone", Error: "net::ERR_FAILED"));

        Assert.Equal(
            [
                (AppLogSource.Console, AppLogLevel.Warning, "deprecated"),
                (AppLogSource.Error, AppLogLevel.Error, "TypeError: x is undefined"),
                (AppLogSource.System, AppLogLevel.Info, "app moved to the background"),
            ],
            heard.Take(3).Select(each => ((AppEvent.Log)each).Entry).Select(e => (e.Source, e.Level, e.Text))
        );
        Assert.Equal(
            [
                new AppNetworkEvent(
                    "GET",
                    "/ok",
                    200,
                    DurationMs: 12,
                    StartedAt: new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)
                ),
                new AppNetworkEvent(
                    "POST-<secret:k>",
                    "/broken/<secret:k>",
                    503,
                    ResourceType: "fetch-<secret:k>",
                    ContentType: "application/vnd.<secret:k>+json",
                    StartedAt: new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero),
                    ResponseBody: "{\"err\":\"<secret:k>\"}"
                ),
                new AppNetworkEvent("GET", "/gone", Error: "net::ERR_FAILED"),
            ],
            heard.Skip(3).Select(each => ((AppEvent.Network)each).Request)
        );
        var heardNet = session.Heard.OfType<SessionEvent.Network>().Single(each => each.Status == 503);
        Assert.Equal(
            new SessionEvent.Network("POST-<secret:k>", "/broken/<secret:k>?k=<secret:k>", 503)
            {
                ResourceType = "fetch-<secret:k>",
                ContentType = "application/vnd.<secret:k>+json",
                StartedAt = plusOne,
                ResponseBody = "{\"err\":\"<secret:k>\"}",
            },
            heardNet
        );
        Assert.Equal(TimeSpan.FromHours(1), heardNet.StartedAt!.Value.Offset);
    }

    [Fact]
    public async Task Holds_up_to_200_pre_recorder_network_failures_for_appLog_while_capping_structured_step_events_at_100_per_attempt()
    {
        var session = SessionRoute.Open(traced: true);
        for (var index = 0; index < 210; index++)
        {
            session.Emit(new EngineEvent.Network("GET", $"http://127.0.0.1:4000/fail/{index}", 500));
        }

        var steps = new StepRecorder("attempt");
        session.Route.Route((appEvent, at) => steps.RecordAppEvent(appEvent, at));
        for (var step = 0; step < 5; step++)
        {
            var current = step;
            await steps.RunAsync(StepKind.App, "app.open", $"/{current}", () =>
            {
                for (var index = 0; index < 30; index++)
                {
                    session.Emit(new EngineEvent.Network("GET", $"http://127.0.0.1:4000/step/{current}/{index}", 500));
                }

                return Task.CompletedTask;
            });
        }

        Assert.Equal(200, steps.AppLog().Count);
        Assert.Equal("GET http://127.0.0.1:4000/fail/199 500", steps.AppLog()[^1].Text);
        Assert.Equal(
            [30, 30, 30, 10, 0],
            steps.All().Select(step => step.Events.Count(item => item.Kind == StepEventKind.Network))
        );
    }

    [Fact]
    public void Keeps_the_HTTP_reason_phrase_and_redacts_its_secrets_in_both_the_app_log_and_onEvent()
    {
        static string Redact(string text) => text.Replace("private-token", "[secret]", StringComparison.Ordinal);
        var session = SessionRoute.Open(Redact);
        var steps = new StepRecorder("attempt", new StepRecorderOptions { Redact = Redact });
        session.Route.Route((appEvent, at) => steps.RecordAppEvent(appEvent, at));
        session.Emit(new EngineEvent.Network("GET", "/api", 503, "Upstream maintenance: private-token"));

        Assert.Equal(["GET /api 503 Upstream maintenance: [secret]"], steps.AppLog().Select(entry => entry.Text));
        var heard = Assert.IsType<SessionEvent.Network>(Assert.Single(session.Heard));
        Assert.Equal("Upstream maintenance: [secret]", heard.StatusText);
    }

    [Fact]
    public void Redacts_a_secret_before_cutting_a_console_or_network_line_and_keeps_the_status_after_a_long_URL()
    {
        const string secret = "apiKey-Tn5Vb8Hs3Jd6";
        static string Redact(string text) => text.Replace(secret, "<secret:key>", StringComparison.Ordinal);
        var steps = new StepRecorder("attempt", new StepRecorderOptions { Redact = Redact });
        var straddled = new string('x', 276);
        steps.RecordAppEvent(
            new AppEvent.Log(new AppLogEntry(AppLogSource.Console, AppLogLevel.Error, $"{straddled} {secret}"))
        );
        var url = $"https://app.test/{new string('a', 240)}.";
        steps.RecordAppEvent(
            new AppEvent.Network(
                new AppNetworkEvent("GET", $"{url}{secret}.{new string('b', 200)}", 503)
                {
                    StatusText = "Service Unavailable",
                }
            )
        );

        var texts = steps.AppLog().Select(entry => entry.Text).ToList();
        Assert.Equal([$"{straddled} <secret:key>", $"GET {url}<secret:key>.… 503 Service Unavailable"], texts);
        Assert.Equal(300, texts[1].Length);
    }

    [Fact]
    public void Keeps_the_HTTP_status_on_a_long_URL_when_tracing_is_off()
    {
        var session = SessionRoute.Open(traced: false);
        var steps = new StepRecorder("attempt");
        session.Route.Route((appEvent, at) => steps.RecordAppEvent(appEvent, at));
        session.Emit(
            new EngineEvent.Network("GET", $"https://app.test/{new string('a', 320)}", 503, "Service Unavailable")
        );

        var entry = Assert.Single(steps.AppLog());
        Assert.Matches("^GET https://app\\.test/a+… 503 Service Unavailable$", entry.Text);
        Assert.Equal(300, entry.Text.Length);
    }

    [Fact]
    public void Tells_onEvent_a_response_body_only_for_a_traced_4xx_5xx_response()
    {
        const string body = "{\"accessToken\":\"unregistered\"}";
        static Dictionary<string, string?> Heard(bool traced)
        {
            var session = SessionRoute.Open(traced: traced);
            session.Emit(new EngineEvent.Network("GET", "/ok", 200) { ResponseBody = body });
            session.Emit(new EngineEvent.Network("GET", "/moved", 302) { ResponseBody = body });
            session.Emit(
                new EngineEvent.Network("GET", "/reset", Error: "net::ERR_CONNECTION_RESET") { ResponseBody = body }
            );
            session.Emit(new EngineEvent.Network("GET", "/broken", 500) { ResponseBody = body });
            return session
                .Heard.OfType<SessionEvent.Network>()
                .ToDictionary(each => each.Url, each => each.ResponseBody);
        }

        Assert.Equal(
            new Dictionary<string, string?>
            {
                ["/ok"] = null,
                ["/moved"] = null,
                ["/reset"] = null,
                ["/broken"] = body,
            },
            Heard(true)
        );
        Assert.Equal(
            new Dictionary<string, string?>
            {
                ["/ok"] = null,
                ["/moved"] = null,
                ["/reset"] = null,
                ["/broken"] = null,
            },
            Heard(false)
        );
    }

    [Fact]
    public void Holds_each_kind_within_its_own_quota_before_a_sink_is_routed_dropping_its_oldest_so_chatter_never_crowds_out_an_error()
    {
        var route = new AppLogRoute();
        for (var index = 0; index < 600; index++)
        {
            route.Push(new AppLogEntry(AppLogSource.Console, AppLogLevel.Info, $"tick {index}"));
        }

        for (var index = 0; index < 80; index++)
        {
            route.Navigated($"navigated to /{index}");
        }

        route.Push(Error);
        var heard = new List<AppEvent>();
        route.Route((appEvent, _) => heard.Add(appEvent));

        var info = heard.Where(appEvent => appEvent is AppEvent.Log { Entry.Level: AppLogLevel.Info }).ToArray();
        Assert.Equal(500, info.Length);
        Assert.Equal("tick 100", ((AppEvent.Log)info[0]).Entry.Text);
        Assert.Equal(50, heard.Count(appEvent => appEvent is AppEvent.Navigation));
        Assert.Equal(new AppEvent.Log(Error), heard[^1]);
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

    private static AppEvent Net(AppNetworkEvent network) => new AppEvent.Network(network);
}
