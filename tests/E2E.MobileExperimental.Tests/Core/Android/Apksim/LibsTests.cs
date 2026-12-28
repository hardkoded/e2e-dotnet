// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Buffers.Binary;
using System.Runtime.Versioning;
using System.Text;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Core.Android.Apksim;
using E2E.MobileExperimental.Tests.Core.Adb;
using static E2E.MobileExperimental.Tests.Core.Android.Apksim.ApksimFakes;
using CoreCall = E2E.MobileExperimental.Core.Call;

namespace E2E.MobileExperimental.Tests.Core.Android.Apksim;

/// <summary>Upstream's <c>tests</c> of <c>android/apksim/libs.rs</c>.</summary>
[UnsupportedOSPlatform("windows")]
public sealed class LibsTests
{
    private static CoreCall Call(int ms) => FakeAdb.Call(ms);

    /// <summary>A ZIP of stored files, or of files that say they are compressed.</summary>
    private static byte[] Zip(params (string Name, string Content, ushort Method)[] files)
    {
        static byte[] Short(ushort value)
        {
            var bytes = new byte[2];
            BinaryPrimitives.WriteUInt16LittleEndian(bytes, value);
            return bytes;
        }

        static byte[] Long(int value)
        {
            var bytes = new byte[4];
            BinaryPrimitives.WriteInt32LittleEndian(bytes, value);
            return bytes;
        }

        var bytes = new List<byte>();
        var directory = new List<byte>();
        foreach (var (name, content, method) in files)
        {
            var (header, size, length) = (bytes.Count, content.Length, (ushort)name.Length);
            // Tools align a library by padding its local header alone.
            bytes.AddRange([
                .. "PK\u0003\u0004"u8,
                .. new byte[14],
                .. Long(size),
                .. Long(size),
                .. Short(length),
                .. Short(3),
                .. Encoding.ASCII.GetBytes(name),
                0,
                0,
                0,
                .. Encoding.ASCII.GetBytes(content),
            ]);
            directory.AddRange([
                .. "PK\u0001\u0002"u8,
                .. new byte[6],
                .. Short(method),
                .. new byte[8],
                .. Long(size),
                .. Long(size),
                .. Short(length),
                .. new byte[12],
                .. Long(header),
                .. Encoding.ASCII.GetBytes(name),
            ]);
        }

        return
        [
            .. bytes,
            .. directory,
            .. "PK\u0005\u0006"u8,
            .. new byte[8],
            .. Long(directory.Count),
            .. Long(bytes.Count),
            0,
            0,
        ];
    }

    private static string App(string name, byte[] apk)
    {
        var directory = Path.Combine(Path.GetTempPath(), $"e2e-apksim-libs-{name}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(directory, "lib", "arm64"));
        File.WriteAllBytes(Path.Combine(directory, "base.apk"), apk);
        return directory;
    }

    [FactUnix]
    public void Only_libraries_of_the_architecture_are_unpacked_and_none_outside_its_directory()
    {
        var directory = App(
            "names",
            Zip(
                ("lib/arm64-v8a/liba.so", "one", 0),
                ("lib/arm64-v8a/../../../evil.so", "two", 0),
                ("lib/arm64-v8a/deeper/libb.so", "three", 0),
                ("lib/x86_64/libc.so", "four", 0),
                ("classes.dex", "five", 8),
                ("lib/arm64-v8a/libd.so", "six", 0)
            )
        );
        Libs.Unpack(directory, Call(30_000));
        var place = Path.Combine(directory, "lib", "arm64");
        var names = Directory.EnumerateFileSystemEntries(place).Select(Path.GetFileName).Order(StringComparer.Ordinal);
        Assert.Equal(["liba.so", "libd.so"], names);
        Assert.Equal("six", File.ReadAllText(Path.Combine(place, "libd.so")));
        // No staging directory is left.
        Assert.Single(Directory.EnumerateFileSystemEntries(Path.Combine(directory, "lib")));
        Directory.Delete(directory, recursive: true);
    }

    [FactUnix]
    public void Compressed_libraries_are_left_to_the_engine_and_a_broken_apk_is_an_error()
    {
        var directory = App("compressed", Zip(("lib/arm64-v8a/liba.so", "one", 8)));
        Libs.Unpack(directory, Call(30_000));
        Assert.Empty(Directory.EnumerateFileSystemEntries(Path.Combine(directory, "lib", "arm64")));
        File.WriteAllText(Path.Combine(directory, "base.apk"), "PK no zip");
        Assert.Throws<InvalidDataException>(() => Libs.Unpack(directory, Call(30_000)));
        Directory.Delete(directory, recursive: true);
    }

    [FactUnix]
    public void A_call_that_is_over_unpacks_nothing()
    {
        var directory = App("over", Zip(("lib/arm64-v8a/liba.so", "one", 0)));
        var failure = Assert.Throws<DriverFailureException>(() => Libs.Unpack(directory, Call(0))).Failure;
        Assert.Equal((DriverErrorCode.Timeout, false), (failure.Code, failure.Delivered));
        Assert.Empty(Directory.EnumerateFileSystemEntries(Path.Combine(directory, "lib", "arm64")));
        // No staging directory is left.
        Assert.Single(Directory.EnumerateFileSystemEntries(Path.Combine(directory, "lib")));
        Directory.Delete(directory, recursive: true);
    }
}
