// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace E2E.Run;

/// <summary>
/// Where a stepped run listens, the lock it holds while it claims that, and the file its output goes to (one per starting command).
/// </summary>
internal sealed record StepAddress(string Socket, string Lock, string Log);

/// <summary>
/// Defines the socket used by later commands from the same directory (<c>e2e run --step next</c>, <c>rest</c>,
/// <c>stop</c>) and for MCP attachments. Upstream's <c>run/step-socket.ts</c>.
/// </summary>
internal static class StepSocket
{
    /// <summary>
    /// Where the stepped run started from <paramref name="cwd"/> listens and logs. The directory holding them is
    /// created for this user alone, and refused when someone else owns it or can read it: the socket drives the run and
    /// the log holds its output.
    /// </summary>
    public static StepAddress StepAddressFor(string cwd)
    {
        ArgumentNullException.ThrowIfNull(cwd);
        var id = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(cwd)))).ToLowerInvariant()[
            ..16
        ];
        var posix = !OperatingSystem.IsWindows();
        var uid = posix ? GetUid() : null;
        var dir = Path.Combine(Path.GetTempPath(), uid is null ? "e2e-step" : $"e2e-step-{uid}");
        if (posix)
        {
            Directory.CreateDirectory(dir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            var info = new DirectoryInfo(dir);
            if (
                info.LinkTarget is not null
                || (
                    info.UnixFileMode
                    & (
                        UnixFileMode.GroupRead
                        | UnixFileMode.GroupWrite
                        | UnixFileMode.GroupExecute
                        | UnixFileMode.OtherRead
                        | UnixFileMode.OtherWrite
                        | UnixFileMode.OtherExecute
                    )
                ) != 0
            )
            {
                throw new InvalidOperationException(
                    $"{dir} must be a directory only you can open; remove it and run again"
                );
            }
        }
        else
        {
            Directory.CreateDirectory(dir);
        }

        return new StepAddress(
            OperatingSystem.IsWindows() ? @"\\.\pipe\e2e-step-" + id : Path.Combine(dir, $"{id}.sock"),
            Path.Combine(dir, $"{id}.lock"),
            Path.Combine(dir, $"{id}-{Environment.ProcessId}.log")
        );
    }

    /// <summary>One JSON message <paramref name="read"/> accepts, or null when the line is not one.</summary>
    public static T? ParseLine<T>(string line, Func<JsonElement, T> read)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(read);
        try
        {
            using var doc = JsonDocument.Parse(line);
            return read(doc.RootElement);
        }
        catch (Exception e)
            when (e is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            return null;
        }
    }

    /// <summary>
    /// Delivers complete lines even when split across chunks. Return false from <paramref name="receive"/> to stop reading.
    /// </summary>
    public static async Task ReadSocketLinesAsync(
        Stream socket,
        Func<string, bool> receive,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(socket);
        ArgumentNullException.ThrowIfNull(receive);
        var decoder = Encoding.UTF8.GetDecoder();
        var chunk = new byte[4096];
        var chars = new char[Encoding.UTF8.GetMaxCharCount(chunk.Length)];
        var buffer = new StringBuilder();
        while (true)
        {
            var read = await socket.ReadAsync(chunk, cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                return;
            }

            var count = decoder.GetChars(chunk, 0, read, chars, 0);
            buffer.Append(chars, 0, count);
            var text = buffer.ToString();
            var start = 0;
            for (var end = text.IndexOf('\n', start); end != -1; end = text.IndexOf('\n', start))
            {
                var line = text[start..end];
                start = end + 1;
                if (!receive(line))
                {
                    return;
                }
            }

            buffer.Clear().Append(text, start, text.Length - start);
        }
    }

    private static uint? GetUid()
    {
        try
        {
            return Environment.UserName is { Length: > 0 } ? (uint)GetUidNative() : null;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            return null;
        }
    }

    [System.Runtime.InteropServices.DllImport("libc", EntryPoint = "getuid")]
    private static extern uint GetUidNative();
}
