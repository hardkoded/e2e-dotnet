// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Electron.Cdp;

namespace E2E.Electron.Tests;

/// <summary>
/// One hidden Electron window for the integration tests, started and reached the way the engine does it: the binary spawned with the DevTools
/// pipe, and its page target attached. Port of upstream's <c>tests/integration/test-window.ts</c> (<c>openTestWindow</c> and <c>TestWindow</c>).
/// </summary>
internal sealed class TestWindow : IAsyncDisposable
{
    private const string Main = """
        const { app, BrowserWindow } = require('electron');
        app.whenReady().then(() => new BrowserWindow({ show: false, width: 800, height: 600 }).loadURL('about:blank'));
        app.on('window-all-closed', () => app.quit());
        """;

    /// <summary>How long the window gets to open.</summary>
    private static readonly TimeSpan StartupTime = TimeSpan.FromSeconds(20);

    private static readonly JsonSerializerOptions s_json = new(JsonSerializerDefaults.Web);

    private readonly ElectronProcess _app;
    private readonly string _directory;

    private TestWindow(ElectronProcess app, string directory, PageTarget page)
    {
        _app = app;
        _directory = directory;
        Page = page;
    }

    /// <summary>The window's page target.</summary>
    public PageTarget Page { get; }

    /// <summary>Starts the app and waits for its window; <paramref name="switches"/> are Chromium switches for this launch, beside the engine's own. Upstream's <c>openTestWindow</c>.</summary>
    public static async Task<TestWindow> OpenTestWindowAsync(IReadOnlyList<string>? switches = null)
    {
        var directory = Path.Combine(Path.GetTempPath(), "e2e-electron-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "main.js"), Main);
        File.WriteAllText(
            Path.Combine(directory, "package.json"),
            JsonSerializer.Serialize(new { name = "test-window", main = "main.js" })
        );
        var app = new ElectronProcess(
            new LaunchCommand(
                ElectronBinary.Binary(),
                [$"--user-data-dir={Path.Combine(directory, "data")}", .. switches ?? [], directory],
                directory,
                ElectronBinary.LaunchEnvironment()
            )
        );
        try
        {
            var page = await OpenPageAsync(app).ConfigureAwait(false);
            return new TestWindow(app, directory, page);
        }
        catch
        {
            await StopAsync(app, directory).ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Replaces the window's document with <paramref name="html"/>. Upstream's <c>setContent</c>.</summary>
    public async Task SetContentAsync(string html)
    {
        var tree = await Page.Session.SendAsync("Page.getFrameTree").ConfigureAwait(false);
        var frameId = tree.GetProperty("frameTree").GetProperty("frame").GetProperty("id").GetString();
        await Page.Session.SendAsync("Page.setDocumentContent", new { frameId, html }).ConfigureAwait(false);
        Page.DocumentChanged();
    }

    /// <summary>
    /// Runs a self-contained function, given as its source, in the page's own world, with a JSON argument. Upstream's <c>inPage</c>, whose
    /// function C# cannot print, so the source is the argument.
    /// </summary>
    public async Task<T?> InPageAsync<T>(string function, object? argument = null)
    {
        var response = await Page
            .Session.SendAsync(
                "Runtime.evaluate",
                new
                {
                    expression = $"({function})({(argument is null ? "undefined" : JsonSerializer.Serialize(argument))})",
                    returnByValue = true,
                    awaitPromise = true,
                }
            )
            .ConfigureAwait(false);
        if (response.TryGetProperty("exceptionDetails", out var details))
        {
            throw new InvalidOperationException(PageTarget.Thrown(details));
        }

        return response.GetProperty("result").TryGetProperty("value", out var value)
            ? value.Deserialize<T>(s_json)
            : default;
    }

    /// <summary>The backend id of the first element <paramref name="selector"/> matches. Upstream's <c>element</c>.</summary>
    public async Task<int> ElementAsync(string selector)
    {
        var evaluated = await Page
            .Session.SendAsync(
                "Runtime.evaluate",
                new { expression = $"document.querySelector({JsonSerializer.Serialize(selector)})" }
            )
            .ConfigureAwait(false);
        if (
            !evaluated.GetProperty("result").TryGetProperty("objectId", out var objectId)
            || objectId.GetString() is not { } id
        )
        {
            throw new InvalidOperationException($"no element matches {selector}");
        }

        var described = await Page.Session.SendAsync("DOM.describeNode", new { objectId = id }).ConfigureAwait(false);
        return described.GetProperty("node").GetProperty("backendNodeId").GetInt32();
    }

    /// <summary>An element's box in the viewport. Upstream's <c>box</c>.</summary>
    public async Task<ElementBox> BoxAsync(string selector) =>
        (
            await InPageAsync<ElementBox>(
                    "(query) => { const { x, y, width, height } = document.querySelector(query).getBoundingClientRect(); return { x, y, width, height }; }",
                    selector
                )
                .ConfigureAwait(false)
        )!;

    /// <summary>The value of the input <paramref name="selector"/> matches. Upstream's <c>inputValue</c>.</summary>
    public async Task<string> InputValueAsync(string selector) =>
        (await InPageAsync<string>("(query) => document.querySelector(query).value", selector).ConfigureAwait(false))!;

    /// <summary>Quits the app and removes its directory. Upstream's <c>close</c>.</summary>
    public ValueTask DisposeAsync() => new(StopAsync(_app, _directory));

    private static async Task StopAsync(ElectronProcess app, string directory)
    {
        app.KillNow();
        try
        {
            await app.Exited.ConfigureAwait(false);
        }
        finally
        {
            LaunchApp.RemoveDirectory(directory);
        }
    }

    private static async Task<PageTarget> OpenPageAsync(ElectronProcess app)
    {
        var root = app.Browser.Root;
        var opened = new TaskCompletionSource<PageTarget>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var created = root.On("Target.targetCreated", parameters =>
        {
            var info = parameters.GetProperty("targetInfo");
            if (info.GetProperty("type").GetString() != "page")
            {
                return;
            }

            _ = AttachAsync(app, info)
                .ContinueWith(
                    attached =>
                    {
                        if (attached.IsFaulted)
                        {
                            opened.TrySetException(attached.Exception!.InnerExceptions);
                        }
                        else
                        {
                            opened.TrySetResult(attached.Result);
                        }
                    },
                    TaskScheduler.Default
                );
        });
        await root.SendAsync("Target.setDiscoverTargets", new { discover = true }).ConfigureAwait(false);
        var exited = app.Exited;
        var finished = await Task.WhenAny(opened.Task, exited, Task.Delay(StartupTime)).ConfigureAwait(false);
        if (finished == opened.Task)
        {
            return await opened.Task.ConfigureAwait(false);
        }

        var tail = string.Join('\n', app.StderrTail(10));
        throw new InvalidOperationException(
            finished == exited
                ? $"Electron exited before it opened a window:\n{tail}"
                : $"Electron opened no window within {StartupTime.TotalMilliseconds}ms:\n{tail}"
        );
    }

    private static async Task<PageTarget> AttachAsync(ElectronProcess app, JsonElement info)
    {
        var targetId = info.GetProperty("targetId").GetString()!;
        var attached = await app
            .Browser.Root.SendAsync("Target.attachToTarget", new { targetId, flatten = true })
            .ConfigureAwait(false);
        var session = app.Browser.Session(attached.GetProperty("sessionId").GetString()!);
        var target = new PageTarget(targetId, session, info.GetProperty("url").GetString() ?? "");
        await target.Session.SendAsync("Page.enable").ConfigureAwait(false);
        await target
            .Session.SendAsync("Emulation.setFocusEmulationEnabled", new { enabled = true })
            .ConfigureAwait(false);
        return target;
    }
}

/// <summary>An element's box in the viewport. .NET-only: upstream's is an inline object type.</summary>
internal sealed record ElementBox(double X, double Y, double Width, double Height)
{
    public ElementBox()
        : this(0, 0, 0, 0) { }
}
