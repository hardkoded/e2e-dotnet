// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;
using CoreArtifacts = E2E.MobileExperimental.Core.Android.Artifacts;

namespace E2E.MobileExperimental.Tests.Core.Artifacts;

/// <summary>The tests of upstream's <c>android/artifacts.rs</c>.</summary>
public sealed class ArtifactsTests
{
    /// <summary>FNV-1a over the manifest and the Java files, as <c>build.ts</c> computes it.</summary>
    [Fact]
    public void The_prebuilt_server_was_built_from_these_sources()
    {
        var server = AndroidServerDirectory();
        var java = Directory
            .GetFiles(Path.Combine(server, "java", "dev", "e2e", "android"))
            .Order(StringComparer.Ordinal);
        var hash = 0xcbf2_9ce4_8422_2325UL;
        foreach (var source in java.Prepend(Path.Combine(server, "AndroidManifest.xml")))
        {
            // A Windows checkout may carry CRLF.
            var text = Encoding
                .UTF8.GetString(File.ReadAllBytes(source))
                .Replace("\r\n", "\n", StringComparison.Ordinal);
            foreach (var value in Encoding.UTF8.GetBytes(text))
            {
                hash = unchecked((hash ^ value) * 0x0100_0000_01b3UL);
            }
        }

        var actual = hash.ToString("x16", CultureInfo.InvariantCulture);
        Assert.True(
            actual == CoreArtifacts.Stamp(),
            $"{actual} != {CoreArtifacts.Stamp()}: run `node src/E2E.MobileExperimental/AndroidServer/build.ts`"
        );
    }

    // .NET-only: Rust's `CARGO_MANIFEST_DIR`.
    internal static string AndroidServerDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(directory.FullName, "E2E.slnx")))
        {
            directory = directory.Parent ?? throw new InvalidOperationException("E2E.slnx was not found");
        }

        return Path.Combine(directory.FullName, "src", "E2E.MobileExperimental", "AndroidServer");
    }
}
