// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using static E2E.Electron.Tests.DownloadWait.DownloadWaitSurfaces;

namespace E2E.Electron.Tests.DownloadWait;

/// <summary>Ported from <c>describe('context.waitForDownload with a finished download')</c> in upstream's <c>packages/electron/tests/unit/download-wait.test.ts</c>.</summary>
public sealed class ElectronWaitForDownloadWithAFinishedDownloadTests : IDisposable
{
    private readonly List<string> _directories = [];

    public void Dispose()
    {
        foreach (var directory in _directories)
        {
            Directory.Delete(directory, true);
        }
    }

    private string TempDirectory()
    {
        var directory = Directory.CreateTempSubdirectory("e2e-electron-download-").FullName;
        _directories.Add(directory);
        return directory;
    }

    /// <summary>A surface whose first read lists nothing and every later one lists <paramref name="finished"/>.</summary>
    private static ElectronSurface Finishing(AppDownload finished, List<(string Text, string SuggestedFilename)> events)
    {
        var reads = 0;
        return SurfaceWith(
            () => Task.FromResult<IReadOnlyList<AppDownload>>(Interlocked.Increment(ref reads) == 1 ? [] : [finished]),
            async download =>
            {
                // The copy is read when it is reported, as upstream's blob is read by the test after the wait: it must stay readable.
                events.Add((await File.ReadAllTextAsync(download.Path), download.SuggestedFilename));
            }
        );
    }

    [Fact]
    public async Task Hands_core_the_apps_own_file_which_the_test_reads_too()
    {
        var directory = TempDirectory();
        var saved = Path.Combine(directory, "report.csv");
        await File.WriteAllTextAsync(saved, "a,b");
        var events = new List<(string Text, string SuggestedFilename)>();
        var surface = Finishing(new AppDownload("report.csv", saved, "completed"), events);
        var file = await surface.WaitForDownloadAsync(() => Task.CompletedTask, Operation(2_000));
        Assert.Equal(new FinishedDownload(saved, "report.csv"), file);
        Assert.Equal([("a,b", "report.csv")], events);
        // Nothing was copied beside it.
        Assert.Equal(["report.csv"], Directory.GetFileSystemEntries(directory).Select(Path.GetFileName));
    }

    [Fact]
    public async Task Reports_a_copy_of_its_own_which_a_test_that_deletes_its_file_right_away_leaves_readable()
    {
        var directory = TempDirectory();
        var saved = Path.Combine(directory, "report.csv");
        await File.WriteAllTextAsync(saved, "a,b");
        string? reported = null;
        var reads = 0;
        var surface = SurfaceWith(
            () =>
                Task.FromResult<IReadOnlyList<AppDownload>>(
                    Interlocked.Increment(ref reads) == 1 ? [] : [new AppDownload("report.csv", saved, "completed")]
                ),
            download =>
            {
                reported = download.Path;
                return Task.CompletedTask;
            }
        );
        await surface.WaitForDownloadAsync(() => Task.CompletedTask, Operation(2_000));
        File.Delete(saved);
        Assert.Equal("a,b", await File.ReadAllTextAsync(reported!));
    }

    [Fact]
    public async Task Reports_nothing_once_its_step_is_cancelled_while_the_copy_is_being_made()
    {
        var directory = TempDirectory();
        var saved = Path.Combine(directory, "report.csv");
        await File.WriteAllTextAsync(saved, "a,b");
        var events = new List<(string Text, string SuggestedFilename)>();
        var surface = Finishing(new AppDownload("report.csv", saved, "completed"), events);
        using var cancel = new CancellationTokenSource();
        // The step is cancelled as the copy starts, after the download finished.
        surface.ScratchHook = () =>
        {
            cancel.Cancel();
            return Path.Combine(directory, "scratch");
        };
        var error = await Assert.ThrowsAsync<EngineException>(() =>
            surface.WaitForDownloadAsync(() => Task.CompletedTask, Operation(2_000, cancel.Token))
        );
        Assert.Equal(EngineErrorCodes.Cancelled, error.Code);
        Assert.Empty(events);
    }

    [Fact]
    public async Task Still_returns_a_completed_download_whose_file_is_gone_before_core_gets_it_and_reports_none()
    {
        var directory = TempDirectory();
        // The app saved it and it went away before it was opened: the download stays finished.
        var gone = Path.Combine(directory, "gone.csv");
        var events = new List<(string Text, string SuggestedFilename)>();
        var surface = Finishing(new AppDownload("gone.csv", gone, "completed"), events);
        var file = await surface.WaitForDownloadAsync(() => Task.CompletedTask, Operation(2_000));
        Assert.Equal(new FinishedDownload(gone, "gone.csv"), file);
        Assert.Empty(events);
    }
}
