// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Electron.Cdp;

namespace E2E.Electron;

/// <summary>
/// What is left of upstream's <c>electron/src/console-text.ts</c>; the text of a console call and of an exception is
/// <see cref="E2E.Engine.ConsoleTexts"/>. .NET-only holder name: C# has no free functions.
/// </summary>
internal static class ConsoleTexts
{
    /// <summary>
    /// Releases the remote objects a console call's arguments hold, which otherwise stay in the app's memory for the rest of the run. A
    /// release that fails is ignored: the window may be gone. Upstream's <c>releaseArguments</c>.
    /// </summary>
    internal static void ReleaseArguments(Session session, JsonElement args)
    {
        if (args.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        foreach (var arg in args.EnumerateArray())
        {
            if (String(arg, "objectId") is { } objectId)
            {
                _ = session
                    .SendAsync("Runtime.releaseObject", new { objectId })
                    .ContinueWith(
                        static sent => _ = sent.Exception,
                        CancellationToken.None,
                        TaskContinuationOptions.OnlyOnFaulted,
                        TaskScheduler.Default
                    );
            }
        }
    }

    private static string? String(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
