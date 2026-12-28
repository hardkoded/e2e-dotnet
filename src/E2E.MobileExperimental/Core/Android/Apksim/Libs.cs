// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Buffers.Binary;
using System.Runtime.Versioning;
using System.Text;

namespace E2E.MobileExperimental.Core.Android.Apksim;

// The native libraries of an APK. Android maps them from inside it, and the engine looks for them next to it, in a directory
// that its installer leaves empty. Upstream's `android/apksim/libs.rs`.

[UnsupportedOSPlatform("windows")]
internal static class Libs
{
    /// <summary>The directories of Android's installer, and what an APK calls the same thing.</summary>
    private static readonly (string Architecture, string Abi)[] s_architectures =
    [
        ("arm64", "arm64-v8a"),
        ("x86_64", "x86_64"),
    ];

    private static ReadOnlySpan<byte> End => "PK\u0005\u0006"u8;

    private static ReadOnlySpan<byte> Entry => "PK\u0001\u0002"u8;

    private static ReadOnlySpan<byte> Local => "PK\u0003\u0004"u8;

    private const long EndSize = 22;
    private const long MostComment = 0xffff;
    private const long MostDirectory = 64 << 20;

    private static readonly UTF8Encoding s_strict = new(false, throwOnInvalidBytes: true);

    /// <summary>A file of a ZIP that is stored as it is.</summary>
    private sealed record Stored(string Name, long Header, long Size);

    private static InvalidDataException Broken() => new("the APK is no ZIP file this driver reads");

    private static int Short(ReadOnlySpan<byte> bytes, long at) =>
        at + 2 <= bytes.Length ? BinaryPrimitives.ReadUInt16LittleEndian(bytes[(int)at..]) : throw Broken();

    private static long Long(ReadOnlySpan<byte> bytes, long at) =>
        at + 4 <= bytes.Length ? BinaryPrimitives.ReadUInt32LittleEndian(bytes[(int)at..]) : throw Broken();

    private static byte[] ReadAt(FileStream file, long at, long size)
    {
        if (at < 0 || size < 0 || at + size > file.Length)
        {
            throw Broken();
        }

        var bytes = new byte[size];
        file.Position = at;
        file.ReadExactly(bytes);
        return bytes;
    }

    /// <summary>The libraries for one architecture, or null when some are compressed, which the engine's installer unpacks itself.</summary>
    private static List<Stored>? Libraries(FileStream file, string abi)
    {
        var size = file.Length;
        var tail = Math.Min(size, EndSize + MostComment);
        var end = ReadAt(file, size - tail, tail);
        var at = end.AsSpan().LastIndexOf(End);
        if (at < 0)
        {
            throw Broken();
        }

        var (length, start) = (Long(end, at + 12), Long(end, at + 16));
        if (length > MostDirectory)
        {
            throw Broken();
        }

        var directory = ReadAt(file, start, length);
        var prefix = $"lib/{abi}/";
        var found = new List<Stored>();
        for (long entry = 0; entry + 4 <= directory.Length && directory.AsSpan((int)entry, 4).SequenceEqual(Entry); )
        {
            var method = Short(directory, entry + 10);
            var (packed, unpacked, header) = (
                Long(directory, entry + 20),
                Long(directory, entry + 24),
                Long(directory, entry + 42)
            );
            var (name, extra, comment) = (
                Short(directory, entry + 28),
                Short(directory, entry + 30),
                Short(directory, entry + 32)
            );
            if (entry + 46 + name > directory.Length)
            {
                throw Broken();
            }

            var path = Name(directory.AsSpan((int)entry + 46, name));
            entry += 46 + name + extra + comment;
            // A name with a directory in it could lead out of the one it is written to.
            if (
                path is null
                || !path.StartsWith(prefix, StringComparison.Ordinal)
                || !path.EndsWith(".so", StringComparison.Ordinal)
                || path.AsSpan(prefix.Length).ContainsAny('/', '\\', '\0')
            )
            {
                continue;
            }

            if (method != 0 || packed != unpacked)
            {
                return null;
            }

            found.Add(new Stored(path[prefix.Length..], header, unpacked));
        }

        return found;
    }

    private static string? Name(ReadOnlySpan<byte> bytes)
    {
        try
        {
            return s_strict.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            return null;
        }
    }

    /// <summary>Copies a library out of the APK, for as long as the call wants it.</summary>
    private static void Copy(FileStream apk, Stored library, Stream target, Call call)
    {
        var header = ReadAt(apk, library.Header, 30);
        if (!header.AsSpan().StartsWith(Local))
        {
            throw Broken();
        }

        apk.Position = library.Header + 30 + Short(header, 26) + Short(header, 28);
        var piece = new byte[64 * 1024];
        for (var left = library.Size; left > 0; )
        {
            call.Check();
            var count = apk.Read(piece, 0, (int)Math.Min(left, piece.Length));
            if (count == 0)
            {
                throw Broken();
            }

            target.Write(piece, 0, count);
            left -= count;
        }
    }

    [SlopwatchSuppress("SW003", "As upstream: a staging directory that is not there, or stays")]
    private static void Remove(string staging)
    {
        try
        {
            Directory.Delete(staging, recursive: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // It is not there, or stays.
        }
    }

    /// <summary>
    /// Puts the libraries of the app in <paramref name="directory"/> where the engine looks for them, unless some are there.
    /// They come in with one rename, so an engine that starts meanwhile sees all of them or none.
    /// </summary>
    /// <exception cref="IOException">A file could not be read or written.</exception>
    /// <exception cref="InvalidDataException">The APK cannot be read.</exception>
    /// <exception cref="DriverFailureException">The call is over.</exception>
    public static void Unpack(string directory, Call call)
    {
        var lib = Path.Combine(directory, "lib");
        foreach (var (architecture, abi) in s_architectures)
        {
            var place = Path.Combine(lib, architecture);
            var isEmpty =
                Directory.Exists(place)
                && new FileInfo(place).LinkTarget is null
                && !Directory.EnumerateFileSystemEntries(place).Any();
            if (!isEmpty)
            {
                continue;
            }

            using var apk = File.OpenRead(Path.Combine(directory, "base.apk"));
            if (Libraries(apk, abi) is not { Count: > 0 } libraries)
            {
                continue;
            }

            var staging = Path.Combine(lib, $".e2e-{Environment.ProcessId}");
            Remove(staging);
            var moved = false;
            try
            {
                if (Path.Exists(staging))
                {
                    throw new IOException($"{staging} is in the way");
                }

                Directory.CreateDirectory(staging);
                foreach (var library in libraries)
                {
                    using var target = new FileStream(Path.Combine(staging, library.Name), FileMode.CreateNew);
                    Copy(apk, library, target, call);
                }

                // .NET moves no directory over an empty one.
                if (Posix.Rename(staging, place) != 0)
                {
                    throw new IOException(System.Runtime.InteropServices.Marshal.GetLastPInvokeErrorMessage());
                }

                moved = true;
            }
            finally
            {
                if (!moved)
                {
                    Remove(staging);
                }
            }
        }
    }
}
