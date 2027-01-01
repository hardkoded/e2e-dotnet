// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Text.Json;
using E2E.Engine;
using AppWindows = E2E.Electron.Windows;

namespace E2E.Electron.Tests;

/// <summary>
/// The helpers at the top of upstream's <c>packages/electron/tests/integration/global-setup.ts</c>: <c>appWith</c>, <c>processesOf</c>, <c>gone</c>, the
/// <c>LOADED</c>, <c>SHOWN</c> and <c>SHOWN_MS</c> constants, and the <c>afterEach</c> that quits every app and removes every directory. A test class
/// holds one <see cref="LaunchApp"/> and disposes it, which is what xunit does with an <see cref="IDisposable"/> test class.
/// </summary>
internal sealed class LaunchApp : IAsyncDisposable
{
    /// <summary>Upstream's <c>LOADED</c>: a window that loads a page titled <c>Loaded</c>.</summary>
    public const string Loaded =
        "new BrowserWindow({ show: false }).loadURL('data:text/html,<title>Loaded</title><h1>Loaded</h1>')";

    /// <summary>
    /// Whether a window whose pixels a test reads is shown: Windows captures nothing of a hidden one, and Linux draws on a virtual display. Hidden on
    /// macOS, where a shown one would take the developer's screen. Upstream's <c>SHOWN</c>.
    /// </summary>
    public static readonly bool Shown = !OperatingSystem.IsMacOS();

    /// <summary>How long a test keeps a window on screen before the app hides it. Upstream's <c>SHOWN_MS</c>.</summary>
    public static readonly TimeSpan ShownTime = TimeSpan.FromMilliseconds(1000);

    private readonly List<string> _directories = [];
    private readonly List<AppProcess> _apps = [];

    /// <summary>
    /// An app whose main script runs <paramref name="body"/> once Electron is ready, with <c>electron</c>'s exports in scope. Upstream's
    /// <c>appWith</c>.
    /// </summary>
    public Launched AppWith(string body, IReadOnlyList<string>? launchArguments = null, ElectronOptions? options = null)
    {
        var directory = Path.Combine(Path.GetTempPath(), "e2e-electron-launch-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        _directories.Add(directory);
        File.WriteAllText(
            Path.Combine(directory, "main.js"),
            $"const {{ app, BrowserWindow, WebContentsView }} = require('electron');\n{body}\n"
        );
        File.WriteAllText(
            Path.Combine(directory, "package.json"),
            JsonSerializer.Serialize(new { name = "launch-test", main = "main.js" })
        );
        var windows = new AppWindows();
        List<Exception> dialogErrors = [];
        var dialogs = new DialogRouter(error =>
        {
            lock (dialogErrors)
            {
                dialogErrors.Add(error);
            }
        });
        var resolved = ElectronOptionsResolver.Resolve(options);
        var app = new AppProcess(resolved, windows, dialogs);
        _apps.Add(app);
        var logs = new List<string>();
        var entries = new List<AppLogEntry>();
        var attempt = new EngineAttemptContext
        {
            AttemptId = "attempt",
            ArtifactsDir = Path.Combine(directory, "artifacts"),
            ResolveSecret = (_, _) => throw new InvalidOperationException("no secrets in these tests"),
            AppLog = entry =>
            {
                lock (logs)
                {
                    logs.Add(entry.Text);
                    entries.Add(entry);
                }
            },
            Navigation = _ => { },
            Environment = _ => { },
        };
        var env = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var pair in ElectronBinary.LaunchEnvironment())
        {
            env[pair.Key] = pair.Value;
        }

        var setup = new LaunchSetup(
            ElectronBinary.Binary(),
            directory,
            new EngineAppInfo { AppPath = ".", LaunchArguments = launchArguments ?? [] },
            env,
            Directory.CreateDirectory(Path.Combine(directory, "data")).FullName,
            attempt
        );
        return new Launched(app, windows, dialogs, dialogErrors, logs, entries, directory, setup);
    }

    /// <summary>The processes started from an app's directory that are still alive. Upstream's <c>processesOf</c>.</summary>
    public static List<string> ProcessesOf(string directory)
    {
        if (OperatingSystem.IsWindows())
        {
            return [];
        }

        var info = new ProcessStartInfo("ps")
        {
            ArgumentList = { "-axo", "pid=,command=" },
            RedirectStandardOutput = true,
            UseShellExecute = false,
        };
        using var ps = Process.Start(info)!;
        var output = ps.StandardOutput.ReadToEnd();
        ps.WaitForExit();
        return [.. output.Split('\n').Where(line => line.Contains(directory, StringComparison.Ordinal))];
    }

    /// <summary>Whether every process started from <paramref name="directory"/> ended within five seconds. Upstream's <c>gone</c>.</summary>
    public static async Task<bool> GoneAsync(string directory)
    {
        for (var attempt = 0; attempt < 50; attempt++)
        {
            if (ProcessesOf(directory).Count == 0)
            {
                return true;
            }

            await Task.Delay(100).ConfigureAwait(false);
        }

        return false;
    }

    /// <summary>Removes a directory, retried while Chromium's helper processes still close their files in it. .NET-only: upstream's <c>rmSync</c> options.</summary>
    public static void RemoveDirectory(string directory)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                Directory.Delete(directory, true);
                return;
            }
            catch (DirectoryNotFoundException)
            {
                return;
            }
            catch (Exception cause) when (cause is IOException or UnauthorizedAccessException && attempt < 5)
            {
                Thread.Sleep(100);
            }
        }
    }

    /// <summary>Upstream's <c>afterEach</c>: quits every app and removes every directory.</summary>
    public async ValueTask DisposeAsync()
    {
        var apps = _apps.ToArray();
        _apps.Clear();
        var directories = _directories.ToArray();
        _directories.Clear();
        List<Exception>? failures = null;
        foreach (var app in apps)
        {
            try
            {
                await app.QuitAsync(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1)).ConfigureAwait(false);
            }
#pragma warning disable CA1031 // One app that fails to quit must not keep the rest, or the directories, from being cleaned up.
            catch (Exception cause)
#pragma warning restore CA1031
            {
                (failures ??= []).Add(cause);
            }
        }

        foreach (var directory in directories)
        {
            try
            {
                RemoveDirectory(directory);
            }
#pragma warning disable CA1031
            catch (Exception cause)
#pragma warning restore CA1031
            {
                (failures ??= []).Add(cause);
            }
        }

        if (failures is not null)
        {
            throw new AggregateException(failures);
        }
    }

    /// <summary>Upstream's <c>Launched</c>.</summary>
    internal sealed class Launched
    {
        private readonly LaunchSetup _setup;

        public Launched(
            AppProcess app,
            AppWindows windows,
            DialogRouter dialogs,
            List<Exception> dialogErrors,
            List<string> logs,
            List<AppLogEntry> entries,
            string directory,
            LaunchSetup setup
        )
        {
            App = app;
            Windows = windows;
            Dialogs = dialogs;
            DialogErrors = dialogErrors;
            Logs = logs;
            Entries = entries;
            Directory = directory;
            _setup = setup;
        }

        public AppProcess App { get; }

        public AppWindows Windows { get; }

        public DialogRouter Dialogs { get; }

        /// <summary>What the dialogs left failed, as the handle's <c>onError</c> takes it. Upstream's <c>dialogErrors</c>.</summary>
        public List<Exception> DialogErrors { get; }

        public List<string> Logs { get; }

        /// <summary>Every log entry whole, as the handle received it. Guarded by <see cref="Logs"/>. Upstream's <c>entries</c>.</summary>
        public List<AppLogEntry> Entries { get; }

        public string Directory { get; }

        /// <summary>What the launch reads, for a test that changes it.</summary>
        public LaunchSetup Setup => _setup;

        /// <summary>Launches; with <paramref name="spent"/>, after the operation spent that much of its time, as a restart's quit does. Upstream's <c>launch</c>.</summary>
        public async Task LaunchAsync(
            TimeSpan? timeout = null,
            CancellationToken signal = default,
            TimeSpan? spent = null
        )
        {
            var operation = new OperationContext(OperationOrigin.Test)
            {
                Signal = signal,
                Timeout = timeout ?? TimeSpan.FromSeconds(20),
                RunId = "run",
                AttemptId = "attempt",
            };
            if (spent is null)
            {
                await App.LaunchAsync(_setup, operation).ConfigureAwait(false);
                return;
            }

            var budget = new E2E.Electron.Budget(operation, "app.open");
            await Task.Delay(spent.Value, CancellationToken.None).ConfigureAwait(false);
            await App.LaunchAsync(_setup, operation, budget).ConfigureAwait(false);
        }
    }
}
