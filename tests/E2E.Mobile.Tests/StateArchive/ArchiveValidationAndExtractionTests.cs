// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Mobile.State;
using static E2E.Mobile.Tests.StateFixtures;
using Archive = E2E.Mobile.State.StateArchive;

namespace E2E.Mobile.Tests.StateArchive;

/// <summary>Upstream's <c>describe('archive validation and extraction')</c> of <c>state-archive.test.ts</c>.</summary>
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class ArchiveValidationAndExtractionTests : StateTestBase
{
    private static bool Lexists(string path) =>
        File.Exists(path) || Directory.Exists(path) || new FileInfo(path).LinkTarget is not null;

    private static EngineException Refuses(Action action) => Assert.Throws<EngineException>(action);

    private static void RefusesWith(Action action, string pattern) =>
        Assert.Matches(
            new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
            Refuses(action).Message
        );

    private static Task<EngineException> RefusesAsync(Func<Task> action) => Assert.ThrowsAsync<EngineException>(action);

    private static async Task<EngineException> RefusesWithAsync(Func<Task> action, string pattern)
    {
        var refused = await Assert.ThrowsAsync<EngineException>(action);
        Assert.Matches(new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), refused.Message);
        return refused;
    }

    private static EngineException RefusesSynchronously(Action action)
    {
        try
        {
            action();
        }
        catch (EngineException refused)
        {
            return refused;
        }

        Assert.Fail("expected a synchronous refusal");
        throw new InvalidOperationException("unreachable");
    }

    private static void Link(string existing, string link)
    {
        var info = new ProcessStartInfo("ln") { UseShellExecute = false };
        info.ArgumentList.Add(existing);
        info.ArgumentList.Add(link);
        using var process = Process.Start(info)!;
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
    }

    [Fact]
    public async Task Counts_headers_and_padding_against_the_same_outer_tar_budget_on_save_and_restore()
    {
        var files = Enumerable
            .Range(0, 1100)
            .Select(index => new SnapshotFile($"entry-{index}", "x"u8.ToArray()))
            .ToList();
        var limits = new SnapshotLimits { MaxUncompressedBytes = files.Count };
        var small = StateCodec.PackMobileStateBlob(
            MobilePlatform.Ios,
            "com.example.app",
            files.Take(3).ToList(),
            limits
        );
        Assert.Equal(3, (await StateCodec.UnpackMobileStateBlobAsync(small, limits)).Files.Count);
        var tooLarge = Refuses(() =>
            StateCodec.PackMobileStateBlob(MobilePlatform.Ios, "com.example.app", files, limits)
        );
        Assert.Equal("ENGINE_FAILURE", tooLarge.Code);
        Assert.Contains("archive exceeds", tooLarge.Message, StringComparison.Ordinal);
        var large = StateCodec.PackMobileStateBlob(MobilePlatform.Ios, "com.example.app", files);
        var refused = await RefusesAsync(() => StateCodec.UnpackMobileStateBlobAsync(large, limits));
        Assert.Equal("INVALID_STATE", refused.Code);
        Assert.Contains("exceeds", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Refuses_a_second_compression_layer_before_tar_can_inflate_it()
    {
        var state = StateCodec.PackMobileStateBlob(MobilePlatform.Android, "com.example.app", []);
        var compressed = await state.Data.ToArrayAsync();
        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            gzip.Write(compressed);
        }

        var nested = new EngineStorageData(Blob.FromBytes(output.ToArray()));
        var refused = await RefusesAsync(() => StateCodec.UnpackMobileStateBlobAsync(nested));
        Assert.Equal("INVALID_STATE", refused.Code);
        Assert.Contains("uncompressed tar", refused.Message, StringComparison.Ordinal);
        // The archive helpers also reject a compressed tar before returning their task.
        var invalidTar = RefusesSynchronously(() =>
        {
            Archive.ValidateTarBuffer(compressed);
        });
        Assert.Equal("INVALID_STATE", invalidTar.Code);
        Assert.Contains("uncompressed tar", invalidTar.Message, StringComparison.Ordinal);
        var invalidCanonical = RefusesSynchronously(() =>
        {
            Archive.CanonicalizeAndroidTar(compressed);
        });
        Assert.Equal("INVALID_STATE", invalidCanonical.Code);
        Assert.Contains("uncompressed tar", invalidCanonical.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Rejects_traversal_protected_paths_disallowed_entry_types_and_external_symlinks()
    {
        var protectedPaths = new HashSet<string> { ".com.apple.mobile_container_manager.metadata.plist", "SystemData" };
        var badCases = new (TestTarEntry[] Entries, string Pattern)[]
        {
            ([TestTarEntry.File("../escape.txt", "x")], "invalid path"),
            ([TestTarEntry.File("/etc/passwd", "x")], "invalid path"),
            ([TestTarEntry.File(".com.apple.mobile_container_manager.metadata.plist", "x")], "protected"),
            ([TestTarEntry.File("systemdata/evil", "x")], "protected"),
            ([new TestTarEntry("Documents/link", "symlink", null, null, "../../outside")], "symlink"),
            ([new TestTarEntry("Documents/link", "symlink", null, null, "/etc/passwd")], "symlink"),
            ([new TestTarEntry("Documents/link", "symlink", null, null, "../systemdata/..")], "symlink"),
            ([new TestTarEntry("Documents/hard", "link", null, null, "Documents/a")], "unsupported entry type"),
            ([new TestTarEntry("Library", "symlink", null, null, "Documents")], "required directory"),
        };
        foreach (var (entries, pattern) in badCases)
        {
            await RefusesWithAsync(
                () =>
                    Archive.ValidateTarBuffer(
                        MakeTar(entries),
                        new ValidateTarOptions
                        {
                            ProtectedPaths = protectedPaths,
                            RequireDirs = new HashSet<string> { "Library" },
                        }
                    ),
                pattern
            );
        }
    }

    [Fact]
    public async Task Drops_links_strict_extraction_cannot_restore_and_rejects_them_in_imported_archives_regardless_of_order()
    {
        var source = MakeTempDir("e2e-link-source-");
        Directory.CreateDirectory(Path.Combine(source, "sub"));
        File.WriteAllText(Path.Combine(source, "file"), "ok");
        File.CreateSymbolicLink(Path.Combine(source, "sub", "direct"), "../file");
        File.CreateSymbolicLink(Path.Combine(source, "chain"), "sub/direct");
        File.CreateSymbolicLink(Path.Combine(source, "backtrack"), "sub/../file");
        File.CreateSymbolicLink(Path.Combine(source, "drive"), "C:notes");
        var destination = MakeTempDir("e2e-link-dest-");
        var packed = await Archive.PackDirectoryAsync(source);
        var tar = await Archive.ValidateTarBuffer(packed);
        await Archive.UnpackDirectory(destination, tar);
        Assert.Equal("ok", File.ReadAllText(Path.Combine(destination, "sub", "direct")));
        Assert.False(Lexists(Path.Combine(destination, "chain")));
        Assert.False(Lexists(Path.Combine(destination, "backtrack")));
        Assert.False(Lexists(Path.Combine(destination, "drive")));

        TestTarEntry[] links =
        [
            new("chain", "symlink", null, null, "sub/direct"),
            new("sub/direct", "symlink", null, null, "../file"),
        ];
        await RefusesWithAsync(() => Archive.ValidateTarBuffer(MakeTar(links)), "symlink chain");
        await RefusesWithAsync(() => Archive.ValidateTarBuffer(MakeTar(links.Reverse())), "symlink chain");
        foreach (var linkname in new[] { "sub/../file", "C:notes", "c:/notes" })
        {
            var unsafeTar = MakeTar([new TestTarEntry("link", "symlink", null, null, linkname)]);
            var refused = await RefusesAsync(() => Archive.ValidateTarBuffer(unsafeTar));
            Assert.Equal("INVALID_STATE", refused.Code);
            Assert.Equal("session state archive contains an unsafe symlink", refused.Message);
        }

        await RefusesWithAsync(
            () => Archive.ValidateTarBuffer(MakeTar([TestTarEntry.File("C:notes", "data")])),
            "invalid path"
        );
    }

    [Fact]
    public async Task Does_not_follow_symlinks_in_clearDirs_and_safely_unpacks_or_clears_read_only_directories()
    {
        var outsideDir = MakeTempDir("e2e-outside-");
        File.WriteAllText(Path.Combine(outsideDir, "precious.txt"), "do-not-delete");

        var rootDir = MakeTempDir("e2e-unpack-root-");
        File.CreateSymbolicLink(Path.Combine(rootDir, "tmp"), outsideDir);

        var tarBuf = await Archive.ValidateTarBuffer(
            MakeTar([
                new TestTarEntry("readonly-dir", "directory", 0x16d),
                new TestTarEntry("readonly-dir/child.txt", "file", 0x1a4, Encoding.UTF8.GetBytes("hello")),
            ])
        );
        await Archive.UnpackDirectory(
            rootDir,
            tarBuf,
            new UnpackDirectoryOptions { ClearDirs = ["tmp"], EnsureDirs = ["tmp"] }
        );

        Assert.Equal("do-not-delete", File.ReadAllText(Path.Combine(outsideDir, "precious.txt")));
        Assert.True(Directory.Exists(Path.Combine(rootDir, "tmp")));
        Assert.Null(new FileInfo(Path.Combine(rootDir, "tmp")).LinkTarget);

        var roDir = Path.Combine(rootDir, "readonly-dir");
        Assert.Equal("hello", File.ReadAllText(Path.Combine(roDir, "child.txt")));
        File.SetUnixFileMode(roDir, (UnixFileMode)0x16d);

        await Archive.UnpackDirectory(
            rootDir,
            null,
            new UnpackDirectoryOptions { ClearDirs = ["tmp"], EnsureDirs = ["tmp"] }
        );
        Assert.False(Directory.Exists(roDir));
    }

    [Fact]
    public async Task Makes_read_only_Android_directories_extractable_and_expands_only_known_hard_links_on_capture()
    {
        var raw = MakeTar([
            new TestTarEntry("./files", "directory", 0x16d),
            new TestTarEntry("./files/original", "file", 0x124, Encoding.UTF8.GetBytes("session")),
            new TestTarEntry("./files/alias", "link", null, null, "./files/original"),
        ]);
        var refused = await RefusesAsync(() => Archive.ValidateAndroidTar(raw));
        Assert.Equal("INVALID_STATE", refused.Code);
        Assert.Equal("Android session state directories must be writable and searchable by the app", refused.Message);
        var destination = MakeTempDir("e2e-android-extract-");
        var canonical = await Archive.CanonicalizeAndroidTar(raw);
        var validated = await Archive.ValidateAndroidTar(canonical);
        await Archive.UnpackDirectory(destination, validated);
        var files = Path.Combine(destination, "files");
        Assert.Equal(0x1c0, (int)File.GetUnixFileMode(files) & 0x1c0);
        Assert.Equal("session", File.ReadAllText(Path.Combine(files, "original")));
        Assert.Equal(0x124, (int)File.GetUnixFileMode(Path.Combine(files, "original")) & 0x1ff);
        Assert.Equal("session", File.ReadAllText(Path.Combine(files, "alias")));
        Assert.Equal(0x124, (int)File.GetUnixFileMode(Path.Combine(files, "alias")) & 0x1ff);
        var unsafeTar = MakeTar([new TestTarEntry("alias", "link", null, null, "../outside")]);
        await RefusesWithAsync(() => Archive.CanonicalizeAndroidTar(unsafeTar), "earlier regular file");
    }

    [Fact]
    public async Task Validates_and_canonicalizes_Android_tar_streams_enforcing_protected_paths_and_Toybox_ustar_symlink_bounds()
    {
        var badAndroidCases = new (TestTarEntry[] Entries, string Pattern)[]
        {
            ([TestTarEntry.File("../escape", "x")], "invalid path"),
            ([TestTarEntry.File("/data/evil", "x")], "invalid path"),
            ([TestTarEntry.File("lib/arm64/evil.so", "x")], "protected"),
            ([TestTarEntry.File($"files/{new string('x', 101)}", "x")], "ustar"),
            ([new TestTarEntry("files/hard", "link", null, null, "files/a")], "unsupported entry type"),
            ([new TestTarEntry("files/link", "symlink", null, null, "../../etc/hosts")], "symlink"),
            ([new TestTarEntry("files/link", "symlink", null, null, "../lib")], "symlink"),
            (
                [
                    new TestTarEntry("files/link", "symlink", null, null, "alias/data"),
                    new TestTarEntry("files/alias", "symlink", null, null, "real"),
                ],
                "symlink chain"
            ),
            (
                [
                    new TestTarEntry("a/b/c/d", "symlink", null, null, "../.."),
                    new TestTarEntry("a/b/c/d/x", "symlink", null, null, "../../outside"),
                    TestTarEntry.File("a/x/pwn", "escaped"),
                ],
                "traverses a symlink"
            ),
            (
                [
                    TestTarEntry.File("files/alias", "real"),
                    new TestTarEntry("files/alias", "symlink", null, null, "other"),
                ],
                "conflicts with a symlink"
            ),
        };
        foreach (var (entries, pattern) in badAndroidCases)
        {
            await RefusesWithAsync(() => Archive.ValidateAndroidTar(MakeTar(entries)), pattern);
        }

        var longFile = $"files/{string.Concat(Enumerable.Repeat("nested_dir_segment_", 5))}end/target.json";
        var goodTar = MakeTar([
            new TestTarEntry("./files", "directory", 0x1ed),
            new TestTarEntry("./files/a.txt", "file", 0x1b0, Encoding.UTF8.GetBytes("ok")),
            new TestTarEntry("files/rel-link", "symlink", null, null, "a.txt"),
            new TestTarEntry("files/chain", "symlink", null, null, "rel-link"),
            TestTarEntry.File(longFile, "long-ok"),
        ]);
        var canonical = await Archive.CanonicalizeAndroidTar(goodTar);
        var trailing = MakeTar([TestTarEntry.File("lib/hidden", "unvalidated")]);
        var validated = await Archive.ValidateAndroidTar([.. canonical, .. trailing]);
        Assert.DoesNotContain("unvalidated", Encoding.Latin1.GetString(validated), StringComparison.Ordinal);
        Assert.Contains(longFile, ListTarPaths(validated));
        var destination = MakeTempDir("e2e-android-restore-");
        await Archive.UnpackDirectory(destination, validated);
        Assert.Equal("ok", File.ReadAllText(Path.Combine(destination, "files/rel-link")));
        Assert.Equal(0x1b0, (int)File.GetUnixFileMode(Path.Combine(destination, "files/a.txt")) & 0x1ff);
        Assert.Empty(await Archive.ValidateAndroidTar(MakeTar([new TestTarEntry(".", "directory")])));

        var longLinkTar = MakeTar([
            new TestTarEntry(
                "files/long-link",
                "symlink",
                null,
                null,
                $"{string.Concat(Enumerable.Repeat("a_very_long_segment_name_", 4))}data.json"
            ),
        ]);
        await RefusesWithAsync(() => Archive.ValidateAndroidTar(longLinkTar), "symlink");
        Assert.Empty(await Archive.CanonicalizeAndroidTar(longLinkTar));
    }

    [Fact]
    public async Task Enforces_byte_limits_when_packing_and_unpacking()
    {
        var dir = MakeTempDir("e2e-limit-");
        File.WriteAllBytes(Path.Combine(dir, "big.bin"), Enumerable.Repeat((byte)0x41, 2048).ToArray());
        var tooBig = await Assert.ThrowsAsync<EngineException>(() =>
            Archive.PackDirectoryAsync(dir, new PackDirectoryOptions { MaxUncompressedBytes = 1024 })
        );
        Assert.Equal("ENGINE_FAILURE", tooBig.Code);

        var packed = await Archive.PackDirectoryAsync(dir);
        await RefusesWithAsync(
            () => Archive.ValidateTarBuffer(packed, new ValidateTarOptions { MaxUncompressedBytes = 512 }),
            "session state limit"
        );

        var dest = MakeTempDir("e2e-limit-dest-");
        var parsed = await Archive.ValidateTarBuffer(packed);
        await Archive.UnpackDirectory(dest, parsed);
        Assert.Equal(2048, File.ReadAllBytes(Path.Combine(dest, "big.bin")).Length);
    }

    [Fact]
    public async Task Packs_empty_all_excluded_containers_at_prefixed_names_and_hard_linked_files_cleanly()
    {
        var emptyGroup = MakeTempDir("e2e-empty-group-");
        File.WriteAllText(Path.Combine(emptyGroup, ".com.apple.mobile_container_manager.metadata.plist"), "meta");
        var emptyRaw = await Archive.PackDirectoryAsync(
            emptyGroup,
            new PackDirectoryOptions
            {
                Exclude = new HashSet<string> { ".com.apple.mobile_container_manager.metadata.plist" },
            }
        );
        var emptyTar = await Archive.ValidateTarBuffer(emptyRaw, new ValidateTarOptions { MaxUncompressedBytes = 0 });
        Assert.Empty(emptyTar);

        var src = MakeTempDir("e2e-edge-pack-");
        File.WriteAllText(Path.Combine(src, "@notes"), "at-file");
        File.SetUnixFileMode(Path.Combine(src, "@notes"), (UnixFileMode)0x1b0);
        File.WriteAllText(Path.Combine(src, "original.txt"), "shared-body");
        File.SetUnixFileMode(Path.Combine(src, "original.txt"), (UnixFileMode)0x124);
        Link(Path.Combine(src, "original.txt"), Path.Combine(src, "hardlink.txt"));

        var packed = await Archive.PackDirectoryAsync(src);
        var parsed = await Archive.ValidateTarBuffer(packed);
        var dest = MakeTempDir("e2e-edge-unpack-");
        File.WriteAllText(Path.Combine(dest, "original.txt"), "old");
        File.SetUnixFileMode(Path.Combine(dest, "original.txt"), (UnixFileMode)0x124);
        await Archive.UnpackDirectory(dest, parsed);
        Assert.Equal("at-file", File.ReadAllText(Path.Combine(dest, "@notes")));
        Assert.Equal(0x1b0, (int)File.GetUnixFileMode(Path.Combine(dest, "@notes")) & 0x1ff);
        Assert.Equal("shared-body", File.ReadAllText(Path.Combine(dest, "original.txt")));
        Assert.Equal(0x124, (int)File.GetUnixFileMode(Path.Combine(dest, "original.txt")) & 0x1ff);
        Assert.Equal("shared-body", File.ReadAllText(Path.Combine(dest, "hardlink.txt")));
        Assert.Equal(0x124, (int)File.GetUnixFileMode(Path.Combine(dest, "hardlink.txt")) & 0x1ff);
    }
}
