// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Electron.Tests.IntegrationLaunch;

/// <summary>Upstream's <c>describe('downloads')</c> of <c>packages/electron/tests/integration/downloads.test.ts</c>. Each test is skipped on Windows, as upstream's <c>it.skipIf(process.platform === 'win32')</c> skips it.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class DownloadsTests : IAsyncDisposable
{
    private const string Download =
        "({ BrowserWindow }, url) => BrowserWindow.getAllWindows()[0]?.webContents.downloadURL(url)";

    private readonly LaunchApp _apps = new();

    public ValueTask DisposeAsync() => _apps.DisposeAsync();

    [FactSkipOnWindows]
    public async Task Saves_inside_the_attempt_a_download_from_a_session_the_app_made_before_any_window_used_it()
    {
        var launched = _apps.AppWith(
            """
            app.setPath('downloads', require('node:path').join(__dirname, 'outside'));
              app.whenReady().then(() => {
                require('electron').session.fromPartition('persist:later');
                const server = require('node:http').createServer((request, response) => {
                  if (request.url !== '/file') return response.end('<title>Loaded</title>');
                  response.setHeader('Content-Disposition', 'attachment; filename="later.txt"');
                  response.end('later');
                });
                server.listen(0, '127.0.0.1', () => new BrowserWindow({ show: false }).loadURL('http://127.0.0.1:' + server.address().port + '/'));
              });
            """
        );
        await launched.LaunchAsync();
        var origin = Origin(launched);
        await launched.App.EvaluateAsync(
            """
            ({ BrowserWindow, session }, url) => {
                  new BrowserWindow({ show: false, webPreferences: { session: session.fromPartition('persist:later') } }).webContents.downloadURL(url);
                }
            """,
            $"{origin}/file"
        );
        var downloads = Path.Combine(launched.Directory, "data", "Downloads");
        await DomReads.PollUntilAsync(() => Task.FromResult(Names(downloads)), names => names.Contains("later.txt"));
        Assert.False(File.Exists(Path.Combine(launched.Directory, "outside", "later.txt")));
    }

    [FactSkipOnWindows]
    public async Task Numbers_a_download_to_avoid_a_filename_that_the_app_saved_itself_or_a_file_written_after_launch_and_shortens_a_name_too_long_for_the_file_system()
    {
        var launched = _apps.AppWith(
            """
            let first = true;
              app.whenReady().then(() => {
                require('electron').session.defaultSession.on('will-download', (_event, item) => {
                  // The app saves its first download itself, under the name it suggests.
                  if (first) item.setSavePath(require('node:path').join(app.getPath('downloads'), item.getFilename()));
                  first = false;
                });
                const server = require('node:http').createServer((request, response) => {
                  if (request.url === '/') return response.end('<title>Loaded</title>');
                  response.setHeader('Content-Disposition', 'attachment; filename="' + request.url.slice(1) + '"');
                  response.end(request.url);
                });
                server.listen(0, '127.0.0.1', () => new BrowserWindow({ show: false }).loadURL('http://127.0.0.1:' + server.address().port + '/'));
              });
            """
        );
        await launched.LaunchAsync();
        var origin = Origin(launched);
        var downloads = Path.Combine(launched.Directory, "data", "Downloads");
        async Task DownloadAsync(string name, string expected)
        {
            await launched.App.EvaluateAsync(Download, $"{origin}/{name}");
            await DomReads.PollUntilAsync(
                () => Task.FromResult(Names(downloads).Order(StringComparer.Ordinal).ToList()),
                names => names.Contains(expected)
            );
        }

        // A file the app wrote there itself before any download.
        await launched.App.EvaluateAsync(
            "({ app }) => process.getBuiltinModule('node:fs').writeFileSync(`${app.getPath('downloads')}/notes.txt`, 'the app\\'s own')",
            null
        );
        await DownloadAsync("report.txt", "report.txt");
        await DownloadAsync("report.txt", "report (1).txt");
        await DownloadAsync("notes.txt", "notes (1).txt");
        await DownloadAsync($"{new string('a', 300)}.txt", $"{new string('a', 251)}.txt");
        await DownloadAsync($"{new string('a', 300)}.txt", $"{new string('a', 247)} (1).txt");
        Assert.Equal("/report.txt", File.ReadAllText(Path.Combine(downloads, "report.txt")));
        Assert.Equal("the app's own", File.ReadAllText(Path.Combine(downloads, "notes.txt")));
    }

    [FactSkipOnWindows]
    public async Task Numbers_a_download_whose_name_the_app_took_for_one_still_downloading_with_no_file_of_that_name_on_disk()
    {
        var launched = _apps.AppWith(
            """
            let first = true;
              app.whenReady().then(() => {
                require('electron').session.defaultSession.on('will-download', (_event, item) => {
                  // The app saves its first download itself, under the name it suggests.
                  if (first) item.setSavePath(require('node:path').join(app.getPath('downloads'), item.getFilename()));
                  first = false;
                });
                const server = require('node:http').createServer((request, response) => {
                  if (request.url === '/') return response.end('<title>Loaded</title>');
                  response.setHeader('Content-Disposition', 'attachment; filename="report.txt"');
                  if (request.url === '/now') return response.end('now');
                  // The first download never finishes: Chromium starts a download once it has a kilobyte of the body.
                  response.write(' '.repeat(2048));
                });
                server.listen(0, '127.0.0.1', () => new BrowserWindow({ show: false }).loadURL('http://127.0.0.1:' + server.address().port + '/'));
              });
            """
        );
        await launched.LaunchAsync();
        var origin = Origin(launched);
        var downloads = Path.Combine(launched.Directory, "data", "Downloads");
        async Task<string> Placed() =>
            string.Join(
                ";",
                (await launched.App.DownloadsAsync()).Select(saved => $"{Path.GetFileName(saved.Path)}|{saved.State}")
            );
        await launched.App.EvaluateAsync(Download, $"{origin}/held");
        await DomReads.PollUntilAsync(Placed, placed => placed == "report.txt|progressing");
        // Chromium writes the file as soon as the app names it, so it is removed: only the name the app took is left to number around.
        await DomReads.PollUntilAsync(
            () => Task.FromResult(File.Exists(Path.Combine(downloads, "report.txt"))),
            exists => exists
        );
        File.Delete(Path.Combine(downloads, "report.txt"));
        await launched.App.EvaluateAsync(Download, $"{origin}/now");
        await DomReads.PollUntilAsync(Placed, placed => placed == "report.txt|progressing;report (1).txt|completed");
        Assert.Equal("now", File.ReadAllText(Path.Combine(downloads, "report (1).txt")));
    }

    [FactSkipOnWindows]
    public async Task Gives_a_download_the_name_of_one_the_app_saved_in_a_folder_of_its_own()
    {
        var launched = _apps.AppWith(
            """
            let first = true;
              app.whenReady().then(() => {
                require('electron').session.defaultSession.on('will-download', (_event, item) => {
                  // The app saves its first download itself, in a folder outside the downloads folder.
                  if (first) item.setSavePath(require('node:path').join(__dirname, 'exports', item.getFilename()));
                  first = false;
                });
                const server = require('node:http').createServer((request, response) => {
                  if (request.url === '/') return response.end('<title>Loaded</title>');
                  response.setHeader('Content-Disposition', 'attachment; filename="' + request.url.slice(1) + '"');
                  response.end(request.url);
                });
                server.listen(0, '127.0.0.1', () => new BrowserWindow({ show: false }).loadURL('http://127.0.0.1:' + server.address().port + '/'));
              });
            """
        );
        await launched.LaunchAsync();
        var origin = Origin(launched);
        var downloads = Path.Combine(launched.Directory, "data", "Downloads");
        var exports = Path.Combine(launched.Directory, "exports");
        await launched.App.EvaluateAsync(Download, $"{origin}/report.txt");
        await DomReads.PollUntilAsync(() => Task.FromResult(Names(exports)), names => names.Contains("report.txt"));
        await launched.App.EvaluateAsync(Download, $"{origin}/report.txt");
        await DomReads.PollUntilAsync(
            () => Task.FromResult(Names(downloads)),
            names => names.Count == 1 && names[0] == "report.txt"
        );
    }

    private static string Origin(LaunchApp.Launched launched) =>
        new Uri(launched.Windows.Require().Page.Url()).GetLeftPart(UriPartial.Authority);

    /// <summary>Upstream's <c>existsSync(d) ? readdirSync(d) : []</c>.</summary>
    private static List<string> Names(string directory) =>
        Directory.Exists(directory)
            ? [.. Directory.GetFileSystemEntries(directory).Select(entry => Path.GetFileName(entry))]
            : [];
}
