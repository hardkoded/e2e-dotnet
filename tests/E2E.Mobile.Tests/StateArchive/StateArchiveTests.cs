// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using E2E.Engine;
using E2E.Mobile.State;
using Archive = E2E.Mobile.State.StateArchive;

namespace E2E.Mobile.Tests.StateArchive;

/// <summary>.NET-only: what Node and the <c>tar</c> package do on their own upstream, so no upstream <c>it</c> covers it.</summary>
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class StateArchiveTests : StateTestBase
{
    [Fact]
    public async Task Packs_an_empty_file_and_leaves_out_a_fifo()
    {
        var source = MakeTempDir("e2e-fifo-");
        await File.WriteAllTextAsync(Path.Combine(source, "empty"), "");
        using (var mkfifo = Process.Start("mkfifo", [Path.Combine(source, "pipe")]))
        {
            await mkfifo.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30));
            Assert.Equal(0, mkfifo.ExitCode);
        }

        var packed = await Archive.PackDirectoryAsync(source).WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Equal(["empty"], StateFixtures.ListTarPaths(packed));
    }

    [Fact]
    public void Keeps_a_long_directory_name_whole()
    {
        var name = new string('d', 120);

        var tar = TarItems.Write([new TarItem { Path = name, Type = TarItemType.Directory }]);

        Assert.Equal(name, Assert.Single(StateFixtures.ListTarPaths(tar)));
    }

    [Fact]
    public async Task Reads_the_last_of_two_equal_keys_in_a_manifest()
    {
        var manifest = Encoding.UTF8.GetBytes(
            """{"format":"mobile-app-state","version":1,"platform":"ios","platform":"android","appId":"com.example.app"}"""
        );
        var tar = TarItems.Write([
            new TarItem
            {
                Path = "manifest.json",
                Type = TarItemType.File,
                Data = manifest,
            },
        ]);
        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            gzip.Write(tar);
        }

        var state = await MobileState.ParseMobileAppStateAsync(
            new EngineStorageData(Blob.FromBytes(output.ToArray())),
            MobilePlatform.Android,
            "com.example.app"
        );

        Assert.IsType<AndroidAppStateData>(state);
    }

    [Fact]
    public void Reads_the_last_of_two_equal_keys_below_the_top_level()
    {
        var parsed = StateCodec.ParseJson("""{"files":[{"name":"a","name":"b"}]}""");

        Assert.Equal("b", (string?)parsed!["files"]![0]!["name"]);
    }

    [Fact]
    public async Task Leaves_a_fifo_named_like_a_plist_out_of_the_preferences_export()
    {
        var container = MakeTempDir("e2e-fifo-prefs-");
        var prefs = Directory.CreateDirectory(Path.Combine(container, "Library", "Preferences")).FullName;
        using (var mkfifo = Process.Start("mkfifo", [Path.Combine(prefs, "com.example.app.plist")]))
        {
            await mkfifo.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30));
            Assert.Equal(0, mkfifo.ExitCode);
        }

        // No runner: exporting the FIFO would hand it to one, and fail here.
        var exported = await IosPrefs.ExportIosContainerPreferencesAsync(
            "udid",
            container,
            "com.example.app.plist",
            runner: null!,
            options: new CommandExecOptions { Env = new Dictionary<string, string?>() }
        );

        Assert.Empty(exported);
    }

    [Fact]
    public async Task Takes_an_empty_file_it_may_not_read_for_a_regular_file()
    {
        var path = Path.Combine(MakeTempDir("e2e-unreadable-"), "empty");
        await File.WriteAllTextAsync(path, "");
        File.SetUnixFileMode(path, UnixFileMode.None);

        Assert.True(Archive.IsRegularFile(path));
    }
}
