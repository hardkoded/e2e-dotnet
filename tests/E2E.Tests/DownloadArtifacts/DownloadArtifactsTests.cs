// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.DownloadArtifacts;

/// <summary>
/// <c>describe('download artifacts')</c> of upstream <c>download-artifacts.test.ts</c>: downloads as an attempt keeps them, with numbered
/// names that never repeat in a shared directory, and only allow-listed extensions. Upstream has six tests; the two here are partial: they
/// call <c>AttemptDownloads.KeepAsync</c>, not <c>routeDownloads</c> over a session and a sink, so they do not cover the registration path.
/// Four are not ported: the scan of a download named only <c>.txt</c>, the label the sink is handed, the label a producer registers, and
/// the step captured when the event fired. They need the download event and the sink's scan, which the port does not have.
/// </summary>
public sealed class DownloadArtifactsTests : IDisposable
{
    private readonly List<string> _scratch = [];

    public void Dispose()
    {
        foreach (var directory in _scratch)
        {
            System.IO.Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Partial_Numbers_downloads_past_what_the_shared_directory_holds_so_neither_a_later_serial_member_nor_one_writing_at_once_overwrites_another()
    {
        var shared = NewDirectory();
        var registered = new List<string>();
        registered.Add(await KeepAsync(shared, "first", "a.csv"));
        registered.Add(await KeepAsync(shared, "second", "b.csv"));

        // The next member of the group keeps into the same directory afresh, and two write at once.
        registered.AddRange(
            await Task.WhenAll(KeepAsync(shared, "third", "c.csv"), KeepAsync(shared, "fourth", "d.csv"))
        );

        Assert.Equal(
            new[] { "001.csv", "002.csv", "003.csv", "004.csv" }.Select(name => "downloads/" + name),
            registered.Order(StringComparer.Ordinal)
        );
        Assert.Equal("first", File.ReadAllText(Path.Combine(shared, "downloads", "001.csv")));
        Assert.Equal(
            new[] { "first", "fourth", "second", "third" },
            System
                .IO.Directory.GetFiles(Path.Combine(shared, "downloads"))
                .Select(File.ReadAllText)
                .Order(StringComparer.Ordinal)
        );
    }

    [Fact]
    public async Task Partial_Keeps_only_an_allow_listed_extension_so_a_page_cannot_put_a_secret_into_a_report_path()
    {
        string?[] suggested =
        [
            "report.CSV",
            "invoice.pdf",
            "token.sk_live_51Habc",
            "dump.ghp1234567890abcd",
            "..",
            "noextension",
            ".txt",
            "/tmp/dl/.json",
            ".sk_live_51Habc",
            null,
        ];
        var directory = NewDirectory();
        var registered = new List<string>();
        foreach (var name in suggested)
        {
            registered.Add(await KeepAsync(directory, "payload", name ?? ""));
        }

        Assert.Equal(
            new[] { "001.csv", "002.pdf", "003", "004", "005", "006", "007.txt", "008.json", "009", "010" },
            registered.Select(relative => Path.GetFileName(relative))
        );
    }

    private async Task<string> KeepAsync(string artifactsDir, string text, string suggestedFilename)
    {
        var source = Path.Combine(NewDirectory(), "saved");
        await File.WriteAllTextAsync(source, text);
        return await AttemptDownloads.KeepAsync(
            artifactsDir,
            new BrowserDownload
            {
                Path = source,
                AbsolutePath = source,
                SuggestedFilename = suggestedFilename,
            },
            CancellationToken.None
        );
    }

    private string NewDirectory()
    {
        var directory = System.IO.Directory.CreateTempSubdirectory("e2e-downloads-").FullName;
        _scratch.Add(directory);
        return directory;
    }
}
