// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections;
using System.ComponentModel;
using System.IO.Pipes;
using System.Runtime.InteropServices;

namespace E2E.MobileExperimental.Core.IosXctest;

// .NET-only: a child that leads a process group of its own, as Rust's `CommandExt::process_group(0)` starts one and
// `Process` cannot, so upstream's `end` and `end_group` reach everything it started.

/// <summary>A child started with <c>posix_spawn</c>, with its input closed.</summary>
internal sealed class ChildProcess
{
    private const short SetProcessGroup = 0x02;
    private const short SetSignalDefaults = 0x04;

    // Apple's own: the child gets only the descriptors that the file actions set.
    private const short CloseOnExecByDefault = 0x4000;

    private const int SigPipe = 13;
    private const int NoHang = 1;
    private const int Interrupted = 4;
    private const int SigKill = 9;

    // `posix_spawnattr_t` and `posix_spawn_file_actions_t` are a pointer on macOS, and 336 and 80 bytes in glibc.
    private const int OpaqueSize = 512;

    private int? _status;

    private ChildProcess(int id)
    {
        Id = id;
    }

    public int Id { get; }

    public bool Succeeded => _status == 0;

    /// <summary>Whether it ended; its status is collected once it did.</summary>
    public bool TryWait() => Wait(NoHang);

    /// <summary>Waits for it to end.</summary>
    public void WaitForExit() => Wait(0);

    /// <summary>Ends this child, which leads its own process group, and that group. Upstream's <c>end</c>.</summary>
    public void End()
    {
        EndGroup();
        WaitForExit();
    }

    public void EndGroup() => EndGroup(Id);

    /// <summary>Upstream's <c>end_group</c>.</summary>
    public static void EndGroup(int leader)
    {
        // A group of 0 or 1 would be this one, or every process of the user.
        if (leader > 1 && !OperatingSystem.IsWindows())
        {
            _ = Kill(-leader, SigKill);
        }
    }

    /// <summary>Starts a command whose output goes into the pipes.</summary>
    /// <exception cref="IOException">The program could not be run.</exception>
    public static ChildProcess Spawn(
        Command command,
        AnonymousPipeServerStream stdout,
        AnonymousPipeServerStream stderr
    ) => Spawn(command, actions =>
        {
            Check(AddDup2(actions, Descriptor(stdout), 1));
            Check(AddDup2(actions, Descriptor(stderr), 2));
        });

    /// <summary>Starts a command whose output is appended to the file at <paramref name="log"/>.</summary>
    /// <exception cref="IOException">The program could not be run.</exception>
    public static ChildProcess Spawn(Command command, string log) => Spawn(command, actions =>
        {
            // O_WRONLY | O_APPEND; the file is there already, so no mode is needed.
            var append = OperatingSystem.IsMacOS() ? 0x1 | 0x8 : 0x1 | 0x400;
            Check(AddOpen(actions, 1, log, append, 0));
            Check(AddDup2(actions, 1, 2));
        });

    private static int Descriptor(AnonymousPipeServerStream pipe) =>
        (int)pipe.ClientSafePipeHandle.DangerousGetHandle();

    private static ChildProcess Spawn(Command command, Action<IntPtr> redirect)
    {
        if (OperatingSystem.IsWindows())
        {
            throw new IOException("Xcode's tools run on a Mac only");
        }

        var environment = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (DictionaryEntry variable in System.Environment.GetEnvironmentVariables())
        {
            environment[(string)variable.Key] = (string?)variable.Value ?? "";
        }

        foreach (var (name, value) in command.Environment)
        {
            environment[name] = value;
        }

        var argv = Strings([command.Program, .. command.Arguments]);
        var envp = Strings([.. environment.Select(pair => $"{pair.Key}={pair.Value}")]);
        var actions = Marshal.AllocHGlobal(OpaqueSize);
        var attributes = Marshal.AllocHGlobal(OpaqueSize);
        // A `sigset_t` is 4 bytes on macOS and 128 in glibc.
        var signals = Marshal.AllocHGlobal(OpaqueSize);
        try
        {
            Check(InitActions(actions));
            try
            {
                Check(InitAttributes(attributes));
                try
                {
                    // Its input is closed, as `Stdio::null` gives it.
                    Check(AddOpen(actions, 0, "/dev/null", 0, 0));
                    redirect(actions);
                    // .NET ignores SIGPIPE, which a child would inherit; Rust's `Command` gives it back its default.
                    _ = EmptySignals(signals);
                    _ = AddSignal(signals, SigPipe);
                    Check(SetDefaults(attributes, signals));
                    var flags = (short)(SetProcessGroup | SetSignalDefaults);
                    if (OperatingSystem.IsMacOS())
                    {
                        flags |= CloseOnExecByDefault;
                    }

                    Check(SetFlags(attributes, flags));
                    Check(SetGroup(attributes, 0));
                    Check(PosixSpawn(out var id, command.Program, actions, attributes, argv, envp));
                    return new ChildProcess(id);
                }
                finally
                {
                    _ = DestroyAttributes(attributes);
                }
            }
            finally
            {
                _ = DestroyActions(actions);
            }
        }
        finally
        {
            Marshal.FreeHGlobal(actions);
            Marshal.FreeHGlobal(attributes);
            Marshal.FreeHGlobal(signals);
            Free(argv);
            Free(envp);
        }
    }

    private static IntPtr[] Strings(string[] texts)
    {
        // A null pointer ends the list.
        var pointers = new IntPtr[texts.Length + 1];
        for (var at = 0; at < texts.Length; at++)
        {
            pointers[at] = Marshal.StringToCoTaskMemUTF8(texts[at]);
        }

        return pointers;
    }

    private static void Free(IntPtr[] strings)
    {
        foreach (var pointer in strings)
        {
            Marshal.FreeCoTaskMem(pointer);
        }
    }

    private static void Check(int error)
    {
        if (error != 0)
        {
            throw new IOException(new Win32Exception(error).Message, error);
        }
    }

    private bool Wait(int options)
    {
        if (_status is not null)
        {
            return true;
        }

        while (true)
        {
            var waited = WaitPid(Id, out var status, options);
            if (waited == Id)
            {
                _status = status;
                return true;
            }

            if (waited == 0)
            {
                return false;
            }

            if (Marshal.GetLastPInvokeError() != Interrupted)
            {
                // Someone else collected it, so how it ended is not known.
                _status = -1;
                return true;
            }
        }
    }

#pragma warning disable SYSLIB1054, CA2101 // Plain imports: LibraryImport would need unsafe blocks in the whole project.
    [DllImport("libc", EntryPoint = "posix_spawn")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int PosixSpawn(
        out int process,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string path,
        IntPtr actions,
        IntPtr attributes,
        IntPtr[] argv,
        IntPtr[] envp
    );

    [DllImport("libc", EntryPoint = "posix_spawn_file_actions_init")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int InitActions(IntPtr actions);

    [DllImport("libc", EntryPoint = "posix_spawn_file_actions_destroy")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int DestroyActions(IntPtr actions);

    [DllImport("libc", EntryPoint = "posix_spawn_file_actions_adddup2")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int AddDup2(IntPtr actions, int from, int to);

    // `mode_t` is 16 bits on macOS and 32 on Linux; either takes this zero.
    [DllImport("libc", EntryPoint = "posix_spawn_file_actions_addopen")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int AddOpen(
        IntPtr actions,
        int descriptor,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string path,
        int flags,
        int mode
    );

    [DllImport("libc", EntryPoint = "posix_spawnattr_init")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int InitAttributes(IntPtr attributes);

    [DllImport("libc", EntryPoint = "posix_spawnattr_destroy")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int DestroyAttributes(IntPtr attributes);

    [DllImport("libc", EntryPoint = "posix_spawnattr_setflags")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int SetFlags(IntPtr attributes, short flags);

    [DllImport("libc", EntryPoint = "posix_spawnattr_setpgroup")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int SetGroup(IntPtr attributes, int group);

    [DllImport("libc", EntryPoint = "posix_spawnattr_setsigdefault")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int SetDefaults(IntPtr attributes, IntPtr signals);

    [DllImport("libc", EntryPoint = "sigemptyset")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int EmptySignals(IntPtr signals);

    [DllImport("libc", EntryPoint = "sigaddset")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int AddSignal(IntPtr signals, int signal);

    [DllImport("libc", EntryPoint = "waitpid", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int WaitPid(int process, out int status, int options);

    [DllImport("libc", EntryPoint = "kill", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int Kill(int process, int signal);
#pragma warning restore SYSLIB1054, CA2101
}
