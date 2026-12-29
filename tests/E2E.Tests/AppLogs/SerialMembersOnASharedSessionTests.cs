// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.AppLogs;

/// <summary>
/// .NET-only: the port's test-framework adapters run the members of a <c>[Serial]</c> group on one shared <see cref="E2ESession"/> rather than
/// one per member, so its <see cref="E2ESession.StartSerialMember"/> and <see cref="E2ESession.FinishSerialMember"/> give each member what upstream's
/// per-member attempt does: its own <c>app.Logs</c> and <c>app.Errors</c>, with what the app logged between members kept by the trace alone.
/// </summary>
public sealed class SerialMembersOnASharedSessionTests
{
    private static async Task<(string[] Logs, string[] Errors)> ReadAsync(App app) =>
        (
            [
                .. (await app.Logs.SnapshotAsync()).Select(entry =>
                    entry.Level.ToString().ToLowerInvariant() + " " + entry.Text
                ),
            ],
            [.. (await app.Errors.SnapshotAsync()).Select(error => error.Name + ": " + error.Message)]
        );

    [Fact]
    public async Task Gives_each_member_only_its_own_logs_and_errors_and_keeps_what_happens_between_members_for_the_trace_alone()
    {
        Action<EngineEvent>? started = null;
        var engine = new Engine<object>
        {
            AppIdentity = (_, _) => "test-app",
            Name = "logging",
            Version = "1.0.0",
            Platform = "custom",
            Start = _ =>
                Task.FromResult(
                    new EngineWorker
                    {
                        Open = open =>
                        {
                            var emit = open.OnEvent!;
                            started = emit;
                            emit(new EngineEvent.Console(E2E.AppLogLevel.Debug, "started"));
                            emit(new EngineEvent.System(E2E.AppLogLevel.Warning, "[engine] handle ready"));
                            return Task.FromResult(
                                new EngineSessionHandle
                                {
                                    Logs = true,
                                    Errors = true,
                                    Observe = (_, _) =>
                                        Task.FromResult(
                                            new EngineSnapshot(
                                                new SemanticNode(new NodeRef("root", ""), Role: "document"),
                                                new E2E.Reports.ViewportSize { Width = 1280, Height = 720 }
                                            )
                                        ),
                                    Navigate = (options, _) =>
                                    {
                                        var pathname = new Uri(
                                            new Uri("http://127.0.0.1:4599"),
                                            options.Url
                                        ).AbsolutePath;
                                        emit(new EngineEvent.Console(E2E.AppLogLevel.Warning, $"opened {pathname}"));
                                        emit(
                                            new EngineEvent.PageError(
                                                Text: $"failed {pathname}",
                                                Error: new ErrorParts("RangeError", $"failed {pathname}", "")
                                            )
                                        );
                                        return Task.CompletedTask;
                                    },
                                    Dispose = _ => Task.CompletedTask,
                                }
                            );
                        },
                        Dispose = _ => Task.CompletedTask,
                    }
                ),
        };

        var session = await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                Definition = engine,
                TestTitle = "serial members",
                BaseUrl = "http://127.0.0.1:4599",
                SerialGroup = true,
            }
        );
        try
        {
            await session.Screen.NavigateAsync("/one");
            var first = await ReadAsync(session.App);
            Assert.Equal(["debug started", "warning opened /one"], first.Logs);
            Assert.Equal(["RangeError: failed /one"], first.Errors);

            session.FinishSerialMember("first", "first", null, false, null, CancellationToken.None);
            started!.Invoke(new EngineEvent.Console(E2E.AppLogLevel.Warning, "between members"));
            started.Invoke(
                new EngineEvent.PageError(
                    Text: "between error",
                    Error: new ErrorParts("TypeError", "between error", "")
                )
            );

            session.StartSerialMember("second", "second");
            var empty = await ReadAsync(session.App);
            Assert.Empty(empty.Logs);
            Assert.Empty(empty.Errors);
            await session.Screen.NavigateAsync("/two");
            var second = await ReadAsync(session.App);
            Assert.Equal(["warning opened /two"], second.Logs);
            Assert.Equal(["RangeError: failed /two"], second.Errors);

            // What the app logged between members is the trace's alone, and the trace's app log leaves debug entries out.
            Assert.Equal(
                [
                    (AppLogSource.System, AppLogLevel.Warning, "[engine] handle ready"),
                    (AppLogSource.Console, AppLogLevel.Warning, "opened /one"),
                    (AppLogSource.Error, AppLogLevel.Error, "failed /one"),
                    (AppLogSource.Console, AppLogLevel.Warning, "between members"),
                    (AppLogSource.Error, AppLogLevel.Error, "between error"),
                    (AppLogSource.Console, AppLogLevel.Warning, "opened /two"),
                    (AppLogSource.Error, AppLogLevel.Error, "failed /two"),
                ],
                session
                    .Recorder.AppLog()
                    .Select(record => ((E2E.AppLogSource)record.Source, record.Level, record.Text))
                    .ToArray()
            );
            session.FinishSerialMember("second", "second", null, false, null, CancellationToken.None);
        }
        finally
        {
            session.Complete();
            await session.DisposeAsync();
        }
    }
}
