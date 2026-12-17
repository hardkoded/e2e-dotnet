// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;

namespace E2E.Electron.Tests.IntegrationLaunch;

/// <summary>Ported from <c>describe('console')</c> in upstream's <c>packages/electron/tests/integration/launch.test.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class ConsoleTests : IAsyncDisposable
{
    private readonly LaunchApp _launch = new();

    public ValueTask DisposeAsync() => _launch.DisposeAsync();

    [Fact]
    public async Task Logs_a_string_V8_shortened_in_an_object_as_so_no_part_of_a_secret_in_it_reaches_the_log()
    {
        var token = "tok_" + string.Concat(Enumerable.Repeat("a1b2c3d4e5", 14));
        var page =
            $"<title>Logged</title><script>console.log({{ token: '{token}' }}); console.log('done');</script>";
        var app = _launch.AppWith(
            $"app.whenReady().then(() => new BrowserWindow({{ show: false }}).loadURL('data:text/html,' + {JsonSerializer.Serialize(Uri.EscapeDataString(page))}));"
        );
        await app.LaunchAsync();
        await DomReads.PollUntilAsync(
            () =>
            {
                lock (app.Logs)
                {
                    return Task.FromResult(app.Logs.Contains("done"));
                }
            },
            found => found
        );
        List<string> logs;
        lock (app.Logs)
        {
            logs = [.. app.Logs];
        }

        Assert.Contains("{token: …}", logs);
        Assert.DoesNotContain(token[..50], string.Join("\n", logs));
    }
}
