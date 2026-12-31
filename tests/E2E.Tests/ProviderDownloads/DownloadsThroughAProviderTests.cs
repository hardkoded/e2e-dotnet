// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.BrowserProvider;
using static E2E.Tests.BrowserProvider.WebProviderHarness;

namespace E2E.Tests.ProviderDownloads;

/// <summary>
/// <c>describe.each(['worker', 'attempt'])('downloads through a provider, %s scope')</c> of upstream
/// <c>provider-downloads.test.ts</c>: a provider that serves downloads, against a real Chrome over CDP. The browser saves the file to
/// the provider's directory on its own disk, not the runner's, and <c>browser.waitForDownload</c> gets it back through the provider's
/// read. Here the "remote" disk is a local directory the provider reads. A trigger can start several files, which
/// <c>browser.waitForDownloads</c> collects, and one timeout bounds a read that stalls.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class DownloadsThroughAProviderTests : IAsyncLifetime
{
    private static readonly CancellationToken None = CancellationToken.None;

    private readonly List<string> _made = [];
    private RemoteChrome? _remote;
    private Prepared? _preparation;
    private EngineWorker? _worker;
    private EngineSessionHandle? _handle;

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        // Every step runs, whatever the earlier ones did, so a failed test never leaves a Chrome process or a directory behind.
        try
        {
            if (_handle is not null)
            {
                await CloseAsync(_handle);
            }
        }
        finally
        {
            try
            {
                if (_worker is not null)
                {
                    try
                    {
                        await WebProviderHarness.DisposeAsync(_worker);
                    }
                    finally
                    {
                        await _preparation!.DisposeAsync();
                    }
                }
            }
            finally
            {
                try
                {
                    if (_remote is not null)
                    {
                        await _remote.DisposeAsync();
                    }
                }
                finally
                {
                    foreach (var dir in _made)
                    {
                        Directory.Delete(dir, recursive: true);
                    }
                }
            }
        }
    }

    [Theory]
    [InlineData(BrowserProviderScope.Worker, 1)]
    [InlineData(BrowserProviderScope.Worker, 2)]
    [InlineData(BrowserProviderScope.Attempt, 1)]
    [InlineData(BrowserProviderScope.Attempt, 2)]
    public async Task Saves_N_files_on_the_browser_disk_through_one_trigger(BrowserProviderScope scope, int count)
    {
        using var app = await FixtureApp.StartAsync();
        var artifactsDir = Directory.CreateTempSubdirectory("e2e-provider-downloads-").FullName;
        var remoteDisk = Directory.CreateTempSubdirectory("e2e-browser-disk-").FullName;
        _made.AddRange([artifactsDir, remoteDisk]);
        _remote = await RemoteChrome.LaunchAsync();
        var reads = new List<(string Lease, string File, string SuggestedFilename)>();
        var cloud = new ToyCloud(scope)
        {
            OnAcquire = (request, token) =>
                Task.FromResult<BrowserLease>(new ToyLease { Id = "lease-1", CdpEndpoint = _remote.Endpoint }),
            Downloads = new BrowserProviderDownloads
            {
                Dir = Path.Combine(remoteDisk, "downloads"),
                ReadAsync = (lease, file, context, token) =>
                {
                    reads.Add((lease.Id, file, context.SuggestedFilename));
                    return File.ReadAllBytesAsync(file, token);
                },
            },
        };
        var engine = WebEngine.Create(new WebEngineOptions { Browser = cloud });
        var lines = new List<string>();
        _preparation = new Prepared(engine, await engine.Prepare!(PrepareOptions(1, lines.Add)), lines);
        _worker = await StartedAsync(_preparation);
        // The engine's `download` events, as the harness's `events` of upstream's test collect them: each carries the saved file's bytes.
        var events = new List<EngineEvent.Download>();
        _handle = await _worker.Open(
            new EngineOpenOptions
            {
                AttemptId = "a1",
                ActionTimeout = TimeSpan.FromSeconds(15),
                OnEvent = engineEvent =>
                {
                    if (engineEvent is EngineEvent.Download download)
                    {
                        events.Add(download);
                    }
                },
            }
        );
        var session = SessionOf(_handle);
        await session.OpenAsync(app.Url + "/login", None);
        var page = WebEngineAdapter.SurfaceOf(session)!.Page();
        await page.EvaluateAsync(
            """
            (downloadCount) => {
              for (let index = 0; index < downloadCount; index += 1) {
                const link = document.createElement('a');
                link.href = URL.createObjectURL(new Blob([`report body ${index}`]));
                link.download = `report-${index}.txt`;
                link.id = `download-${index}`;
                link.textContent = 'Download';
                document.body.append(link);
              }
            }
            """,
            count
        );
        var browser = new Browser(
            (IBrowserSession)session,
            "web",
            app.Url,
            artifactsDir,
            TimeSpan.FromSeconds(15),
            TimeSpan.FromSeconds(15),
            () => None,
            static () => { },
            new SoftFailures()
        );

        var triggers = 0;
        async Task Trigger()
        {
            triggers++;
            for (var index = 0; index < count; index++)
            {
                await page.Locator($"#download-{index}").ClickAsync();
            }
        }

        IReadOnlyList<BrowserDownload> files =
            count == 1
                ? [await browser.WaitForDownloadAsync(Trigger)]
                : await browser.WaitForDownloadsAsync(Trigger, count);
        Assert.Equal(1, triggers);
        Assert.Equal(count, files.Count);
        static string BodyOf(string name) => "report body " + new string([.. name.Where(char.IsAsciiDigit)]);
        Assert.Equal(
            Enumerable.Range(0, count).Select(index => $"report-{index}.txt"),
            files.Select(file => file.SuggestedFilename).Order(StringComparer.Ordinal)
        );
        foreach (var file in files)
        {
            Assert.True(Path.IsPathRooted(file.Path));
            Assert.Equal(BodyOf(file.SuggestedFilename), await File.ReadAllTextAsync(file.Path));
        }

        // Each event carries the saved file's bytes; the test keeps the file itself.
        Assert.Equal(
            files.Select(file => file.SuggestedFilename),
            events.Select(download => download.SuggestedFilename)
        );
        foreach (var download in events)
        {
            Assert.Equal(
                BodyOf(download.SuggestedFilename!),
                System.Text.Encoding.UTF8.GetString(await download.Data.ToArrayAsync(None))
            );
        }

        Assert.Equal(count, reads.Count);
        Assert.Equal(
            Enumerable.Range(0, count).Select(index => $"report-{index}.txt").Order(StringComparer.Ordinal),
            reads.Select(read => read.SuggestedFilename).Order(StringComparer.Ordinal)
        );
        Assert.All(reads, read => Assert.Equal("lease-1", read.Lease));
        Assert.All(reads, read =>
            Assert.Equal(Path.Combine(remoteDisk, "downloads"), Path.GetDirectoryName(read.File))
        );
        Assert.Equal(
            reads.Select(read => Path.GetFileName(read.File)).Order(StringComparer.Ordinal),
            Directory
                .GetFiles(Path.Combine(remoteDisk, "downloads"))
                .Select(Path.GetFileName)
                .Order(StringComparer.Ordinal)
        );
    }

    [Theory]
    [InlineData(BrowserProviderScope.Worker, "waitForDownload")]
    [InlineData(BrowserProviderScope.Worker, "waitForDownloads")]
    [InlineData(BrowserProviderScope.Attempt, "waitForDownload")]
    [InlineData(BrowserProviderScope.Attempt, "waitForDownloads")]
    public async Task Bounds_a_completed_download_whose_provider_read_stalls(BrowserProviderScope scope, string method)
    {
        using var app = await FixtureApp.StartAsync();
        var artifactsDir = Directory.CreateTempSubdirectory("e2e-provider-stalled-").FullName;
        var remoteDisk = Directory.CreateTempSubdirectory("e2e-browser-stalled-").FullName;
        _made.AddRange([artifactsDir, remoteDisk]);
        _remote = await RemoteChrome.LaunchAsync();
        CancellationToken? readSignal = null;
        var cloud = new ToyCloud(scope)
        {
            OnAcquire = (request, token) =>
                Task.FromResult<BrowserLease>(new ToyLease { Id = "stalled-lease", CdpEndpoint = _remote.Endpoint }),
            Downloads = new BrowserProviderDownloads
            {
                Dir = Path.Combine(remoteDisk, "downloads"),
                ReadAsync = async (lease, file, context, token) =>
                {
                    Assert.Equal("stalled provider body", await File.ReadAllTextAsync(file, token));
                    readSignal = token;
                    await Task.Delay(Timeout.Infinite, token);
                    return [];
                },
            },
        };
        var engine = WebEngine.Create(new WebEngineOptions { Browser = cloud });
        var lines = new List<string>();
        _preparation = new Prepared(engine, await engine.Prepare!(PrepareOptions(1, lines.Add)), lines);
        _worker = await StartedAsync(_preparation);
        var reported = new List<EngineEvent.Download>();
        _handle = await _worker.Open(
            new EngineOpenOptions
            {
                AttemptId = "a1",
                ActionTimeout = TimeSpan.FromSeconds(15),
                OnEvent = engineEvent =>
                {
                    if (engineEvent is EngineEvent.Download download)
                    {
                        reported.Add(download);
                    }
                },
            }
        );
        var session = SessionOf(_handle);
        await session.OpenAsync(app.Url, None);
        var page = WebEngineAdapter.SurfaceOf(session)!.Page();
        await page.EvaluateAsync(
            """
            () => {
              const link = document.createElement('a');
              link.href = URL.createObjectURL(new Blob(['stalled provider body']));
              link.download = 'report.txt';
              link.id = 'download';
              link.textContent = 'Download';
              document.body.append(link);
            }
            """
        );
        var browser = new Browser(
            (IBrowserSession)session,
            "web",
            app.Url,
            artifactsDir,
            TimeSpan.FromSeconds(15),
            TimeSpan.FromSeconds(15),
            () => None,
            static () => { },
            new SoftFailures()
        );

        Task Trigger() => page.Locator("#download").ClickAsync();
        Task work =
            method == "waitForDownload"
                ? browser.WaitForDownloadAsync(Trigger, TimeSpan.FromMilliseconds(500))
                : browser.WaitForDownloadsAsync(Trigger, 1, TimeSpan.FromMilliseconds(500));
        var finished = await Task.WhenAny(work, Task.Delay(1500));

        Assert.NotNull(readSignal);
        Assert.Same(work, finished);
        var failure = await Assert.ThrowsAsync<TestException>(() => work);
        Assert.Equal("ACTION_FAILED", failure.Code);
        Assert.Contains("did not finish", failure.Message, StringComparison.Ordinal);
        Assert.True(readSignal!.Value.IsCancellationRequested);
        Assert.Empty(reported);
    }
}
