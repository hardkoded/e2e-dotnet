// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Electron.Tests.Support;
using E2E.Engine;
using Microsoft.Extensions.Time.Testing;

namespace E2E.Electron.Tests.Launch;

/// <summary>
/// Ported from <c>describe('starting an app launched from its path')</c> in upstream's <c>packages/electron/tests/unit/launch.test.ts</c>.
/// Upstream mocks <c>ElectronProcess</c>; the port starts a shell script in the binary's place, which answers the engine's DevTools commands on
/// the pipe (file descriptors 3 and 4) and never opens an inspector. Upstream runs the <c>--require</c> module the engine wrote in-process; the
/// port runs it on Node (<c>Harness</c>), as <c>NodeRun</c> runs the page-side functions, and reads what it saw from files.
/// </summary>
public sealed class StartingAnAppLaunchedFromItsPathTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "e2e-launch-" + Guid.NewGuid().ToString("N"));

    public StartingAnAppLaunchedFromItsPathTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => LaunchApp.RemoveDirectory(_directory);

    /// <summary>
    /// .NET-only: runs the <c>--require</c> module (<c>HoldFirstWindows</c>) in Node against a stand-in <c>app</c>, as upstream's stand-in runs
    /// it in-process with <c>new Function(...)</c>. It loads the module, adds a <c>ready</c> listener that throws, lets the app become ready,
    /// and reports <c>seen</c>, <c>isReady()</c> and the uncaught errors to <c>held.json</c> and <c>released.json</c> for the test to read.
    /// </summary>
    private const string Harness = """
        const fs = require('node:fs');
        const path = require('node:path');
        const { EventEmitter } = require('node:events');

        const requireFile = process.argv[2];
        const directory = process.argv[3];
        const write = (name, value) => fs.writeFileSync(path.join(directory, name), JSON.stringify(value));

        const app = Object.assign(new EventEmitter(), { whenReady: () => started, isReady: () => ready });
        let ready = false;
        let start;
        const started = new Promise((resolve) => { start = resolve; });
        const uncaught = [];
        const fakeProcess = {
          argv: ['electron', '--require', requireFile, 'main.js'],
          nextTick: (fn) => { try { fn(); } catch (error) { uncaught.push(error.message); } },
        };
        new Function('require', '__filename', 'process', fs.readFileSync(requireFile, 'utf8'))(
          (name) => (name === 'electron' ? { app } : require(name)),
          requireFile,
          fakeProcess,
        );

        const seen = [];
        app.on('ready', () => {
          seen.push('ready');
          void app.whenReady().then(() => seen.push('inside ready'));
          throw new Error('listener broke');
        });
        ready = true;
        start();
        app.emit('ready');
        void app.whenReady().then(() => seen.push('whenReady'));

        const deadline = Date.now() + 5000;
        setImmediate(() => {
          write('held.json', { seen, isReady: app.isReady() });
          const finish = setInterval(() => {
            if (seen.length < 3 && Date.now() < deadline) return;
            clearInterval(finish);
            setImmediate(() => write('released.json', { seen, isReady: app.isReady(), uncaught }));
          }, 5);
        });
        """;

    [FactOnLinux]
    public async Task Holds_its_ready_event_and_whenReady_until_its_windows_are_attached_and_runs_both_past_a_ready_listener_that_throws()
    {
        // A harness loads the `--require` module the engine wrote, against a stand-in `app`, and reports what it saw to files; the launch's
        // stand-in answers `Target.setAutoAttach` only once the test lets it, so the release file the module waits for is written last.
        File.WriteAllText(Path.Combine(_directory, "harness.js"), Harness);
        using var stop = new CancellationTokenSource();
        var launching = LaunchOnStandIn(
            """
            *Target.setAutoAttach*)
              while [ ! -f allow-attach ]; do sleep 0.02; done
              reply '{}'
              ;;
            *) reply '{}' ;;
            """,
            TimeSpan.FromSeconds(10),
            out _,
            signal: stop.Token
        );

        // The app said it is ready, but its ready event and whenReady() are held until the engine attached: nothing ran yet.
        var held = await WaitForJsonAsync("held.json", launching);
        Assert.Empty(Seen(held));
        Assert.False(held["isReady"]!.GetValue<bool>());

        File.WriteAllText(Path.Combine(_directory, "allow-attach"), "");
        var released = await WaitForJsonAsync("released.json", launching);
        Assert.Equal(new[] { "ready", "whenReady", "inside ready" }, Seen(released));
        Assert.True(released["isReady"]!.GetValue<bool>());
        Assert.Equal(new[] { "listener broke" }, Messages(released["uncaught"]));

        stop.Cancel();
        await Assert.ThrowsAnyAsync<Exception>(() => launching);
    }

    [FactOnLinux]
    public async Task Waits_for_the_target_to_confirm_about_blank_and_opens_as_soon_as_its_URL_changes()
    {
        // The window attaches with no address, and the target names one only once the test lets it. The launch's clock stands still, so no
        // later poll finds the address: only the change itself wakes the launch.
        var launching = LaunchOnStandIn(
            """
            *Target.setAutoAttach*'"sessionId"'*) reply '{}' ;;
            *Target.setAutoAttach*)
              reply '{}'
              send '{"method":"Target.attachedToTarget","params":{"sessionId":"S1","targetInfo":{"type":"page","targetId":"T1","url":""}}}'
              (
                while [ ! -f change ]; do sleep 0.02; done
                : > changed
                send '{"method":"Target.targetInfoChanged","params":{"targetInfo":{"type":"page","targetId":"T1","url":"about:blank"}}}'
              ) &
              ;;
            *Runtime.evaluate*) reply '{"result":{"value":["complete","about:blank"]}}' ;;
            *Target.getTargetInfo*)
              url=
              [ -f changed ] && url=about:blank
              : > asked
              reply '{"targetInfo":{"type":"page","targetId":"T1","url":"'"$url"'"}}'
              ;;
            *Browser.getVersion*) reply '{"product":"Chrome/1","userAgent":"Electron/1"}' ;;
            *) reply '{}' ;;
            """,
            TimeSpan.FromSeconds(10),
            out var app,
            new FakeTimeProvider()
        );
        try
        {
            var waited = Stopwatch.StartNew();
            while (!File.Exists(Path.Combine(_directory, "asked")))
            {
                Assert.False(launching.IsCompleted, "the launch ended before it asked for the target's address");
                Assert.True(waited.Elapsed < TimeSpan.FromSeconds(8), "the target's address was never asked for");
                await Task.Delay(20);
            }

            await Task.Delay(500);
            Assert.False(launching.IsCompleted);

            File.WriteAllText(Path.Combine(_directory, "change"), "");
            await launching.WaitAsync(TimeSpan.FromSeconds(8));
        }
        finally
        {
            await app.QuitAsync(TimeSpan.Zero, TimeSpan.FromSeconds(1));
        }
    }

    [FactOnLinux]
    public async Task Fails_at_once_with_the_reason_when_it_cannot_attach_to_the_windows()
    {
        var begun = Stopwatch.StartNew();
        var launching = LaunchOnStandIn(
            """
            *Target.setAutoAttach*) fail 'Target.setAutoAttach is not allowed' ;;
            """,
            TimeSpan.FromSeconds(8),
            out _
        );

        var failure = await Assert.ThrowsAsync<EngineException>(() => launching);

        Assert.Equal("ENGINE_FAILURE", failure.Code);
        Assert.Contains("Target.setAutoAttach is not allowed", failure.Message, StringComparison.Ordinal);
        Assert.True(begun.Elapsed < TimeSpan.FromSeconds(5), $"took {begun.Elapsed}");
    }

    /// <summary>
    /// Upstream's <c>launchOnStandIn</c>: <paramref name="answers"/> are the <c>case</c> arms that answer each command, with <c>reply</c>,
    /// <c>fail</c> and <c>send</c> to hand. The launch runs on <paramref name="clock"/>, and on <paramref name="signal"/>, which aborts it as
    /// upstream's <c>stop()</c> does. A <c>harness.js</c> in the directory is started against the module the engine passed with
    /// <c>--require</c>, as upstream's mock runs it in-process.
    /// </summary>
    private Task LaunchOnStandIn(
        string answers,
        TimeSpan timeout,
        out AppProcess app,
        TimeProvider? clock = null,
        CancellationToken signal = default
    )
    {
        // Upstream's `mkdtempSync` makes the attempt's user-data directory, and the engine's surface makes it before a launch: there before the
        // app starts, so a test can put data in it, and the hold module the engine writes there for an app launched from its path goes in too.
        var data = Path.Combine(_directory, "data");
        Directory.CreateDirectory(data);
        var executable = Path.Combine(_directory, "electron");
        File.WriteAllText(
            executable,
            $$"""
            #!/usr/bin/env bash
            cd '{{_directory}}'
            send() { printf '%s\0' "$1" >&4; }
            session() { [[ $message =~ \"sessionId\":\"([^\"]+)\" ]] && printf ',"sessionId":"%s"' "${BASH_REMATCH[1]}"; }
            reply() { send "{\"id\":$id,\"result\":$1$(session)}"; }
            fail() { send "{\"id\":$id,\"error\":{\"code\":-32000,\"message\":\"$1\"}$(session)}"; }
            # The engine starts the app with `--require <file> <path>`; Electron's default app loads that module before the app's entry
            # point. Run it here on Node, as upstream's mock does in-process (`new Function(...)`), against a harness that stands in for
            # `electron`'s `app`. The harness writes what it saw to files the test reads.
            require=
            previous=
            for argument in "$@"; do
              [ "$previous" = "--require" ] && require="$argument"
              previous="$argument"
            done
            if [ -f harness.js ] && [ -n "$require" ]; then
              node harness.js "$require" '{{_directory}}' 3<&- 4>&- >harness.log 2>&1 </dev/null &
            fi
            while IFS= read -r -d '' message <&3; do
              [[ $message =~ \"id\":([0-9]+) ]] || continue
              id=${BASH_REMATCH[1]}
              case $message in
            {{answers}}
              esac
            done
            """
        );
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(executable, (UnixFileMode)0b111_101_101);
        }

        app = new AppProcess(ElectronOptionsResolver.Resolve(null), new E2E.Electron.Windows(), new DialogRouter());
        var setup = new LaunchSetup(
            executable,
            _directory,
            new EngineAppInfo { AppPath = "main.js" },
            new Dictionary<string, string?> { ["PATH"] = Environment.GetEnvironmentVariable("PATH") },
            data,
            new EngineAttemptContext
            {
                AttemptId = "attempt",
                ArtifactsDir = Path.Combine(_directory, "artifacts"),
                ResolveSecret = (_, _) => throw new InvalidOperationException("no secrets in these tests"),
                AppLog = _ => { },
                Navigation = _ => { },
                Environment = _ => { },
            }
        );
        var operation = new OperationContext(OperationOrigin.Test)
        {
            Signal = signal,
            Timeout = timeout,
            RunId = "run",
            AttemptId = "attempt",
        };
        return LaunchAsync(app, setup, operation, clock);
    }

    /// <summary>
    /// Waits until the harness's report appears and reads it. The launch must still be running: a report the app never wrote is a failure,
    /// not a green test. The file is written once, whole, by <c>JSON.stringify</c>, so a half-read retries.
    /// </summary>
    [SlopwatchSuppress("SW003", "A report read while it is written is read again on the next poll")]
    private async Task<JsonObject> WaitForJsonAsync(string name, Task launching)
    {
        var file = Path.Combine(_directory, name);
        var waited = Stopwatch.StartNew();
        while (true)
        {
            Assert.False(launching.IsCompleted, $"the launch ended before {name} was written");
            Assert.True(waited.Elapsed < TimeSpan.FromSeconds(8), $"{name} was never written");
            if (File.Exists(file))
            {
                try
                {
                    return JsonNode.Parse(await File.ReadAllTextAsync(file))!.AsObject();
                }
                catch (JsonException)
                {
                    // The write is under way: read it again.
                }
            }

            await Task.Delay(20);
        }
    }

    /// <summary>What the harness reported for the <c>seen</c> list or the <c>uncaught</c> messages.</summary>
    private static List<string> Seen(JsonObject report) => Messages(report["seen"]);

    private static List<string> Messages(JsonNode? list) =>
        [.. list!.AsArray().Select(each => each!.GetValue<string>())];

    private static async Task LaunchAsync(
        AppProcess app,
        LaunchSetup setup,
        OperationContext operation,
        TimeProvider? clock
    )
    {
        using var budget = new E2E.Electron.Budget(operation, "app.open", clock);
        await app.LaunchAsync(setup, operation, budget);
    }
}
