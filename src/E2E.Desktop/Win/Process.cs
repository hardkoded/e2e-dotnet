// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace E2E.Desktop.Win;

/// <summary>An open process (or snapshot) handle, closed when disposed. Upstream's <c>Process</c>.</summary>
[SupportedOSPlatform("windows")]
internal sealed unsafe class ProcessHandle(nint handle) : IDisposable
{
    private const uint StillActive = 259;

    public nint Handle { get; } = handle;

    public static ProcessHandle? Open(int pid, uint access)
    {
        if (pid <= 0)
        {
            return null;
        }

        var opened = Native.OpenProcess(access, false, (uint)pid);
        return opened == 0 ? null : new ProcessHandle(opened);
    }

    /// <summary>Whether the process has not exited.</summary>
    public bool Running()
    {
        uint code = 0;
        return Native.GetExitCodeProcess(Handle, &code) && code == StillActive;
    }

    /// <summary>When the process started, in microseconds since the epoch.</summary>
    public long? Started()
    {
        FileTime created,
            exited,
            kernel,
            user;
        return Native.GetProcessTimes(Handle, &created, &exited, &kernel, &user)
            ? ProcessInfo.FiletimeMicros(created)
            : null;
    }

    /// <summary>The id of the process that started this one, as Windows recorded it in the process itself: unlike a process list's, it belongs to the same process as this handle, whatever id it had before.</summary>
    public int? Parent() =>
        ProcessInfo.BasicInformation(this) is { } basic && basic.InheritedFromUniqueProcessId <= int.MaxValue
            ? (int)basic.InheritedFromUniqueProcessId
            : null;

    /// <summary>The full path of the process's executable.</summary>
    public string? Image()
    {
        var buffer = new char[32_768];
        var size = (uint)buffer.Length;
        fixed (char* name = buffer)
        {
            return Native.QueryFullProcessImageName(Handle, 0, name, &size) ? new string(name, 0, (int)size) : null;
        }
    }

    public void Dispose() => Native.CloseHandle(Handle);
}

/// <summary>
/// Processes: whether one runs, when it started (which tells it from a later process Windows gives the same id), and whether its
/// environment carries a launch token. The environment is read out of the process's own memory (its PEB's process parameters),
/// as Process Explorer reads it: a process this user cannot open for reading answers null, no evidence either way. Rust's
/// <c>win/process.rs</c>.
/// </summary>
[SupportedOSPlatform("windows")]
internal static unsafe class ProcessInfo
{
    /// <summary>The variable that carries a launch's token into the process it starts, and into every process that inherits its environment.</summary>
    public const string TokenVariable = "E2E_DESKTOP_LAUNCH";

    /// <summary>The largest environment block read, in bytes: far past any real one, so a corrupt size cannot make a read huge.</summary>
    private const int MaxEnvironmentBytes = 4 * 1024 * 1024;

    public const uint Terminate = 0x0001;
    public const uint VmRead = 0x0010;
    public const uint QueryLimitedInformation = 0x1000;
    private const int AccessDenied = 5;

    /// <summary>A <c>FILETIME</c> (100-nanosecond intervals since 1601) in microseconds since the Unix epoch.</summary>
    internal static long? FiletimeMicros(FileTime time)
    {
        const ulong epochDifferenceMicros = 11_644_473_600_000_000;
        var micros = (((ulong)time.High << 32) | time.Low) / 10;
        return micros < epochDifferenceMicros ? null : (long)(micros - epochDifferenceMicros);
    }

    /// <summary>Whether a process with this id runs, this user's or another's: one that cannot be opened at all, as a protected system process, runs too.</summary>
    public static bool Alive(int pid)
    {
        if (pid <= 0)
        {
            return false;
        }

        var opened = Native.OpenProcess(QueryLimitedInformation, false, (uint)pid);
        if (opened == 0)
        {
            // Access denied: the process exists. Invalid parameter: no process has the id.
            return Marshal.GetLastPInvokeError() == AccessDenied;
        }

        using var process = new ProcessHandle(opened);
        return process.Running();
    }

    /// <summary>When a process started, in microseconds since the epoch; null when it is not running.</summary>
    public static long? Started(int pid)
    {
        using var process = ProcessHandle.Open(pid, QueryLimitedInformation);
        return process is not null && process.Running() ? process.Started() : null;
    }

    /// <summary>A process's basic information: where its PEB is, and the id of the process that started it.</summary>
    internal static ProcessBasicInformation? BasicInformation(ProcessHandle process)
    {
        var basic = default(ProcessBasicInformation);
        uint length = 0;
        var status = Native.NtQueryInformationProcess(
            process.Handle,
            0,
            &basic,
            (uint)sizeof(ProcessBasicInformation),
            &length
        );
        return status >= 0 ? basic : null;
    }

    /// <summary>Reads <paramref name="size"/> bytes at <paramref name="address"/> of another process.</summary>
    private static byte[]? Read(ProcessHandle process, nint address, int size)
    {
        var buffer = new byte[size];
        nuint done = 0;
        fixed (byte* bytes = buffer)
        {
            return Native.ReadProcessMemory(process.Handle, address, bytes, (nuint)size, &done) && done == (nuint)size
                ? buffer
                : null;
        }
    }

    private static nint? ReadPointer(ProcessHandle process, nint address) =>
        Read(process, address, sizeof(nint)) is { } bytes ? MemoryMarshal.Read<nint>(bytes) : null;

    /// <summary>
    /// A process's environment block, as <c>NAME=value</c> entries; null when it cannot be read. The offsets are those of a 64-bit
    /// process (<c>PEB.ProcessParameters</c>, and <c>RTL_USER_PROCESS_PARAMETERS.Environment</c> and <c>.EnvironmentSize</c>), which
    /// a 32-bit process under WOW64 has too.
    /// </summary>
    private static List<string>? EnvironmentOf(ProcessHandle process)
    {
        const int parametersInPeb = 0x20;
        const int environmentInParameters = 0x80;
        const int environmentSizeInParameters = 0x3F0;
        if (BasicInformation(process) is not { PebBaseAddress: not 0 } basic)
        {
            return null;
        }

        if (ReadPointer(process, basic.PebBaseAddress + parametersInPeb) is not { } parameters || parameters == 0)
        {
            return null;
        }

        if (
            ReadPointer(process, parameters + environmentInParameters) is not { } block
            || ReadPointer(process, parameters + environmentSizeInParameters) is not { } stored
        )
        {
            return null;
        }

        var size = (int)Math.Min((ulong)stored, MaxEnvironmentBytes);
        return block != 0 && size != 0 && Read(process, block, size & ~1) is { } bytes
            ? ParseEnvironment(MemoryMarshal.Cast<byte, char>(bytes))
            : null;
    }

    /// <summary>The entries of a UTF-16 environment block: NUL-terminated strings, ended by an empty one.</summary>
    internal static List<string> ParseEnvironment(ReadOnlySpan<char> units)
    {
        var entries = new List<string>();
        while (!units.IsEmpty)
        {
            var end = units.IndexOf('\0');
            var entry = end < 0 ? units : units[..end];
            if (entry.IsEmpty)
            {
                break;
            }

            entries.Add(new string(entry));
            units = end < 0 ? [] : units[(end + 1)..];
        }

        return entries;
    }

    /// <summary>Whether an environment entry is <paramref name="marker"/>: the names compare in any case, the values exactly.</summary>
    internal static bool SameEntry(string entry, string marker)
    {
        var parts = entry.Split('=', 2);
        var wanted = marker.Split('=', 2);
        return parts.Length == 2
            && wanted.Length == 2
            && string.Equals(parts[0], wanted[0], StringComparison.OrdinalIgnoreCase)
            && parts[1] == wanted[1];
    }

    /// <summary>One process of the system's list.</summary>
    private sealed record Listed(int Pid, int Parent, string Name);

    /// <summary>Every process running, with its parent; null when the list cannot be taken.</summary>
    private static List<Listed>? List()
    {
        const uint snapshotProcesses = 0x2;
        var taken = Native.CreateToolhelp32Snapshot(snapshotProcesses, 0);
        if (taken == -1)
        {
            return null;
        }

        using var snapshot = new ProcessHandle(taken);
        var entry = default(ProcessEntry);
        entry.Size = (uint)sizeof(ProcessEntry);
        var listed = new List<Listed>();
        var next = Native.Process32First(snapshot.Handle, &entry);
        while (next)
        {
            listed.Add(
                new Listed(
                    (int)entry.ProcessId,
                    (int)entry.ParentProcessId,
                    Mod.FromWide(new ReadOnlySpan<char>(entry.ExeFile, 260))
                )
            );
            next = Native.Process32Next(snapshot.Handle, &entry);
        }

        return listed;
    }

    /// <summary>The ids of the processes running an executable, by its full path, in any case.</summary>
    public static List<int> RunningImage(string image)
    {
        var wanted = Path.GetFileName(image);
        return
        [
            .. (List() ?? [])
                .Where(process => string.Equals(process.Name, wanted, StringComparison.OrdinalIgnoreCase))
                .Where(process =>
                {
                    using var handle = ProcessHandle.Open(process.Pid, QueryLimitedInformation);
                    return string.Equals(handle?.Image(), image, StringComparison.OrdinalIgnoreCase);
                })
                .Select(process => process.Pid),
        ];
    }

    /// <summary>
    /// Every process the worker may end that carries the launch <paramref name="token"/> in its environment, and every live
    /// process those started that it may end; null when the processes cannot be listed. The process list only proposes a child:
    /// its id may go to another process between the list and the check. The child counts only when the process opened under its
    /// id names the parent itself (its own record, not the list's) and started after the parent did, since a parent's id may go to
    /// another process once the parent exits.
    /// </summary>
    public static List<int>? Carrying(string token)
    {
        var marker = $"{TokenVariable}={token}";
        if (List() is not { } processes)
        {
            return null;
        }

        const uint access = QueryLimitedInformation | VmRead | Terminate;
        var owned = new List<int>();
        var starts = new Dictionary<int, long>();
        foreach (var process in processes)
        {
            if (process.Pid == Environment.ProcessId)
            {
                continue;
            }

            using var handle = ProcessHandle.Open(process.Pid, access);
            if (handle is null || !handle.Running())
            {
                continue;
            }

            if (EnvironmentOf(handle)?.Any(entry => SameEntry(entry, marker)) == true)
            {
                owned.Add(process.Pid);
                if (handle.Started() is { } start)
                {
                    starts[process.Pid] = start;
                }
            }
        }

        // The processes they started, and the ones those started, that the worker may end.
        var seen = owned.ToHashSet();
        var frontier = new Stack<int>(owned);
        while (frontier.TryPop(out var parent))
        {
            if (!starts.TryGetValue(parent, out var parentStart))
            {
                continue;
            }

            foreach (
                var child in processes
                    .Where(process => process.Parent == parent && !seen.Contains(process.Pid))
                    .Select(process => process.Pid)
                    .ToList()
            )
            {
                using var handle = ProcessHandle.Open(child, QueryLimitedInformation | Terminate);
                if (handle?.Started() is not { } start)
                {
                    continue;
                }

                if (!handle.Running() || start < parentStart || handle.Parent() != parent)
                {
                    continue;
                }

                seen.Add(child);
                starts[child] = start;
                owned.Add(child);
                frontier.Push(child);
            }
        }

        return owned;
    }
}
