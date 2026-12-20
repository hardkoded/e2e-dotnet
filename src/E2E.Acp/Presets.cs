// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace E2E.Acp;

/// <summary>
/// How to start each agent with e2e's step tools as its only tools. ACP lets a client add tools but not take the agent's own away, so each
/// preset turns them off the way its agent allows. The adapter runs from the install found from the working directory up, never fetched by
/// name at run time. Upstream's <c>presets.ts</c>.
/// </summary>
internal static class Presets
{
    /// <summary>The Codex features that give the agent a tool of its own, and shell snapshots, which copy the shell's environment, keys included, to disk.</summary>
    private static readonly string[] CodexFeaturesOff =
    [
        "apps",
        "browser_use",
        "browser_use_external",
        "computer_use",
        "goals",
        "image_generation",
        "multi_agent",
        "multi_agent_v2",
        "plugins",
        "shell_snapshot",
        "shell_snapshot_v2",
        "shell_tool",
        "skill_search",
        "tool_suggest",
        "unified_exec",
        "view_image",
    ];

    /// <summary>How long <c>codex mcp list</c> may take.</summary>
    private const int PnpTimeout = 30_000;

    private static readonly TimeSpan CodexListTimeout = TimeSpan.FromSeconds(30);

    /// <summary>Claude Code with no built-in tools, no user or project settings or MCP servers, and no saved session. Upstream's <c>claudeCodeLaunch</c>.</summary>
    public static Func<CancellationToken, Task<AgentLaunch>> ClaudeCodeLaunch(AcpAgentOptions options)
    {
        var bin = AdapterBin("@agentclientprotocol/claude-agent-acp", "claude-agent-acp");
        var env = new Dictionary<string, string>();

        // The adapter starts on ANTHROPIC_MODEL ahead of the user's own settings, whose model may not start outside their CLI.
        if (options.Model is not null)
        {
            env["ANTHROPIC_MODEL"] = options.Model;
        }

        foreach (var (name, value) in options.Env ?? new Dictionary<string, string>())
        {
            env[name] = value;
        }

        var launch = new AgentLaunch(
            "node",
            [bin],
            env,
            options.Model,
            options.Effort,
            SessionMeta: new Dictionary<string, object?>
            {
                ["claudeCode"] = new Dictionary<string, object?>
                {
                    ["options"] = new Dictionary<string, object?>
                    {
                        ["tools"] = Array.Empty<string>(),
                        ["settingSources"] = Array.Empty<string>(),
                        ["strictMcpConfig"] = true,
                        ["persistSession"] = false,
                        ["allowDangerouslySkipPermissions"] = false,
                    },
                },
            },
            SignIn: "run `claude` and log in, or set ANTHROPIC_API_KEY"
        );
        return _ => Task.FromResult(launch);
    }

    /// <summary>
    /// Codex in its read-only mode with no shell, web search, apps, plugins, browser or computer use, and the user's own MCP servers turned off
    /// by name, as <c>codex mcp list</c> reports them. The adapter merges this over the user's Codex config for its sessions only. Codex may
    /// still start a subagent, which fails the step like any tool of its own. Upstream's <c>codexLaunch</c>.
    /// </summary>
    public static Func<CancellationToken, Task<AgentLaunch>> CodexLaunch(AcpAgentOptions options)
    {
        var package = AdapterPackage("@agentclientprotocol/codex-acp");
        var bin = BinOf(package, "codex-acp");
        Task<IReadOnlyList<string>>? servers = null;
        var gate = new object();
        return async token =>
        {
            Task<IReadOnlyList<string>> shared;
            lock (gate)
            {
                // A failed list is not kept: the next step lists again. The list belongs to no caller, so one caller's cancel
                // does not fail another; it is bounded by its own timeout.
                if (servers is not { IsFaulted: false, IsCanceled: false })
                {
                    servers = CodexServersAsync(package, options.Env, CancellationToken.None);
                }

                shared = servers;
            }

            var config = CodexConfig(await shared.WaitAsync(token).ConfigureAwait(false)).ToJsonString();
            // Read at each session, so a request or key set after the first one counts, and pinned for it.
            var auth = CodexAuth(options.Env);
            var env = new Dictionary<string, string>(options.Env ?? new Dictionary<string, string>());
            foreach (var (name, value) in auth.Env)
            {
                env[name] = value;
            }

            env["CODEX_CONFIG"] = config;
            return new AgentLaunch(
                "node",
                [bin],
                env,
                options.Model,
                options.Effort,
                "read-only",
                SignIn: auth.SignIn,
                LoginRefused: auth.LoginRefused
            );
        };
    }

    /// <summary>
    /// How one Codex session signs in: the variables it starts with, the hint for a session it refuses, and the hint for a turn refused because
    /// the saved login no longer works, which Codex keeps until logout. Upstream's <c>CodexAuth</c>.
    /// </summary>
    internal sealed record CodexAuthResult(IReadOnlyDictionary<string, string> Env, string SignIn, string LoginRefused);

    /// <summary>The credential Codex ACP reads from an explicit API-key auth request. Upstream's <c>registerCodexRequestKey</c>.</summary>
    private static void RegisterCodexRequestKey(string request)
    {
        JsonNode? decoded;
        try
        {
            decoded = JsonNode.Parse(request);
        }
        catch (JsonException)
        {
            // The adapter owns validation and gets the original text.
            return;
        }

        if (
            decoded is JsonObject parsed
            && parsed["methodId"] is JsonValue method
            && method.TryGetValue<string>(out var methodId)
            && methodId == "api-key"
            && parsed["_meta"] is JsonObject meta
            && meta["api-key"] is JsonObject apiKey
            && apiKey["apiKey"] is JsonValue key
            && key.TryGetValue<string>(out var secret)
        )
        {
            ProviderKeys.RegisterProviderKey("codex.api-key", secret);
        }
    }

    /// <summary>
    /// Signs Codex in with an OpenAI API key when one is set, in <paramref name="env"/> or the runner's environment, and no
    /// <c>DEFAULT_AUTH_REQUEST</c> is. The adapter takes the first nonblank of <c>CODEX_API_KEY</c> and <c>OPENAI_API_KEY</c>, but logs in with
    /// it only when the client asks; <c>DEFAULT_AUTH_REQUEST</c> asks whenever Codex has no login of its own. The request names the method only.
    /// The adapter's log, which <c>APP_SERVER_LOGS</c> turns on, records the request and the login call it makes, key included, in plain text,
    /// so with that log on the adapter gets no request at all. A variable in <paramref name="env"/> replaces the runner's, blank included; a
    /// blank request or key then counts as none, and none reaches the adapter empty. Every variable the decision read is pinned, an unset one
    /// as empty, so the agent starts on what was decided even if the environment changes before it spawns. Upstream's <c>codexAuth</c>.
    /// </summary>
    internal static CodexAuthResult CodexAuth(IReadOnlyDictionary<string, string>? env)
    {
        string Value(string name) =>
            (env is not null && env.TryGetValue(name, out var given) ? given : Environment.GetEnvironmentVariable(name))
            ?? "";
        string Nonblank(string name) => string.IsNullOrWhiteSpace(Value(name)) ? "" : Value(name);

        var apiKey = Nonblank("CODEX_API_KEY");
        var openAiKey = Nonblank("OPENAI_API_KEY");
        var authRequest = Nonblank("DEFAULT_AUTH_REQUEST");
        var pinned = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["CODEX_API_KEY"] = apiKey,
            ["OPENAI_API_KEY"] = openAiKey,
            ["DEFAULT_AUTH_REQUEST"] = authRequest,
            ["APP_SERVER_LOGS"] = Value("APP_SERVER_LOGS"),
        };
        var logged = pinned["APP_SERVER_LOGS"] != "";
        var request = authRequest != "";
        var keyName = apiKey == "" ? "OPENAI_API_KEY" : "CODEX_API_KEY";
        var signIn = $"run `codex login`, or set {keyName}";
        var freshAction = request ? "fix DEFAULT_AUTH_REQUEST" : $"set a working {keyName}";
        var withLoggingDisabled = $"unset APP_SERVER_LOGS and {freshAction}";
        var fresh = logged
            ? $"`codex login`, or {withLoggingDisabled}"
            : $"`codex login`{(request ? "," : "")} or {freshAction}";
        var loginRefused =
            $"the model provider refused Codex's credentials. If Codex signed in with a saved login or key, run `codex logout` first, then {fresh}. If they come from a custom model provider's key, fix that key";
        var withoutRequest = new Dictionary<string, string>(pinned, StringComparer.Ordinal)
        {
            ["DEFAULT_AUTH_REQUEST"] = "",
        };
        var key = apiKey != "" || openAiKey != "";
        // The adapter logs whenever the variable is not empty, spaces included.
        if (logged && (request || key))
        {
            return new CodexAuthResult(
                withoutRequest,
                "APP_SERVER_LOGS is set, and the Codex adapter would write sign-in credentials to its log in plain text, so e2e passes it no sign-in request: unset APP_SERVER_LOGS, or run `codex login`",
                loginRefused
            );
        }

        if (request)
        {
            RegisterCodexRequestKey(authRequest);
            return new CodexAuthResult(
                pinned,
                "the DEFAULT_AUTH_REQUEST you set did not sign Codex in: fix or unset it, or run `codex login`",
                loginRefused
            );
        }

        if (!key)
        {
            return new CodexAuthResult(
                withoutRequest,
                logged ? "run `codex login`, or unset APP_SERVER_LOGS and set OPENAI_API_KEY" : signIn,
                loginRefused
            );
        }

        pinned["DEFAULT_AUTH_REQUEST"] = "{\"methodId\":\"api-key\"}";
        return new CodexAuthResult(pinned, signIn, loginRefused);
    }

    /// <summary>More than any <c>auth.json</c> holds: a login with its tokens is a few kilobytes.</summary>
    private const int MaxSavedLoginBytes = 1_048_576;

    /// <summary>
    /// Has the run redact the login Codex saved in <c>CODEX_HOME/auth.json</c>: a key from an earlier <c>codex login --with-api-key</c>, which
    /// need not be the environment's, or the tokens of a ChatGPT login. Codex signs in with it ahead of any key, and a provider that quotes it
    /// back would otherwise put it in the report. A login in the OS keyring cannot be read, and is not redacted; nor is a file that is no
    /// login: not a regular file, or larger than any login. Upstream's <c>registerSavedCodexLogin</c>.
    /// </summary>
    public static void RegisterSavedCodexLogin(IReadOnlyDictionary<string, string>? env)
    {
        try
        {
            ReadSavedCodexLogin(env);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            // No saved login, or one this version cannot read: the registration runs where a step's own error must survive it.
            return;
        }
    }

    private static void ReadSavedCodexLogin(IReadOnlyDictionary<string, string>? env)
    {
        // Where the agent will look, from the environment it starts with: its CODEX_HOME, an empty one being none, else `.codex` in its home.
        string? Given(string name) =>
            env is not null && env.TryGetValue(name, out var value) ? value : Environment.GetEnvironmentVariable(name);
        var codexHome = Given("CODEX_HOME");
        var home = !string.IsNullOrEmpty(codexHome)
            ? codexHome
            : Path.Combine(
                Given("HOME") is { Length: > 0 } userHome
                    ? userHome
                    : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                ".codex"
            );
        JsonNode? saved;
        try
        {
            saved = JsonNode.Parse(ReadBounded(Path.Combine(home, "auth.json")) ?? "null");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            // No saved login, or one this version cannot read.
            return;
        }

        if (saved is not JsonObject login)
        {
            return;
        }

        var tokens = login["tokens"] as JsonObject;
        foreach (
            var (name, value) in new (string, JsonNode?)[]
            {
                ("codex.api-key", login["OPENAI_API_KEY"]),
                ("codex.id-token", tokens?["id_token"]),
                ("codex.access-token", tokens?["access_token"]),
                ("codex.refresh-token", tokens?["refresh_token"]),
            }
        )
        {
            // A field of another shape is left out, as the rest of the login is still read.
            ProviderKeys.RegisterProviderKey(
                name,
                value is JsonValue text && text.TryGetValue<string>(out var secret) ? secret : null
            );
        }
    }

    /// <summary>
    /// The text of a regular file of at most <see cref="MaxSavedLoginBytes"/>, checked and read through one open file, so what is read is
    /// what was checked. Null for a file that is neither; throws where there is none. Upstream's <c>readBounded</c>.
    /// </summary>
    private static string? ReadBounded(string file)
    {
        if (Directory.Exists(file))
        {
            return null;
        }

        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        if (!stream.CanSeek || stream.Length > MaxSavedLoginBytes)
        {
            return null;
        }

        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static JsonObject CodexConfig(IEnumerable<string> servers)
    {
        var features = new JsonObject();
        foreach (var feature in CodexFeaturesOff)
        {
            features[feature] = false;
        }

        var mcpServers = new JsonObject();
        foreach (var name in servers)
        {
            mcpServers[name] = new JsonObject { ["enabled"] = false };
        }

        return new JsonObject
        {
            ["web_search"] = "disabled",
            ["features"] = features,
            ["mcp_servers"] = mcpServers,
        };
    }

    /// <summary>The MCP servers the user's Codex config declares, from the Codex the adapter runs. Upstream's <c>codexServers</c>.</summary>
    private static async Task<IReadOnlyList<string>> CodexServersAsync(
        string adapter,
        IReadOnlyDictionary<string, string>? env,
        CancellationToken token
    )
    {
        try
        {
            var codexPath =
                env is not null && env.TryGetValue("CODEX_PATH", out var configured)
                    ? configured
                    : Environment.GetEnvironmentVariable("CODEX_PATH");
            var command = codexPath ?? "node";
            List<string> args = codexPath is null ? [ResolveCodexBin(adapter)] : [];
            args.AddRange(["mcp", "list", "--json"]);

            // Codex lists the servers its features add, such as the plugins' own. Off, they are not there to turn off.
            foreach (var feature in CodexFeaturesOff)
            {
                args.AddRange(["--disable", feature]);
            }

            var stdout = await RunAsync(command, args, env, CodexListTimeout, token).ConfigureAwait(false);
            using var list = JsonDocument.Parse(stdout);
            return
            [
                .. list
                    .RootElement.EnumerateArray()
                    .Select(server =>
                        server.GetProperty("name").GetString() ?? throw new JsonException("a server has no name")
                    ),
            ];
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            throw new InvalidOperationException(
                $"could not list your Codex MCP servers to turn them off: {error.Message}",
                error
            );
        }
    }

    /// <summary>
    /// Runs a command to the end and returns its stdout, without a shell. Stdout and stderr are read together, the wait is bounded, and the
    /// process tree is killed on a timeout or a cancel. Upstream's <c>execFileAsync</c> with <c>timeout</c>.
    /// </summary>
    private static async Task<string> RunAsync(
        string command,
        IReadOnlyList<string> args,
        IReadOnlyDictionary<string, string>? env,
        TimeSpan timeout,
        CancellationToken token
    )
    {
        var start = new ProcessStartInfo(command)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var argument in args)
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment.Clear();
        foreach (var (name, value) in AcpSession.AgentEnvironment(AcpSession.ProcessEnvironment(), env))
        {
            start.Environment[name] = value;
        }

        using var process = new Process { StartInfo = start };
        process.Start();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(timeout);
        var stdout = process.StandardOutput.ReadToEndAsync(limit.Token);
        var stderr = process.StandardError.ReadToEndAsync(limit.Token);
        try
        {
            await process.WaitForExitAsync(limit.Token).ConfigureAwait(false);
            var output = await stdout.ConfigureAwait(false);
            var errors = (await stderr.ConfigureAwait(false)).Trim();
            return process.ExitCode == 0
                ? output
                : throw new InvalidOperationException(
                    $"{Path.GetFileName(command)} exited with code {process.ExitCode}{(errors.Length > 0 ? $": {errors}" : "")}"
                );
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new TimeoutException($"{Path.GetFileName(command)} did not finish in {timeout.TotalSeconds:0} s");
        }
        finally
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }
            }
            catch (Exception error)
                when (error
                        is InvalidOperationException
                            or System.ComponentModel.Win32Exception
                            or NotSupportedException
                            or AggregateException
                )
            {
                // Already exited, or part of the tree could not be killed.
            }

            // The reads end with the process or the limit; observe them so a failed one is not left unobserved.
            await Task.WhenAll(stdout, stderr)
                .ContinueWith(static _ => { }, TaskScheduler.Default)
                .ConfigureAwait(false);
        }
    }

    /// <summary>The file Node resolves for <c>@openai/codex/bin/codex.js</c> from the adapter's directory.</summary>
    private static string ResolveCodexBin(string adapter)
    {
        for (var directory = adapter; directory is not null; directory = Path.GetDirectoryName(directory))
        {
            var candidate = Path.Combine(directory, "node_modules", "@openai", "codex", "bin", "codex.js");
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new FileNotFoundException($"@openai/codex is not installed for {adapter}");
    }

    /// <summary>
    /// The directory of an adapter package installed in the project, found the way Node finds a dependency, with links resolved: pnpm links a
    /// package into the project, and its own dependencies resolve only from where it is. Upstream's <c>adapterPackage</c>.
    /// </summary>
    private static string AdapterPackage(string name)
    {
        for (
            var directory = Directory.GetCurrentDirectory();
            directory is not null;
            directory = Path.GetDirectoryName(directory)
        )
        {
            var candidate = Path.Combine(directory, "node_modules", name);
            if (File.Exists(Path.Combine(candidate, "package.json")))
            {
                return new DirectoryInfo(candidate).ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? candidate;
            }
        }

        var pnp = PnpPackage(name, Directory.GetCurrentDirectory());
        if (pnp is not null)
        {
            return pnp;
        }

        throw new ConfigurationException(
            "INVALID_CONFIG",
            $"{name} is not installed in {Directory.GetCurrentDirectory()} or a directory above it: npm install -D {name}, and run e2e from that project"
        );
    }

    /// <summary>
    /// Where Yarn Plug'n'Play keeps a dependency of the project in <paramref name="directory"/>; null without it, or when the project does not
    /// list the package. Upstream's <c>pnpPackage</c> asks <c>findPnpApi</c> of its own Node process; the port is not one, so it loads the
    /// nearest <c>.pnp.cjs</c> in a short Node process, which adds <c>findPnpApi</c> to <c>node:module</c>, and asks it.
    /// </summary>
    private static string? PnpPackage(string name, string directory)
    {
        string? loader = null;
        for (var current = directory; current is not null; current = Path.GetDirectoryName(current))
        {
            var candidate = Path.Combine(current, ".pnp.cjs");
            if (File.Exists(candidate))
            {
                loader = candidate;
                break;
            }
        }

        if (loader is null)
        {
            return null;
        }

        try
        {
            var start = new ProcessStartInfo("node")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
            };
            start.ArgumentList.Add("-r");
            start.ArgumentList.Add(loader);
            start.ArgumentList.Add("-e");
            start.ArgumentList.Add(
                "const found = require('node:module').findPnpApi?.(process.argv[2])?.resolveToUnqualified(process.argv[1], process.argv[2]); if (found) process.stdout.write(found);"
            );
            start.ArgumentList.Add(name);
            start.ArgumentList.Add(directory + Path.DirectorySeparatorChar);
            using var process = new Process { StartInfo = start };
            process.Start();
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(PnpTimeout))
            {
                process.Kill(entireProcessTree: true);
                return null;
            }

            var found = stdout.GetAwaiter().GetResult().Trim();
            _ = stderr.GetAwaiter().GetResult();
            return process.ExitCode == 0 && found.Length > 0 && Directory.Exists(found) ? found : null;
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            // No Node to ask, or it stopped: the adapter counts as not installed, as upstream's catch does.
            return null;
        }
    }

    private static string AdapterBin(string name, string bin) => BinOf(AdapterPackage(name), bin);

    /// <summary>The file a package manifest's <c>bin</c> field names for <paramref name="bin"/>. Upstream's <c>binOf</c>.</summary>
    private static string BinOf(string package, string bin)
    {
        string? path = null;
        using (var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(package, "package.json"))))
        {
            if (manifest.RootElement.TryGetProperty("bin", out var declared))
            {
                if (declared.ValueKind == JsonValueKind.String)
                {
                    path = declared.GetString();
                }
                else if (
                    declared.ValueKind == JsonValueKind.Object
                    && declared.TryGetProperty(bin, out var named)
                    && named.ValueKind == JsonValueKind.String
                )
                {
                    path = named.GetString();
                }
            }
        }

        return path is null
            ? throw new ConfigurationException("INVALID_CONFIG", $"{package} has no {bin} command")
            : Path.Combine(package, path);
    }
}
