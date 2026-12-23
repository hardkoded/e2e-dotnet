// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Electron.Tests.Support;
using E2E.Engine;
using static E2E.Electron.Tests.LaunchApp;

namespace E2E.Electron.Tests.IntegrationLaunch;

/// <summary>Ported from <c>describe('the app log')</c> in upstream's <c>packages/electron/tests/integration/launch.test.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class TheAppLogTests : IAsyncDisposable
{
    private readonly LaunchApp _launch = new();

    public ValueTask DisposeAsync() => _launch.DisposeAsync();

    /// <summary>An app whose windows load <c>first.html</c>, then <c>second.html</c> once the first has loaded, each with its script beside it. Upstream's <c>twoWindows</c>.</summary>
    private Launched TwoWindows(string first, string second)
    {
        var launched = _launch.AppWith(
            """
            app.whenReady().then(() => {
              console.log('main started');
              const first = new BrowserWindow({ show: false });
              first.webContents.once('did-finish-load', () => void new BrowserWindow({ show: false }).loadFile(require('node:path').join(__dirname, 'second.html')));
              void first.loadFile(require('node:path').join(__dirname, 'first.html'));
            });
            """
        );
        foreach (var (name, script) in new[] { ("first", first), ("second", second) })
        {
            File.WriteAllText(
                Path.Combine(launched.Directory, $"{name}.html"),
                $"<title>{name}</title><script src=\"{name}.js\"></script>"
            );
            File.WriteAllText(Path.Combine(launched.Directory, $"{name}.js"), script);
        }

        return launched;
    }

    /// <summary>A snapshot of every entry the handle received so far.</summary>
    private static List<AppLogEntry> Snapshot(Launched launched)
    {
        lock (launched.Logs)
        {
            return [.. launched.Entries];
        }
    }

    /// <summary>The entries <c>app.Logs</c> and <c>app.Errors</c> keep of one window, by the window's screen id, or of the main process for null. Upstream's <c>of</c>.</summary>
    private static List<AppLogEntry> Of(Launched launched, string? screenId) =>
        [
            .. Snapshot(launched)
                .Where(entry => entry.Source != AppLogSource.System && entry.ScreenId == screenId && !entry.TraceOnly),
        ];

    private static List<AppLogEntry> Errors(IEnumerable<AppLogEntry> entries) =>
        [.. entries.Where(entry => entry.Source == AppLogSource.Error)];

    private static List<AppLogEntry> KeptConsole(Launched launched) =>
        [.. Snapshot(launched).Where(entry => entry.Source == AppLogSource.Console && !entry.TraceOnly)];

    private static Task<T> PollAsync<T>(Func<T> read, Func<T, bool> done) =>
        DomReads.PollUntilAsync(() => Task.FromResult(read()), done);

    private static void AssertConsole(
        AppLogEntry entry,
        AppLogLevel level,
        string text,
        string? screenId,
        bool firstScreen,
        string script,
        int line
    )
    {
        Assert.Equal(AppLogSource.Console, entry.Source);
        Assert.Equal(level, entry.Level);
        Assert.Equal(text, entry.Text);
        Assert.Equal(screenId, entry.ScreenId);
        Assert.Equal(firstScreen, entry.FirstScreen);
        Assert.False(entry.TraceOnly);
        Assert.Matches(new Regex($@"^file:///.*/{script}\.js\z"), entry.Location?.Url);
        Assert.Equal(line, entry.Location?.Line);
        Assert.NotNull(entry.Location?.Column);
    }

    [Fact]
    public async Task Names_the_window_each_console_entry_came_from_with_its_level_and_its_place_counted_from_1_and_no_window_for_the_main_process()
    {
        var launched = TwoWindows(
            "console.info('first info');\nconsole.debug('first debug');\nconsole.warn('first warn');\nconsole.error('first error');\nconsole.log('');",
            "console.log('second log');"
        );
        await launched.LaunchAsync();
        await PollAsync(() => launched.Windows.Open().Count, count => count == 2);
        var open = launched.Windows.Open().Select(window => window.Serial.ToString()).ToList();
        var (first, second) = (open[0], open[1]);
        await PollAsync(() => Of(launched, second).Count, count => count == 1);
        var inFirst = Of(launched, first);
        Assert.Equal(4, inFirst.Count);
        AssertConsole(inFirst[0], AppLogLevel.Info, "first info", first, true, "first", 1);
        AssertConsole(inFirst[1], AppLogLevel.Debug, "first debug", first, true, "first", 2);
        AssertConsole(inFirst[2], AppLogLevel.Warning, "first warn", first, true, "first", 3);
        AssertConsole(inFirst[3], AppLogLevel.Error, "first error", first, true, "first", 4);
        AssertConsole(Assert.Single(Of(launched, second)), AppLogLevel.Info, "second log", second, false, "second", 1);
        var main = Assert.Single(Of(launched, null), entry => entry.Text == "[main] main started");
        Assert.Equal(AppLogSource.Console, main.Source);
        Assert.Equal(AppLogLevel.Info, main.Level);
        Assert.Matches(new Regex(@"main\.js\z"), main.Location?.Url);
    }

    [Fact]
    public async Task Reports_an_error_nothing_caught_with_its_name_message_and_stack_on_the_window_it_was_thrown_in()
    {
        var launched = TwoWindows(
            "setTimeout(() => {\n  throw new TypeError('first broke');\n});\nsetTimeout(() => {\n  throw new RangeError();\n});",
            "void Promise.reject('second refused');"
        );
        await launched.LaunchAsync();
        await PollAsync(() => Errors(Snapshot(launched)).Count, count => count == 3);
        var open = launched.Windows.Open().Select(window => window.Serial.ToString()).ToList();
        var (first, second) = (open[0], open[1]);
        var inFirst = Errors(Of(launched, first));
        Assert.Equal(2, inFirst.Count);
        Assert.All(inFirst, entry => Assert.True(entry.FirstScreen));
        Assert.Equal("TypeError", inFirst[0].Error?.Name);
        Assert.Equal("first broke", inFirst[0].Error?.Message);
        Assert.Matches(new Regex(@"^TypeError: first broke\n {4}at .*first\.js:2:"), inFirst[0].Error?.Stack);
        Assert.Equal("RangeError", inFirst[1].Error?.Name);
        Assert.Equal("", inFirst[1].Error?.Message);
        Assert.Matches(new Regex(@"^RangeError\n {4}at .*first\.js:5:"), inFirst[1].Error?.Stack);
        var inSecond = Assert.Single(Errors(Of(launched, second)));
        Assert.Equal(second, inSecond.ScreenId);
        Assert.Equal(new ErrorParts("", "second refused", ""), inSecond.Error);
    }

    [Fact]
    public async Task Reports_an_error_nothing_caught_whose_name_is_no_identifier_with_that_whole_name_apart_from_its_message()
    {
        var launched = TwoWindows(
            "class Blocked extends Error {\n  name = 'HTTP Error';\n}\nsetTimeout(() => {\n  throw new Blocked('blocked: by policy');\n});",
            "void 0;"
        );
        await launched.LaunchAsync();
        await PollAsync(() => Errors(Snapshot(launched)).Count, count => count == 1);
        var error = Assert.Single(Errors(Snapshot(launched))).Error!;
        Assert.Equal("HTTP Error", error.Name);
        Assert.Equal("blocked: by policy", error.Message);
        Assert.Matches(new Regex(@"^HTTP Error: blocked: by policy\n {4}at "), error.Stack);
    }

    [Fact]
    public async Task Keeps_a_line_of_an_errors_message_that_reads_like_a_frame_in_the_message()
    {
        var launched = TwoWindows(
            "setTimeout(() => {\n  throw new Error('private-prefix\\n    at private-suffix');\n});",
            "void 0;"
        );
        await launched.LaunchAsync();
        await PollAsync(() => Errors(Snapshot(launched)).Count, count => count == 1);
        var error = Assert.Single(Errors(Snapshot(launched))).Error!;
        Assert.Equal("Error", error.Name);
        Assert.Equal("private-prefix\n    at private-suffix", error.Message);
        // V8 itself describes this error with the message's frame-like line twice, so the stack is checked only around it.
        Assert.Matches(
            new Regex(@"^Error: private-prefix\n {4}at private-suffix\n[\s\S]* {4}at .*first\.js:2:"),
            error.Stack
        );
    }

    [Fact]
    public async Task Keeps_the_order_the_main_process_and_a_window_logged_in_while_the_app_launches()
    {
        // The script the window writes after its line holds its parsing, and so the launch, past the main process's line.
        var launched = _launch.AppWith(
            """
            app.whenReady().then(() => {
              require('electron').session.defaultSession.webRequest.onBeforeRequest((details, callback) => {
                if (!details.url.endsWith('slow.js')) return callback({});
                setTimeout(() => console.log('after the window'), 100);
                setTimeout(() => callback({}), 1_000);
              });
              void new BrowserWindow({ show: false }).loadFile(require('node:path').join(__dirname, 'index.html'));
            });
            """
        );
        File.WriteAllText(
            Path.Combine(launched.Directory, "index.html"),
            "<title>Slow</title><script>console.log('from the window'); document.write('<script src=\"slow.js\"></' + 'script>');</script>"
        );
        File.WriteAllText(Path.Combine(launched.Directory, "slow.js"), "");
        await launched.LaunchAsync();
        var texts = await PollAsync(
            () => KeptConsole(launched).Select(entry => entry.Text).ToList(),
            kept => kept.Count >= 2
        );
        Assert.Equal(["from the window", "[main] after the window"], texts);
    }

    [Fact]
    public async Task Keeps_an_error_a_window_logged_while_the_app_launches_though_more_lines_than_it_holds_came_after_it()
    {
        // The script the window writes after its lines holds the launch, so every line waits until it ends.
        var launched = BusyWindow(
            "<title>Busy</title><script>console.error('broke'); for (let i = 1; i <= 600; i++) console.log('line ' + i); document.write('<script src=\"slow.js\"></' + 'script>');</script>"
        );
        await launched.LaunchAsync();
        var kept = await PollAsync(
            () => KeptConsole(launched).Select(entry => entry.Text).ToList(),
            texts => texts.Count >= 501
        );
        Assert.Equal(501, kept.Count);
        Assert.Equal(["broke", .. Enumerable.Range(0, 500).Select(index => $"line {index + 101}")], kept);
    }

    [Fact]
    public async Task Keeps_an_error_a_window_logged_while_the_app_launches_and_the_newest_of_its_very_long_lines()
    {
        // The script the window writes after its lines holds the launch, so every line waits until it ends.
        var launched = BusyWindow(
            "<title>Busy</title><script>console.error('broke'); for (let i = 1; i <= 4; i++) console.log(i + 'x'.repeat(400_000)); document.write('<script src=\"slow.js\"></' + 'script>');</script>"
        );
        await launched.LaunchAsync();
        var kept = await PollAsync(
            () => KeptConsole(launched).Select(entry => entry.Text[..Math.Min(5, entry.Text.Length)]).ToList(),
            texts => texts.Count >= 3
        );
        Assert.Equal(3, kept.Count);
        Assert.Equal(["broke", "3xxxx", "4xxxx"], kept);
    }

    [Fact]
    public async Task Keeps_every_console_line_a_window_logged_while_the_app_launches_though_dialogs_opened_after_them()
    {
        // The script the window writes after its lines holds the launch, so every line and dialog notice waits until it ends.
        var launched = BusyWindow(
            "<title>Asking</title><script>for (let i = 1; i <= 500; i++) console.log('line ' + i); for (let i = 0; i < 5; i++) alert('Heads up'); document.write('<script src=\"slow.js\"></' + 'script>');</script>"
        );
        await launched.LaunchAsync();
        await PollAsync(
            () => Snapshot(launched).Count(entry => entry.Source == AppLogSource.System),
            count => count == 5
        );
        Assert.Equal(
            Enumerable.Range(1, 500).Select(index => $"line {index}").ToList(),
            KeptConsole(launched).Select(entry => entry.Text).ToList()
        );
    }

    /// <summary>An app whose one window loads <c>index.html</c>, which holds the launch for a second on a script it asks for.</summary>
    private Launched BusyWindow(string page)
    {
        var launched = _launch.AppWith(
            """
            app.whenReady().then(() => {
              require('electron').session.defaultSession.webRequest.onBeforeRequest((details, callback) => {
                if (!details.url.endsWith('slow.js')) return callback({});
                setTimeout(() => callback({}), 1_000);
              });
              void new BrowserWindow({ show: false }).loadFile(require('node:path').join(__dirname, 'index.html'));
            });
            """
        );
        File.WriteAllText(Path.Combine(launched.Directory, "index.html"), page);
        File.WriteAllText(Path.Combine(launched.Directory, "slow.js"), "");
        return launched;
    }

    [Fact]
    public async Task Logs_a_string_V8_shortened_in_an_object_as_an_ellipsis_from_the_main_process_and_a_window_so_no_part_of_a_secret_reaches_the_log()
    {
        var token = "tok_" + string.Concat(Enumerable.Repeat("a1b2c3d4e5", 14));
        var page = $"<title>Logged</title><script>console.log({{ token: '{token}' }}); console.log('done');</script>";
        var launched = _launch.AppWith(
            $$"""
            app.whenReady().then(() => {
              console.log({ token: '{{token}}' });
              void new BrowserWindow({ show: false }).loadURL({{Reading.DataUrl(page)}});
            });
            """
        );
        await launched.LaunchAsync();
        List<string> Texts() =>
            [.. Snapshot(launched).Where(entry => entry.Source == AppLogSource.Console).Select(entry => entry.Text)];
        await PollAsync(Texts, texts => texts.Contains("done"));
        var logged = Texts();
        Assert.Contains("{token: …}", logged);
        Assert.Contains("[main] {token: …}", logged);
        Assert.DoesNotContain(token[..50], string.Join("\n", logged), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Keeps_the_browsers_own_lines_for_the_trace_alone_and_tells_a_dialog_as_a_system_line()
    {
        var launched = _launch.AppWith(
            """
            app.whenReady().then(() => new BrowserWindow({ show: false }).loadURL('data:text/html,<title>Broken</title><img src="http://127.0.0.1:9/missing.png"><script>setTimeout(() => alert("Heads up"), 50)</script>'));
            """
        );
        await launched.LaunchAsync();
        await PollAsync(
            () =>
            {
                var entries = Snapshot(launched);
                return entries.Any(entry =>
                        entry.Source == AppLogSource.Console
                        && entry.TraceOnly
                        && entry.Text.StartsWith("Failed to load resource", StringComparison.Ordinal)
                    )
                    && entries.Any(entry =>
                        entry.Source == AppLogSource.System
                        && entry.Text.StartsWith("alert dialog opened", StringComparison.Ordinal)
                    );
            },
            found => found
        );
        Assert.DoesNotContain(Snapshot(launched), entry =>
            entry.Source != AppLogSource.System && !entry.TraceOnly && entry.ScreenId is not null
        );
    }

    [Fact]
    public async Task Lets_the_app_collect_an_object_it_logged_in_a_window_or_the_main_process_once_the_console_history_drops_it()
    {
        await using var app = await PublicApp.LaunchAsync(
            $$"""
            app.commandLine.appendSwitch('js-flags', '--expose-gc');
            require('node:v8').setFlagsFromString('--expose-gc');
            globalThis.collect = require('node:vm').runInNewContext('gc');
            app.whenReady().then(() => { {{LaunchApp.Loaded}}; });
            """
        );
        await app.App.OpenAsync();
        const string logRecord = """
            () => {
              const record = { id: 1 };
              console.log('record', record);
              Reflect.set(globalThis, 'logged', new WeakRef(record));
              for (let line = 0; line < 1000; line += 1) console.log('filler');
              console.log('logged');
            }
            """;
        const string collected = "() => Reflect.get(globalThis, 'logged').deref() === undefined";

        await app.ScreenEvaluateAsync<object>(logRecord);
        await DomReads.PollUntilAsync(
            async () => (await app.Screen.Logs.SnapshotAsync()).Select(entry => entry.Text).ToList(),
            texts => texts.Contains("logged")
        );
        await app.ScreenEvaluateAsync<object>("() => Reflect.get(globalThis, 'gc')()");
        Assert.True(await app.ScreenEvaluateAsync<bool>(collected));

        await app.EvaluateAsync<object>(logRecord);
        await DomReads.PollUntilAsync(
            async () => (await app.App.Logs.SnapshotAsync()).Select(entry => entry.Text).ToList(),
            texts => texts.Contains("[main] logged")
        );
        await app.EvaluateAsync<object>("() => Reflect.get(globalThis, 'collect')()");
        Assert.True(await app.EvaluateAsync<bool>(collected));
    }

    [Fact]
    public async Task Reports_a_crashed_renderer_as_an_error_of_its_window()
    {
        var launched = _launch.AppWith($"app.whenReady().then(() => {{ {Loaded}; }});");
        await launched.LaunchAsync();
        var window = launched.Windows.Require().Serial.ToString();
        await launched.App.EvaluateAsync(
            "({ BrowserWindow }) => BrowserWindow.getAllWindows()[0]?.webContents.forcefullyCrashRenderer()",
            null
        );
        var errors = await PollAsync(() => Errors(Snapshot(launched)), found => found.Count >= 1);
        var crash = Assert.Single(errors);
        Assert.Equal(window, crash.ScreenId);
        Assert.True(crash.FirstScreen);
        Assert.Equal(new ErrorParts("Crash", "a window's renderer crashed", ""), crash.Error);
    }
}
