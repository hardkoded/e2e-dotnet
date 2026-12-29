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
    public static Engine<object> Create(bool errors = true) =>
        new()
        {
            AppIdentity = (_, _) => "test-app",
            Name = "fake",
            Version = "test",
            Platform = "web",
            Start = _ =>
                Task.FromResult(
                    new EngineWorker
                    {
                        Open = open =>
                        {
                            var emit = open.OnEvent!;
                            var pathname = "";
                            void Emit(string message) =>
                                emit(
                                    new EngineEvent.PageError(
                                        Text: message,
                                        Error: new ErrorParts(
                                            "TypeError",
                                            message,
                                            $"TypeError: {message}\n    at page (app.js:1:1)"
                                        )
                                    )
                                );

                            return Task.FromResult(
                                new EngineSessionHandle
                                {
                                    Errors = errors ? true : null,
                                    Observe = (_, _) =>
                                        Task.FromResult(
                                            new EngineSnapshot(
                                                new SemanticNode(new NodeRef("root", ""), Role: "document"),
                                                new ViewportSize { Width = 800, Height = 600 }
                                            )
                                        ),
                                    Navigate = (options, _) =>
                                    {
                                        pathname = Uri.TryCreate(options.Url, UriKind.Absolute, out var uri)
                                            ? uri.AbsolutePath
                                            : options.Url;
                                        if (pathname.StartsWith("/boom", StringComparison.Ordinal))
                                        {
                                            var message =
                                                pathname == "/boom-teardown" ? "failed /boom-teardown" : "failed /boom";
                                            Emit(message);
                                        }

                                        return Task.CompletedTask;
                                    },
                                    Dispose = _ =>
                                    {
                                        if (pathname == "/throws-on-close")
                                        {
                                            // The app log route is still the attempt's while its session closes, as the fake engine's close event is upstream.
                                            Emit("thrown as it closed");
                                        }

                                        return Task.CompletedTask;
                                    },
                                }
                            );
                        },
                        Dispose = _ => Task.CompletedTask,
                    }
                ),
        };
}
