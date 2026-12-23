// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Reports;

namespace E2E.NUnit.Tests.FailOnAppError;

/// <summary>
/// The fake engine of the <c>failOnAppError</c> MCP tests (upstream's <c>throwingEngine</c> in
/// <c>packages/e2e/tests/integration/fail-on-app-error.test.ts</c>): its app throws on every page under <c>/boom</c>, and once as a
/// handle closes after <c>/throws-on-close</c>.
/// </summary>
internal static class FailOnAppErrorEngine
{
    public static EngineHandle Create(bool errors = true)
    {
        var gate = new object();
        var appLogs = new Dictionary<string, Action<AppLogEntry>>(StringComparer.Ordinal);
        var paths = new Dictionary<string, string>(StringComparer.Ordinal);

        void Emit(string attemptId, string message)
        {
            Action<AppLogEntry>? appLog;
            lock (gate)
            {
                _ = appLogs.TryGetValue(attemptId, out appLog);
            }

            appLog?.Invoke(
                new AppLogEntry(
                    AppLogSource.Error,
                    AppLogLevel.Error,
                    message,
                    Error: new ErrorParts("TypeError", message, $"TypeError: {message}\n    at page (app.js:1:1)")
                )
            );
        }

        return EngineManifest.DefineEngine(
            new EngineSpec
            {
                AppIdentity = (_, _) => "test-app",
                Name = "fake",
                Version = "test",
                Platform = "web",
                Errors = errors ? true : null,
                Observe = (_, _) =>
                    Task.FromResult(
                        new EngineSnapshot(
                            new SemanticNode(new NodeRef("root", ""), Role: "document"),
                            new ViewportSize { Width = 800, Height = 600 }
                        )
                    ),
                Session = new EngineSessionSpec
                {
                    Open = (url, context) =>
                    {
                        var pathname = Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.AbsolutePath : url;
                        lock (gate)
                        {
                            paths[context.AttemptId] = pathname;
                        }

                        if (pathname.StartsWith("/boom", StringComparison.Ordinal))
                        {
                            var message = pathname == "/boom-teardown" ? "failed /boom-teardown" : "failed /boom";
                            Emit(context.AttemptId, message);
                        }

                        return Task.CompletedTask;
                    },
                },
                StartAttempt = context =>
                {
                    lock (gate)
                    {
                        appLogs[context.AttemptId] = context.AppLog;
                        paths[context.AttemptId] = "";
                    }

                    return Task.CompletedTask;
                },
                EndAttempt = context =>
                {
                    var attemptId = context.AttemptId ?? "";
                    string path;
                    Action<AppLogEntry>? appLog;
                    lock (gate)
                    {
                        path = paths.TryGetValue(attemptId, out var found) ? found : "";
                        _ = appLogs.TryGetValue(attemptId, out appLog);
                        _ = appLogs.Remove(attemptId);
                        _ = paths.Remove(attemptId);
                    }

                    if (path == "/throws-on-close")
                    {
                        // The app log route is still the attempt's while its session closes, as the fake engine's close event is upstream.
                        appLog?.Invoke(
                            new AppLogEntry(
                                AppLogSource.Error,
                                AppLogLevel.Error,
                                "thrown as it closed",
                                Error: new ErrorParts(
                                    "TypeError",
                                    "thrown as it closed",
                                    "TypeError: thrown as it closed\n    at page (app.js:1:1)"
                                )
                            )
                        );
                    }

                    return Task.CompletedTask;
                },
            }
        );
    }
}
