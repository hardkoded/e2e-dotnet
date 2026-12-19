// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;
using E2E.Tests.Core;

namespace E2E.Tests.AppLogFiles;

/// <summary>What <c>tests/integration/app-log-files.test.ts</c> declares at the top of the file: the engine that logs on each open, and a reader of the files.</summary>
internal static class AppLogFilesKit
{
    public const string Sibling = "sibling-value-9154";

    /// <summary>The provider of the secret the tests resolve in a context they made (upstream's config <c>secrets: { sibling: () =&gt; SIBLING }</c>).</summary>
    public static readonly SecretProvider SiblingProvider = _ => Task.FromResult(Sibling);

    /// <summary>The session a serial group's member with no step logs on without one (upstream's <c>globalThis.emitAppLog</c>).</summary>
    public static int GroupSession = -1;

    /// <summary>An engine that logs on each open as the path says; the test resolves the secrets the entries hold after them. Upstream's <c>loggingEngine</c>.</summary>
    public static CoreFakeEngine LoggingEngine()
    {
        CoreFakeEngine? fake = null;
        void Log(int index, AppLogLevel level, string text) =>
            fake!.Emit(index, new AppLogEntry(AppLogSource.Console, level, text));
        fake = new CoreFakeEngine(
            [new SemanticNode(new NodeRef("field", ""), Role: "textbox", Name: "Field", Value: "")],
            logs: true,
            errors: true
        )
        {
            OnNavigateAt = (url, index) =>
            {
                var path = new Uri(new Uri("https://counter.test"), url).AbsolutePath;
                switch (path)
                {
                    case "/sibling":
                        Log(index, AppLogLevel.Info, $"context has {Sibling}");
                        return;

                    // 200,000 characters, cut to 65,506 and its marker: the cut keeps the value's first 10.
                    case "/long-echo":
                        Log(index, AppLogLevel.Warning, new string('x', 65_496) + Sibling + new string('z', 134_486));
                        return;
                    case "/echo":
                        Log(index, AppLogLevel.Warning, $"echo {Sibling}");
                        return;

                    // The serial group's session, for its member with no step to log on without one.
                    case "/one":
                        GroupSession = index;
                        break;
                }

                Log(index, AppLogLevel.Warning, $"opened {path}");
            },
        };
        return fake;
    }

    /// <summary>The lines of the JSON Lines file at <paramref name="reportPath"/>, parsed. Upstream's <c>readLines</c>.</summary>
    public static IReadOnlyList<JsonElement> ReadLines(FixtureProject project, string? reportPath) =>
        [
            .. File.ReadAllText(Path.Combine(project.Dir, ".e2e/results", reportPath ?? ""))
                .Split('\n')
                .Where(line => line != "")
                .Select(line => JsonDocument.Parse(line).RootElement.Clone()),
        ];
}
