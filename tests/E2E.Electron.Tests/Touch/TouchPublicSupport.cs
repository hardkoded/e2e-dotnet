// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Electron.Tests.IntegrationLaunch;
using E2E.Electron.Tests.Support;
using E2E.Engine;
using Core = E2E;
using WindowReading = E2E.Electron.Tests.IntegrationLaunch.Reading;

namespace E2E.Electron.Tests.Touch;

/// <summary>
/// A session on an app showing a served page route, opened through the public <c>Launch.LaunchAsync</c> with
/// <see cref="ElectronEngine"/>. Upstream's <c>openOn</c> in <c>integration/touch.test.ts</c>.
/// </summary>
internal sealed class TouchPublicApp : IAsyncDisposable
{
    public TouchPublicApp(Core.Context context, string directory)
    {
        Context = context;
        Electron = context.Members<ElectronContextMembers>();
        Directory = directory;
    }

    public Core.Context Context { get; }

    public ElectronContextMembers Electron { get; }

    public Core.Screen Screen => Context.Screen;

    public ElectronKeyboard Keyboard => (ElectronKeyboard)Screen.Keyboard;

    public ElectronMouse Mouse => Screen.Members<ElectronScreenMembers>().Mouse;

    public string Directory { get; }

    /// <summary>What the page read, through the engine's screen member.</summary>
    public Task<object?> EvaluateRawAsync(string function, object? arg = null) =>
        Screen.Members<ElectronScreenMembers>().EvaluateAsync(function, arg);

    public async Task<T> EvaluateAsync<T>(string function, object? arg = null) =>
        WindowReading.Json<T>(await EvaluateRawAsync(function, arg).ConfigureAwait(false))!;

    /// <summary>The window's CSS locator.</summary>
    public Core.Locator Locator(string selector) => Screen.Members<ElectronScreenMembers>().Locator(selector);

    /// <summary>A main-process function, as <c>app.evaluate</c>.</summary>
    public Task<object?> MainEvaluateAsync(string function, object? arg = null) =>
        Context.App.Members<ElectronApp>().EvaluateAsync(function, arg);

    public Task<Func<Task>> OnDialogAsync(Func<Dialog, Task> handler) => Electron.OnDialogAsync(handler);

    public async ValueTask DisposeAsync()
    {
        try
        {
            await Context.DisposeAsync().ConfigureAwait(false);
        }
        finally
        {
            LaunchApp.RemoveDirectory(Directory);
        }
    }
}

/// <summary>.NET-only holder for the public-API tests' launch helper, upstream's <c>openOn</c>.</summary>
internal static class TouchPublic
{
    /// <summary>A session on an app showing the page <paramref name="route"/>, opened through the public launch.</summary>
    public static async Task<TouchPublicApp> OpenOnAsync(string route)
    {
        var directory = Path.Combine(Path.GetTempPath(), "e2e-electron-touch-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        File.WriteAllText(
            Path.Combine(directory, "main.js"),
            "const { app, BrowserWindow } = require('electron');\n" + TouchIntegration.ServingMain
        );
        File.WriteAllText(
            Path.Combine(directory, "package.json"),
            JsonSerializer.Serialize(new { name = "touch-test", main = "main.js" })
        );
        Core.Context? context = null;
        try
        {
            var engine = ElectronEngine.Create(
                new ElectronOptions
                {
                    ExecutablePath = ElectronBinary.Binary(),
                    Touchscreen = true,
                    Env = new Dictionary<string, string> { ["E2E_PAGE"] = route },
                }
            );
            context = await Core
                .Launch.LaunchAsync(
                    engine,
                    new Core.LaunchOptions
                    {
                        App = new Core.LaunchApp { AppPath = "." },
                        Cwd = directory,
                    }
                )
                .ConfigureAwait(false);
            await context.App.OpenAsync().ConfigureAwait(false);
            return new TouchPublicApp(context, directory);
        }
        catch
        {
            if (context is not null)
            {
                try
                {
                    await context.DisposeAsync().ConfigureAwait(false);
                }
                finally
                {
                    LaunchApp.RemoveDirectory(directory);
                }
            }
            else
            {
                LaunchApp.RemoveDirectory(directory);
            }

            throw;
        }
    }
}
