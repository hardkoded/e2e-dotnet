// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using E2E.Engine;

namespace E2E.Tests.ConsoleMessages;

/// <summary>
/// Upstream's <c>describe('console messages and uncaught errors')</c> (<c>packages/web/tests/integration/console-messages.test.ts</c>): the console
/// messages and uncaught errors the web engine reports to core, in a real browser, which <c>app.Logs</c> and <c>app.Errors</c> read. Each has its
/// level, its text, where it was logged from (1-based), and the parts of an error. Not ported: the tests on a persistent browser (they need the
/// remote Chrome helper and the persistent tabs' left-out entries, which the port does not report yet), the burst of values a frame in another
/// process throws, and the Firefox and WebKit ones (their builds are not installed where the tests run).
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class ConsoleMessagesAndUncaughtErrorsTests
{
    private const string Console = """
        <!doctype html>
        <html>
        <head><title>Fixture Console</title></head>
        <body><script>
        console.log('ready');
        console.info('note');
        console.warn('slow');
        console.error('broken', 42);
        console.debug('details');
        console.assert(false, 'checked');
        console.table(['row']);
        console.log('   ');
        </script></body>
        </html>
        """;

    private const string PageErrors = """
        <!doctype html>
        <html>
        <head><title>Fixture Page Errors</title></head>
        <body><script>
          Promise.reject(new Error('rejected'));
          setTimeout(() => { throw new TypeError('thrown'); });
        </script></body>
        </html>
        """;

    private const string ThrownValues = """
        <!doctype html>
        <html>
        <head><title>Fixture Thrown Values</title></head>
        <body><script>
          Promise.reject('plain');
          Promise.reject('Request failed: 500');
          setTimeout(() => { throw 7; });
          setTimeout(() => { throw 'token:hunter2'; });
          setTimeout(() => { throw ':ready'; });
          setTimeout(() => { throw 'UI:'; });
        </script></body>
        </html>
        """;

    private const string WorkerThrows = """
        <!doctype html>
        <html>
        <head><title>Fixture Worker Throws</title></head>
        <body><script>
          const source = "setTimeout(() => { throw 'plain'; }); Promise.reject({ status: 500 });";
          new Worker(URL.createObjectURL(new Blob([source], { type: 'text/javascript' })));
        </script></body>
        </html>
        """;

    private static readonly Dictionary<string, string> Pages = new()
    {
        ["/"] = "<!doctype html><title>Home</title><h1>Home</h1>",
        ["/console"] = Console,
        ["/page-errors"] = PageErrors,
        ["/thrown-values"] = ThrownValues,
        ["/worker-throws"] = WorkerThrows,
    };

    private static Task<TinySite> StartSiteAsync() =>
        TinySite.StartAsync(async context =>
        {
            if (Pages.TryGetValue(context.Request.Url!.AbsolutePath, out var page))
            {
                await TinySite.RespondAsync(context, page);
                return;
            }

            context.Response.StatusCode = 404;
            context.Response.Close();
        });

    private sealed class Opened(TinySite site, IEngineSession session, ConcurrentQueue<AppLogEntry> entries)
        : IAsyncDisposable
    {
        public string Url => site.Url.TrimEnd('/');

        public IBrowserSession Session => (IBrowserSession)session;

        public async Task GotoAsync(string path) => await session.OpenAsync(Url + path, CancellationToken.None);

        public IReadOnlyList<AppLogEntry> Console => [.. entries.Where(entry => entry.Source == AppLogSource.Console)];

        public IReadOnlyList<AppLogEntry> Errors => [.. entries.Where(entry => entry.Source == AppLogSource.Error)];

        public async ValueTask DisposeAsync()
        {
            await session.DisposeAsync();
            site.Dispose();
        }
    }

    private static async Task<Opened> StartAsync()
    {
        var site = await StartSiteAsync();
        var entries = new ConcurrentQueue<AppLogEntry>();
        var session = await new WebEngine(headless: true).StartAsync(
            new EngineStartOptions { BaseUrl = site.Url, AppLog = entries.Enqueue },
            CancellationToken.None
        );
        return new Opened(site, session, entries);
    }

    private static async Task PollAsync(Func<bool> condition, int timeoutMs = 5_000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (!condition() && DateTime.UtcNow < deadline)
        {
            await Task.Delay(25);
        }

        Assert.True(condition(), "the condition did not hold in time");
    }

    private static IReadOnlyList<string> Messages(IEnumerable<AppLogEntry> errors) =>
        [.. errors.Select(entry => entry.Error?.Message ?? "").Order(StringComparer.Ordinal)];

    [Fact]
    public void Declares_logs_and_errors()
    {
        var capabilities = ((IEngine)new WebEngine(headless: true)).Capabilities;
        Assert.True(capabilities.HasFlag(EngineCapabilities.Logs));
        Assert.True(capabilities.HasFlag(EngineCapabilities.Errors));
    }

    [Fact]
    public async Task Reports_each_console_message_with_its_level_its_text_and_where_it_was_logged_from()
    {
        await using var opened = await StartAsync();
        await opened.GotoAsync("/console");
        LogLocation At(int line) => new($"{opened.Url}/console", line, 9);

        await PollAsync(() => opened.Console.Count >= 7);
        Assert.Equal(
            [
                (AppLogLevel.Info, "ready", At(5)),
                (AppLogLevel.Info, "note", At(6)),
                (AppLogLevel.Warning, "slow", At(7)),
                (AppLogLevel.Error, "broken 42", At(8)),
                (AppLogLevel.Debug, "details", At(9)),
                (AppLogLevel.Error, "checked", At(10)),
                (AppLogLevel.Info, "[row]", At(11)),
            ],
            opened.Console.Select(entry => (entry.Level, entry.Text, entry.Location!))
        );
    }

    [Fact]
    public async Task Reports_thrown_errors_and_unhandled_rejections_with_their_name_message_and_stack()
    {
        await using var opened = await StartAsync();
        await opened.GotoAsync("/page-errors");

        await PollAsync(() => opened.Errors.Count >= 2);
        Assert.Equal(["rejected", "thrown"], Messages(opened.Errors));
        foreach (var entry in opened.Errors)
        {
            var name = entry.Error!.Message == "thrown" ? "TypeError" : "Error";
            Assert.Equal(name, entry.Error.Name);
            Assert.Contains($"{name}: {entry.Error.Message}", entry.Error.Stack, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Reports_thrown_and_rejected_non_Error_values_as_their_whole_text_with_an_empty_stack_in_Chromium()
    {
        await using var opened = await StartAsync();
        await opened.GotoAsync("/thrown-values");

        await PollAsync(() => opened.Errors.Count >= 6);
        Assert.Equal(["7", ":ready", "Request failed: 500", "UI:", "plain", "token:hunter2"], Messages(opened.Errors));
        foreach (var entry in opened.Errors)
        {
            Assert.Equal(new ErrorParts("", entry.Error!.Message, ""), entry.Error);
        }
    }

    [Fact]
    public async Task Reports_an_Error_with_no_stack_frames_in_Chromium_at_once()
    {
        await using var opened = await StartAsync();
        await opened.GotoAsync("/");
        await opened.Session.EvaluateAsync(
            "(setTimeout(() => { Error.stackTraceLimit = 0; throw new SyntaxError('no frames'); }), null)",
            null,
            false,
            CancellationToken.None
        );

        await PollAsync(() => opened.Errors.Count >= 1, 500);
        Assert.Equal([new ErrorParts("SyntaxError", "no frames", "")], opened.Errors.Select(entry => entry.Error));
    }

    [Fact]
    public async Task Reports_the_values_a_worker_throws_and_rejects_with_in_Chromium_at_once()
    {
        await using var opened = await StartAsync();
        await opened.GotoAsync("/worker-throws");

        await PollAsync(() => opened.Errors.Count >= 2, 500);
        Assert.Contains(new ErrorParts("", "plain", ""), opened.Errors.Select(entry => entry.Error));
        Assert.Contains(new ErrorParts("", "Object", ""), opened.Errors.Select(entry => entry.Error));
    }

    [Fact]
    public async Task Reports_an_empty_rejection_with_a_line_of_its_own_and_an_apps_own_Failed_to_load_resource_message()
    {
        await using var opened = await StartAsync();
        await opened.GotoAsync("/");
        await opened.Session.EvaluateAsync(
            "(console.error('Failed to load resource: invoice'), setTimeout(() => { void Promise.reject(''); }), null)",
            null,
            false,
            CancellationToken.None
        );

        await PollAsync(() => opened.Errors.Count >= 1);
        Assert.Equal(new ErrorParts("", "", ""), Assert.Single(opened.Errors).Error);
        Assert.Equal(["Failed to load resource: invoice"], opened.Console.Select(entry => entry.Text));
    }
}
