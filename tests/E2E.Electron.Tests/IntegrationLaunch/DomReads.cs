// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;
using ElectronLocate = E2E.Electron.Locate;

namespace E2E.Electron.Tests.IntegrationLaunch;

/// <summary>
/// What the <c>describe</c>s of upstream's <c>packages/electron/tests/integration/dom-reads.test.ts</c> that read a window's DOM repeat inline: the data URL a page is
/// loaded from, the walk of a read's tree, and a poll like vitest's <c>expect.poll</c>. .NET-only: C# has no inline closures shared across test files.
/// </summary>
internal static class DomReads
{
    /// <summary>The app body of a test that loads <paramref name="page"/> from a data URL in a hidden window.</summary>
    public static string LoadingPage(string page) =>
        $"app.whenReady().then(() => new BrowserWindow({{ show: false }}).loadURL('data:text/html,' + {JsonSerializer.Serialize(Uri.EscapeDataString(page))}));";

    /// <summary>The nodes of a window's read, of every element as a locator reads them by default, or of the observation's tree, in document order. Upstream's <c>walk</c> over <c>readWindow(..., 'all', ...)</c>.</summary>
    public static async Task<List<SemanticNode>> NodesAsync(AppWindow window, ReadMode mode = ReadMode.All)
    {
        var nodes = new List<SemanticNode>();
        Walk(
            (
                await ElectronLocate
                    .ReadWindowAsync(new DevTools(), window, mode, new ReadContext("data-testid", [window]))
                    .ConfigureAwait(false)
            ).Root,
            nodes
        );
        return nodes;
    }

    /// <summary>Polls <paramref name="read"/> until <paramref name="done"/> holds, as vitest's <c>expect.poll</c> does (every 50 ms), and fails with the last read.</summary>
    public static async Task<T> PollUntilAsync<T>(Func<Task<T>> read, Func<T, bool> done, int timeoutMs = 5000)
    {
        var until = Environment.TickCount64 + timeoutMs;
        T last;
        for (; ; )
        {
            last = await read().ConfigureAwait(false);
            if (done(last))
            {
                return last;
            }

            if (Environment.TickCount64 > until)
            {
                throw new Xunit.Sdk.XunitException(
                    $"the poll did not reach its expectation within {timeoutMs} ms; last read: {last}"
                );
            }

            await Task.Delay(50).ConfigureAwait(false);
        }
    }

    /// <summary>A value an evaluation returned, as text: a JSON string's own text, anything else as JSON.</summary>
    public static string? Text(object? value) =>
        value switch
        {
            JsonElement { ValueKind: JsonValueKind.String } text => text.GetString(),
            JsonElement { ValueKind: JsonValueKind.Null or JsonValueKind.Undefined } => null,
            null => null,
            _ => value.ToString(),
        };

    private static void Walk(SemanticNode node, List<SemanticNode> into)
    {
        into.Add(node);
        foreach (var child in node.Children ?? [])
        {
            Walk(child, into);
        }
    }
}
