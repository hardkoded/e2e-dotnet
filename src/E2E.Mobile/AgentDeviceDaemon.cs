// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace E2E.Mobile;

/// <summary>
/// The agent-device daemon the engine talks to, and the checks that fail early with a clear error: Node 22.12 or
/// newer on the path, the pinned agent-device, a daemon that speaks the RPC protocol this client was written for.
/// agent-device is a Node program, so a local daemon needs Node at run time. The daemon is started the way
/// agent-device's own CLI starts it, by running one cheap command, and it keeps running after that command exits.
/// </summary>
public static partial class AgentDeviceDaemon
{
    /// <summary>The environment variable that names a local <c>agent-device.mjs</c> to run in place of <c>npx agent-device</c>.</summary>
    public const string BinaryVariable = "E2E_AGENT_DEVICE_BIN";

    private static readonly ConcurrentDictionary<string, Lazy<Task<DaemonEndpoint>>> Local = new(
        StringComparer.Ordinal
    );

    /// <summary>The most stderr text an error message keeps.</summary>
    private const int MaxExcerpt = 2000;

    /// <summary>The shortest environment value an error message blanks: shorter ones (flags, "1") match too much text.</summary>
    private const int SecretFloor = 8;

    private static readonly HttpClient Http = new() { Timeout = Timeout.InfiniteTimeSpan };

    /// <summary>The transport every client shares.</summary>
    internal static HttpClient SharedHttp => Http;

    /// <summary>
    /// Where agent-device keeps its daemon when neither <c>AGENT_DEVICE_STATE_DIR</c> nor a connection's
    /// <c>stateDir</c> names another: <c>~/.agent-device</c>, the same directory agent-device's own CLI uses, so the
    /// port and a session a user opened with <c>npx agent-device open ... --session qa</c> share one daemon.
    /// </summary>
    public static string DefaultStateDirectory { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".agent-device");

    /// <summary>A trimmed value, or null when it is unset or blank.</summary>
    internal static string? NonBlank(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

    /// <summary>
    /// The state directory a call uses: the explicit one, else <c>AGENT_DEVICE_STATE_DIR</c>, else
    /// <see cref="DefaultStateDirectory"/>, with a leading <c>~</c> expanded against <c>HOME</c> as agent-device does.
    /// </summary>
    internal static string ResolveStateDirectory(
        string? explicitDirectory,
        Func<string, string?>? readEnvironment = null
    )
    {
        readEnvironment ??= static name => Environment.GetEnvironmentVariable(name);
        var directory = NonBlank(explicitDirectory) ?? NonBlank(readEnvironment("AGENT_DEVICE_STATE_DIR"));
        if (directory is null)
        {
            return DefaultStateDirectory;
        }

        if (directory == "~" || directory.StartsWith("~/", StringComparison.Ordinal))
        {
            var home = NonBlank(readEnvironment("HOME"))
                ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            directory = Path.Combine(home, directory[1..].TrimStart('/'));
        }

        return Path.GetFullPath(directory);
    }

    /// <summary>
    /// The local daemon for a state directory: found if one runs there, else started. One start per directory per
    /// process. A provider's own daemon is started with the <paramref name="environment"/> it needs and nothing else
    /// from this process (its credentials and its device's address); a daemon already running keeps the one it started with.
    /// </summary>
    public static async Task<DaemonEndpoint> LocalAsync(
        string? stateDirectory,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string?>? environment = null
    )
    {
        var directory = ResolveStateDirectory(stateDirectory);
        var starting = Local.GetOrAdd(directory, key => new Lazy<Task<DaemonEndpoint>>(() =>
            StartAsync(key, environment)
        ));
        try
        {
            return await starting.Value.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception) when (starting.Value.IsFaulted)
        {
            // A failed start is not kept: the user may fix Node or stop the stale daemon and run again in this process.
            Local.TryRemove(new KeyValuePair<string, Lazy<Task<DaemonEndpoint>>>(directory, starting));
            throw;
        }
    }

    /// <summary>
    /// The local daemon of a state directory when one runs there, and never a new one (upstream's <c>daemonLifecycle: 'attach'</c>). Throws
    /// an <see cref="AgentDeviceError"/> with the <c>daemon-not-running</c> reason when none answers.
    /// </summary>
    public static async Task<DaemonEndpoint> AttachAsync(string stateDirectory)
    {
        stateDirectory = ResolveStateDirectory(stateDirectory);
        if (ReadEndpoint(stateDirectory) is { } running && await IsHealthyAsync(running).ConfigureAwait(false))
        {
            CheckVersion(stateDirectory);
            return running;
        }

        throw new AgentDeviceError(
            "COMMAND_FAILED",
            "No daemon is running.",
            new Dictionary<string, object?>(StringComparer.Ordinal) { ["reason"] = "daemon-not-running" }
        );
    }

    /// <summary>
    /// Asks a daemon who it is and checks it is the version and protocol this client speaks. Throws a
    /// <see cref="ConfigurationException"/> naming the mismatch. An HTTP daemon answers <c>GET /health</c>; a socket
    /// daemon has no health route, so this sends the liveness <c>session_list</c> request its own client uses.
    /// </summary>
    public static async Task CheckHealthAsync(
        DaemonEndpoint endpoint,
        HttpClient http,
        CancellationToken cancellationToken
    )
    {
        if (endpoint.SocketPort is { } socketPort)
        {
            await CheckSocketHealthAsync(endpoint, socketPort, cancellationToken).ConfigureAwait(false);
            return;
        }

        JsonNode? health;
        try
        {
            using var reply = await http.GetAsync(
                    new Uri(endpoint.BaseUrl.AbsoluteUri.TrimEnd('/') + "/health"),
                    cancellationToken
                )
                .ConfigureAwait(false);
            health = JsonNode.Parse(await reply.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
        }
        catch (Exception cause) when (cause is HttpRequestException or JsonException)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"The agent-device daemon at {endpoint.BaseUrl} did not answer GET /health: {cause.Message}",
                cause
            );
        }

        var protocol =
            health?["rpcProtocolVersion"] is JsonValue value && value.TryGetValue<int>(out var number)
                ? number
                : (int?)null;
        var ok = health?["ok"] is JsonValue flag && flag.TryGetValue<bool>(out var healthy) && healthy;
        if (!ok || protocol != AgentDeviceVersion.RpcProtocol)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"The agent-device daemon at {endpoint.BaseUrl} speaks RPC protocol {protocol?.ToString(CultureInfo.InvariantCulture) ?? "none"}, but this client speaks {AgentDeviceVersion.RpcProtocol}. Use agent-device {AgentDeviceVersion.Pinned}."
            );
        }
    }

    /// <summary>
    /// Probes a socket daemon with the same liveness request agent-device's own client sends: a <c>session_list</c>
    /// line answered with one response line means the daemon is up. Its version was already checked from <c>daemon.json</c>.
    /// </summary>
    private static async Task CheckSocketHealthAsync(
        DaemonEndpoint endpoint,
        int socketPort,
        CancellationToken cancellationToken
    )
    {
        var request = new JsonObject
        {
            ["session"] = "default",
            ["command"] = "session_list",
            ["positionals"] = new JsonArray(),
            ["flags"] = new JsonObject(),
            ["meta"] = new JsonObject { ["requestId"] = $"e2e-health-{Guid.NewGuid():N}"[..20] },
        };
        if (!string.IsNullOrEmpty(endpoint.Token))
        {
            request["token"] = endpoint.Token;
        }

        try
        {
            using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            await socket
                .ConnectAsync(new IPEndPoint(IPAddress.Loopback, socketPort), cancellationToken)
                .ConfigureAwait(false);
            using var stream = new NetworkStream(socket, ownsSocket: false);
            await stream
                .WriteAsync(Encoding.UTF8.GetBytes(request.ToJsonString() + "\n"), cancellationToken)
                .ConfigureAwait(false);
            using var reader = new StreamReader(
                stream,
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
                detectEncodingFromByteOrderMarks: false,
                bufferSize: 4096,
                leaveOpen: true
            );
            string? line;
            while (true)
            {
                line = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
                if (line is null || !string.IsNullOrWhiteSpace(line))
                {
                    break;
                }
            }

            if (line is null)
            {
                throw new IOException("the connection closed without a response");
            }

            if (JsonNode.Parse(line) is not JsonObject)
            {
                throw new JsonException("the response is not a JSON object");
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception cause)
            when (cause is SocketException or IOException or JsonException or OperationCanceledException)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"The agent-device daemon at {endpoint.BaseUrl} did not answer the socket health check: {cause.Message}",
                cause
            );
        }
    }

    /// <summary>
    /// <see cref="CheckHealthAsync"/> within <paramref name="bound"/>. A daemon that does not answer in time is a
    /// <see cref="ConfigurationException"/>; a cancelled <paramref name="cancellationToken"/> stays a cancellation.
    /// </summary>
    public static async Task CheckHealthWithinAsync(
        DaemonEndpoint endpoint,
        HttpClient http,
        TimeSpan bound,
        CancellationToken cancellationToken
    )
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(bound);
        try
        {
            await CheckHealthAsync(endpoint, http, timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException cause) when (!cancellationToken.IsCancellationRequested)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"The agent-device daemon at {endpoint.BaseUrl} did not answer GET /health within {bound.TotalSeconds.ToString(CultureInfo.InvariantCulture)} s",
                cause
            );
        }
    }

    /// <summary>The Node version a <c>node --version</c> line reports, or null when it names none.</summary>
    public static Version? ParseNodeVersion(string output)
    {
        var match = NodeVersion().Match(output.Trim());
        return match.Success
            ? new Version(
                int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture),
                int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture)
            )
            : null;
    }

    /// <summary>
    /// Stops the daemon of a state directory and removes the directory, as <c>agent-device daemon stop --clean</c> does,
    /// and forgets it. Throws when the command fails, so a caller can report a daemon left running.
    /// </summary>
    public static async Task StopAsync(
        string stateDirectory,
        IReadOnlyDictionary<string, string?>? environment,
        CancellationToken cancellationToken
    ) => await StopReportAsync(stateDirectory, environment, cancellationToken).ConfigureAwait(false);

    /// <summary><see cref="StopAsync"/>, answering the JSON shutdown report <c>daemon stop --json</c> printed, for a caller that must see whether the provider sessions ended.</summary>
    internal static async Task<string> StopReportAsync(
        string stateDirectory,
        IReadOnlyDictionary<string, string?>? environment,
        CancellationToken cancellationToken
    )
    {
        var (program, arguments) = Launcher();
        var start = new ProcessStartInfo(program)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (
            var argument in arguments.Concat(["daemon", "stop", "--state-dir", stateDirectory, "--clean", "--json"])
        )
        {
            start.ArgumentList.Add(argument);
        }

        if (environment is not null)
        {
            Isolate(start, environment);
        }

        LocalHost.Apply(start.Environment);
        var (exitCode, output, error) = await RunAsync(start, TimeSpan.FromSeconds(60), cancellationToken)
            .ConfigureAwait(false);
        if (exitCode != 0)
        {
            throw new InvalidOperationException(
                $"`agent-device daemon stop` for {stateDirectory} exited with code {exitCode}: {Excerpt(FailureOutput(output, error), environment)}"
            );
        }

        Local.TryRemove(stateDirectory, out _);
        return output;
    }

    /// <summary>
    /// Installs the npm provider plugin <paramref name="package"/> (<c>@agent-device/revyl@0.22.9</c>) in the agent-device home
    /// <paramref name="home"/>, as <c>agent-device plugins add</c> does, so the daemon started with that home loads it. .NET-only:
    /// upstream links the plugin its integration package installed, and this port has no npm install to link.
    /// </summary>
    internal static async Task AddPluginAsync(string home, string package, CancellationToken cancellationToken)
    {
        var (program, arguments) = Launcher();
        var start = new ProcessStartInfo(program)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var argument in arguments.Concat(["plugins", "add", package, "--json"]))
        {
            start.ArgumentList.Add(argument);
        }

        // The home is the child's own, and no daemon setting of this process may select another.
        var environment = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (System.Collections.DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            if (
                entry.Key is string key
                && entry.Value is string value
                && !key.StartsWith("AGENT_DEVICE_", StringComparison.Ordinal)
            )
            {
                environment[key] = value;
            }
        }

        environment["AGENT_DEVICE_HOME"] = home;
        Isolate(start, environment);
        var (exitCode, output, error) = await RunAsync(start, TimeSpan.FromMinutes(3), cancellationToken)
            .ConfigureAwait(false);
        if (exitCode != 0)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"Could not install the agent-device plugin {package} (exit code {exitCode}): {Excerpt(FailureOutput(output, error), environment)}"
            );
        }
    }

    /// <summary>
    /// Why a credential may not be sent to <paramref name="url"/>, or null when it may: only https, or http to a loopback host, unless
    /// <c>AGENT_DEVICE_ALLOW_INSECURE_TRANSPORT=1</c> (agent-device's <c>credentialTransportRefusal</c>, 0.22).
    /// </summary>
    internal static AgentDeviceError? CredentialTransportRefusal(
        string url,
        IReadOnlyDictionary<string, string?>? environment = null,
        string hint = "Use https, ssh -L, or Tailscale Serve, or set AGENT_DEVICE_ALLOW_INSECURE_TRANSPORT=1."
    )
    {
        var allow = environment is null
            ? Environment.GetEnvironmentVariable("AGENT_DEVICE_ALLOW_INSECURE_TRANSPORT")
            : environment.GetValueOrDefault("AGENT_DEVICE_ALLOW_INSECURE_TRANSPORT");
        if (allow == "1")
        {
            return null;
        }

        var parsed = Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri : null;
        if (parsed?.Scheme == Uri.UriSchemeHttps || (parsed?.Scheme == Uri.UriSchemeHttp && IsLoopback(parsed.Host)))
        {
            return null;
        }

        // Scheme, host and port only, as URL.origin: a userinfo in the URL is a credential too.
        var origin = parsed is null ? "an invalid URL" : $"{parsed.Scheme}://{parsed.Authority.Split('@')[^1]}";
        return new AgentDeviceError(
            "INVALID_ARGS",
            $"Refusing to send a credential in cleartext to {origin}.",
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["reason"] = "insecure_credential_transport",
                ["origin"] = origin,
                ["hint"] = hint,
            }
        );
    }

    private static bool IsLoopback(string host)
    {
        var name = host.Trim().Trim('[', ']').ToLowerInvariant();
        return name == "localhost"
            || (
                IPAddress.TryParse(name, out var address)
                && IPAddress.IsLoopback(address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address)
            );
    }

    /// <summary>A child that sees exactly <paramref name="environment"/>, not this process's own variables.</summary>
    private static void Isolate(ProcessStartInfo start, IReadOnlyDictionary<string, string?> environment)
    {
        start.Environment.Clear();
        foreach (var (key, value) in environment)
        {
            if (value is not null)
            {
                start.Environment[key] = value;
            }
        }
    }

    private static async Task<DaemonEndpoint> StartAsync(
        string stateDirectory,
        IReadOnlyDictionary<string, string?>? environment
    )
    {
        Directory.CreateDirectory(stateDirectory);
        if (ReadEndpoint(stateDirectory) is { } running && await IsHealthyAsync(running).ConfigureAwait(false))
        {
            // A daemon of another version speaks another wire format, even when it answers the same protocol.
            CheckVersion(stateDirectory);
            return running;
        }

        await CheckNodeAsync().ConfigureAwait(false);
        var (program, arguments) = Launcher();
        var start = new ProcessStartInfo(program)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        foreach (var argument in new[] { "session", "list", "--json" })
        {
            start.ArgumentList.Add(argument);
        }

        if (environment is not null)
        {
            Isolate(start, environment);
        }

        LocalHost.Apply(start.Environment);
        start.Environment["AGENT_DEVICE_STATE_DIR"] = stateDirectory;
        start.Environment["AGENT_DEVICE_DAEMON_TRANSPORT"] = "http";
        start.Environment["AGENT_DEVICE_DAEMON_SERVER_MODE"] = "http";
        var (exitCode, output, error) = await RunAsync(start, TimeSpan.FromMinutes(3)).ConfigureAwait(false);
        if (exitCode != 0)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"Could not start the agent-device daemon ({Path.GetFileName(program)} {string.Join(' ', arguments)}) with exit code {exitCode}: {Excerpt(FailureOutput(output, error), environment)}. agent-device {AgentDeviceVersion.Pinned} needs Node {AgentDeviceVersion.MinimumNode} or newer; install it with `npm install --global agent-device@{AgentDeviceVersion.Pinned}` or let npx fetch it."
            );
        }

        var endpoint = ReadEndpoint(stateDirectory)
            ?? throw new ConfigurationException(
                "INVALID_CONFIG",
                $"The agent-device daemon in {stateDirectory} does not advertise a transport this client can reach (an HTTP or socket port). Stop it with `npx agent-device daemon stop --state-dir {stateDirectory}` and run again."
            );
        await CheckHealthWithinAsync(endpoint, Http, TimeSpan.FromSeconds(5), CancellationToken.None)
            .ConfigureAwait(false);
        CheckVersion(stateDirectory);
        return endpoint;
    }

    /// <summary>
    /// Reads the transport a running daemon registered in its state directory's <c>daemon.json</c>: agent-device's
    /// socket transport (<c>port</c>, preferred when the daemon advertises <c>socket</c> or <c>dual</c> as its own
    /// client does), else its HTTP one (<c>httpPort</c>). Null when it advertises neither.
    /// </summary>
    private static DaemonEndpoint? ReadEndpoint(string stateDirectory)
    {
        var info = ReadInfo(stateDirectory);
        if (info is null)
        {
            return null;
        }

        var token = Text(info["token"]);
        var httpPort = Port(info["httpPort"]);
        var socketPort = Port(info["port"]);
        var transport = Text(info["transport"]);
        var capabilities = CapabilitiesOf(info);
        var preferSocket = socketPort is not null && (transport is "socket" or "dual" || httpPort is null);
        var port = preferSocket ? socketPort : httpPort ?? socketPort;
        if (port is not { } number)
        {
            return null;
        }

        return new DaemonEndpoint(new Uri($"http://127.0.0.1:{number.ToString(CultureInfo.InvariantCulture)}/"), token)
        {
            SocketPort = preferSocket || httpPort is null ? number : null,
            Capabilities = capabilities,
        };
    }

    private static int? Port(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<int>(out var number) && number is > 0 and <= 65535 ? number : null;

    private static IReadOnlyList<string>? CapabilitiesOf(JsonNode? info) =>
        info?["capabilities"] is JsonArray capabilities
            ? [.. capabilities.OfType<JsonValue>().Select(Text).OfType<string>()]
            : null;

    private static JsonNode? ReadInfo(string stateDirectory)
    {
        try
        {
            return JsonNode.Parse(File.ReadAllText(Path.Combine(stateDirectory, "daemon.json")));
        }
        catch (Exception cause) when (cause is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static void CheckVersion(string stateDirectory)
    {
        var version = Text(ReadInfo(stateDirectory)?["version"]);
        if (version != AgentDeviceVersion.Pinned)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"The agent-device daemon in {stateDirectory} is version {version ?? "unknown"}, but this client was written for {AgentDeviceVersion.Pinned}. Stop it with `npx agent-device daemon stop --state-dir {stateDirectory}` and run again.",
                // agent-device's own client refuses such a daemon with this error: DeviceErrors and e2e doctor read it.
                new AgentDeviceError(
                    "COMMAND_FAILED",
                    "The running daemon cannot serve this client.",
                    new Dictionary<string, object?>(StringComparer.Ordinal)
                    {
                        ["reason"] = "daemon-incompatible",
                        ["daemon"] = new Dictionary<string, object?>(StringComparer.Ordinal) { ["version"] = version },
                        ["client"] = new Dictionary<string, object?>(StringComparer.Ordinal)
                        {
                            ["version"] = AgentDeviceVersion.Pinned,
                        },
                    }
                )
            );
        }
    }

    private static async Task<bool> IsHealthyAsync(DaemonEndpoint endpoint)
    {
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await CheckHealthAsync(endpoint, Http, timeout.Token).ConfigureAwait(false);
            return true;
        }
        catch (Exception cause) when (cause is ConfigurationException or OperationCanceledException)
        {
            return false;
        }
    }

    private static async Task CheckNodeAsync()
    {
        (int ExitCode, string Output, string Error) result;
        try
        {
            result = await RunAsync(
                    new ProcessStartInfo("node", "--version")
                    {
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        UseShellExecute = false,
                    },
                    TimeSpan.FromSeconds(30)
                )
                .ConfigureAwait(false);
        }
        catch (System.ComponentModel.Win32Exception cause)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"Node {AgentDeviceVersion.MinimumNode} or newer is required to run agent-device, and `node` is not on the path. Install it from https://nodejs.org.",
                cause
            );
        }

        var version = result.ExitCode == 0 ? ParseNodeVersion(result.Output) : null;
        if (version is null || version < AgentDeviceVersion.MinimumNode)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"agent-device needs Node {AgentDeviceVersion.MinimumNode} or newer, and `node --version` reported {FirstLine(result.Output)}. Install a newer Node from https://nodejs.org."
            );
        }
    }

    /// <summary>
    /// The agent-device package the port runs: its version and the CLI entry (upstream's <c>agentDevice()</c> in <c>daemon.ts</c>). The
    /// entry is <see cref="BinaryVariable"/> when set, else the <c>bin</c> the pinned release's <c>package.json</c> declares, found where
    /// npx installs it. Upstream finds the package next to its own install; the port has none, so it asks npx.
    /// </summary>
    internal static async Task<AgentDeviceInstall> AgentDeviceAsync(CancellationToken cancellationToken = default)
    {
        if (Environment.GetEnvironmentVariable(BinaryVariable) is { Length: > 0 } binary)
        {
            return new AgentDeviceInstall(AgentDeviceVersion.Pinned, binary);
        }

        const string script =
            "const fs=require('fs'),path=require('path');"
            + "for(const dir of (process.env.PATH||'').split(path.delimiter)){"
            + "const pkg=path.join(dir,'..','agent-device');"
            + "try{const m=JSON.parse(fs.readFileSync(path.join(pkg,'package.json'),'utf8'));"
            + "if(m.name==='agent-device'){console.log(JSON.stringify({version:m.version,bin:path.join(fs.realpathSync(pkg),m.bin['agent-device'])}));process.exit(0)}}catch{}}"
            + "process.exit(1)";
        var start = new ProcessStartInfo(ResolveProgram(OperatingSystem.IsWindows() ? "npx.cmd" : "npx"))
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (
            var argument in new[] { "--yes", "-p", $"agent-device@{AgentDeviceVersion.Pinned}", "node", "-e", script }
        )
        {
            start.ArgumentList.Add(argument);
        }

        var (exitCode, output, error) = await RunAsync(start, TimeSpan.FromMinutes(3), cancellationToken)
            .ConfigureAwait(false);
        var manifest = exitCode == 0 ? JsonNode.Parse(output.Trim()) : null;
        if (Text(manifest?["version"]) is { } version && Text(manifest?["bin"]) is { } bin)
        {
            return new AgentDeviceInstall(version, bin);
        }

        throw new ConfigurationException(
            "INVALID_CONFIG",
            $"Cannot find the installed agent-device package: {Excerpt(FailureOutput(output, error), null)}"
        );
    }

    /// <summary>The command that runs agent-device: the binary <see cref="BinaryVariable"/> names under node, else the pinned release through npx.</summary>
    internal static (string Program, string[] Arguments) Launcher() =>
        Environment.GetEnvironmentVariable(BinaryVariable) is { Length: > 0 } binary
            ? (ResolveProgram(OperatingSystem.IsWindows() ? "node.exe" : "node"), [binary])
            : (
                ResolveProgram(OperatingSystem.IsWindows() ? "npx.cmd" : "npx"),
                ["--yes", $"agent-device@{AgentDeviceVersion.Pinned}"]
            );

    /// <summary>
    /// The full path of a program, found on the absolute entries of <c>PATH</c>. Starting a bare name made
    /// <c>npx.cmd</c> fail under <c>dotnet test</c>: npm resolved its own folder against the test's working directory
    /// and could not find its modules. A full path starts the same program in every host.
    /// </summary>
    private static string ResolveProgram(string name)
    {
        foreach (
            var entry in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(
                Path.PathSeparator,
                StringSplitOptions.RemoveEmptyEntries
            )
        )
        {
            var directory = entry.Trim('"');
            if (!Path.IsPathFullyQualified(directory))
            {
                continue;
            }

            var candidate = Path.Combine(directory, name);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return name;
    }

    private static async Task<(int ExitCode, string Output, string Error)> RunAsync(
        ProcessStartInfo start,
        TimeSpan timeout,
        CancellationToken cancellationToken = default
    )
    {
        using var process = new Process { StartInfo = start };
        try
        {
            process.Start();
        }
        catch (System.ComponentModel.Win32Exception cause)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"Could not run `{start.FileName}`: {cause.Message}. agent-device needs Node {AgentDeviceVersion.MinimumNode} or newer, and npx comes with it.",
                cause
            );
        }

        using var expiry = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        expiry.CancelAfter(timeout);
        var output = process.StandardOutput.ReadToEndAsync(expiry.Token);
        var error = process.StandardError.ReadToEndAsync(expiry.Token);
        try
        {
            await process.WaitForExitAsync(expiry.Token).ConfigureAwait(false);
            return (process.ExitCode, await output.ConfigureAwait(false), await error.ConfigureAwait(false));
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            cancellationToken.ThrowIfCancellationRequested();
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"`{start.FileName}` did not finish within {timeout.TotalSeconds:0} seconds."
            );
        }
    }

    private static string? Text(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    /// <summary>The stream that carries the failure: stderr when it has text, else stdout.</summary>
    private static string FailureOutput(string output, string error) =>
        string.IsNullOrWhiteSpace(error) ? output : error;

    /// <summary>
    /// The start of a process's output, trimmed, with the values of the child's environment blanked (a provider's
    /// credentials reach the daemon that way) and capped, so a Node stack trace shows its real cause.
    /// </summary>
    private static string Excerpt(string text, IReadOnlyDictionary<string, string?>? environment)
    {
        var trimmed = text.Trim();
        if (trimmed.Length == 0)
        {
            return "no output";
        }

        if (environment is not null)
        {
            foreach (var value in environment.Values)
            {
                if (value is { Length: >= SecretFloor })
                {
                    trimmed = trimmed.Replace(value, "[redacted]", StringComparison.Ordinal);
                }
            }
        }

        if (trimmed.Length <= MaxExcerpt)
        {
            return trimmed;
        }

        // Do not cut a surrogate pair in half: that leaves a lone surrogate in the message.
        var cut = char.IsHighSurrogate(trimmed[MaxExcerpt - 1]) ? MaxExcerpt - 1 : MaxExcerpt;
        return trimmed[..cut] + " [truncated]";
    }

    private static string FirstLine(string text) =>
        text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault()
        ?? "no output";

    [GeneratedRegex(@"^v?(\d+)\.(\d+)")]
    private static partial Regex NodeVersion();
}

/// <summary>The installed agent-device package: its version and CLI entry (upstream's <c>agentDevice()</c> result).</summary>
internal sealed record AgentDeviceInstall(string Version, string Bin);

/// <summary>What the engine hands to a client: the session, and where and how to reach the daemon.</summary>
public sealed record DeviceClientConfig
{
    public required string Session { get; init; }

    /// <summary>The daemon's base URL. Empty is the local daemon, forced by a lease's own <c>stateDir</c>. Null leaves the choice to the client's defaults.</summary>
    public string? DaemonBaseUrl { get; init; }

    public string? DaemonAuthToken { get; init; }

    /// <summary>The transport to the local daemon, <c>auto</c> when a lease's local daemon must not inherit a remote one.</summary>
    public string? DaemonTransport { get; init; }

    /// <summary><c>attach</c> to reach only a daemon already running in the state directory, never start one.</summary>
    public string? DaemonLifecycle { get; init; }

    /// <summary>
    /// <c>dp</c> to have the daemon answer in density-independent pixels (Android), sent in every command's <c>meta</c>; null leaves the unit
    /// unset, so agent-device keeps its own. Upstream's <c>coordinateUnit</c> client setting.
    /// </summary>
    public string? CoordinateUnit { get; init; }

    /// <summary>The lease's client configuration, as it arrived.</summary>
    public JsonObject Settings { get; init; } = [];

    /// <summary>.NET-only: how the configuration reads the daemon's environment variables; null reads the process environment.</summary>
    internal Func<string, string?>? EnvironmentReader { get; init; }

    /// <summary>
    /// The configuration for one session. A provider's local daemon (a lease with a <c>stateDir</c> and no daemon)
    /// must not inherit the user's remote-daemon connection, so it is pinned local.
    /// </summary>
    public static DeviceClientConfig For(string session, DeviceConnection? connection, string? coordinateUnit = null)
    {
        var local = connection?.Client?["stateDir"] is not null && connection.Daemon is null;
        return new DeviceClientConfig
        {
            Session = session,
            Settings = connection?.Client is { } client ? (JsonObject)client.DeepClone() : [],
            DaemonBaseUrl = local ? "" : connection?.Daemon?.BaseUrl,
            DaemonAuthToken = local ? "" : connection?.Daemon?.AuthToken,
            DaemonTransport = local ? "auto" : null,
            DaemonLifecycle = connection?.ReachesRunningDaemonOnly == true ? "attach" : null,
            CoordinateUnit = coordinateUnit,
            EnvironmentReader = connection?.ReadEnvironment,
        };
    }

    /// <summary>
    /// The client for this configuration: a remote daemon at its base URL (or <c>AGENT_DEVICE_DAEMON_BASE_URL</c> when
    /// the connection pins no other), else the local daemon in the state directory (or <c>AGENT_DEVICE_STATE_DIR</c>).
    /// </summary>
    public IDeviceClient Connect()
    {
        var read = EnvironmentReader ?? (static name => Environment.GetEnvironmentVariable(name));
        var baseUrl = DaemonBaseUrl;
        var authToken = DaemonAuthToken;
        var pinnedLocal = DaemonBaseUrl == "";
        if (!pinnedLocal && string.IsNullOrEmpty(baseUrl))
        {
            baseUrl = AgentDeviceDaemon.NonBlank(read("AGENT_DEVICE_DAEMON_BASE_URL"));
        }

        if (!pinnedLocal && string.IsNullOrEmpty(authToken) && !string.IsNullOrEmpty(baseUrl))
        {
            authToken = AgentDeviceDaemon.NonBlank(read("AGENT_DEVICE_DAEMON_AUTH_TOKEN"));
        }

        if (!string.IsNullOrEmpty(baseUrl))
        {
            if (
                !string.IsNullOrEmpty(authToken) && AgentDeviceDaemon.CredentialTransportRefusal(baseUrl) is { } refusal
            )
            {
                throw refusal;
            }

            var remote = new DaemonEndpoint(new Uri(baseUrl), string.IsNullOrEmpty(authToken) ? null : authToken);
            async Task<DaemonEndpoint> CheckAsync()
            {
                await AgentDeviceDaemon
                    .CheckHealthWithinAsync(
                        remote,
                        AgentDeviceDaemon.SharedHttp,
                        TimeSpan.FromSeconds(30),
                        CancellationToken.None
                    )
                    .ConfigureAwait(false);
                return remote;
            }

            // A passed check is kept for the life of the client. A failed one is asked again on the next call.
            var gate = new object();
            Task<DaemonEndpoint>? checkedOnce = null;
            Task<DaemonEndpoint> CheckedOnce()
            {
                lock (gate)
                {
                    if (checkedOnce is null || checkedOnce.IsFaulted || checkedOnce.IsCanceled)
                    {
                        checkedOnce = CheckAsync();
                    }

                    return checkedOnce;
                }
            }

            return new AgentDeviceRpcClient(
                Session,
                Settings,
                token => CheckedOnce().WaitAsync(token),
                AgentDeviceDaemon.SharedHttp
            )
            {
                CoordinateUnit = CoordinateUnit,
            };
        }

        var stateDirectory = AgentDeviceDaemon.ResolveStateDirectory(
            Settings["stateDir"] is JsonValue stateDir ? stateDir.GetValue<string>() : null,
            read
        );
        if (DaemonLifecycle == "attach")
        {
            return new AgentDeviceRpcClient(
                Session,
                Settings,
                _ => AgentDeviceDaemon.AttachAsync(stateDirectory),
                AgentDeviceDaemon.SharedHttp
            )
            {
                CoordinateUnit = CoordinateUnit,
            };
        }

        return new AgentDeviceRpcClient(
            Session,
            Settings,
            token => AgentDeviceDaemon.LocalAsync(stateDirectory, token),
            AgentDeviceDaemon.SharedHttp
        )
        {
            CoordinateUnit = CoordinateUnit,
        };
    }
}
