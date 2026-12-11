// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace E2E.Electron;

/// <summary>
/// An app process on Windows, started with the native <c>CreateProcess</c>. .NET-only: upstream's <c>spawn</c> hands the child fd 3 and 4,
/// which libuv maps onto inherited handles; .NET's <c>Process</c> cannot pass handles other than the three standard ones. The app gets
/// two anonymous pipes by handle inheritance (<c>--remote-debugging-io-pipes=&lt;read&gt;,&lt;write&gt;</c>, with
/// <c>--remote-debugging-pipe</c>), its stdin and stdout on <c>NUL</c> and its stderr on a pipe the engine reads. The process
/// belongs to a job object that kills its whole tree, as upstream's <c>taskkill /T /F</c> does, and the app with it if the runner dies: the job is attached at creation (`PROC_THREAD_ATTRIBUTE_JOB_LIST`), so the app is never outside it.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed partial class WindowsChild : IElectronChild
{
    private const uint ExtendedStartupInfoPresent = 0x00080000;
    private const uint CreateUnicodeEnvironment = 0x00000400;
    private const uint StartfUseStdHandles = 0x00000100;
    private const uint HandleFlagInherit = 0x00000001;
    private const uint GenericRead = 0x80000000;
    private const uint GenericWrite = 0x40000000;
    private const uint FileShareReadWrite = 0x00000003;
    private const uint OpenExisting = 3;
    private const uint WaitObject0 = 0;
    private const int ProcThreadAttributeHandleList = 0x00020002;
    private const int ProcThreadAttributeJobList = 0x0002000D;
    private const int JobObjectExtendedLimitInformationClass = 9;
    private const uint JobObjectLimitKillOnJobClose = 0x00002000;

    private readonly SafeProcessHandle _process;
    private readonly SafeFileHandle _job;
    private readonly FileStream _commands;
    private readonly FileStream _answers;
    private readonly StreamReader _stderr;
    private readonly ManualResetEvent _exitEvent;
    private readonly RegisteredWaitHandle _exitWait;
    private int _disposed;

    private readonly int _pid;

    private WindowsChild(
        SafeProcessHandle process,
        int pid,
        SafeFileHandle job,
        FileStream commands,
        FileStream answers,
        StreamReader stderr,
        Action onExited
    )
    {
        _pid = pid;
        _process = process;
        _job = job;
        _commands = commands;
        _answers = answers;
        _stderr = stderr;
        _exitEvent = new ManualResetEvent(false)
        {
            SafeWaitHandle = new SafeWaitHandle(process.DangerousGetHandle(), false),
        };
        _exitWait = ThreadPool.RegisterWaitForSingleObject(
            _exitEvent,
            (_, _) => onExited(),
            null,
            Timeout.Infinite,
            true
        );
    }

    public Stream StandardInput => _commands;

    public Stream StandardOutput => _answers;

    public TextReader StandardError => _stderr;

    // The exit code 259 (STILL_ACTIVE) is also a code a process can exit with, so the process handle's signal says whether it ended.
    public int? ExitCode =>
        WaitForSingleObject(_process, 0) == WaitObject0 && GetExitCodeProcess(_process, out var code)
            ? unchecked((int)code)
            : null;

    public bool HasExited => ExitCode is not null;

    public int? Pid => _pid;

    /// <summary>Starts <paramref name="executable"/> with the DevTools pipe; <paramref name="onExited"/> runs when it ends.</summary>
    public static WindowsChild Start(
        string executable,
        IReadOnlyList<string> args,
        string cwd,
        IReadOnlyDictionary<string, string> env,
        Action onExited
    )
    {
        SafeFileHandle? commandsRead = null,
            commandsWrite = null,
            answersRead = null,
            answersWrite = null,
            stderrRead = null,
            stderrWrite = null,
            nul = null,
            job = null;
        SafeProcessHandle? launched = null;
        try
        {
            var inheritable = new SecurityAttributes
            {
                Length = Marshal.SizeOf<SecurityAttributes>(),
                InheritHandle = 1,
            };
            CreatePipeOrThrow(out commandsRead, out commandsWrite, ref inheritable);
            CreatePipeOrThrow(out answersRead, out answersWrite, ref inheritable);
            CreatePipeOrThrow(out stderrRead, out stderrWrite, ref inheritable);
            // The engine's ends must not leak into the app, or a closed pipe would never reach it as end of file.
            foreach (var ours in new[] { commandsWrite, answersRead, stderrRead })
            {
                if (!SetHandleInformation(ours, HandleFlagInherit, 0))
                {
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                }
            }

            nul = CreateFileW(
                "NUL",
                GenericRead | GenericWrite,
                FileShareReadWrite,
                ref inheritable,
                OpenExisting,
                0,
                IntPtr.Zero
            );
            if (nul.IsInvalid)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }

            var commandLine = WindowsCommandLine.Build(
                executable,
                [
                    $"--remote-debugging-io-pipes={commandsRead.DangerousGetHandle().ToInt64()},{answersWrite.DangerousGetHandle().ToInt64()}",
                    .. args,
                ]
            );
            var environment = WindowsCommandLine.EnvironmentBlock(env);
            job = CreateKillOnCloseJob();
            var process = CreateProcess(
                executable,
                commandLine,
                environment,
                cwd,
                nul,
                stderrWrite,
                [nul, stderrWrite, commandsRead, answersWrite],
                job
            );
            launched = process.Handle;
            // The app has its ends now; ours of them must go, or the pipes never report its exit.
            commandsRead.Dispose();
            answersWrite.Dispose();
            stderrWrite.Dispose();
            nul.Dispose();

            var commands = new FileStream(commandsWrite, FileAccess.Write, 4096, false);
            var answers = new FileStream(answersRead, FileAccess.Read, 4096, false);
            var stderr = new StreamReader(new FileStream(stderrRead, FileAccess.Read, 4096, false), Encoding.UTF8);
            return new WindowsChild(process.Handle, process.Pid, job, commands, answers, stderr, onExited);
        }
        catch
        {
            foreach (
                var handle in new[]
                {
                    commandsRead,
                    commandsWrite,
                    answersRead,
                    answersWrite,
                    stderrRead,
                    stderrWrite,
                    nul,
                    job,
                }
            )
            {
                handle?.Dispose();
            }

            // The job's close has ended the app if it was started; its process handle goes too.
            launched?.Dispose();
            throw;
        }
    }

    /// <summary>Kills the process and every process it started. Upstream's <c>taskkill /pid &lt;pid&gt; /T /F</c>.</summary>
    public void Kill()
    {
        // After Dispose the job is closed, which has killed the tree: a process id looked up now could be another process's.
        if (Volatile.Read(ref _disposed) == 1)
        {
            return;
        }

        if (!TerminateJobObject(_job, 1))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
        {
            return;
        }

        _exitWait.Unregister(null);
        _exitEvent.Dispose();
        _commands.Dispose();
        _answers.Dispose();
        _stderr.Dispose();
        _job.Dispose();
        _process.Dispose();
    }

    private static void CreatePipeOrThrow(
        out SafeFileHandle read,
        out SafeFileHandle write,
        ref SecurityAttributes attributes
    )
    {
        if (!CreatePipe(out read, out write, ref attributes, 0))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }
    }

    private static SafeFileHandle CreateKillOnCloseJob()
    {
        var job = CreateJobObjectW(IntPtr.Zero, null);
        if (job.IsInvalid)
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }

        var limits = new ExtendedLimitInformation();
        limits.BasicLimitInformation.LimitFlags = JobObjectLimitKillOnJobClose;
        if (
            !SetInformationJobObject(
                job,
                JobObjectExtendedLimitInformationClass,
                ref limits,
                Marshal.SizeOf<ExtendedLimitInformation>()
            )
        )
        {
            var error = Marshal.GetLastWin32Error();
            job.Dispose();
            throw new Win32Exception(error);
        }

        return job;
    }

    private static unsafe (SafeProcessHandle Handle, int Pid) CreateProcess(
        string executable,
        string commandLine,
        string environment,
        string cwd,
        SafeFileHandle stdin,
        SafeFileHandle stderr,
        SafeFileHandle[] inherited,
        SafeFileHandle job
    )
    {
        var size = IntPtr.Zero;
        InitializeProcThreadAttributeList(IntPtr.Zero, 2, 0, ref size);
        var attributeList = Marshal.AllocHGlobal(size);
        var handles = Marshal.AllocHGlobal(IntPtr.Size * inherited.Length);
        var jobHandle = Marshal.AllocHGlobal(IntPtr.Size);
        var listInitialized = false;
        try
        {
            if (!InitializeProcThreadAttributeList(attributeList, 2, 0, ref size))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }

            listInitialized = true;
            for (var index = 0; index < inherited.Length; index++)
            {
                Marshal.WriteIntPtr(handles, index * IntPtr.Size, inherited[index].DangerousGetHandle());
            }

            if (
                !UpdateProcThreadAttribute(
                    attributeList,
                    0,
                    new IntPtr(ProcThreadAttributeHandleList),
                    handles,
                    new IntPtr(IntPtr.Size * inherited.Length),
                    IntPtr.Zero,
                    IntPtr.Zero
                )
            )
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }

            // The job at creation: the process is never outside it, so a runner that dies at any moment takes the app with it.
            Marshal.WriteIntPtr(jobHandle, job.DangerousGetHandle());
            if (
                !UpdateProcThreadAttribute(
                    attributeList,
                    0,
                    new IntPtr(ProcThreadAttributeJobList),
                    jobHandle,
                    new IntPtr(IntPtr.Size),
                    IntPtr.Zero,
                    IntPtr.Zero
                )
            )
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }

            var startup = new StartupInfoEx
            {
                StartupInfo = new StartupInfo
                {
                    Size = Marshal.SizeOf<StartupInfoEx>(),
                    Flags = StartfUseStdHandles,
                    StdInput = stdin.DangerousGetHandle(),
                    StdOutput = stdin.DangerousGetHandle(),
                    StdError = stderr.DangerousGetHandle(),
                },
                AttributeList = attributeList,
            };
            fixed (char* block = environment)
            // A writable buffer: CreateProcessW may modify its command line.
            fixed (char* line = (commandLine + "\0").ToCharArray())
            {
                if (
                    !CreateProcessW(
                        executable,
                        line,
                        IntPtr.Zero,
                        IntPtr.Zero,
                        true,
                        ExtendedStartupInfoPresent | CreateUnicodeEnvironment,
                        (IntPtr)block,
                        cwd,
                        ref startup,
                        out var info
                    )
                )
                {
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                }

                CloseHandle(info.Thread);
                return (new SafeProcessHandle(info.Process, true), info.ProcessId);
            }
        }
        finally
        {
            if (listInitialized)
            {
                DeleteProcThreadAttributeList(attributeList);
            }

            Marshal.FreeHGlobal(jobHandle);
            Marshal.FreeHGlobal(handles);
            Marshal.FreeHGlobal(attributeList);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SecurityAttributes
    {
        public int Length;
        public IntPtr SecurityDescriptor;

        public int InheritHandle;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct StartupInfo
    {
        public int Size;
        public IntPtr Reserved;
        public IntPtr Desktop;
        public IntPtr Title;
        public int X;
        public int Y;
        public int XSize;
        public int YSize;
        public int XCountChars;
        public int YCountChars;
        public int FillAttribute;
        public uint Flags;
        public short ShowWindow;
        public short Reserved2;
        public IntPtr Reserved2Data;
        public IntPtr StdInput;
        public IntPtr StdOutput;
        public IntPtr StdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct StartupInfoEx
    {
        public StartupInfo StartupInfo;
        public IntPtr AttributeList;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInformation
    {
        public IntPtr Process;
        public IntPtr Thread;
        public int ProcessId;
        public int ThreadId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BasicLimitInformation
    {
        public long PerProcessUserTimeLimit;
        public long PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize;
        public UIntPtr MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass;
        public uint SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IoCounters
    {
        public ulong ReadOperationCount;
        public ulong WriteOperationCount;
        public ulong OtherOperationCount;
        public ulong ReadTransferCount;
        public ulong WriteTransferCount;
        public ulong OtherTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ExtendedLimitInformation
    {
        public BasicLimitInformation BasicLimitInformation;
        public IoCounters IoInfo;
        public UIntPtr ProcessMemoryLimit;
        public UIntPtr JobMemoryLimit;
        public UIntPtr PeakProcessMemoryUsed;
        public UIntPtr PeakJobMemoryUsed;
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CreatePipe(
        out SafeFileHandle read,
        out SafeFileHandle write,
        ref SecurityAttributes attributes,
        uint size
    );

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetHandleInformation(SafeFileHandle handle, uint mask, uint flags);

    [LibraryImport(
        "kernel32.dll",
        EntryPoint = "CreateFileW",
        SetLastError = true,
        StringMarshalling = StringMarshalling.Utf16
    )]
    private static partial SafeFileHandle CreateFileW(
        string name,
        uint access,
        uint share,
        ref SecurityAttributes attributes,
        uint disposition,
        uint flags,
        IntPtr template
    );

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool InitializeProcThreadAttributeList(IntPtr list, int count, int flags, ref IntPtr size);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UpdateProcThreadAttribute(
        IntPtr list,
        uint flags,
        IntPtr attribute,
        IntPtr value,
        IntPtr size,
        IntPtr previous,
        IntPtr returnSize
    );

    [LibraryImport("kernel32.dll")]
    private static partial void DeleteProcThreadAttributeList(IntPtr list);

    // The command line is a mutable buffer: CreateProcessW may write to it.
    [LibraryImport(
        "kernel32.dll",
        EntryPoint = "CreateProcessW",
        SetLastError = true,
        StringMarshalling = StringMarshalling.Utf16
    )]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool CreateProcessW(
        string application,
        char* commandLine,
        IntPtr processAttributes,
        IntPtr threadAttributes,
        [MarshalAs(UnmanagedType.Bool)] bool inheritHandles,
        uint flags,
        IntPtr environment,
        string directory,
        ref StartupInfoEx startup,
        out ProcessInformation info
    );

    [LibraryImport(
        "kernel32.dll",
        EntryPoint = "CreateJobObjectW",
        SetLastError = true,
        StringMarshalling = StringMarshalling.Utf16
    )]
    private static partial SafeFileHandle CreateJobObjectW(IntPtr attributes, string? name);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetInformationJobObject(
        SafeFileHandle job,
        int informationClass,
        ref ExtendedLimitInformation information,
        int length
    );

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool TerminateJobObject(SafeFileHandle job, uint exitCode);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(IntPtr handle);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial uint WaitForSingleObject(SafeProcessHandle handle, uint milliseconds);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetExitCodeProcess(SafeProcessHandle process, out uint code);
}

/// <summary>.NET-only: the command line and the environment block <see cref="WindowsChild"/> hands to <c>CreateProcess</c>.</summary>
internal static class WindowsCommandLine
{
    /// <summary>One argument as the Windows C runtime (<c>CommandLineToArgvW</c>) reads it back.</summary>
    internal static string QuoteArgument(string argument)
    {
        if (argument.Length > 0 && argument.IndexOfAny([' ', '\t', '\n', '\v', '"']) < 0)
        {
            return argument;
        }

        var quoted = new StringBuilder("\"");
        var backslashes = 0;
        foreach (var character in argument)
        {
            if (character == '\\')
            {
                backslashes++;
                continue;
            }

            if (character == '"')
            {
                // Backslashes before a quote are doubled, and the quote itself escaped.
                quoted.Append('\\', (backslashes * 2) + 1).Append('"');
            }
            else
            {
                quoted.Append('\\', backslashes).Append(character);
            }

            backslashes = 0;
        }

        // Backslashes before the closing quote are doubled so they do not escape it.
        return quoted.Append('\\', backslashes * 2).Append('"').ToString();
    }

    internal static string Build(string executable, IEnumerable<string> args) =>
        string.Join(' ', new[] { QuoteArgument(executable) }.Concat(args.Select(QuoteArgument)));

    /// <summary>A UTF-16 environment block: <c>name=value</c> entries sorted by name, each ended by a NUL, and a last NUL.</summary>
    internal static string EnvironmentBlock(IReadOnlyDictionary<string, string> env)
    {
        var block = new StringBuilder();
        foreach (var (name, value) in env.OrderBy(entry => entry.Key, StringComparer.OrdinalIgnoreCase))
        {
            block.Append(name).Append('=').Append(value).Append('\0');
        }

        return block.Append('\0').ToString();
    }
}
