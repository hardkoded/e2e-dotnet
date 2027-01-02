// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using E2E.Engine;

namespace E2E.Electron.Tests.IntegrationLaunch;

/// <summary>Ported from <c>describe('setInputFiles')</c> in upstream's <c>packages/electron/tests/integration/actions.test.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
[Collection("Electron apps")]
public sealed class SetInputFilesTests : IAsyncLifetime
{
    private static readonly LocatorAction.SetInputFilePayloads s_note = new([
        new FilePayload("note.txt", "text/plain", Encoding.UTF8.GetBytes("note")),
    ]);

    private readonly LaunchApp _apps = new();
    private readonly List<string> _folders = [];

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        await _apps.DisposeAsync();
        foreach (var folder in _folders)
        {
            LaunchApp.RemoveDirectory(folder);
        }
    }

    [Fact]
    public async Task Fails_through_a_file_chooser_whose_click_handler_made_its_input_a_text_one_and_fires_no_change()
    {
        var page = """
            <body>
                  <input id="picker" type="file" style="display:none" onchange="document.title = 'changed'">
                  <button onclick="const picker = document.getElementById('picker'); picker.click(); picker.type = 'text'">Pick</button></body>
            """;
        var on = await SurfaceOnPage.OpenAsync(_apps, page);
        await on.RejectsAsync(
            await on.NamedAsync("button", "Pick"),
            s_note,
            "ACTION_MAY_HAVE_COMMITTED",
            "no longer takes files"
        );
        Assert.NotEqual("changed", await on.Windows.Require().Page.TitleAsync());
    }

    [Fact]
    public async Task Gives_a_directory_the_files_under_it_to_an_input_with_webkitdirectory_and_refuses_it_to_one_without_and_files_to_one_with_it()
    {
        var folder = Path.Combine(Path.GetTempPath(), "e2e-electron-folder-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        _folders.Add(folder);
        Directory.CreateDirectory(Path.Combine(folder, "sub"));
        File.WriteAllText(Path.Combine(folder, "a.txt"), "a");
        File.WriteAllText(Path.Combine(folder, "sub", "b.txt"), "b");
        var listed = "document.title = [...this.files].map((file) => file.webkitRelativePath).sort().join(',')";
        var page = $$"""
            <body>
                  <input type="file" webkitdirectory data-testid="folder" onchange="{{listed}}">
                  <input type="file" data-testid="plain" onchange="document.title = 'plain'">
                  <button onclick="const picker = document.createElement('input'); picker.type = 'file'; picker.webkitdirectory = true; picker.onchange = function () { {{listed}} }; picker.click()">Pick folder</button>
                  <button onclick="const picker = document.createElement('input'); picker.type = 'file'; picker.onchange = () => { document.title = 'picked'; }; picker.click()">Pick files</button></body>
            """;
        var on = await SurfaceOnPage.OpenAsync(_apps, page);
        var page_ = on.Windows.Require().Page;
        var theBase = Path.GetFileName(folder);
        var uploaded = $"{theBase}/a.txt,{theBase}/sub/b.txt";
        var folderOnly = new LocatorAction.SetInputFiles([folder]);
        var file = Path.Combine(folder, "a.txt");
        // Chromium lists the directory in a later task, and the input's change event fires after it.
        await on.PerformAsync(await on.ByTestIdAsync("folder"), folderOnly);
        await Reading.PollAsync(() => page_.TitleAsync(), uploaded);
        await page_.EvaluateAsync<string>("() => (document.title = '')");
        await on.PerformAsync(await on.NamedAsync("button", "Pick folder"), folderOnly);
        await Reading.PollAsync(() => page_.TitleAsync(), uploaded);
        await on.RejectsAsync(await on.ByTestIdAsync("plain"), folderOnly, "INVALID_ARGUMENT", "takes no directory");
        await on.RejectsAsync(
            await on.NamedAsync("button", "Pick files"),
            folderOnly,
            "INVALID_ARGUMENT",
            "takes no directory"
        );
        // A directory beside another path is no folder upload.
        await on.RejectsAsync(
            await on.ByTestIdAsync("folder"),
            new LocatorAction.SetInputFiles([folder, file]),
            "INVALID_ARGUMENT",
            "one directory alone"
        );
        // An input with webkitdirectory lets the user pick a folder only: a file, from disk or from memory, is refused.
        await on.RejectsAsync(
            await on.ByTestIdAsync("folder"),
            new LocatorAction.SetInputFiles([file]),
            "INVALID_ARGUMENT",
            "takes a directory"
        );
        await on.RejectsAsync(await on.ByTestIdAsync("folder"), s_note, "INVALID_ARGUMENT", "takes a directory");
        await on.RejectsAsync(
            await on.NamedAsync("button", "Pick folder"),
            new LocatorAction.SetInputFiles([file]),
            "INVALID_ARGUMENT",
            "takes a directory"
        );
        Assert.Equal(uploaded, await page_.TitleAsync());

        var large = Path.Combine(Path.GetTempPath(), "e2e-electron-folder-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(large);
        _folders.Add(large);
        for (var i = 0; i < 500; i++)
        {
            File.WriteAllText(Path.Combine(large, $"{i}.txt"), "");
        }

        Task<int> ListedCountAsync() => page_.EvaluateAsync<int>("() => document.title.split(',').length");
        // The action returns only once the input holds every file.
        await on.PerformAsync(await on.ByTestIdAsync("folder"), new LocatorAction.SetInputFiles([large]));
        Assert.Equal(500, await ListedCountAsync());
        await page_.EvaluateAsync<string>("() => (document.title = '')");
        await on.PerformAsync(await on.NamedAsync("button", "Pick folder"), new LocatorAction.SetInputFiles([large]));
        Assert.Equal(500, await ListedCountAsync());
    }

    [Fact]
    public async Task Gives_the_files_to_a_file_choosers_input_the_app_never_put_in_the_document()
    {
        var page = """
            <body><button onclick="const picker = document.createElement('input'); picker.type = 'file'; picker.onchange = () => { document.title = picker.files[0].name + ' ' + picker.files[0].type; }; picker.click()">Pick</button></body>
            """;
        var on = await SurfaceOnPage.OpenAsync(_apps, page);
        await on.PerformAsync(await on.NamedAsync("button", "Pick"), s_note);
        Assert.Equal("note.txt text/plain", await on.Windows.Require().Page.TitleAsync());
    }
}
