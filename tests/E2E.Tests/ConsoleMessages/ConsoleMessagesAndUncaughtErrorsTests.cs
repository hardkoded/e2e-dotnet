// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using E2E.Engine;

namespace E2E.Tests.ConsoleMessages;

/// <summary>
/// Upstream's <c>describe('console messages and uncaught errors')</c> (<c>packages/web/tests/integration/console-messages.test.ts</c>): the console
/// messages and uncaught errors the web engine reports to core, in a real browser, which <c>app.Logs</c>, <c>app.Errors</c>, and each screen's
/// <c>Logs</c> and <c>Errors</c> read. Each has its level, its text, where it was logged from (1-based), the parts of an error, and the tab it came
/// from, frames and dedicated workers included. Not ported: the tests on a persistent browser (the remote Chrome helper and the persistent tabs'
/// left-out entries, which the port does not report yet, issue #3951), the burst of values a frame in another process throws, and the Firefox and
/// WebKit ones (their builds are not installed where the tests run).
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

    private const string NestedConsole = """
        <!doctype html>
        <html>
        <head><title>Fixture Nested Console</title></head>
        <body>
        <iframe srcdoc="<script>console.log('from frame'); setTimeout(() => { throw new Error('frame error'); });</script>"></iframe>
        <script>
          new Worker(URL.createObjectURL(new Blob(["console.log('from worker'); setTimeout(() => { throw new Error('worker error'); });"], { type: 'text/javascript' })));
        </script>
        </body>
        </html>
        """;

    private static readonly Dictionary<string, string> Pages = new()
    {
        ["/"] = "<!doctype html><title>Home</title><h1>Home</h1>",
        ["/console"] = Console,
        ["/page-errors"] = PageErrors,
        ["/thrown-values"] = ThrownValues,
        ["/worker-throws"] = WorkerThrows,
        ["/nested-console"] = NestedConsole,
    };

    internal static Task<TinySite> StartSiteAsync() =>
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

    internal sealed class Opened(TinySite site, IEngineSession session, ConcurrentQueue<AppLogEntry> entries)
        : IAsyncDisposable
    {
        public string Url => site.Url.TrimEnd('/');

        public IBrowserSession Session => (IBrowserSession)session;

        public IReadOnlyList<AppLogEntry> Entries => [.. entries];

        public IReadOnlyList<AppLogEntry> Console => [.. entries.Where(entry => entry.Source == AppLogSource.Console)];

        public IReadOnlyList<AppLogEntry> Errors => [.. entries.Where(entry => entry.Source == AppLogSource.Error)];

        public async Task GotoAsync(string path) => await session.OpenAsync(Url + path, CancellationToken.None);

        /// <summary>A call on the tab shown (upstream's <c>operation()</c>).</summary>
        public static OperationContext Operation(string? screen = null) =>
            OperationContext.Test with
            {
                Timeout = TimeSpan.FromSeconds(30),
                Screen = screen,
            };

        public Task<IReadOnlyList<EngineScreen>> ScreensAsync() =>
            session.ScreensAsync(Operation(), CancellationToken.None);

        public Task<EngineScreen> OpenScreenAsync() => session.OpenScreenAsync(Operation(), CancellationToken.None);

        /// <summary>Opens <paramref name="path"/> on the screen <paramref name="screen"/> names, as <c>screen.navigate()</c> there does (upstream's <c>navigateOn</c>).</summary>
        public Task NavigateOnAsync(string screen, string path) =>
            session.OpenAsync(Url + path, Operation(screen), CancellationToken.None);

        public async ValueTask DisposeAsync()
        {
            await session.DisposeAsync();
            site.Dispose();
        }
    }

    internal static async Task<Opened> StartAsync(
        IReadOnlyList<WebInitScript>? initScripts = null,
        BrowserName? browser = null
    )
    {
        var site = await StartSiteAsync();
        var entries = new ConcurrentQueue<AppLogEntry>();
        var engine = new WebEngine(
            new WebEngineOptions
            {
                Headless = true,
                InitScripts = initScripts ?? [],
                BrowserName = browser ?? BrowserName.Chromium,
            }
        );
        var session = await engine.StartAsync(
            new EngineStartOptions { BaseUrl = site.Url, AppLog = entries.Enqueue },
            CancellationToken.None
        );
        return new Opened(site, session, entries);
    }

    private static (string ScreenId, bool FirstScreen) ScreenOf(AppLogEntry entry) =>
        (entry.ScreenId ?? "", entry.FirstScreen);

    internal static async Task PollAsync(Func<bool> condition, int timeoutMs = 5_000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (!condition() && DateTime.UtcNow < deadline)
        {
            await Task.Delay(25);
        }

        Assert.True(condition(), "the condition did not hold in time");
    }

    internal static async Task PollAsync(Func<Task<bool>> condition, int timeoutMs = 5_000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (!await condition() && DateTime.UtcNow < deadline)
        {
            await Task.Delay(25);
        }

        Assert.True(await condition(), "the condition did not hold in time");
    }

    private static IReadOnlyList<string> Texts(IEnumerable<AppLogEntry> entries) =>
        [.. entries.Select(entry => entry.Text)];

    /// <summary>The text of each console message among <paramref name="entries"/>, sorted (upstream's <c>texts</c>).</summary>
    private static IReadOnlyList<string> SortedTexts(IEnumerable<AppLogEntry> entries) =>
        [
            .. entries
                .Where(entry => entry.Source == AppLogSource.Console)
                .Select(entry => entry.Text)
                .Order(StringComparer.Ordinal),
        ];

    internal static IReadOnlyList<string> Messages(IEnumerable<AppLogEntry> errors) =>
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
        var first = (await opened.ScreensAsync())[0];
        LogLocation At(int line) => new($"{opened.Url}/console", line, 9);

        await PollAsync(() => opened.Console.Count >= 7);
        Assert.Equal(
            [
                (AppLogLevel.Info, "ready", first.Id, true, At(5)),
                (AppLogLevel.Info, "note", first.Id, true, At(6)),
                (AppLogLevel.Warning, "slow", first.Id, true, At(7)),
                (AppLogLevel.Error, "broken 42", first.Id, true, At(8)),
                (AppLogLevel.Debug, "details", first.Id, true, At(9)),
                (AppLogLevel.Error, "checked", first.Id, true, At(10)),
                (AppLogLevel.Info, "[row]", first.Id, true, At(11)),
            ],
            opened.Console.Select(entry =>
                (entry.Level, entry.Text, entry.ScreenId!, entry.FirstScreen, entry.Location!)
            )
        );
    }

    [Fact]
    public async Task Reports_thrown_errors_and_unhandled_rejections_with_their_name_message_and_stack()
    {
        await using var opened = await StartAsync();
        await opened.GotoAsync("/page-errors");
        var first = (await opened.ScreensAsync())[0];

        await PollAsync(() => opened.Errors.Count >= 2);
        Assert.Equal(["rejected", "thrown"], Messages(opened.Errors));
        foreach (var entry in opened.Errors)
        {
            var name = entry.Error!.Message == "thrown" ? "TypeError" : "Error";
            Assert.Equal((first.Id, true), ScreenOf(entry));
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

    [Fact]
    public async Task Names_the_screen_of_the_entries_a_page_logs_before_it_joins_the_tabs()
    {
        await using var opened = await StartAsync(
            initScripts: [WebInitScript.FromSource("console.log(`init ${location.protocol}`)")]
        );
        await opened.GotoAsync("/");
        var first = (await opened.ScreensAsync())[0];
        await opened.Session.EvaluateAsync(
            "(() => { window.open('/console', '_blank'); return null; })()",
            null,
            false,
            CancellationToken.None
        );

        await PollAsync(async () => (await opened.ScreensAsync()).Count == 2);
        var second = (await opened.ScreensAsync())[1];
        IReadOnlyList<AppLogEntry> From(string id) => [.. opened.Entries.Where(entry => entry.ScreenId == id)];
        string[] expected = ["[row]", "broken 42", "checked", "details", "note", "ready", "slow"];
        await PollAsync(() => expected.All(text => SortedTexts(From(second.Id)).Contains(text)));
        Assert.All(expected, text => Assert.Contains(text, SortedTexts(From(second.Id))));
        Assert.Equal(["init about:", "init http:"], Texts(From(first.Id)));
        Assert.All(From(first.Id), entry => Assert.True(entry.FirstScreen));
        Assert.DoesNotContain(opened.Entries, entry => entry.ScreenId is null);
    }

    [Fact]
    public async Task Reports_the_messages_and_errors_of_the_tabs_frames_and_dedicated_workers_as_the_tabs()
    {
        await using var opened = await StartAsync();
        await opened.GotoAsync("/nested-console");
        var first = (await opened.ScreensAsync())[0];

        await PollAsync(() => SortedTexts(opened.Entries).SequenceEqual(["from frame", "from worker"]));
        Assert.Equal(["from frame", "from worker"], SortedTexts(opened.Entries));
        await PollAsync(() => Messages(opened.Errors).SequenceEqual(["frame error", "worker error"]));
        Assert.Equal(["frame error", "worker error"], Messages(opened.Errors));
        Assert.All(opened.Entries, entry => Assert.Equal((first.Id, true), ScreenOf(entry)));
    }

    [Fact]
    public async Task Names_a_background_tab_as_the_screen_of_its_entries_never_as_the_first()
    {
        await using var opened = await StartAsync();
        await opened.GotoAsync("/");
        var first = (await opened.ScreensAsync())[0];
        var second = await opened.OpenScreenAsync();

        await opened.NavigateOnAsync(second.Id, "/console");
        await opened.NavigateOnAsync(second.Id, "/page-errors");
        await opened.GotoAsync("/nested-console");

        await PollAsync(() => opened.Entries.Count >= 13);
        Assert.Equal(13, opened.Entries.Count);
        IReadOnlyList<AppLogEntry> From(string id) => [.. opened.Entries.Where(entry => entry.ScreenId == id)];
        Assert.Equal(
            ["[row]", "broken 42", "checked", "details", "note", "ready", "slow"],
            SortedTexts(From(second.Id))
        );
        Assert.Equal(
            ["rejected", "thrown"],
            Messages(From(second.Id).Where(entry => entry.Source == AppLogSource.Error))
        );
        Assert.All(From(second.Id), entry => Assert.False(entry.FirstScreen));
        Assert.Equal(["from frame", "from worker"], SortedTexts(From(first.Id)));
        Assert.All(From(first.Id), entry => Assert.True(entry.FirstScreen));
        Assert.Equal([true, false], (await opened.ScreensAsync()).Select(screen => screen.Active));
    }
}
