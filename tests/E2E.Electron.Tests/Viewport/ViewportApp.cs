// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Electron.Tests.Support;
using Core = E2E;

namespace E2E.Electron.Tests.Viewport;

/// <summary>
/// The session upstream's <c>beforeAll</c> in <c>integration/viewport.test.ts</c> opens: an app whose window shows
/// <see cref="ViewportPages.Page"/>, launched through the public <c>Launch.LaunchAsync</c>, and removed with its directory when the class ends.
/// .NET-only holder: xunit shares what <c>beforeAll</c>/<c>afterAll</c> hold through a class fixture.
/// </summary>
public sealed class ViewportApp : IAsyncLifetime
{
    private const string Main = """
        const { app, BrowserWindow } = require('electron');
        app.whenReady().then(() => new BrowserWindow({ show: false, width: 500, height: 400, useContentSize: true }).loadURL('data:text/html,' + encodeURIComponent(process.env.E2E_PAGE)));
        """;

    private string _directory = "";

    internal Touch.TouchPublicApp? Session { get; private set; }

    public async Task InitializeAsync()
    {
        _directory = Path.Combine(Path.GetTempPath(), "e2e-electron-viewport-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        File.WriteAllText(Path.Combine(_directory, "main.js"), Main);
        File.WriteAllText(
            Path.Combine(_directory, "package.json"),
            JsonSerializer.Serialize(new { name = "viewport-test", main = "main.js" })
        );
        Core.Context? context = null;
        try
        {
            var engine = new ElectronEngineAdapter(
                new ElectronOptions
                {
                    ExecutablePath = ElectronBinary.Binary(),
                    Env = new Dictionary<string, string> { ["E2E_PAGE"] = ViewportPages.Page },
                }
            );
            context = await Core
                .Launch.LaunchAsync<ElectronFixtures>(
                    engine,
                    new Core.LaunchOptions
                    {
                        App = new Core.LaunchApp { AppPath = "." },
                        Cwd = _directory,
                    }
                )
                .ConfigureAwait(false);
            await context.App.OpenAsync().ConfigureAwait(false);
            Session = new Touch.TouchPublicApp(context, _directory);
        }
        catch
        {
            if (context is not null)
            {
                await context.DisposeAsync().ConfigureAwait(false);
            }

            LaunchApp.RemoveDirectory(_directory);
            throw;
        }
    }

    public async Task DisposeAsync()
    {
        if (Session is { } session)
        {
            // Removes the directory too.
            await session.DisposeAsync().ConfigureAwait(false);
        }
    }
}
