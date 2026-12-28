// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.IO.Pipes;
using System.Text;

namespace E2E.MobileExperimental.Core.IosXctest;

// Runs Xcode's command line tools inside a call's own time. Upstream's `ios_xctest/tool.rs`.

/// <summary>A program and what it is started with. .NET-only: Rust's <c>std::process::Command</c>.</summary>
internal sealed class Command(string program)
{
    public string Program { get; } = program;

    public List<string> Arguments { get; } = [];

    /// <summary>What it gets on top of this process's environment.</summary>
    public Dictionary<string, string> Environment { get; } = new(StringComparer.Ordinal);

    public Command Args(params IEnumerable<string> arguments)
    {
        Arguments.AddRange(arguments);
        return this;
    }

    public Command Env(string name, string value)
    {
        Environment[name] = value;
        return this;
    }
}

/// <summary>What a tool said. Upstream's <c>Output</c>.</summary>
internal sealed record Output(bool Ok, byte[] Stdout, string Stderr)
{
    public string Text() => Encoding.UTF8.GetString(Stdout).Trim();

    /// <summary>The last lines of what the tool said about its failure.</summary>
    public string Complaint()
    {
        var said = Stderr.Trim().Length == 0 ? Text() : Stderr.Trim();
        return Tool.Tail(said, 6);
    }
}

internal static class Tool
{
    private static readonly TimeSpan s_poll = TimeSpan.FromMilliseconds(5);

    /// <summary>How long what a tool started may keep its output open after the tool itself ended.</summary>
    private static readonly TimeSpan s_drains = TimeSpan.FromSeconds(1);

    public static string Tail(string text, int lines)
    {
        var all = text.ReplaceLineEndings("\n").Split('\n').Where(line => line.Trim().Length != 0).ToList();
        return string.Join('\n', all.Skip(Math.Max(all.Count - lines, 0)));
    }

    /// <summary>Runs a tool to its end, and ends it with everything it started when the call stops first.</summary>
    public static Output Run(Command command, Call call)
    {
        call.Check();
        var name = Path.GetFileName(command.Program);
        // Not disposed while its thread reads them: a process that left the group can hold a pipe for good.
        var stdout = new Drain();
        var stderr = new Drain();
        ChildProcess child;
        try
        {
            child = ChildProcess.Spawn(command, stdout.Writer, stderr.Writer);
        }
        catch (IOException error)
        {
            stdout.Abandon();
            stderr.Abandon();
            throw new DriverFailureException(
                DriverFailure.Engine($"{call.Label}: {name} could not run: {error.Message}")
            );
        }

        stdout.Start();
        stderr.Start();
        while (!child.TryWait())
        {
            try
            {
                call.Wait(s_poll);
            }
            catch (DriverFailureException)
            {
                child.End();
                throw;
            }
        }

        // What the tool started can hold its output open for good.
        bool Held() => !(stdout.IsFinished && stderr.IsFinished);
        var over = Call.Now + s_drains;
        while (Held() && Call.Now < over)
        {
            try
            {
                call.Wait(s_poll);
            }
            catch (DriverFailureException)
            {
                child.EndGroup();
                throw;
            }
        }

        if (Held())
        {
            child.EndGroup();
        }

        return new Output(child.Succeeded, stdout.Take(), Encoding.UTF8.GetString(stderr.Take()));
    }

    /// <summary><see cref="Run"/> for a command that changes the device: once it started, it may have done so.</summary>
    public static Output Act(Command command, Call call)
    {
        call.Check();
        try
        {
            return Run(command, call);
        }
        catch (DriverFailureException failure)
        {
            throw new DriverFailureException(failure.Failure.AsDelivered());
        }
    }

    /// <summary>Installs an app after <paramref name="remove"/> took the old one away. Once that one is gone, a failure has changed the device.</summary>
    public static void Reinstall(Func<bool> remove, Action install)
    {
        var removed = remove();
        try
        {
            install();
        }
        catch (DriverFailureException failure) when (removed)
        {
            throw new DriverFailureException(failure.Failure.AsDelivered());
        }
    }

    /// <summary>The developer directory of the Xcode in use, as <c>xcode-select -p</c> answers it.</summary>
    public static string DeveloperDir()
    {
        var chosen = System.Environment.GetEnvironmentVariable("DEVELOPER_DIR");
        if (string.IsNullOrEmpty(chosen))
        {
            chosen = new FileInfo("/var/db/xcode_select_link").LinkTarget;
        }

        chosen ??= "/Applications/Xcode.app/Contents/Developer";
        // `DEVELOPER_DIR` may name the app itself, as `xcrun` allows.
        var inside = Path.Combine(chosen, "Contents", "Developer");
        return Directory.Exists(inside) ? inside : chosen;
    }

    /// <summary>One of Xcode's own tools, started without the lookup <c>xcrun</c> does each time.</summary>
    public static Command XcodeTool(string name)
    {
        var path = Path.Combine(DeveloperDir(), "usr", "bin", name);
        if (File.Exists(path))
        {
            return new Command(path);
        }

        throw new DriverFailureException(
            DriverFailure
                .InvalidConfig($"{name} is not in the selected Xcode: {DeveloperDir()}")
                .WithHint("install Xcode, then select it: sudo xcode-select -s /Applications/Xcode.app")
        );
    }

    /// <summary>The version and build of the Xcode in use.</summary>
    public static (string Version, string Build) XcodeVersion()
    {
        var developer = DeveloperDir().TrimEnd('/');
        var path = Path.Combine(Path.GetDirectoryName(developer) ?? developer, "version.plist");
        if (
            PropertyList.ReadFile(path) is Dictionary<string, object> plist
            && plist.GetValueOrDefault("CFBundleShortVersionString") is string version
            && plist.GetValueOrDefault("ProductBuildVersion") is string build
        )
        {
            return (version, build);
        }

        throw new DriverFailureException(
            DriverFailure
                .InvalidConfig(
                    string.Create(CultureInfo.InvariantCulture, $"no Xcode is selected: {path} cannot be read")
                )
                .WithHint("install Xcode, then select it: sudo xcode-select -s /Applications/Xcode.app")
        );
    }

    /// <summary>What a pipe has said so far. Its thread is never joined: a process that left the group can hold the pipe for good.</summary>
    private sealed class Drain
    {
        private readonly Lock _turn = new();
        private MemoryStream _read = new();
        private readonly AnonymousPipeServerStream _pipe = new(PipeDirection.In, HandleInheritability.None);
        private readonly Thread _thread;

        public Drain()
        {
            _thread = new Thread(Copy) { IsBackground = true, Name = "e2e-tool-output" };
        }

        /// <summary>The end the child writes to.</summary>
        public AnonymousPipeServerStream Writer => _pipe;

        public bool IsFinished => !_thread.IsAlive;

        public void Start()
        {
            _pipe.DisposeLocalCopyOfClientHandle();
            _thread.Start();
        }

        public void Abandon()
        {
            _pipe.DisposeLocalCopyOfClientHandle();
            _pipe.Dispose();
        }

        public byte[] Take()
        {
            // Moved out, as `mem::take` does: a process that holds the pipe for good keeps this drain alive.
            lock (_turn)
            {
                var taken = _read.ToArray();
                _read = new MemoryStream();
                return taken;
            }
        }

        [SlopwatchSuppress("SW003", "As upstream: a pipe that breaks keeps what was read")]
        private void Copy()
        {
            var chunk = new byte[8192];
            try
            {
                using (_pipe)
                {
                    int length;
                    while ((length = _pipe.Read(chunk, 0, chunk.Length)) > 0)
                    {
                        lock (_turn)
                        {
                            _read.Write(chunk, 0, length);
                        }
                    }
                }
            }
            catch (IOException)
            {
                // What was read stays.
            }
        }
    }
}
