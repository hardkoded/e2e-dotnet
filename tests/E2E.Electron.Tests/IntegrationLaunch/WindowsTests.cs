// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;
using static E2E.Electron.Tests.IntegrationLaunch.LaunchTestHelpers;

namespace E2E.Electron.Tests.IntegrationLaunch;

/// <summary>Ported from <c>describe('windows')</c> in upstream's <c>packages/electron/tests/integration/windows.test.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class WindowsTests : IAsyncDisposable
{
    private const string Loaded = LaunchApp.Loaded;
    private readonly LaunchApp _launch = new();

    public ValueTask DisposeAsync() => _launch.DisposeAsync();

    [Fact]
    public async Task Goes_back_to_the_window_that_opened_the_one_that_closed_not_the_one_shown_before_it()
    {
        var app = _launch.AppWith(
            $$"""app.on('web-contents-created', (_event, contents) => contents.setWindowOpenHandler(() => ({ action: 'allow', overrideBrowserWindowOptions: { show: false } }))); app.whenReady().then(() => { {{Loaded}}; });"""
        );
        await app.LaunchAsync();
        var first = app.Windows.Open()[0];
        await app.App.EvaluateAsync(OpenNewWindow, null);
        await PollValueAsync(() => app.Windows.Open().Count, 2);
        var second = app.Windows.Open()[1];
        await EvaluateRawAsync(
            first,
            new { expression = "void window.open(\"data:text/html,<title>Popup</title>\")", userGesture = true }
        );
        await PollValueAsync(() => app.Windows.Open().Count, 3);
        var popup = app.Windows.Open()[2];
        app.Windows.Activate(second);
        app.Windows.Activate(popup);
        await app.App.CloseWindowAsync(popup.Page);
        Assert.Same(first, app.Windows.Current());
        // A window the main process opened has no opener: the one shown before it is next.
        app.Windows.Activate(second);
        await app.App.CloseWindowAsync(second.Page);
        Assert.Same(first, app.Windows.Current());
    }

    [Fact]
    public async Task Starts_the_app_with_the_switches_of_app_launchArguments_Chromiums_as_well_as_its_own()
    {
        var app = _launch.AppWith(
            $$"""app.whenReady().then(() => { {{Loaded}}; });""",
            ["--lang=de", "--no-update-check"]
        );
        await app.LaunchAsync();
        var switches = await app.App.EvaluateAsync(
            "({ app: main }) => [main.commandLine.getSwitchValue('lang'), process.argv.includes('--no-update-check')]",
            null
        );
        Assert.Equal("[\"de\",true]", ((JsonElement)switches!).GetRawText());
    }
}
