// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using E2E.Electron.Tests.Support;
using E2E.Engine;
using Microsoft.Extensions.Time.Testing;

namespace E2E.Electron.Tests.Launch;

/// <summary>
/// Ported from <c>describe('starting an app launched from its path')</c> in upstream's <c>packages/electron/tests/unit/launch.test.ts</c>.
/// Upstream mocks <c>ElectronProcess</c>; the port starts a shell script in the binary's place, which answers the engine's DevTools commands on
/// the pipe (file descriptors 3 and 4) and never opens an inspector. Its <c>it</c> on the held ready event waits for the port of
/// <c>holdFirstWindows</c>.
/// </summary>
public sealed class StartingAnAppLaunchedFromItsPathTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "e2e-launch-" + Guid.NewGuid().ToString("N"));

    public StartingAnAppLaunchedFromItsPathTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => LaunchApp.RemoveDirectory(_directory);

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
    /// <c>fail</c> and <c>send</c> to hand. The launch runs on <paramref name="clock"/>.
    /// </summary>
    private Task LaunchOnStandIn(string answers, TimeSpan timeout, out AppProcess app, TimeProvider? clock = null)
    {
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
            Path.Combine(_directory, "data"),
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
            Timeout = timeout,
            RunId = "run",
            AttemptId = "attempt",
        };
        return LaunchAsync(app, setup, operation, clock);
    }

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
