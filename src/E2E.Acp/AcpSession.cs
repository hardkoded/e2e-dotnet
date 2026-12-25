// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace E2E.Acp;

/// <summary>How to start one agent and what its session gets. Upstream's <c>AgentLaunch</c> (<c>session.ts</c>).</summary>
/// <param name="Command">The command that starts the agent in ACP mode on stdio.</param>
/// <param name="Args">Its arguments, passed one by one: nothing goes through a shell.</param>
/// <param name="Env">Variables added to the agent's environment, on top of this process's.</param>
/// <param name="Model">A value of the session's <c>model</c> config option.</param>
/// <param name="Effort">A value of the session's reasoning effort config option (category <c>thought_level</c>).</param>
/// <param name="Mode">A session mode id to select.</param>
/// <param name="SessionMeta"><c>_meta</c> for <c>session/new</c>.</param>
/// <param name="ToolMeta"><c>_meta</c> of every step tool the agent lists.</param>
/// <param name="SignIn">How the user signs the agent in, for a session it refuses until they do.</param>
/// <param name="IsSignInError">Narrows the startup authentication code for agents that reuse it for other errors.</param>
/// <param name="ToolIdentity">Reads a preset's tool identity format. Null means the format is absent.</param>
/// <param name="LoginRefused">What to tell the user when the agent refuses a prompt for its credentials: a saved login that no longer works.</param>
internal sealed record AgentLaunch(
    string Command,
    IReadOnlyList<string> Args,
    IReadOnlyDictionary<string, string>? Env = null,
    string? Model = null,
    string? Effort = null,
    string? Mode = null,
    IReadOnlyDictionary<string, object?>? SessionMeta = null,
    IReadOnlyDictionary<string, object?>? ToolMeta = null,
    string? SignIn = null,
    string? LoginRefused = null,
    Func<Exception, bool>? IsSignInError = null,
    ToolIdentityReader? ToolIdentity = null
);

/// <summary>What an agent reports of a prompt turn's token use. ACP's <c>Usage</c>.</summary>
internal sealed record TurnUsage(
    long TotalTokens,
    long InputTokens,
    long OutputTokens,
    long? CachedReadTokens,
    long? CachedWriteTokens
);

/// <summary>A base64 image, as a prompt sends one and a tool result returns one. Upstream's <c>PromptImage</c>.</summary>
/// <param name="Data">The base64 data.</param>
/// <param name="MimeType">Its media type.</param>
internal sealed record PromptImage(string Data, string MimeType);

/// <summary>What one prompt turn reported. Upstream's <c>TurnReport</c> (<c>session.ts</c>).</summary>
/// <param name="StartedAt">When the turn began.</param>
/// <param name="DurationMs">How long it took.</param>
/// <param name="StopReason">Why the agent ended it.</param>
/// <param name="Usage">The agent's token use for the turn.</param>
/// <param name="CostUsd">The turn's cost in USD, when the agent reports a session cost.</param>
/// <param name="Text">The agent's text replies during the turn.</param>
/// <param name="Rejected">Tool calls of the agent's own that asked permission and were rejected.</param>
/// <param name="Ran">Tool calls of the agent's own that ran without asking.</param>
internal sealed record TurnReport(
    DateTimeOffset StartedAt,
    int DurationMs,
    string StopReason,
    TurnUsage? Usage,
    double? CostUsd,
    string Text,
    IReadOnlyList<string> Rejected,
    IReadOnlyList<string> Ran
);

/// <summary>
/// One ACP agent process and one session in it. The agent process starts in the project directory, so a command installed there
/// resolves, and gets <c>initialize</c> and one <c>session/new</c> in an empty temporary directory with the step tools as its only MCP
/// server. The client advertises no file system or terminal capability, and answers permission requests itself: calls of the step
/// tools are allowed, anything else is rejected. Each <see cref="PromptAsync"/> is one <c>session/prompt</c> and resolves when the
/// agent's turn ends. Upstream's <c>AcpSession</c> and <c>startSession</c> (<c>session.ts</c>).
/// </summary>
internal sealed partial class AcpSession
{
    /// <summary>The ACP protocol version the client speaks. Pinned: upstream takes the SDK's <c>PROTOCOL_VERSION</c>.</summary>
    internal const int ProtocolVersion = 1;

    /// <summary>ACP's error code for a request the agent refuses until the user signs in.</summary>
    private const int AuthRequired = -32000;

    /// <summary>The most stderr kept, raw and far longer than what is shown of it, so a key in pieces across two writes is whole again. Upstream's <c>STDERR_KEPT</c>.</summary>
    private const int StderrLimit = 65_536;

    /// <summary>How long to wait for the agent to close its stderr after it exited, as upstream's <c>EXIT_GRACE_MS</c>.</summary>
    private const int ExitGraceMs = 1_000;

    private static readonly UTF8Encoding Utf8 = new(false);

    private readonly AgentLaunch _launch;
    private readonly HashSet<string> _ours;
    private readonly string _serverName = $"e2e{Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(8))}";
    private readonly IReadOnlyList<ServedTool> _tools;
    private readonly Action<string> _onOwnTool;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly CancellationToken _lifetimeToken;
    private readonly Lock _turnGate = new();
    private readonly Dictionary<string, CallFields> _calls = new(StringComparer.Ordinal);
    private readonly StringBuilder _stderr = new();
    private readonly string _directory;
    private TurnState _turn = new();
    private Process? _process;
    private McpToolServer? _server;
    private JsonRpcConnection? _connection;
    private Task _stderrReader = Task.CompletedTask;
    private TaskCompletionSource _processExited = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private TaskCompletionSource _exitSettled = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private TaskCompletionSource _processReady = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private string? _sessionId;
    private bool _canClose;
    private int _closed;
    private double? _cost;

    private AcpSession(AgentLaunch launch, IReadOnlyList<ServedTool> tools, Action<string> onOwnTool)
    {
        _launch = launch;
        _tools = tools;
        _ours = new HashSet<string>(tools.Select(tool => tool.Name), StringComparer.Ordinal);
        _onOwnTool = onOwnTool;
        _lifetimeToken = _lifetime.Token;
        _directory = Directory.CreateTempSubdirectory("e2e-acp-").FullName;
    }

    /// <summary>The model the session runs, when the agent names it.</summary>
    public string? ModelId { get; private set; }

    public string? AgentName { get; private set; }

    /// <summary>The name of the MCP server the session injects, distinct from MCP servers the agent configures itself.</summary>
    public string ServerName => _serverName;

    /// <summary>Whether the agent takes images in a prompt.</summary>
    public bool AcceptsImages { get; private set; }

    /// <summary>Whether <see cref="Close"/> ran: the agent is stopped and the session takes no more prompts.</summary>
    public bool IsClosed => Volatile.Read(ref _closed) == 1;

    /// <summary>
    /// Starts the agent, initializes it, and opens a session with the tools. Cancelling <paramref name="token"/> before the session is open
    /// stops the agent and the tool server and fails. <paramref name="onOwnTool"/> hears of every tool of the agent's own that runs
    /// without asking, as soon as it starts or finishes. Upstream's <c>startSession</c>.
    /// </summary>
    public static async Task<AcpSession> StartAsync(
        AgentLaunch launch,
        IReadOnlyList<ServedTool> tools,
        CancellationToken token,
        Action<string>? onOwnTool = null
    )
    {
        token.ThrowIfCancellationRequested();
        var session = new AcpSession(launch, tools, onOwnTool ?? (_ => { }));
        try
        {
            await session.OpenAsync(token).ConfigureAwait(false);
            return session;
        }
        catch (Exception error)
        {
            session.Close();
            if (error is OperationCanceledException && token.IsCancellationRequested)
            {
                throw new InvalidOperationException("the step ended while the agent was starting", error);
            }

            if (
                error is AcpRequestException { Code: AuthRequired } refused
                && (
                    launch.IsSignInError?.Invoke(refused)
                    ?? (launch.SignIn is not null || SignInMessage().IsMatch(refused.Message))
                )
            )
            {
                throw SignedOut(launch, error);
            }

            throw WithDetails(error);
        }
    }

    // The prompt: the text, then each image as a block, for an agent that takes images (<see cref="AcceptsImages"/>).
    private static JsonArray Prompt(string text, IReadOnlyList<PromptImage> images)
    {
        var blocks = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = text });
        foreach (var image in images)
        {
            blocks.Add(
                new JsonObject
                {
                    ["type"] = "image",
                    ["data"] = image.Data,
                    ["mimeType"] = image.MimeType,
                }
            );
        }

        return blocks;
    }

    /// <summary>Sends one prompt and resolves when the agent's turn ends. The wait lasts as long as the session: a step that gives up on it calls <see cref="Cancel"/>.</summary>
    public async Task<TurnReport> PromptAsync(string text, IReadOnlyList<PromptImage>? images = null)
    {
        var started = DateTimeOffset.UtcNow;
        var clock = Stopwatch.StartNew();
        double? costBefore;
        lock (_turnGate)
        {
            _turn = new TurnState();
            costBefore = _cost;
        }

        JsonElement response;
        try
        {
            response = await _connection!
                .RequestAsync(
                    "session/prompt",
                    new JsonObject { ["sessionId"] = _sessionId, ["prompt"] = Prompt(text, images ?? []) },
                    _lifetimeToken
                )
                .ConfigureAwait(false);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            if (error is AcpRequestException { Code: AuthRequired } && _launch.LoginRefused is { } refused)
            {
                throw new InvalidOperationException($"the agent's credentials were refused: {refused}", error);
            }

            throw WithDetails(error);
        }

        lock (_turnGate)
        {
            return new TurnReport(
                started,
                (int)clock.ElapsedMilliseconds,
                Text(response, "stopReason") ?? "unknown",
                UsageOf(response),
                _cost is { } cost ? cost - (costBefore ?? 0) : null,
                _turn.Text.ToString(),
                [.. _turn.Rejected.Values],
                [.. _turn.Ran.Values]
            );
        }
    }

    /// <summary>
    /// Cancels the turn in flight, if any. The returned task completes once the cancel is written to the agent and never faults, so a step
    /// that ends right after can await it and the agent has the cancel before the step's error surfaces, as upstream's does.
    /// </summary>
    public Task Cancel()
    {
        if (_sessionId is null || _connection is null || Volatile.Read(ref _closed) == 1)
        {
            return Task.CompletedTask;
        }

        return SendCancelAsync(_connection, _sessionId);
    }

    private static Task SendCancelAsync(JsonRpcConnection connection, string sessionId) =>
        connection
            .NotifyAsync("session/cancel", new JsonObject { ["sessionId"] = sessionId }, CancellationToken.None)
            .ContinueWith(
                // The agent is gone or the connection closed: there is no turn left to cancel, so the error is observed and dropped.
                static task =>
                    _ = task.Exception,
                CancellationToken.None,
                TaskContinuationOptions.None,
                TaskScheduler.Default
            );

    /// <summary>
    /// Ends the session: the agent process and everything under it, the tool server, and the temporary directory. Synchronous to the end,
    /// so a process exiting right after the attempt still stops the agent. Safe to call twice.
    /// </summary>
    public void Close()
    {
        if (Interlocked.Exchange(ref _closed, 1) == 1)
        {
            return;
        }

        try
        {
            if (_canClose && _sessionId is not null && _connection is not null)
            {
                _ = _connection
                    .RequestAsync(
                        "session/close",
                        new JsonObject { ["sessionId"] = _sessionId },
                        CancellationToken.None
                    )
                    .ContinueWith(
                        static task => _ = task.Exception,
                        CancellationToken.None,
                        TaskContinuationOptions.OnlyOnFaulted,
                        TaskScheduler.Default
                    );
            }
        }
        finally
        {
            Teardown();
        }
    }

    /// <summary>The sign-in instructions for a request the agent refused with <c>AUTH_REQUIRED</c>. Upstream's <c>signedOut</c>.</summary>
    private static InvalidOperationException SignedOut(AgentLaunch launch, Exception cause) =>
        new(
            $"the agent is not signed in: {launch.SignIn ?? "sign in with the agent CLI or configure its credentials. See https://www.hardkoded.com/e2e-dotnet/features/acp/"}",
            cause
        );

    [GeneratedRegex(
        @"^(?:Authentication required|Please (?:log|sign) in)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    )]
    private static partial Regex SignInMessage();

    private static string? Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static long? Number(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.Number
        && value.TryGetInt64(out var number)
            ? number
            : null;

    private static TurnUsage? UsageOf(JsonElement response)
    {
        if (
            response.ValueKind != JsonValueKind.Object
            || !response.TryGetProperty("usage", out var usage)
            || usage.ValueKind != JsonValueKind.Object
        )
        {
            return null;
        }

        return new TurnUsage(
            Number(usage, "totalTokens") ?? 0,
            Number(usage, "inputTokens") ?? 0,
            Number(usage, "outputTokens") ?? 0,
            Number(usage, "cachedReadTokens"),
            Number(usage, "cachedWriteTokens")
        );
    }

    /// <summary><paramref name="error"/> with what the agent said about it beyond its message appended, if anything.</summary>
    private static Exception WithDetails(Exception error) =>
        error is AcpRequestException request && DetailsOf(request) is { } details
            ? new InvalidOperationException($"{error.Message}: {details}", error)
            : error;

    /// <summary>What an agent said about a refused request beyond its message: the Claude adapter's <c>data.details</c>, the Codex adapter's <c>data.message</c>.</summary>
    private static string? DetailsOf(AcpRequestException error)
    {
        var data = error.ErrorData;
        var details =
            data.ValueKind == JsonValueKind.Object ? Text(data, "details") ?? Text(data, "message")
            : data.ValueKind == JsonValueKind.String ? data.GetString()
            : null;
        return string.IsNullOrEmpty(details) ? null : details;
    }

    /// <summary>The values of a select config option, groups flattened.</summary>
    private static List<string> SelectValues(JsonElement option)
    {
        var values = new List<string>();
        if (
            Text(option, "type") != "select"
            || !option.TryGetProperty("options", out var entries)
            || entries.ValueKind != JsonValueKind.Array
        )
        {
            return values;
        }

        foreach (var entry in entries.EnumerateArray())
        {
            if (
                entry.ValueKind == JsonValueKind.Object
                && entry.TryGetProperty("group", out _)
                && entry.TryGetProperty("options", out var inner)
                && inner.ValueKind == JsonValueKind.Array
            )
            {
                values.AddRange(inner.EnumerateArray().Select(item => Text(item, "value")).OfType<string>());
            }
            else if (Text(entry, "value") is { } value)
            {
                values.Add(value);
            }
        }

        return values;
    }

    private static string DisplayOf(JsonElement value) =>
        value.ValueKind == JsonValueKind.String ? value.GetString()! : value.GetRawText();

    private async Task OpenAsync(CancellationToken token)
    {
        _server = McpToolServer.Start(_tools, _serverName, _launch.ToolMeta);
        StartProcess();

        var initialize = await RequestAsync(
                "initialize",
                new JsonObject
                {
                    ["protocolVersion"] = ProtocolVersion,
                    ["clientCapabilities"] = new JsonObject
                    {
                        ["fs"] = new JsonObject { ["readTextFile"] = false, ["writeTextFile"] = false },
                        ["terminal"] = false,
                    },
                    ["clientInfo"] = new JsonObject { ["name"] = "e2e", ["version"] = "1" },
                },
                token
            )
            .ConfigureAwait(false);
        if (Number(initialize, "protocolVersion") != ProtocolVersion)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"{_launch.Command} speaks another version of the Agent Client Protocol than {ProtocolVersion}, which this client needs"
            );
        }

        JsonElement capabilities = initialize.TryGetProperty("agentCapabilities", out var found) ? found : default;
        var http =
            capabilities.ValueKind == JsonValueKind.Object
            && capabilities.TryGetProperty("mcpCapabilities", out var mcp)
            && mcp.ValueKind == JsonValueKind.Object
            && mcp.TryGetProperty("http", out var flag)
            && flag.ValueKind == JsonValueKind.True;

        _canClose =
            capabilities.TryGetProperty("sessionCapabilities", out var sessionCapabilities)
            && sessionCapabilities.ValueKind == JsonValueKind.Object
            && sessionCapabilities.TryGetProperty("close", out var close)
            && close.ValueKind != JsonValueKind.Null;
        AcceptsImages =
            capabilities.TryGetProperty("promptCapabilities", out var promptCapabilities)
            && promptCapabilities.ValueKind == JsonValueKind.Object
            && promptCapabilities.TryGetProperty("image", out var image)
            && image.ValueKind == JsonValueKind.True;
        AgentName = initialize.TryGetProperty("agentInfo", out var info) ? Text(info, "name") : null;

        var parameters = new JsonObject
        {
            ["cwd"] = _directory,
            ["mcpServers"] = new JsonArray(
                http
                    ? new JsonObject
                    {
                        ["type"] = "http",
                        ["name"] = _serverName,
                        ["url"] = _server.Url,
                        ["headers"] = new JsonArray(),
                    }
                    : _server.StdioConfig()
            ),
        };
        if (_launch.SessionMeta is not null)
        {
            parameters["_meta"] = JsonSerializer.SerializeToNode(_launch.SessionMeta);
        }

        var session = await RequestAsync("session/new", parameters, token).ConfigureAwait(false);
        _sessionId = Text(session, "sessionId")
            ?? throw new InvalidOperationException("the agent answered session/new without a session id");

        var configOptions =
            session.TryGetProperty("configOptions", out var options) && options.ValueKind == JsonValueKind.Array
                ? options.EnumerateArray().ToList()
                : [];
        JsonElement? modelOption = configOptions
            .Where(option => Text(option, "category") == "model" || Text(option, "id") == "model")
            .Select(option => (JsonElement?)option)
            .FirstOrDefault();
        if (_launch.Model is { } model)
        {
            configOptions = await SetSelectOptionAsync(modelOption, "model", model, token).ConfigureAwait(false);
            ModelId = model;
        }
        else if (
            modelOption is { } current
            && Text(current, "type") == "select"
            && current.TryGetProperty("currentValue", out var value)
            && DisplayOf(value) != ""
        )
        {
            ModelId = DisplayOf(value);
        }

        if (_launch.Effort is { } effort)
        {
            JsonElement? effortOption = configOptions
                .Where(option => Text(option, "category") == "thought_level")
                .Select(option => (JsonElement?)option)
                .FirstOrDefault();
            configOptions = await SetSelectOptionAsync(effortOption, "reasoning effort", effort, token)
                .ConfigureAwait(false);
        }

        if (_launch.Mode is { } mode)
        {
            await SelectModeAsync(session, configOptions, mode, token).ConfigureAwait(false);
        }
    }

    /// <summary>Selects <paramref name="value"/> for one ACP select config option and returns the agent's updated config options. Upstream's <c>setSelectOption</c>.</summary>
    private async Task<List<JsonElement>> SetSelectOptionAsync(
        JsonElement? option,
        string label,
        string value,
        CancellationToken token
    )
    {
        var offered = option is { } choice ? SelectValues(choice) : [];
        if (option is null || !offered.Contains(value))
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"the agent does not offer {label} {value}{(offered.Count == 0 ? "" : $"; it offers {string.Join(", ", offered)}")}"
            );
        }

        var updated = await RequestAsync(
                "session/set_config_option",
                new JsonObject
                {
                    ["sessionId"] = _sessionId,
                    ["configId"] = Text(option.Value, "id")!,
                    ["value"] = value,
                },
                token
            )
            .ConfigureAwait(false);
        return
            updated.ValueKind == JsonValueKind.Object
            && updated.TryGetProperty("configOptions", out var configOptions)
            && configOptions.ValueKind == JsonValueKind.Array
            ? configOptions.EnumerateArray().ToList()
            : [];
    }

    private async Task SelectModeAsync(
        JsonElement session,
        IReadOnlyList<JsonElement> configOptions,
        string mode,
        CancellationToken token
    )
    {
        JsonElement? option = configOptions
            .Where(entry => Text(entry, "category") == "mode")
            .Select(entry => (JsonElement?)entry)
            .FirstOrDefault();
        if (option is { } configured && SelectValues(configured).Contains(mode))
        {
            await SetConfigOptionAsync(Text(configured, "id")!, mode, token).ConfigureAwait(false);
        }
        else if (
            session.TryGetProperty("modes", out var modes)
            && modes.ValueKind == JsonValueKind.Object
            && modes.TryGetProperty("availableModes", out var available)
            && available.ValueKind == JsonValueKind.Array
            && available.EnumerateArray().Any(entry => Text(entry, "id") == mode)
        )
        {
            await RequestAsync(
                    "session/set_mode",
                    new JsonObject { ["sessionId"] = _sessionId, ["modeId"] = mode },
                    token
                )
                .ConfigureAwait(false);
        }
        else
        {
            throw new ConfigurationException("INVALID_CONFIG", $"the agent has no mode {mode}");
        }
    }

    private Task SetConfigOptionAsync(string id, string value, CancellationToken token) =>
        RequestAsync(
            "session/set_config_option",
            new JsonObject
            {
                ["sessionId"] = _sessionId,
                ["configId"] = id,
                ["value"] = value,
            },
            token
        );

    private async Task<JsonElement> RequestAsync(string method, JsonNode? parameters, CancellationToken token)
    {
        // Linked to the session's own end, so a Close() from another thread frees a startup that waits.
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, _lifetimeToken);
        return await _connection!.RequestAsync(method, parameters, linked.Token).ConfigureAwait(false);
    }

    private void StartProcess()
    {
        var start = new ProcessStartInfo(_launch.Command)
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardInputEncoding = Utf8,
            StandardOutputEncoding = Utf8,
            StandardErrorEncoding = Utf8,
        };
        foreach (var argument in _launch.Args)
        {
            start.ArgumentList.Add(argument);
        }

        var env = AgentEnvironment(ProcessEnvironment(), _launch.Env);
        start.Environment.Clear();
        foreach (var (name, value) in env)
        {
            start.Environment[name] = value;
        }

        // A key the agent gets from its own Env and not the runner's is one the run has not seen yet.
        RegisterAgentProviderKeys(env);
        var process = new Process { StartInfo = start, EnableRaisingEvents = true };
        process.Exited += (_, _) => _ = Task.Run(OnExitedAsync);
        _process = process;
        try
        {
            process.Start();
        }
        catch (Exception error)
            when (error is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            if (
                error
                is System.ComponentModel.Win32Exception { NativeErrorCode: 2 }
                    or FileNotFoundException
                    or DirectoryNotFoundException
            )
            {
                throw new InvalidOperationException(
                    $"ACP executable {_launch.Command} was not found. Install the agent's CLI or adapter and put its executable on PATH, or set command to its absolute path. See https://www.hardkoded.com/e2e-dotnet/features/acp/",
                    error
                );
            }

            throw new InvalidOperationException($"could not start {_launch.Command}: {error.Message}", error);
        }

        try
        {
            _stderrReader = Task.Run(() => ReadStderrAsync(process.StandardError));
            _connection = new JsonRpcConnection(
                process.StandardInput.BaseStream,
                process.StandardOutput,
                OnRequest,
                OnNotification
            );
            _connection.InputClosed = WaitForAgentExit;
            _connection.Start();
        }
        finally
        {
            // The exit handler may already be waiting for the stderr reader and the connection.
            _processReady.TrySetResult();
        }
    }

    /// <summary>The variables e2e reads secrets and credentials from, in any casing.</summary>
    [GeneratedRegex(
        @"^E2E_(?:(?:SECRET|USER)_|OAUTH_CREDENTIALS\z)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    )]
    private static partial Regex SecretVariable();

    /// <summary>
    /// The environment an agent starts with: <paramref name="inherited"/> with <paramref name="overrides"/> on top, without the variables e2e
    /// reads secrets from, wherever they came from, and without <c>NODE_DEBUG</c>, which makes a Node agent print the environment of each
    /// process it starts in turn, keys included, to its log or to the run's output. On Windows, where names are not case-sensitive, an
    /// inherited alias of an override is dropped first. Upstream's <c>agentEnvironment</c> (<c>session.ts</c>).
    /// </summary>
    internal static Dictionary<string, string> AgentEnvironment(
        IReadOnlyDictionary<string, string> inherited,
        IReadOnlyDictionary<string, string>? overrides = null,
        bool? windows = null
    )
    {
        var comparer =
            (windows ?? OperatingSystem.IsWindows()) ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var env = new Dictionary<string, string>(StringComparer.Ordinal);
        var overridden = new HashSet<string>(overrides?.Keys ?? [], comparer);
        foreach (var (name, value) in inherited)
        {
            if (!overridden.Contains(name))
            {
                env[name] = value;
            }
        }

        foreach (var (name, value) in overrides ?? new Dictionary<string, string>())
        {
            env[name] = value;
        }

        return env.Where(pair =>
                !SecretVariable().IsMatch(pair.Key)
                && !pair.Key.Equals("NODE_DEBUG", StringComparison.OrdinalIgnoreCase)
            )
            .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
    }

    /// <summary>The environment of this process, as <see cref="AgentEnvironment"/> takes it.</summary>
    internal static Dictionary<string, string> ProcessEnvironment() =>
        Environment
            .GetEnvironmentVariables()
            .Cast<System.Collections.DictionaryEntry>()
            .Where(entry => entry.Value is string)
            .ToDictionary(entry => (string)entry.Key, entry => (string)entry.Value!, StringComparer.Ordinal);

    /// <summary>
    /// The provider keys an agent sees, including on peers that predate these two names. Upstream's <c>registerAgentProviderKeys</c>
    /// (<c>session.ts</c>).
    /// </summary>
    internal static void RegisterAgentProviderKeys(IReadOnlyDictionary<string, string> env, bool? windows = null)
    {
        ProviderKeys.RegisterProviderKeys(
            env.ToDictionary(pair => pair.Key, pair => (string?)pair.Value, StringComparer.Ordinal)
        );
        // Windows passes the first spelling of a key in lexicographic order to the child.
        var sorted = (windows ?? OperatingSystem.IsWindows()) ? env.Keys.Order(StringComparer.Ordinal).ToList() : null;
        foreach (var key in new[] { "GEMINI_API_KEY", "WINDSURF_API_KEY" })
        {
            var name = sorted is null
                ? key
                : sorted.FirstOrDefault(entry => entry.Equals(key, StringComparison.OrdinalIgnoreCase));
            if (name is not null && env.TryGetValue(name, out var value))
            {
                ProviderKeys.RegisterProviderKey(key, value);
            }
        }
    }

    /// <summary>Reads stderr as the agent writes it, so a full pipe never stops the agent, and keeps its last lines for a failure message.</summary>
    private async Task ReadStderrAsync(StreamReader reader)
    {
        var buffer = new char[4096];
        try
        {
            int read;
            while ((read = await reader.ReadAsync(buffer.AsMemory(), _lifetimeToken).ConfigureAwait(false)) > 0)
            {
                lock (_stderr)
                {
                    _stderr.Append(buffer, 0, read);
                    if (_stderr.Length > StderrLimit)
                    {
                        _stderr.Remove(0, _stderr.Length - StderrLimit);
                    }
                }
            }
        }
        catch (Exception error)
            when (error
                    is OperationCanceledException
                        or IOException
                        or ObjectDisposedException
                        or InvalidOperationException
            )
        {
            // The agent is gone.
        }
    }

    private async Task OnExitedAsync()
    {
        // The process can exit before StartProcess has wired the stderr reader and the connection; wait for that setup.
        await _processReady.Task.ConfigureAwait(false);

        // The process-exit observation is separate from the stderr settlement.
        _processExited.TrySetResult();

        // The agent may need a moment to close its stderr after it exited; a timeout just means we have what the agent said so far.
        var settled = await Task.WhenAny(_stderrReader, Task.Delay(ExitGraceMs)).ConfigureAwait(false);
        if (settled == _stderrReader)
        {
            await _stderrReader.ConfigureAwait(false);
        }

        string how;
        try
        {
            how = $"code {_process!.ExitCode}";
        }
        catch (Exception error) when (error is InvalidOperationException or ObjectDisposedException)
        {
            how = "killed";
        }

        string? reason = null;
        lock (_stderr)
        {
            if (_stderr.Length > 0)
            {
                reason = ExitReason(_stderr.ToString());
            }
        }

        var tail = reason is null || reason.Length == 0 ? "" : $": {reason}";
        _connection?.Fail(new IOException($"the agent exited ({how}){tail}"));
        _exitSettled.TrySetResult();
    }

    /// <summary>Waits for the agent process to exit and its exit error to be delivered, so a call that lost the connection race sees the exit error, as upstream's <c>exitedInstead</c> does. Bounded by the exit grace.</summary>
    private async Task WaitForAgentExit()
    {
        // Bound the wait for the process to exit on its own.
        var exited = await Task.WhenAny(_processExited.Task, Task.Delay(ExitGraceMs)).ConfigureAwait(false);
        if (exited != _processExited.Task)
        {
            return;
        }

        // The process exited within the bound: await the stderr settlement, with the collected reason. The settlement is
        // bounded by the exit grace inside OnExitedAsync, so no second timer races it.
        await _exitSettled.Task.ConfigureAwait(false);
    }

    /// <summary>Why the agent exited, from its stderr: the last line, or the error a Node crash dump holds. Redacted, like a message that is shown.</summary>
    private static string ExitReason(string stderr)
    {
        var written = ProviderKeys.RedactSecrets(stderr.Trim()).Replace("\r\n", "\n");
        var lastLine = written[(written.LastIndexOf('\n') + 1)..];
        var crash = System.Text.RegularExpressions.Regex.IsMatch(lastLine, @"^Node\.js v\S+$")
            ? NodeCrashMessage(written[..^lastLine.Length])
            : null;
        if (crash is not null)
        {
            return crash.Length > 2000 ? crash[..2000] : crash;
        }

        return lastLine.Length > 2000 ? lastLine[^2000..] : lastLine;
    }

    /// <summary>The error a Node crash dump holds: the part after the last dump header, without the stack frames. Upstream's <c>nodeCrashMessage</c>.</summary>
    private static string? NodeCrashMessage(string dump)
    {
        var parts = System.Text.RegularExpressions.Regex.Split(
            dump,
            @"^.+:\d+\n.*\n[ \t]*\^+\n",
            System.Text.RegularExpressions.RegexOptions.Multiline
        );
        if (parts.Length < 2)
        {
            return null;
        }

        var last = parts[^1];
        return System
            .Text.RegularExpressions.Regex.Replace(
                last,
                @"\n\S* {4,}at .*(?::\d+:\d+|<anonymous>)\S*(?: \{)?\n(?s:.*)$",
                string.Empty
            )
            .Trim();
    }

    private void Teardown()
    {
        try
        {
            _lifetime.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // Already ended.
        }

        _connection?.Dispose();
        var process = _process;
        if (process is not null)
        {
            try
            {
                process.StandardInput.Close();
            }
            catch (Exception error) when (error is IOException or InvalidOperationException or ObjectDisposedException)
            {
                // The pipe is gone.
            }

            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (Exception error)
                when (error
                        is InvalidOperationException
                            or System.ComponentModel.Win32Exception
                            or NotSupportedException
                            or AggregateException
                )
            {
                // Not started, already exited, or part of the tree could not be killed.
            }
        }

        _server?.Dispose();
        // Try at once, then once the agent is gone: removing at once avoids leaking the directory when the worker exits before the
        // agent does, and on Windows a process the agent started in the directory still holds it, so an early removal throws.
        if (!TryRemoveDirectory() && process is not null)
        {
            _ = RetryRemoveDirectoryAfterExitAsync(process);
        }
        else
        {
            process?.Dispose();
        }

        _lifetime.Dispose();
    }

    private bool TryRemoveDirectory()
    {
        try
        {
            Directory.Delete(_directory, recursive: true);
            return true;
        }
        catch (DirectoryNotFoundException)
        {
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Waits for the agent to exit, then retries the removal 10 times at 200 ms, and disposes the process. Left to the temporary directory's own cleanup if it still fails.</summary>
    private async Task RetryRemoveDirectoryAfterExitAsync(Process process)
    {
        try
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            try
            {
                await process.WaitForExitAsync(limit.Token).ConfigureAwait(false);
            }
            catch (Exception error)
                when (error is OperationCanceledException or InvalidOperationException or ObjectDisposedException)
            {
                // The agent did not exit in time: try anyway.
            }

            for (var attempt = 0; attempt < 10 && !TryRemoveDirectory(); attempt++)
            {
                await Task.Delay(200).ConfigureAwait(false);
            }
        }
        finally
        {
            process.Dispose();
        }
    }

    private JsonNode? OnRequest(string method, JsonElement parameters) =>
        method == "session/request_permission"
            ? AnswerPermission(parameters)
            : throw new AcpRequestException(JsonRpcConnection.MethodNotFound, "Method not found", default);

    private void OnNotification(string method, JsonElement parameters)
    {
        if (
            method == "session/update"
            && parameters.ValueKind == JsonValueKind.Object
            && parameters.TryGetProperty("update", out var update)
        )
        {
            Observe(update);
        }
    }

    /// <summary>Allows calls of the step tools and an adapter's supported MCP discovery; rejects everything else, and when a request does not read, cancels it: it fails closed.</summary>
    private JsonNode AnswerPermission(JsonElement parameters)
    {
        try
        {
            if (
                parameters.ValueKind == JsonValueKind.Object
                && parameters.TryGetProperty("toolCall", out var requested)
                && requested.ValueKind == JsonValueKind.Object
                && Text(requested, "toolCallId") is { } callId
                && parameters.TryGetProperty("options", out var options)
                && options.ValueKind == JsonValueKind.Array
            )
            {
                CallFields call;
                lock (_turnGate)
                {
                    call = _calls.GetValueOrDefault(callId)?.Merged(requested) ?? CallFields.From(requested);
                }

                var allowed = AllowsTool(
                    call,
                    parameters.TryGetProperty("_meta", out var requestMeta) ? requestMeta : default
                );
                lock (_turnGate)
                {
                    // Remembered, since the call's later updates may not carry what the request named it by.
                    if (allowed)
                    {
                        _turn.Allowed.Add(callId);
                    }
                    else
                    {
                        _turn.Rejected[callId] = call.Title;
                    }
                }

                string[] kinds = allowed ? ["allow_once", "allow_always"] : ["reject_once", "reject_always"];
                foreach (var kind in kinds)
                {
                    var option = options.EnumerateArray().FirstOrDefault(entry => Text(entry, "kind") == kind);
                    if (option.ValueKind == JsonValueKind.Object && Text(option, "optionId") is { } optionId)
                    {
                        return new JsonObject
                        {
                            ["outcome"] = new JsonObject { ["outcome"] = "selected", ["optionId"] = optionId },
                        };
                    }
                }
            }
        }
        catch (Exception error) when (error is InvalidOperationException or KeyNotFoundException or JsonException)
        {
            // Unreadable: refuse.
        }

        return new JsonObject { ["outcome"] = new JsonObject { ["outcome"] = "cancelled" } };
    }

    private void Observe(JsonElement update)
    {
        switch (Text(update, "sessionUpdate"))
        {
            case "tool_call" or "tool_call_update" when Text(update, "toolCallId") is { } callId:
                string? title = null;
                lock (_turnGate)
                {
                    var call = _calls.GetValueOrDefault(callId)?.Merged(update) ?? CallFields.From(update);
                    _calls[callId] = call;
                    // A call of the agent's own that started or finished without a permission we rejected ran without asking:
                    // caught when it starts, so a long one cannot feed what it read to the step tools before it ends.
                    var started = call.Status is "in_progress" or "completed" or "failed";
                    var turn = _turn;
                    var ran =
                        started
                        && !turn.Allowed.Contains(callId)
                        && !turn.Rejected.ContainsKey(callId)
                        && !turn.Ran.ContainsKey(callId);
                    if (ran && !AllowsTool(call, default))
                    {
                        title = call.Title;
                        turn.Ran[callId] = title;
                    }
                }

                if (title is not null)
                {
                    _onOwnTool(title);
                }

                break;
            case "agent_message_chunk":
                if (
                    update.TryGetProperty("content", out var content)
                    && Text(content, "type") == "text"
                    && Text(content, "text") is { } chunk
                )
                {
                    lock (_turnGate)
                    {
                        _turn.Text.Append(chunk);
                    }
                }

                break;
            case "usage_update":
                if (
                    update.TryGetProperty("cost", out var cost)
                    && cost.ValueKind == JsonValueKind.Object
                    && Text(cost, "currency") == "USD"
                    && cost.TryGetProperty("amount", out var amount)
                    && amount.ValueKind == JsonValueKind.Number
                )
                {
                    lock (_turnGate)
                    {
                        _cost = amount.GetDouble();
                    }
                }

                break;
            default:
                break;
        }
    }

    /// <summary>Whether a session allows the tool named by a structured ACP call. Upstream's <c>AllowsTool</c>.</summary>
    private bool AllowsTool(CallFields call, JsonElement requestMeta) =>
        _launch.ToolIdentity?.Invoke(call, requestMeta, _serverName, _ours)
        ?? ToolIdentity.AllowsStepTool(call, requestMeta, _serverName, _ours);

    /// <summary>What the session gathers over one prompt turn.</summary>
    private sealed class TurnState
    {
        public StringBuilder Text { get; } = new();

        public HashSet<string> Allowed { get; } = new(StringComparer.Ordinal);

        public Dictionary<string, string> Rejected { get; } = new(StringComparer.Ordinal);

        public Dictionary<string, string> Ran { get; } = new(StringComparer.Ordinal);
    }
}
