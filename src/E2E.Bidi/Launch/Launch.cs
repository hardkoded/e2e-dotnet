// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using E2E.Bidi.Install;
using E2E.Engine;
using E2E.Internal;
using WebDriverBiDi;
using WebDriverBiDi.Protocol;
using WebDriverBiDi.Session;
using BrowserName = E2E.Bidi.Install.BrowserName;

namespace E2E.Bidi.Launch;

/// <summary>One launched browser with its open BiDi session. Upstream's <c>LaunchedBrowser</c>.</summary>
internal sealed class LaunchedBrowser
{
    private readonly Process _child;
    private readonly Func<string> _output;
    private readonly Func<string?> _lost;
    private readonly BiDiDriver _connection;
    private readonly Lazy<Task> _closing;

    internal LaunchedBrowser(
        BrowserName name,
        string version,
        BiDiDriver connection,
        CdpEvents cdp,
        Process child,
        Func<string> output,
        Func<string?> lost,
        Func<Task> close
    )
    {
        Name = name;
        Version = version;
        _connection = connection;
        Cdp = cdp;
        _child = child;
        _output = output;
        _lost = lost;
        _closing = new Lazy<Task>(close);
    }

    public BrowserName Name { get; }

    /// <summary>The browser's version, as the session reports it.</summary>
    public string Version { get; }

    /// <summary>The BiDi session's client. Upstream's <c>connection</c>, which is its own <c>BidiConnection</c>; here the library's.</summary>
    public BiDiDriver Connection => _connection;

    /// <summary>The DevTools events the mapper forwards on Chromium. .NET-only: the library's driver registers each event before it starts.</summary>
    public CdpEvents Cdp { get; }

    /// <summary>Why the browser or its connection went away, once it has: an exit code or signal, or the connection's close reason.</summary>
    public string? LostReason
    {
        get
        {
            if (_lost() is not { } lost)
            {
                return null;
            }

            var label = Name == BrowserName.Chromium ? "chromium" : "firefox";
            var exited = _child.HasExited;
            // The connection usually goes first; the browser's own exit, once it came, says whether it crashed.
            var reason =
                exited && !lost.StartsWith($"{label} exited", StringComparison.Ordinal)
                    ? $"{lost}; {label} exited (code {_child.ExitCode.ToString(CultureInfo.InvariantCulture)})"
                    : lost;
            // The browser's last lines of output, which name a crash or a closed pipe when there was one.
            var tail = string.Join('\n', _output().Trim().Split('\n').TakeLast(6));
            return tail.Length == 0 ? reason : $"{reason}\n{label} output:\n{tail}";
        }
    }

    /// <summary>Whether the browser process is still running.</summary>
    public bool Running => !_child.HasExited && _connection.IsStarted;

    /// <summary>Ends the session, kills the browser, and removes its profile. Upstream's <c>close</c>.</summary>
    public Task CloseAsync() => _closing.Value;
}

/// <summary>What <see cref="BrowserLauncher.LaunchBrowserAsync"/> starts. Upstream's <c>LaunchOptions</c>; its <c>signal</c> is the call's <see cref="CancellationToken"/>.</summary>
internal sealed record LaunchOptions(
    BrowserName Browser,
    string Executable,
    bool Headed,
    IReadOnlyList<string> Args,
    IReadOnlyDictionary<string, string?> Env,
    TimeSpan Timeout
);

/// <summary>
/// Launches a local browser on a fresh profile and opens a WebDriver BiDi session on it. Firefox speaks BiDi natively over a WebSocket;
/// Chromium speaks CDP, so the <c>chromium-bidi</c> mapper translates, in a child process of its own. Port of upstream's
/// <c>packages/bidi/src/launch/launch.ts</c>. .NET-only holder name: C# has no free functions.
/// </summary>
internal static partial class BrowserLauncher
{
    /// <summary>The line each browser prints once its endpoint listens. Upstream's <c>ENDPOINT</c>.</summary>
    [GeneratedRegex(@"^DevTools listening on (ws://\S+)", RegexOptions.None, 1000)]
    private static partial Regex ChromiumEndpoint();

    [GeneratedRegex(@"^WebDriver BiDi listening on (ws://\S+)", RegexOptions.None, 1000)]
    private static partial Regex FirefoxEndpoint();

    /// <summary>Process groups still alive, killed when the worker exits through its exit hook. Upstream's <c>live</c>.</summary>
    private static readonly HashSet<Process> s_live = [];
    private static readonly object s_gate = new();
    private static bool s_exitHookInstalled;

    /// <summary>Launches the browser and opens a BiDi session on it. Upstream's <c>launchBrowser</c>.</summary>
    public static async Task<LaunchedBrowser> LaunchBrowserAsync(
        LaunchOptions options,
        CancellationToken cancellationToken
    )
    {
        var label = Label(options.Browser);
        var profile = Directory.CreateTempSubdirectory($"e2e-bidi-{label}-").FullName;
        var watchdogs = new List<IWatchdog>();
        var children = new List<Process>();
        BiDiDriver? connection = null;
        var removed = false;
        void RemoveProfile()
        {
            if (removed)
            {
                return;
            }

            removed = true;
            var deleted = false;
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    if (Directory.Exists(profile))
                    {
                        Directory.Delete(profile, true);
                    }

                    deleted = true;
                    break;
                }
                catch (Exception e) when (attempt < 5 && e is IOException or UnauthorizedAccessException)
                {
                    Thread.Sleep(100);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    break;
                }
            }

            // Nothing is left behind now: the watchdog would end the browser only if the worker died first. A profile that could not be removed is left to it.
            foreach (var watchdog in watchdogs)
            {
                if (deleted)
                {
                    watchdog.Release();
                }
                else
                {
                    watchdog.Exited();
                }
            }
        }

        async Task KillAsync()
        {
            if (connection is { } open)
            {
                try
                {
                    await open.StopAsync(CancellationToken.None).ConfigureAwait(false);
                }
                catch (Exception e) when (e is not OutOfMemoryException)
                {
                    // Closed already.
                    Debug.WriteLine(e.Message);
                }
            }

            foreach (var child in children)
            {
                KillTree(child);
            }
        }

        try
        {
            var started = Stopwatch.StartNew();
            TimeSpan Left() =>
                TimeSpan.FromMilliseconds(Math.Max(1, (options.Timeout - started.Elapsed).TotalMilliseconds));
            var launched = await SpawnBrowserAsync(options, profile, watchdogs, children, cancellationToken)
                .ConfigureAwait(false);
            var (child, endpoint) = (launched.Child, launched.Endpoint);
            Connection transport;
            MapperHandle? mapper = null;
            if (options.Browser == BrowserName.Chromium)
            {
                mapper = await ChromiumMapperAsync(endpoint, Left(), cancellationToken, children).ConfigureAwait(false);
                transport = mapper.Connection;
            }
            else
            {
                transport = new WebSocketConnection { StartupTimeout = Left() };
            }

            var driver = new BiDiDriver(Left(), new Transport(transport));
            var cdp = CdpEvents.Attach(driver);
            connection = driver;
            var url = options.Browser == BrowserName.Chromium ? "mapper:stdio" : $"{endpoint.TrimEnd('/')}/session";
            // Its own signal, so a handshake the launch stopped waiting for is cut, not left to open a socket no one closes.
            using var handshake = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            try
            {
                await Timing
                    .RaceAbortAsync(
                        () =>
                            Within(
                                StartAsync(driver, url, label, options.Browser == BrowserName.Firefox, handshake.Token),
                                Left(),
                                () =>
                                    LaunchFailed(
                                        options.Browser == BrowserName.Chromium
                                            ? $"{label} did not open a BiDi session within {Ms(options.Timeout)}ms"
                                            : $"{label} did not accept a BiDi connection within {Ms(options.Timeout)}ms"
                                    )
                            ),
                        cancellationToken,
                        "browser launch"
                    )
                    .ConfigureAwait(false);
            }
            catch
            {
                await handshake.CancelAsync().ConfigureAwait(false);
                throw;
            }

            var parameters = new NewCommandParameters
            {
                Capabilities = new CapabilitiesRequest
                {
                    AlwaysMatch = new CapabilityRequest
                    {
                        AcceptInsecureCerts = false,
                        UnhandledPromptBehavior = new UserPromptHandler
                        {
                            Default = UserPromptHandlerType.Ignore,
                            File = UserPromptHandlerType.Dismiss,
                        },
                    },
                },
            };
            var session = await Timing
                .RaceAbortAsync(
                    () =>
                        Time.WithTimeout(
                            driver.Session.NewSessionAsync(parameters, null, cancellationToken),
                            Left(),
                            () => LaunchFailed($"{label} did not open a BiDi session within {Ms(options.Timeout)}ms")
                        ),
                    cancellationToken,
                    "browser launch"
                )
                .ConfigureAwait(false);
            var version =
                options.Browser == BrowserName.Chromium
                    ? await ChromiumVersionAsync(endpoint, session.Capabilities.BrowserVersion, cancellationToken)
                        .ConfigureAwait(false)
                    : session.Capabilities.BrowserVersion;
            string? lost = null;
            child.Exited += (_, _) =>
            {
                try
                {
                    _ = Interlocked.CompareExchange(
                        ref lost,
                        $"{label} exited (code {child.ExitCode.ToString(CultureInfo.InvariantCulture)})",
                        null
                    );
                }
                catch (InvalidOperationException e)
                {
                    // Disposed already.
                    Debug.WriteLine(e.Message);
                }
            };
            driver.OnConnectionLost.AddObserver(args =>
            {
                var reason = args.Exception.Message;
                _ = Interlocked.CompareExchange(
                    ref lost,
                    string.IsNullOrEmpty(reason) ? "the BiDi connection closed" : reason,
                    null
                );
            });
            return new LaunchedBrowser(
                options.Browser,
                version,
                driver,
                cdp,
                child,
                launched.Output,
                () => Volatile.Read(ref lost),
                async () =>
                {
                    // A browser asked to close flushes its profile; one that does not answer in time is killed.
                    try
                    {
                        await Within(
                                driver.Browser.CloseAsync(
                                    new WebDriverBiDi.Browser.CloseCommandParameters(),
                                    null,
                                    CancellationToken.None
                                ),
                                TimeSpan.FromSeconds(3),
                                () => new TimeoutException("browser.close timed out")
                            )
                            .ConfigureAwait(false);
                    }
                    catch (Exception e) when (e is not OutOfMemoryException)
                    {
                        // Killed below.
                        Debug.WriteLine(e.Message);
                    }

                    try
                    {
                        await Within(child.WaitForExitAsync(), TimeSpan.FromSeconds(2), () =>
                                new TimeoutException("the browser did not exit")
                            )
                            .ConfigureAwait(false);
                    }
                    catch (Exception e) when (e is not OutOfMemoryException)
                    {
                        // Killed below.
                        Debug.WriteLine(e.Message);
                    }

                    await KillAsync().ConfigureAwait(false);
                    RemoveProfile();
                }
            );
        }
        catch (Exception cause)
        {
            await KillAsync().ConfigureAwait(false);
            RemoveProfile();
            if (cause is WebDriverBiDiErrorResponseException refused)
            {
                throw LaunchFailed($"{label} refused the BiDi session: {refused.Message}", refused);
            }

            throw;
        }
    }

    /// <summary>Connects the driver; a connection that cannot open is a failed launch, as upstream's <c>openSocket</c> rejection is.</summary>
    private static async Task StartAsync(
        BiDiDriver driver,
        string url,
        string label,
        bool probe,
        CancellationToken cancellationToken
    )
    {
        try
        {
            if (probe)
            {
                // The library retries a refused connection until its startup budget runs out; a browser that printed its endpoint and refuses it fails the launch at once.
                var uri = new Uri(url);
                using var tcp = new System.Net.Sockets.TcpClient();
                await tcp.ConnectAsync(uri.Host, uri.Port, cancellationToken).ConfigureAwait(false);
            }

            await driver.StartAsync(url, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e)
            when (e is not OperationCanceledException and not E2EException and not WebDriverBiDiTimeoutException)
        {
            throw LaunchFailed($"{label}'s BiDi WebSocket failed to open: {e.Message}", e);
        }
    }

    /// <summary>Upstream's <c>withTimeout</c> for a wait with no result.</summary>
    private static async Task<bool> Within(Task work, TimeSpan timeout, Func<Exception> onTimeout)
    {
        await Time.WithTimeout(
                Task.Run(async () =>
                {
                    await work.ConfigureAwait(false);
                    return true;
                }),
                timeout,
                onTimeout
            )
            .ConfigureAwait(false);
        return true;
    }

    private static string Label(BrowserName browser) => browser == BrowserName.Chromium ? "chromium" : "firefox";

    private static string Ms(TimeSpan span) => ((long)span.TotalMilliseconds).ToString(CultureInfo.InvariantCulture);

    private static InfrastructureException LaunchFailed(string message, Exception? cause = null) =>
        cause is null ? new("BROWSER_LAUNCH_FAILED", message) : new("BROWSER_LAUNCH_FAILED", message, cause);

    private sealed record Spawned(Process Child, string Endpoint, Func<string> Output);

    private sealed record MapperHandle(Process Child, Connection Connection);

    private static void InstallExitHook()
    {
        lock (s_gate)
        {
            if (s_exitHookInstalled)
            {
                return;
            }

            s_exitHookInstalled = true;
            AppDomain.CurrentDomain.ProcessExit += (_, _) =>
            {
                Process[] live;
                lock (s_gate)
                {
                    live = [.. s_live];
                }

                foreach (var child in live)
                {
                    KillTree(child);
                }
            };
        }
    }

    private static void Track(Process child)
    {
        InstallExitHook();
        lock (s_gate)
        {
            _ = s_live.Add(child);
        }

        child.Exited += (_, _) =>
        {
            lock (s_gate)
            {
                _ = s_live.Remove(child);
            }
        };
    }

    /// <summary>Kills a process and, on POSIX, the process group it leads. Upstream's <c>killTree</c>.</summary>
    private static void KillTree(Process child)
    {
        try
        {
            if (child.HasExited)
            {
                return;
            }

            if (OperatingSystem.IsWindows())
            {
                child.Kill(true);
            }
            else
            {
                _ = Kill(-child.Id, 9);
                if (!child.HasExited)
                {
                    child.Kill(true);
                }
            }
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // Gone already.
            Debug.WriteLine(e.Message);
        }
    }

    [System.Runtime.InteropServices.DllImport("libc", EntryPoint = "kill", SetLastError = true)]
    private static extern int Kill(int pid, int signal);

    /// <summary>Spawns the browser, with its watchdog added to <paramref name="watchdogs"/>, and resolves with the endpoint URL it prints. Upstream's <c>spawnBrowser</c>.</summary>
    private static async Task<Spawned> SpawnBrowserAsync(
        LaunchOptions options,
        string profile,
        List<IWatchdog> watchdogs,
        List<Process> children,
        CancellationToken cancellationToken
    )
    {
        var label = Label(options.Browser);
        var args =
            options.Browser == BrowserName.Chromium
                ? Flags.ChromiumArgs(profile, options.Headed, options.Args)
                : Flags.FirefoxArgs(profile, options.Headed, options.Args);
        var info = new ProcessStartInfo(options.Executable)
        {
            RedirectStandardInput = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var argument in args)
        {
            info.ArgumentList.Add(argument);
        }

        info.Environment.Clear();
        foreach (var (key, value) in options.Env)
        {
            if (value is not null)
            {
                info.Environment[key] = value;
            }
        }

        if (options.Browser == BrowserName.Firefox)
        {
            // A crash leaves no reporter dialog waiting on a headless run.
            info.Environment["MOZ_CRASHREPORTER_DISABLE"] = "1";
        }

        Process child;
        try
        {
            child = Launcher.Start(info, ownGroup: true);
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            throw LaunchFailed($"{label} could not start ({options.Executable}): {e.Message}", e);
        }

        children.Add(child);
        Track(child);
        var watchdog = Watchdog.Start(child.Id, profile);
        if (watchdog is not null)
        {
            watchdogs.Add(watchdog);
        }

        var output = new StringBuilder();
        var pattern = options.Browser == BrowserName.Chromium ? ChromiumEndpoint() : FirefoxEndpoint();
        var endpoint = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        string Output()
        {
            lock (output)
            {
                return output.ToString();
            }
        }

        string Quoted()
        {
            var text = Output().Trim();
            return text.Length == 0 ? "" : $":\n{text}";
        }

        void Read(string? line)
        {
            if (line is null)
            {
                return;
            }

            lock (output)
            {
                _ = output.Append(line).Append('\n');
                if (output.Length > 8000)
                {
                    _ = output.Remove(0, output.Length - 8000);
                }
            }

            if (pattern.Match(line.Trim()) is { Success: true } match)
            {
                _ = endpoint.TrySetResult(match.Groups[1].Value);
            }
        }

        child.OutputDataReceived += (_, e) => Read(e.Data);
        child.ErrorDataReceived += (_, e) => Read(e.Data);
        child.Exited += (_, _) =>
        {
            // The browser leads its process group, and its helpers can outlive it when it crashes: the group goes with it, while its id still names this browser's group.
            if (!OperatingSystem.IsWindows())
            {
                _ = Kill(-child.Id, 9);
            }

            // Only once the group is gone: a worker killed before this line leaves the group to the watchdog.
            watchdog?.Exited();
            // Let the last lines of output arrive before the failure quotes them.
            _ = Task.Run(async () =>
            {
                await Task.Delay(200).ConfigureAwait(false);
                _ = endpoint.TrySetException(
                    LaunchFailed(
                        $"{label} exited before it listened (code {child.ExitCode.ToString(CultureInfo.InvariantCulture)}){Quoted()}"
                    )
                );
            });
        };
        child.EnableRaisingEvents = true;
        child.BeginOutputReadLine();
        child.BeginErrorReadLine();
        try
        {
            var url = await Timing
                .RaceAbortAsync(
                    () =>
                        Time.WithTimeout(endpoint.Task, options.Timeout, () =>
                            LaunchFailed($"{label} did not open its endpoint within {Ms(options.Timeout)}ms{Quoted()}")
                        ),
                    cancellationToken,
                    "browser launch"
                )
                .ConfigureAwait(false);
            return new Spawned(child, url, Output);
        }
        catch
        {
            KillTree(child);
            // The failure the exit hook sets after the kill is never awaited: observe it.
            _ = endpoint.Task.ContinueWith(static task => _ = task.Exception, TaskContinuationOptions.OnlyOnFaulted);
            throw;
        }
    }

    /// <summary>Starts the chromium-bidi mapper on Chromium's CDP endpoint and returns BiDi over its stdio. Upstream's <c>chromiumMapper</c>.</summary>
    private static async Task<MapperHandle> ChromiumMapperAsync(
        string cdpUrl,
        TimeSpan timeout,
        CancellationToken cancellationToken,
        List<Process> children
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var entry = MapperProcess.EntryPath();
        var info = new ProcessStartInfo(MapperProcess.FindNode()!)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = new UTF8Encoding(false),
        };
        info.ArgumentList.Add(entry);
        info.ArgumentList.Add(cdpUrl);
        Process child;
        try
        {
            child = Process.Start(info) ?? throw new InvalidOperationException("no process");
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            throw LaunchFailed($"the chromium-bidi mapper could not start: {e.Message}", e);
        }

        children.Add(child);
        Track(child);
        var errors = new StringBuilder();
        string Errors()
        {
            lock (errors)
            {
                var text = errors.ToString().Trim();
                return text.Length == 0 ? "" : $": {text}";
            }
        }

        child.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is null)
            {
                return;
            }

            lock (errors)
            {
                _ = errors.Append(e.Data).Append('\n');
                if (errors.Length > 4000)
                {
                    _ = errors.Remove(0, errors.Length - 4000);
                }
            }
        };
        child.BeginErrorReadLine();
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        child.Exited += (_, _) =>
            _ = Task.Run(async () =>
            {
                await Task.Delay(100).ConfigureAwait(false);
                _ = ready.TrySetException(
                    LaunchFailed(
                        $"the chromium-bidi mapper exited (code {child.ExitCode.ToString(CultureInfo.InvariantCulture)}){Errors()}"
                    )
                );
            });
        child.EnableRaisingEvents = true;
        var reader = child.StandardOutput;
        _ = Task.Run(async () =>
        {
            try
            {
                while (await reader.ReadLineAsync().ConfigureAwait(false) is { } line)
                {
                    if (line == MapperProcess.MapperReady)
                    {
                        _ = ready.TrySetResult();
                        return;
                    }
                }
            }
            catch (Exception e) when (e is IOException or ObjectDisposedException)
            {
                // The exit handler reports it.
                Debug.WriteLine(e.Message);
            }
        });
        try
        {
            await Timing
                .RaceAbortAsync(
                    () =>
                        Within(ready.Task, timeout, () =>
                            LaunchFailed($"the chromium-bidi mapper did not start within {Ms(timeout)}ms{Errors()}")
                        ),
                    cancellationToken,
                    "browser launch"
                )
                .ConfigureAwait(false);
        }
        catch
        {
            KillTree(child);
            _ = ready.Task.ContinueWith(static task => _ = task.Exception, TaskContinuationOptions.OnlyOnFaulted);
            throw;
        }

        return new MapperHandle(child, new MapperConnection(child, reader));
    }

    /// <summary>
    /// Chromium's version as its DevTools endpoint reports it (<c>Chrome/158.0.8127.107</c>): the mapper names a build revision in the
    /// session's <c>browserVersion</c> instead. Falls back to that when the endpoint does not answer. Upstream's <c>chromiumVersion</c>.
    /// </summary>
    private static async Task<string> ChromiumVersionAsync(
        string endpoint,
        string reported,
        CancellationToken cancellationToken
    )
    {
        try
        {
            var host = new Uri(endpoint).Authority;
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
            using var response = await http.GetAsync($"http://{host}/json/version", cancellationToken)
                .ConfigureAwait(false);
            using var body = JsonDocument.Parse(
                await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false)
            );
            var browser =
                body.RootElement.ValueKind == JsonValueKind.Object
                && body.RootElement.TryGetProperty("Browser", out var value)
                && value.ValueKind == JsonValueKind.String
                    ? value.GetString()
                    : null;
            var match = browser is null
                ? null
                : Regex.Match(browser, @"/(\d[\w.]*)\z", RegexOptions.None, TimeSpan.FromSeconds(1));
            return match is { Success: true } ? match.Groups[1].Value : reported;
        }
        catch (Exception e)
            when (e
                    is HttpRequestException
                        or JsonException
                        or UriFormatException
                        or TaskCanceledException
                        or RegexMatchTimeoutException
            )
        {
            cancellationToken.ThrowIfCancellationRequested();
            return reported;
        }
    }
}
