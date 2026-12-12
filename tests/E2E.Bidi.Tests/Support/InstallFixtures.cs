// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.IO.Compression;
using System.Security.Cryptography;
using E2E.Bidi.Install;

namespace E2E.Bidi.Tests.Support;

/// <summary>An entry of the zip <see cref="InstallFixtures.Zip"/> writes.</summary>
internal sealed record ZipEntryData(string Name, byte[] Data, int Mode);

/// <summary>Helpers shared by upstream's install tests, which each define them at the top of their file. .NET-only holder name.</summary>
internal static class InstallFixtures
{
    /// <summary>A zip of stored (uncompressed) entries, each with a Unix mode. Upstream's <c>zip</c>; the BCL writes it where upstream's test writes the bytes by hand.</summary>
    public static byte[] Zip(IEnumerable<ZipEntryData> entries)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, true))
        {
            foreach (var entry in entries)
            {
                var item = archive.CreateEntry(entry.Name, CompressionLevel.NoCompression);
                item.ExternalAttributes = (0x8000 | entry.Mode) << 16;
                using var output = item.Open();
                output.Write(entry.Data);
            }
        }

        return stream.ToArray();
    }

    /// <summary>A build record for an archive the local server answers at <c>/name</c>. Upstream's <c>record</c>.</summary>
    public static BuildRecord Record(
        LocalServer server,
        string name,
        byte[] body,
        Func<BuildRecord, BuildRecord>? overrides = null
    )
    {
        server.Set(name, body);
        var build = new BuildRecord
        {
            Browser = BuildName.Chromium,
            Product = "Test Browser",
            Version = "1.0.0",
            Platform = "test",
            Url = $"{server.Origin}/{name}",
            Sha256 = Convert.ToHexStringLower(SHA256.HashData(body)),
            Size = body.Length,
            Archive = ArchiveKind.Zip,
            Executable = "browser/bin/browser",
        };
        return overrides is null ? build : overrides(build);
    }

    /// <summary>The names in <paramref name="dir"/> other than the install directories and locks: downloads, staging directories, mount points. Upstream's <c>leftovers</c>.</summary>
    public static List<string> Leftovers(string dir) =>
        Directory
            .EnumerateFileSystemEntries(dir)
            .Select(Path.GetFileName)
            .OfType<string>()
            .Where(name =>
                name.StartsWith(".download-", StringComparison.Ordinal)
                || name.StartsWith(".staging-", StringComparison.Ordinal)
                || name.StartsWith(".mount-", StringComparison.Ordinal)
            )
            .ToList();
}

/// <summary>The tests that read or change the process's PATH or platform run one at a time.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class InstallCollection
{
    public const string Name = "install";
}
