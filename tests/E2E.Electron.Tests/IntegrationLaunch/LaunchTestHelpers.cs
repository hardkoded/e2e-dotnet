// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;

namespace E2E.Electron.Tests.IntegrationLaunch;

/// <summary>
/// What the <c>describe</c>s of upstream's <c>packages/electron/tests/integration/global-setup.ts</c> use of vitest and of the engine's contexts: <c>expect.poll</c>, the
/// operation context a test builds by hand, and the failure of a promise (<c>.then(() =&gt; undefined, (error) =&gt; error)</c>). .NET-only.
/// </summary>
internal static class LaunchTestHelpers
{
    /// <summary>Upstream's <c>expect.poll(read, { timeout }).toBe(expected)</c>: reads until the value is the expected one, or fails with the last one.</summary>
    public static async Task PollAsync<T>(Func<Task<T>> read, T expected, TimeSpan? timeout = null)
    {
        var until = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(5));
        T last;
        while (true)
        {
            last = await read().ConfigureAwait(false);
            if (EqualityComparer<T>.Default.Equals(last, expected) || DateTime.UtcNow >= until)
            {
                break;
            }

            await Task.Delay(50).ConfigureAwait(false);
        }

        Assert.Equal(expected, last);
    }

    /// <summary>The synchronous form of <c>PollAsync</c>.</summary>
    public static Task PollValueAsync<T>(Func<T> read, T expected, TimeSpan? timeout = null) =>
        PollAsync(() => Task.FromResult(read()), expected, timeout);

    /// <summary>Simulates a packaged binary with the EnableNodeCliInspectArguments fuse off. Upstream's <c>launchWithoutInspector</c>.</summary>
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    internal static async Task LaunchWithoutInspectorAsync(LaunchApp.Launched launched)
    {
        // Drops the engine's first switch, --inspect=0, as a binary with the EnableNodeCliInspectArguments fuse off ignores it.
        var wrapper = Path.Combine(launched.Directory, "no-inspector");
        File.WriteAllText(wrapper, $"#!/bin/sh\nshift\nexec \"{ElectronBinary.Binary()}\" \"$@\"\n");
        File.SetUnixFileMode(wrapper, (UnixFileMode)0b111_101_101);
        var setup = launched.Setup with
        {
            Executable = wrapper,
            ProjectRoot = launched.Directory,
            App = new EngineAppInfo { AppPath = "." },
            UserDataDir = Path.Combine(launched.Directory, "data"),
        };
        await launched.App.LaunchAsync(setup, Operation(TimeSpan.FromSeconds(20)));
        Assert.Matches("opened no inspector", string.Join("\n", launched.Logs));
    }

    /// <summary>Upstream's <c>.then(() =&gt; undefined, (error) =&gt; error)</c>: the failure of a call, or null when it succeeded.</summary>
    public static async Task<Exception?> FailureOfAsync(Func<Task> call)
    {
        try
        {
            await call().ConfigureAwait(false);
            return null;
        }
        catch (Exception error)
        {
            return error;
        }
    }

    /// <summary>The operation context upstream's tests cast by hand: <c>{ signal, timeoutMs, runId, attemptId, origin: 'test' }</c>.</summary>
    public static OperationContext Operation(TimeSpan timeout, CancellationToken signal = default) =>
        new(OperationOrigin.Test)
        {
            Signal = signal,
            Timeout = timeout,
            RunId = "run",
            AttemptId = "attempt",
        };

    /// <summary>The title of a window's page, as upstream's <c>window.page.title()</c>.</summary>
    public static Task<string> TitleOfAsync(AppWindow window) => window.Page.TitleAsync();

    /// <summary>Upstream's <c>page.session.send('Runtime.evaluate', params)</c>: the <c>result.value</c> of the answer.</summary>
    public static async Task<JsonElement> EvaluateRawAsync(AppWindow window, object parameters)
    {
        var answer = await window.Page.Session.SendAsync("Runtime.evaluate", parameters).ConfigureAwait(false);
        return answer.GetProperty("result");
    }

    /// <summary>The main-process function that opens a second window, which upstream's tests repeat inline.</summary>
    public const string OpenNewWindow =
        "({ BrowserWindow }) => void new BrowserWindow({ show: false }).loadURL('data:text/html,<title>Second</title>')";
}
