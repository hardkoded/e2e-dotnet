// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using Core = E2E;

namespace E2E.Electron.Tests.Support;

/// <summary>
/// A real Electron app for a test, started through the public API as a program on <c>E2E</c> starts one, in a folder of its own that is removed
/// when the test ends. Upstream's <c>launchApp</c> of <c>integration/app.ts</c>. .NET-only holder: a C# test has no <c>await using</c> in its
/// helper module, so the app and its folder are one disposable.
/// </summary>
internal sealed class PublicApp : IAsyncDisposable
{
    private readonly string _directory;

    private PublicApp(Core.WindowContext context, string directory)
    {
        Context = context;
        Electron = context.Members<ElectronContextMembers>();
        _directory = directory;
    }

    /// <summary>The core context of the app's target: its screens and its app.</summary>
    public Core.WindowContext Context { get; }

    /// <summary>What the Electron engine adds to the context. Upstream's members, flat on <c>context</c>.</summary>
    public ElectronContextMembers Electron { get; }

    public Core.App App => Context.App;

    public WindowScreen Screen => Context.Screen;

    /// <summary>What the Electron engine adds to the app. Upstream's members, flat on <c>app</c>.</summary>
    public ElectronApp ElectronApp => Context.App.Members<ElectronApp>();

    /// <summary>The user-data directory of the app, which every process it starts gets on its command line.</summary>
    public string UserDataDir => ElectronApp.UserDataDir;

    /// <summary>Upstream's <c>dataUrl</c>: a URL that shows <paramref name="html"/>.</summary>
    public static string DataUrl(string html) => "data:text/html," + Uri.EscapeDataString(html);

    /// <summary>A JavaScript string literal.</summary>
    public static string Literal(string text) => JsonSerializer.Serialize(text);

    /// <summary>
    /// Writes an app whose main process runs <paramref name="main"/>, with <c>app</c> and <c>BrowserWindow</c> in scope, and launches it. The app is
    /// not open yet: <c>App.OpenAsync()</c> starts it. <paramref name="options"/> go to <c>Launch.LaunchAsync</c> as they are, <paramref name="executable"/> is a
    /// shell script the engine starts in place of the Electron binary, as it starts a packaged app's own binary. <paramref name="files"/> are written
    /// into the folder by name (upstream's <c>folder.files</c>).
    /// <paramref name="packaged"/> launches with no app path, as upstream's <c>{ app: {} }</c> does.
    /// </summary>
    public static async Task<PublicApp> LaunchAsync(
        string main,
        Core.LaunchOptions? options = null,
        string? executable = null,
        IReadOnlyDictionary<string, string>? files = null,
        bool packaged = false
    )
    {
        var directory = Path.Combine(Path.GetTempPath(), "e2e-electron-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        File.WriteAllText(
            Path.Combine(directory, "main.js"),
            $"const {{ app, BrowserWindow }} = require('electron');\n{main}\n"
        );
        File.WriteAllText(
            Path.Combine(directory, "package.json"),
            JsonSerializer.Serialize(new { name = "electron-test", main = "main.js" })
        );
        Core.Context? context = null;
        try
        {
            foreach (var (name, content) in files ?? new Dictionary<string, string>())
            {
                var file = Path.Combine(directory, name);
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllText(file, content);
            }

            string executablePath;
            if (executable is null)
            {
                executablePath = ElectronBinary.Binary();
            }
            else
            {
                executablePath = Path.Combine(directory, "executable");
                File.WriteAllText(executablePath, executable);
                if (!OperatingSystem.IsWindows())
                {
                    File.SetUnixFileMode(executablePath, (UnixFileMode)0b111_101_101);
                }
            }

            var engine = ElectronEngine.Create(
                new ElectronOptions { ExecutablePath = executablePath, Env = ElectronBinary.LaunchEnvironment() }
            );
            context = await Core
                .Launch.LaunchAsync(
                    engine,
                    (options ?? new Core.LaunchOptions()) with
                    {
                        App = (options?.App ?? new Core.LaunchApp()) with { AppPath = packaged ? null : "." },
                        Timeout = options?.Timeout ?? TimeSpan.FromSeconds(20),
                        Cwd = directory,
                    }
                )
                .ConfigureAwait(false);
            return new PublicApp(Assert.IsType<Core.WindowContext>(context), directory);
        }
        catch
        {
            try
            {
                if (context is not null)
                {
                    await context.DisposeAsync().ConfigureAwait(false);
                }
            }
            finally
            {
                LaunchApp.RemoveDirectory(directory);
            }

            throw;
        }
    }

    /// <summary>A launched and open app of one hidden window that shows <paramref name="html"/>. Upstream's <c>launchApp(oneWindow(html))</c> then <c>app.open()</c>.</summary>
    public static async Task<PublicApp> OneWindowAsync(string html)
    {
        var app = await LaunchAsync(
            $"app.whenReady().then(() => new BrowserWindow({{ show: false }}).loadURL({Literal(DataUrl(html))}));"
        );
        try
        {
            await app.App.OpenAsync();
            return app;
        }
        catch
        {
            await app.DisposeAsync();
            throw;
        }
    }

    /// <summary>A main-process function, as <c>app.evaluate</c>.</summary>
    public async Task<T?> EvaluateAsync<T>(string function, object? arg = null) =>
        JsonSerializer.Deserialize<T>(
            JsonSerializer.Serialize(await ElectronApp.EvaluateAsync(function, arg).ConfigureAwait(false))
        );

    /// <summary>A function in the page of the active window, as <c>context.screen.evaluate</c>.</summary>
    public async Task<T?> ScreenEvaluateAsync<T>(string function, object? arg = null) =>
        JsonSerializer.Deserialize<T>(
            JsonSerializer.Serialize(
                await Screen.Members<ElectronScreenMembers>().EvaluateAsync(function, arg).ConfigureAwait(false)
            )
        );

    public async ValueTask DisposeAsync()
    {
        try
        {
            await Context.DisposeAsync().ConfigureAwait(false);
        }
        finally
        {
            LaunchApp.RemoveDirectory(_directory);
        }
    }
}
