// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.Uploads;

/// <summary>Upstream's tests of <c>packages/web/tests/unit/uploads.test.ts</c> outside any <c>describe</c>.</summary>
[Collection(BrowserCollection.Name)]
public sealed class UploadsTests
{
    // Partial: the port has no UploadStaging (Playwright hands the browser the paths), so the page's File.lastModified is read instead
    // of the staged copy's mtime.
    [Fact]
    public async Task Partial_preserves_File_lastModified_for_a_staged_file_and_a_directory_upload()
    {
        var dir = Directory.CreateTempSubdirectory("e2e-uploads-").FullName;
        try
        {
            var folder = Path.Combine(dir, "folder");
            Directory.CreateDirectory(folder);
            var source = Path.Combine(folder, "report.txt");
            await File.WriteAllTextAsync(source, "report");
            var modified = new DateTimeOffset(2020, 3, 2, 12, 34, 56, 125, TimeSpan.Zero);
            File.SetLastWriteTimeUtc(source, modified.UtcDateTime);
            using var site = await TinySite.StartAsync(
                "<input type=file aria-label=File><input type=file aria-label=Folder webkitdirectory>"
            );
            await using var context = await Launch.LaunchAsync(
                new WebEngineAdapter(new WebEngineOptions { Headless = true }),
                new LaunchOptions { App = new LaunchApp { Url = site.Url } }
            );
            var web = Assert.IsType<WebContext>(context);
            await web.GotoAsync("/");

            await context.Screen.GetByLabel("File").SetInputFilesAsync(source);
            await context.Screen.GetByLabel("Folder").SetInputFilesAsync(folder);

            Assert.Equal(
                [modified.ToUnixTimeMilliseconds(), modified.ToUnixTimeMilliseconds()],
                (
                    await web.EvaluateAsync<long[]>(
                        "() => Array.from(document.querySelectorAll('input'), (input) => input.files[0].lastModified)"
                    )
                )!
            );
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
