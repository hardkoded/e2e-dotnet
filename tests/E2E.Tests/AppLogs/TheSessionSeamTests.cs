// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.AppLogs;

/// <summary>
/// Upstream's <c>describe('the session seam')</c> (<c>packages/e2e/tests/unit/app-logs.test.ts</c>): what the app log and a program's
/// <c>onEvent</c> take of the events a handle reports. The port routes them in <c>EngineSessions.Route</c> and the session's <c>PushRedacted</c>,
/// which <see cref="Routed"/> wires the way <c>E2ESession</c> does. Partial: a C# event is typed, so upstream's malformed events with a
/// <c>traceOnly</c> that is no boolean, a location that is no object, a location with no URL, error parts with no stack or that are no object,
/// text that is no string, and fields an engine put on an event beyond the contract cannot be built, and are not ported; the port keeps the
/// URL of a failed request whole in its line (redacted), so upstream's two cases about the label's query are not ported; and the port's
/// network line has no <c>navigationLabel</c>.
/// </summary>
public sealed class TheSessionSeamTests
{
    private static readonly Func<string, string> NoRedaction = text => text;

    private static (AppLogRoute Route, List<SessionEvent> Heard, Action<EngineEvent> Emit) Open(
        Func<string, string>? redact = null
    )
    {
        redact ??= NoRedaction;
        var route = new AppLogRoute();
        var heard = new List<SessionEvent>();
        route.Heard = appEvent =>
        {
            if (HeardEvents.Of(appEvent) is { } event_)
            {
                heard.Add(HeardEvents.Redacted(event_, redact));
            }
        };
        var sinks = new EngineAttemptSinks
        {
            AppLog = entry => route.Push(AppLogRoute.RedactEntry(entry, redact)),
            Navigation = route.Navigated,
            Environment = _ => { },
            Ledger = [],
        };
        var opening = new AttemptOpening
        {
            AttemptId = "attempt",
            ArtifactsDir = Path.GetTempPath(),
            Start = new EngineStartOptions(),
            Sinks = sinks,
            ResolveSecret = (_, _, _) => Task.FromResult(""),
        };
        return (route, heard, EngineSessions.Route(sinks, opening, false));
    }

    private static (List<AppEvent> Logged, List<SessionEvent> Heard) Routed(
        IEnumerable<EngineEvent> events,
        Func<string, string>? redact = null
    )
    {
        var (route, heard, emit) = Open(redact);
        var logged = new List<AppEvent>();
        route.Route((appEvent, _) => logged.Add(appEvent));
        foreach (var engineEvent in events)
        {
            emit(engineEvent);
        }

        return (logged, heard);
    }

    private static AppEvent Log(AppLogEntry entry) => new AppEvent.Log(entry);

    [Fact]
    public void Passes_the_contracts_fields_on_to_both()
    {
        var location = new LogLocation("https://shop.test/app.js", 1, 2);
        var error = new ErrorParts("Error", "boom", "");
        var (logged, heard) = Routed([
            new EngineEvent.Console(AppLogLevel.Debug, "tick", location, ScreenId: "tab-2", FirstScreen: false),
            new EngineEvent.PageError("boom", error, ScreenId: "tab-1", FirstScreen: true, TraceOnly: true),
        ]);
        Assert.Equal(
            [
                Log(
                    new AppLogEntry(
                        AppLogSource.Console,
                        AppLogLevel.Debug,
                        "tick",
                        Location: location,
                        ScreenId: "tab-2"
                    )
                ),
                Log(
                    new AppLogEntry(
                        AppLogSource.Error,
                        AppLogLevel.Error,
                        "boom",
                        Error: error,
                        ScreenId: "tab-1",
                        FirstScreen: true,
                        TraceOnly: true
                    )
                ),
            ],
            logged
        );
        Assert.Equal(
            [
                new SessionEvent.Console(AppLogLevel.Debug, "tick", location, ScreenId: "tab-2"),
                new SessionEvent.PageError("boom", error, "tab-1", true, true),
            ],
            heard
        );
    }

    [Theory]
    [InlineData(
        "TypeError",
        "x is undefined",
        "TypeError: x is undefined\n    at load (app.js:3:1)\n    at app.js:9:2",
        "TypeError: x is undefined at load (app.js:3:1)"
    )]
    [InlineData("", "plain", "", "plain")]
    [InlineData("", "", "", "Uncaught error")]
    public void Gives_a_pageError_with_no_text_the_line_text_for_both(
        string name,
        string message,
        string stack,
        string text
    )
    {
        var error = new ErrorParts(name, message, stack);
        var (logged, heard) = Routed([new EngineEvent.PageError(Error: error)]);
        Assert.Equal([Log(new AppLogEntry(AppLogSource.Error, AppLogLevel.Error, text, Error: error))], logged);
        Assert.Equal([new SessionEvent.PageError(text, error)], heard);
    }

    public static TheoryData<string, EngineEvent> Malformed =>
        new()
        {
            { "an unknown level", new EngineEvent.Console((AppLogLevel)99, "ok") },
            { "blank text", new EngineEvent.Console(AppLogLevel.Info, "  ") },
            { "a line from 0", new EngineEvent.Console(AppLogLevel.Info, "ok", new LogLocation("app.js", 0)) },
            { "a column from 0", new EngineEvent.Console(AppLogLevel.Info, "ok", new LogLocation("app.js", null, 0)) },
            { "an empty screenId", new EngineEvent.Console(AppLogLevel.Info, "ok", ScreenId: "") },
            { "a firstScreen with no screenId", new EngineEvent.Console(AppLogLevel.Info, "ok", FirstScreen: true) },
            {
                "the screenId core keeps for the first screen",
                new EngineEvent.PageError("boom", ScreenId: OperationContext.FirstScreen)
            },
            { "neither text nor error parts", new EngineEvent.PageError() },
        };

    [Theory]
    [MemberData(nameof(Malformed))]
    public void Drops_an_event_with_field_whole_from_the_app_log_and_from_onEvent(string field, EngineEvent engineEvent)
    {
        Assert.NotEmpty(field);
        var (logged, heard) = Routed([engineEvent], AppLogsAttempt.Redactor(new HashSet<string> { "hunter2" }));
        Assert.Empty(logged);
        Assert.Empty(heard);
    }

    [Fact]
    public void Tells_a_program_its_events_with_every_text_redacted_the_errors_parts_a_secret_across_its_name_and_message_and_the_locations_URL_included()
    {
        string Redact(string text) =>
            text.Replace("hunter2", "[secret]", StringComparison.Ordinal)
                .Replace("Leak: pw", "[secret]", StringComparison.Ordinal);
        var (_, heard) = Routed(
            [
                new EngineEvent.Console(
                    AppLogLevel.Info,
                    "pw hunter2",
                    new LogLocation("https://shop.test/?k=hunter2", 3)
                ),
                new EngineEvent.PageError(
                    Error: new ErrorParts("Error", "bad hunter2", "Error: bad hunter2\n    at f")
                ),
                new EngineEvent.PageError(Error: new ErrorParts("Leak", "pw ok", "")),
            ],
            Redact
        );
        Assert.Equal(
            [
                new SessionEvent.Console(
                    AppLogLevel.Info,
                    "pw [secret]",
                    new LogLocation("https://shop.test/?k=[secret]", 3)
                ),
                new SessionEvent.PageError(
                    "Error: bad [secret] at f",
                    new ErrorParts("Error", "bad [secret]", "Error: bad [secret]\n    at f")
                ),
                new SessionEvent.PageError("[secret] ok", new ErrorParts("", "[secret] ok", "")),
            ],
            heard
        );
    }

    [Fact]
    public void Tells_a_program_a_provider_key_the_host_set_after_the_session_opened_redacted_from_the_first_event_that_prints_it()
    {
        var key = "sk-host-" + new string('h', 24);
        Environment.SetEnvironmentVariable("ANTHROPIC_API_KEY", key);
        try
        {
            var (logged, heard) = Routed(
                [
                    new EngineEvent.Console(AppLogLevel.Info, $"using {key}"),
                    new EngineEvent.Network("GET", $"https://shop.test/{key}", 500),
                ],
                text =>
                {
                    Secrecy.RegisterProviderKeys();
                    return global::E2E.OpenSession.Redact(text);
                }
            );
            Assert.DoesNotContain(
                key,
                System.Text.Json.JsonSerializer.Serialize(heard.Select(each => each.ToString())),
                StringComparison.Ordinal
            );
            Assert.DoesNotContain(
                key,
                string.Join("\n", logged.Select(each => each.ToString())),
                StringComparison.Ordinal
            );
        }
        finally
        {
            Environment.SetEnvironmentVariable("ANTHROPIC_API_KEY", null);
        }
    }

    [Fact]
    public async Task Holds_each_kind_apart_while_no_recorder_takes_them_so_console_warnings_never_push_out_an_uncaught_error_or_an_info_line()
    {
        var (route, _, emit) = Open();
        for (var index = 0; index < 110; index++)
        {
            emit(new EngineEvent.Console(AppLogLevel.Debug, $"tick {index}"));
        }

        emit(new EngineEvent.Console(AppLogLevel.Info, "ready"));
        for (var index = 0; index < 210; index++)
        {
            emit(new EngineEvent.Console(AppLogLevel.Warning, $"careful {index}"));
        }

        emit(new EngineEvent.PageError("boom"));

        var attempt = AppLogsAttempt.Open();
        route.Route((appEvent, at) => attempt.Steps.RecordAppEvent(appEvent, at));
        var logs = await attempt.App.Logs.SnapshotAsync();
        Assert.Equal(110, logs.Count(entry => entry.Level == AppLogLevel.Debug));
        Assert.Equal(210, logs.Count(entry => entry.Level == AppLogLevel.Warning));
        Assert.Equal((AppLogLevel.Info, "ready"), (logs[110].Level, logs[110].Text));
        Assert.Equal(["boom"], AppLogsAttempt.Messages(await attempt.App.Errors.SnapshotAsync()));
    }

    [Fact]
    public async Task Redacts_what_it_holds_with_the_secrets_known_when_it_arrived_so_a_secret_a_closed_session_took_back_stays_hidden()
    {
        var known = new HashSet<string> { "hunter2" };
        var (route, _, emit) = Open(AppLogsAttempt.Redactor(known));
        emit(
            new EngineEvent.Console(AppLogLevel.Info, "token hunter2", new LogLocation("https://shop.test/?t=hunter2"))
        );
        emit(new EngineEvent.PageError(Error: new ErrorParts("Error", "bad hunter2", "Error: bad hunter2")));
        emit(new EngineEvent.Network("GET", "https://shop.test/?t=hunter2", 500));

        known.Clear();
        var attempt = AppLogsAttempt.Open();
        route.Route((appEvent, at) => attempt.Steps.RecordAppEvent(appEvent, at));
        var logs = await attempt.App.Logs.SnapshotAsync();
        Assert.Equal(("token [secret]", "https://shop.test/?t=[secret]"), (logs[0].Text, logs[0].Location!.Url));
        var error = (await attempt.App.Errors.SnapshotAsync())[0];
        Assert.Equal(("Error", "bad [secret]", "Error: bad [secret]"), (error.Name, error.Message, error.Stack));
        Assert.DoesNotContain(
            "hunter2",
            string.Join("\n", attempt.Steps.AppLog().Select(record => record.Text)),
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Holds_the_engines_own_traceOnly_lines_apart_so_a_burst_of_them_never_pushes_out_an_apps_log_or_error()
    {
        var (route, _, emit) = Open();
        emit(new EngineEvent.Console(AppLogLevel.Info, "ready"));
        emit(new EngineEvent.PageError("boom"));
        for (var index = 0; index < 600; index++)
        {
            emit(new EngineEvent.Console(AppLogLevel.Info, $"[engine] note {index}", TraceOnly: true));
        }

        var attempt = AppLogsAttempt.Open();
        route.Route((appEvent, at) => attempt.Steps.RecordAppEvent(appEvent, at));
        Assert.Equal(["ready"], AppLogsAttempt.Texts(await attempt.App.Logs.SnapshotAsync()));
        Assert.Equal(["boom"], AppLogsAttempt.Messages(await attempt.App.Errors.SnapshotAsync()));
    }

    [Fact]
    public void Cuts_each_text_field_of_what_it_holds_as_app_logs_keeps_it()
    {
        const int cap = 65_536;
        var text = new string('x', cap * 2);
        var (logged, _) = Routed([
            new EngineEvent.Console(AppLogLevel.Info, text, new LogLocation("https://shop.test/" + text)),
            new EngineEvent.PageError(Error: new ErrorParts(text, text, text)),
        ]);
        var fields = logged
            .OfType<AppEvent.Log>()
            .SelectMany(log =>
                new[]
                {
                    log.Entry.Text,
                    log.Entry.Location?.Url ?? "",
                    log.Entry.Error?.Name ?? "",
                    log.Entry.Error?.Message ?? "",
                    log.Entry.Error?.Stack ?? "",
                }
            )
            .Where(field => field != "")
            .ToArray();
        Assert.Equal(6, fields.Length);
        Assert.All(fields, field => Assert.True(field.Length <= cap));
    }

    [Fact]
    public void Holds_what_arrives_while_let_go_with_traceOnly_as_the_traces_alone_until_the_next_route()
    {
        var route = new AppLogRoute();
        var events = new List<AppEvent>();
        AppLogEntry Line(string text) => new(AppLogSource.Console, AppLogLevel.Info, text);
        route.Route(null, traceOnly: true);
        route.Push(Line("between members"));
        route.Navigated("navigated to /next");
        route.Route((appEvent, _) => events.Add(appEvent));
        route.Push(Line("during"));
        route.Route(null);
        route.Push(Line("held"));
        route.Route((appEvent, _) => events.Add(appEvent));
        Assert.Equal(
            [
                Log(Line("between members") with { TraceOnly = true }),
                new AppEvent.Navigation("navigated to /next"),
                Log(Line("during")),
                Log(Line("held")),
            ],
            events
        );
    }

    [Fact]
    public void Reads_the_handles_logs_and_errors_declarations()
    {
        ITargetSession Session(bool declared) =>
            EngineSessionFactory.CreateEngineSession(
                new EngineSessionOptions
                {
                    Engine = new EngineSessionHandle
                    {
                        Logs = declared ? true : null,
                        Errors = declared ? true : null,
                        Dispose = _ => Task.CompletedTask,
                    },
                    EngineName = "toy",
                    TargetName = "toy",
                    ArtifactsDir = Path.GetTempPath(),
                }
            );
        var declared = Session(true);
        var bare = Session(false);
        Assert.Equal(
            [true, true, false, false],
            [declared.ReportsLogs, declared.ReportsErrors, bare.ReportsLogs, bare.ReportsErrors]
        );
    }
}
