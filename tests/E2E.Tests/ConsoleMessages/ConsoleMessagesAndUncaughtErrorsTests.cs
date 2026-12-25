// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using E2E.Engine;
using Microsoft.Playwright;

namespace E2E.Tests.ConsoleMessages;

/// <summary>
/// Upstream's <c>describe('console messages and uncaught errors')</c> (<c>packages/web/tests/integration/console-messages.test.ts</c>): the console
/// messages and uncaught errors the web engine reports to core, in a real browser, which <c>app.Logs</c>, <c>app.Errors</c>, and each screen's
/// <c>Logs</c> and <c>Errors</c> read. Each has its level, its text, where it was logged from (1-based), the parts of an error, and the tab it came
/// from, frames and dedicated workers included. On a persistent browser, nothing from before the handle opened, and nothing from another tab it had
/// open or another client opens, is reported. Not ported: the Firefox and WebKit ones (their builds are not installed where the tests run).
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

    // Each target throws an Error whose own name is empty, and a plain object with a name, which Playwright for .NET reports by another name.
    private const string NamedThrows = """
        <!doctype html>
        <html>
        <head><title>Fixture Named Throws</title></head>
        <body><script>
          class Unnamed extends Error { name = ''; }
          throw new Unnamed('early');
        </script><script>
          const nested = "class Unnamed extends Error { name = ''; }\nsetTimeout(() => { throw new Unnamed('nested worker'); });";
          const source = "class Unnamed extends Error { name = ''; }\nsetTimeout(() => { throw new Unnamed('worker'); });\nsetTimeout(() => { throw { name: 'Named' }; });\nnew Worker(URL.createObjectURL(new Blob([" + JSON.stringify(nested) + "])));";
          new Worker(URL.createObjectURL(new Blob([source], { type: 'text/javascript' })));
          const frame = document.createElement('iframe');
          frame.src = 'http://localhost:' + location.port + '/named-frame';
          document.body.append(frame);
        </script></body>
        </html>
        """;

    private const string NamedFrame = """
        <!doctype html>
        <script>
          class Unnamed extends Error { name = ''; }
          setTimeout(() => { throw new Unnamed('other process'); });
        </script>
        """;

    private const string ThrownBurst = """
        <!doctype html>
        <html>
        <head><title>Fixture Thrown Burst</title></head>
        <body><script>
          for (let index = 0; index <= 100; index += 1) setTimeout(() => { throw 'burst:' + index; });
        </script></body>
        </html>
        """;

    private const string ConsoleTicks = """
        <!doctype html>
        <html>
        <head><title>Fixture Console Ticks</title></head>
        <body><script>
          setInterval(() => {
            console.log('still open');
            throw new Error('still open');
          });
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
        ["/thrown-burst"] = ThrownBurst,
        ["/worker-throws"] = WorkerThrows,
        ["/named-throws"] = NamedThrows,
        ["/named-frame"] = NamedFrame,
        ["/console-ticks"] = ConsoleTicks,
        ["/nested-console"] = NestedConsole,
    };

    private static Task<TinySite> StartSiteAsync() =>
        TinySite.StartAsync(
            async context =>
            {
                if (Pages.TryGetValue(context.Request.Url!.AbsolutePath, out var page))
                {
                    await TinySite.RespondAsync(context, page);
                    return;
                }

                context.Response.StatusCode = 404;
                context.Response.Close();
            },
            extraHosts: ["localhost"]
        );

    internal sealed class Opened(
        TinySite site,
        IEngineSession session,
        ConcurrentQueue<AppLogEntry> entries,
        RemoteChrome? remote = null
    ) : IAsyncDisposable
    {
        public string Url => site.Url.TrimEnd('/');

        public IBrowserSession Session => (IBrowserSession)session;

        public IEngineSession EngineSession => session;

        public RemoteChrome? Remote => remote;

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
            if (remote is not null)
            {
                await remote.DisposeAsync();
            }
        }
    }

    /// <summary>Counts the uncaught errors a page reports, as Playwright's <c>page.pageErrors()</c> records them (upstream's <c>tab.pageErrors({ filter: 'all' })</c>).</summary>
    private sealed class PageErrorCounter
    {
        private int _count;

        public PageErrorCounter(IPage page) => page.PageError += (_, _) => Interlocked.Increment(ref _count);

        public int Count => Volatile.Read(ref _count);
    }

    internal static async Task<Opened> StartAsync(
        IReadOnlyList<WebInitScript>? initScripts = null,
        BrowserName? browser = null
    )
    {
        var site = await StartSiteAsync();
        var entries = new ConcurrentQueue<AppLogEntry>();
        var engine = new WebEngineAdapter(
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

    /// <summary>Opens an attempt on a remote Chrome whose own tab first ran <paramref name="prepare"/> (upstream's <c>startPersistent</c>).</summary>
    private static async Task<Opened> StartPersistentAsync(
        Func<IPage, string, Task> prepare,
        IReadOnlyList<WebInitScript>? initScripts = null
    )
    {
        var site = await StartSiteAsync();
        var remote = await RemoteChrome.LaunchAsync();
        try
        {
            using (var playwright = await Playwright.CreateAsync())
            {
                var host = await playwright.Chromium.ConnectOverCDPAsync(remote.Endpoint);
                try
                {
                    await prepare(host.Contexts[0].Pages[0], site.Url.TrimEnd('/'));
                }
                finally
                {
                    await host.CloseAsync();
                }
            }

            var entries = new ConcurrentQueue<AppLogEntry>();
            var engine = new WebEngineAdapter(
                new WebEngineOptions
                {
                    Headless = true,
                    Connect = new WebConnectOptions
                    {
                        CdpEndpoint = _ => Task.FromResult<CdpTarget>(remote.Endpoint),
                        ReconnectEndpoint = _ => Task.FromResult<CdpTarget>(remote.Endpoint),
                    },
                    InitScripts = initScripts,
                }
            );
            var session = await engine.StartAsync(
                new EngineStartOptions { BaseUrl = site.Url, AppLog = entries.Enqueue },
                CancellationToken.None
            );
            return new Opened(site, session, entries, remote);
        }
        catch
        {
            await remote.DisposeAsync();
            site.Dispose();
            throw;
        }
    }

    private static string[] Paths(Opened opened) =>
        [
            .. WebEngineAdapter
                .SurfaceOf(opened.EngineSession)!
                .Context()
                .Pages.Select(page => new Uri(page.Url).AbsolutePath)
                .Order(StringComparer.Ordinal),
        ];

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
        var capabilities = ((IEngine)new WebEngineAdapter(headless: true)).Capabilities;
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
    public async Task Lets_the_page_collect_an_object_it_logged_once_Chromiums_console_history_drops_it()
    {
        await using var opened = await StartAsync();
        await opened.GotoAsync("/console");
        await opened.Session.EvaluateAsync(
            """
            () => {
              const record = { id: 1 };
              console.debug('record', record);
              window.logged = new WeakRef(record);
              for (let line = 0; line < 1000; line += 1) console.debug('filler');
            }
            """,
            null,
            false,
            CancellationToken.None
        );
        await PollAsync(() => opened.Console.Count(entry => entry.Text == "filler") == 1000);

        var context = WebEngineAdapter.SurfaceOf(opened.EngineSession)!.Context();
        var page = context.Pages[0];
        var session = await context.NewCDPSessionAsync(page);
        await session.SendAsync("HeapProfiler.collectGarbage");
        Assert.True(await page.EvaluateAsync<bool>("() => window.logged.deref() === undefined"));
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
    public async Task Reports_a_plain_object_or_array_by_its_properties_and_any_other_object_as_the_browser_describes_it()
    {
        await using var opened = await StartAsync();
        await opened.GotoAsync("/");
        var date = (
            await opened.Session.EvaluateAsync(
                """
                () => {
                  const at = new Date(Date.UTC(2026, 0, 2, 3, 4, 5));
                  console.log('plain', { id: 7 }, [1, 'two']);
                  console.info('Filled', { qty: 10, price: 100, get value() { return this.qty * this.price; } });
                  console.log('at', at);
                  console.log('pattern', /^\d+$/g);
                  console.log('cache', new Map([['user', 1]]), new Set(['a', 'b']));
                  console.log('request', new URL('https://api.example.test/v1/orders?id=7'));
                  console.log('clicked', document.body);
                  console.log('pending', Promise.resolve(1));
                  console.log('wide', { a: 1, b: 2, c: 3, d: 4, e: 5, f: 6, g: 7 }, Array.from({ length: 101 }, () => 0));
                  document.body.className = 'a b';
                  console.log('indexed', '2026-10-03'.match(/(\d+)-(\d+)/), document.body.classList);
                  return String(at);
                }
                """,
                null,
                false,
                CancellationToken.None
            )
        )!.Value.GetString();

        await PollAsync(() => opened.Console.Count >= 10);
        Assert.Equal(
            [
                "Filled {qty: 10, price: 100, value: undefined}",
                $"at {date}",
                "cache Map(1) Set(2)",
                "clicked body",
                "indexed [2026-10, 2026, 10] [a, b]",
                "pattern /^\\d+$/g",
                "pending Promise",
                "plain {id: 7} [1, two]",
                "request URL",
                $"wide {{a: 1, b: 2, c: 3, d: 4, e: 5}} [{string.Join(", ", Enumerable.Repeat("0", 100))}]",
            ],
            SortedTexts(opened.Console)
        );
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
    public async Task Reports_the_name_an_Error_inherits_from_its_class_apart_from_its_message_and_the_own_name_of_an_error_even_an_empty_one()
    {
        await using var opened = await StartAsync();
        await opened.GotoAsync("/");
        // A script of the page's own: what a function screen.evaluate ran throws arrives with no exception object.
        await opened.Session.EvaluateAsync(
            "(source) => { document.body.append(Object.assign(document.createElement('script'), { textContent: source })); return null; }",
            "class DeviceError extends Error { get name() { return 'Media Error'; } }\nsetTimeout(() => { throw new DeviceError('Audio disconnected'); });\nsetTimeout(() => { throw new DeviceError('Audio disconnected: '.repeat(6)); });\nclass InvoiceExportError extends Error { name = ''; }\nsetTimeout(() => { throw new InvoiceExportError('Invoice is locked'); });\nfunction AxiosError(message, code, config, request, response) { Error.captureStackTrace(this, AxiosError); this.message = message; this.name = 'AxiosError'; this.code = code; this.config = config; this.request = request; this.response = response; this.status = response.status; }\nObject.setPrototypeOf(AxiosError.prototype, Error.prototype);\nsetTimeout(() => { throw { name: 'NetworkFailure', stack: 'NetworkFailure: remote trace' }; });\nsetTimeout(() => { void Promise.reject(new AxiosError('Request failed with status code 500', 'ERR_BAD_RESPONSE', { url: '/orders' }, {}, { status: 500 })); });",
            hasArg: true,
            CancellationToken.None
        );

        // V8 shortens a message of more than 100 characters in the preview.
        await PollAsync(() => opened.Errors.Count >= 5);
        Assert.Equal(
            [
                ("Media Error", "Audio disconnected"),
                ("Media Error", string.Concat(Enumerable.Repeat("Audio disconnected: ", 6))),
                ("", "Invoice is locked"),
                ("", "Object"),
                ("AxiosError", "AxiosError"),
            ],
            opened.Errors.Select(entry => (entry.Error?.Name, entry.Error?.Message))
        );
    }

    // .NET-only: upstream's engine attaches to these targets itself, and no upstream it asserts their names. A popup's first document throws
    // before the session on it opens.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Reports_the_name_of_an_error_thrown_by_a_worker_by_a_frame_in_another_process_and_before_the_session_opened(
        bool popup
    )
    {
        await using var opened = await StartAsync();
        await opened.GotoAsync(popup ? "/" : "/named-throws");
        if (popup)
        {
            await opened.Session.EvaluateAsync(
                "(window.open('/named-throws'), null)",
                null,
                false,
                CancellationToken.None
            );
        }

        await PollAsync(() => opened.Errors.Count >= 6);
        Assert.Equal(
            [
                ("", "Object"),
                ("", "early"),
                ("", "nested worker"),
                // Chromium tells a worker's own parent that one of its workers threw, with no value.
                ("", "null"),
                ("", "other process"),
                ("", "worker"),
            ],
            opened
                .Errors.Select(entry => (entry.Error!.Name, entry.Error.Message))
                .OrderBy(error => error.Message, StringComparer.Ordinal)
        );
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

    [Fact]
    public async Task Reports_nothing_from_before_the_attempt_on_a_persistent_browser_while_reporting_init_script_entries()
    {
        await using var opened = await StartPersistentAsync(
            async (tab, url) =>
            {
                var errors = new PageErrorCounter(tab);
                await tab.GotoAsync(url + "/page-errors");
                await tab.EvaluateAsync("() => { console.log('before the attempt'); return null; }");
                await PollAsync(() => errors.Count == 2);
            },
            initScripts:
            [
                WebInitScript.FromSource(
                    "if (location.protocol === 'http:') { console.log('from init script'); throw new Error('from init script'); }"
                ),
            ]
        );
        await opened.GotoAsync("/");
        await opened.Session.EvaluateAsync("(console.log('after'), null)", null, false, CancellationToken.None);

        await PollAsync(() => SortedTexts(opened.Entries).SequenceEqual(["after", "from init script"]));
        await PollAsync(() => Messages(opened.Errors).SequenceEqual(["from init script"]));
        Assert.Equal(["after", "from init script"], SortedTexts(opened.Entries));
        Assert.Equal(["from init script"], Messages(opened.Errors));
    }

    [Fact]
    public async Task Reports_nothing_the_persistent_tabs_document_logs_or_throws_until_it_leaves()
    {
        await using var opened = await StartPersistentAsync(
            async (tab, url) =>
            {
                var errors = new PageErrorCounter(tab);
                await tab.GotoAsync(url + "/console-ticks");
                await PollAsync(() => errors.Count > 0);
            }
        );
        await opened.GotoAsync("/");
        await opened.Session.EvaluateAsync("(console.log('after'), null)", null, false, CancellationToken.None);

        await PollAsync(() => SortedTexts(opened.Entries).SequenceEqual(["after"]));
        Assert.Equal(["after"], SortedTexts(opened.Entries));
        Assert.Empty(opened.Errors);
    }

    [Fact]
    public async Task Reports_nothing_from_another_tab_the_persistent_browser_had_open_across_a_reconnect_too()
    {
        // Both tabs tick, since the browser does not say which of them it lists first, the one the attempt takes.
        await using var opened = await StartPersistentAsync(
            async (tab, url) =>
            {
                var other = await tab.Context.NewPageAsync();
                var pages = new[] { tab, other };
                var counters = pages.Select(page => new PageErrorCounter(page)).ToArray();
                for (var index = 0; index < pages.Length; index++)
                {
                    await pages[index].GotoAsync(url + "/console-ticks");
                    await PollAsync(() => counters[index].Count > 0);
                }
            }
        );
        await opened.GotoAsync("/");
        await opened.Session.EvaluateAsync("(console.log('after'), null)", null, false, CancellationToken.None);
        await PollAsync(() => SortedTexts(opened.Entries).SequenceEqual(["after"]));

        await WebEngineAdapter.SurfaceOf(opened.EngineSession)!.Context().Browser!.CloseAsync();
        await opened.Session.EvaluateAsync("(console.log('reconnected'), null)", null, false, CancellationToken.None);

        await PollAsync(() => SortedTexts(opened.Entries).SequenceEqual(["after", "reconnected"]));
        Assert.Equal(["after", "reconnected"], SortedTexts(opened.Entries));
        Assert.Empty(opened.Errors);
        Assert.Equal(["/", "/console-ticks"], Paths(opened));
    }

    [Fact]
    public async Task Reports_nothing_from_a_tab_another_client_opens_in_the_persistent_browser_during_the_attempt()
    {
        await using var opened = await StartPersistentAsync((_, _) => Task.CompletedTask);
        await opened.GotoAsync("/");
        using (var playwright = await Playwright.CreateAsync())
        {
            var host = await playwright.Chromium.ConnectOverCDPAsync(opened.Remote!.Endpoint);
            try
            {
                var other = await host.Contexts[0].NewPageAsync();
                var errors = new PageErrorCounter(other);
                await other.GotoAsync(opened.Url + "/console-ticks");
                await PollAsync(() => errors.Count > 0);
            }
            finally
            {
                await host.CloseAsync();
            }
        }

        await opened.Session.EvaluateAsync("(console.log('after'), null)", null, false, CancellationToken.None);
        await PollAsync(() => SortedTexts(opened.Entries).SequenceEqual(["after"]));
        Assert.Equal(["after"], SortedTexts(opened.Entries));
        Assert.Empty(opened.Errors);
    }

    [Fact]
    public async Task Opens_a_new_tab_and_reports_what_it_logs_when_the_persistent_browsers_own_tab_closed_and_another_client_opened_one()
    {
        await using var opened = await StartPersistentAsync((_, _) => Task.CompletedTask);
        using (var playwright = await Playwright.CreateAsync())
        {
            var host = await playwright.Chromium.ConnectOverCDPAsync(opened.Remote!.Endpoint);
            try
            {
                var context = host.Contexts[0];
                var own = context.Pages[0];
                var other = await context.NewPageAsync();
                var errors = new PageErrorCounter(other);
                await other.GotoAsync(opened.Url + "/console-ticks");
                await own.CloseAsync();
                await PollAsync(() => errors.Count > 0);
            }
            finally
            {
                await host.CloseAsync();
            }
        }

        await PollAsync(() => WebEngineAdapter.SurfaceOf(opened.EngineSession)!.Context().Pages.Count == 1);
        await opened.GotoAsync("/");
        await opened.Session.EvaluateAsync("(console.log('after'), null)", null, false, CancellationToken.None);
        await PollAsync(() => SortedTexts(opened.Entries).SequenceEqual(["after"]));
        Assert.Equal(["after"], SortedTexts(opened.Entries));
        Assert.Empty(opened.Errors);
        Assert.Equal(["/", "/console-ticks"], Paths(opened));
    }

    [Fact]
    public async Task Reports_nothing_from_a_tab_another_client_opens_in_the_persistent_browser_while_the_connection_is_down()
    {
        await using var opened = await StartPersistentAsync((_, _) => Task.CompletedTask);
        await opened.GotoAsync("/");
        await WebEngineAdapter.SurfaceOf(opened.EngineSession)!.Context().Browser!.CloseAsync();
        using (var playwright = await Playwright.CreateAsync())
        {
            var host = await playwright.Chromium.ConnectOverCDPAsync(opened.Remote!.Endpoint);
            try
            {
                var other = await host.Contexts[0].NewPageAsync();
                var errors = new PageErrorCounter(other);
                await other.GotoAsync(opened.Url + "/console-ticks");
                await PollAsync(() => errors.Count > 0);
            }
            finally
            {
                await host.CloseAsync();
            }
        }

        await opened.Session.EvaluateAsync("(console.log('reconnected'), null)", null, false, CancellationToken.None);
        await PollAsync(() => SortedTexts(opened.Entries).SequenceEqual(["reconnected"]));
        Assert.Equal(["reconnected"], SortedTexts(opened.Entries));
        Assert.Empty(opened.Errors);
    }

    [Fact]
    public async Task Reports_nothing_from_a_tab_that_a_tab_of_another_client_opens_in_the_persistent_browser()
    {
        await using var opened = await StartPersistentAsync((_, _) => Task.CompletedTask);
        await opened.GotoAsync("/");
        using (var playwright = await Playwright.CreateAsync())
        {
            var host = await playwright.Chromium.ConnectOverCDPAsync(opened.Remote!.Endpoint);
            try
            {
                var context = host.Contexts[0];
                var other = await context.NewPageAsync();
                await other.GotoAsync(opened.Url + "/");
                var popup = await context.RunAndWaitForPageAsync(() =>
                    other.EvaluateAsync("url => { window.open(url); return null; }", opened.Url + "/console-ticks")
                );
                var errors = new PageErrorCounter(popup);
                await PollAsync(() => errors.Count > 0);
            }
            finally
            {
                await host.CloseAsync();
            }
        }

        await opened.Session.EvaluateAsync("(console.log('after'), null)", null, false, CancellationToken.None);
        await PollAsync(() => SortedTexts(opened.Entries).SequenceEqual(["after"]));
        Assert.Equal(["after"], SortedTexts(opened.Entries));
        Assert.Empty(opened.Errors);
    }

    [Fact]
    public async Task Reports_the_values_a_frame_in_another_process_throws_without_splitting_strings()
    {
        // The remote Chrome puts each site in its own process, where the Chromium Playwright launches here does not.
        await using var opened = await StartPersistentAsync((_, _) => Task.CompletedTask);
        await opened.GotoAsync("/");
        var burst = opened.Url.Replace("127.0.0.1", "localhost", StringComparison.Ordinal) + "/thrown-burst";
        var src = System.Text.Json.JsonSerializer.Serialize(burst);
        await opened.Session.EvaluateAsync(
            $"(() => {{ const frame = document.createElement('iframe'); frame.src = {src}; document.body.append(frame); return null; }})()",
            null,
            false,
            CancellationToken.None
        );

        await PollAsync(() => opened.Errors.Count == 101, 500);
        Assert.Equal(new ErrorParts("", "burst:1", ""), opened.Errors[1].Error);
    }

    [Fact]
    public async Task Names_the_tabs_screen_on_every_entry_it_logs_while_the_engine_reconnects()
    {
        await using var opened = await StartPersistentAsync((_, _) => Task.CompletedTask);
        await opened.GotoAsync("/console-ticks");
        var first = (await opened.ScreensAsync())[0];
        await PollAsync(() => opened.Entries.Count > 0);

        await WebEngineAdapter.SurfaceOf(opened.EngineSession)!.Context().Browser!.CloseAsync();
        var reconnected = opened.Entries.Count;
        await opened.Session.EvaluateAsync("() => null", null, false, CancellationToken.None);

        await PollAsync(() => opened.Entries.Count > reconnected + 10);
        Assert.DoesNotContain(opened.Entries, entry => entry.ScreenId != first.Id || !entry.FirstScreen);
    }
}
