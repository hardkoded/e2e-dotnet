// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Cli.SessionTools;
using E2E.Internal;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

// Upstream's server still declares logging and sends log messages; the 2026-07-28 MCP revision deprecates them.
#pragma warning disable MCP9005

namespace E2E.Cli.Mcp;

/// <summary>What <see cref="Server.ServeAsync"/> serves, and where.</summary>
internal sealed class ServeOptions
{
    public required string Cwd { get; init; }

    /// <summary>The config every session loads unless <c>open_session</c> names one.</summary>
    public string? ConfigPath { get; init; }

    /// <summary>The target every session opens on; otherwise a call names one, or the only one is used.</summary>
    public string? Target { get; init; }

    /// <summary>Whether a session shows its UI when <c>open_session</c> does not set <c>headed</c>.</summary>
    public bool Headed { get; init; }

    /// <summary>How many sessions may be open at once, from <c>--max-sessions</c>.</summary>
    public int MaxSessions { get; init; } = SessionHost.SessionBounds.Default;

    public required string Version { get; init; }

    public required Stream Stdin { get; init; }

    /// <summary>The protocol stream: nothing else may write to it.</summary>
    public required Stream Stdout { get; init; }

    /// <summary>Diagnostics for the operator, normally stderr.</summary>
    public required Action<string> Log { get; init; }

    /// <summary>What user code in this process prints: held while a config loads, and its unfinished lines released once no tool call is in flight.</summary>
    public McpOutput? Output { get; init; }

    /// <summary>Every secret value the process knows; the one <see cref="Output"/> redacts with.</summary>
    public SecretLedger? Secrets { get; init; }

    /// <summary>Told once per <c>open_session</c>, when its session closes or its open fails, with the client that asked; null before <c>initialize</c>.</summary>
    public Action<McpSessionSummary, McpClient?>? OnSessionEnd { get; init; }
}

/// <summary>The name and version an MCP client gives itself in <c>initialize</c> (upstream's <c>McpClient</c>).</summary>
internal sealed record McpClient(string Name, string Version);

/// <summary>
/// The <c>e2e mcp</c> server: a live session on the app for a coding agent, with the skill as resources,
/// served over one stdio transport. The tool list is four tools and never changes: the session's own
/// vocabulary is a catalog behind <c>call</c>. Streams are injected, so the CLI hands it the process's and a
/// test hands it pipes.
/// </summary>
internal static class Server
{
    public const string Instructions = $$"""
        e2e-dotnet is the .NET port of the e2e end-to-end test framework; this server drives an e2e project's app (its e2e.config.json) live.
        open_session returns a session ID and the session's tools. call {tool, args} runs one of those tools; call {tool: "observe"} lists the screen. close_session when done.
        Several sessions can be open at once, so each parallel agent can open its own browser or device. Pass the session ID from open_session to tools, call, and close_session.
        {{SessionHost.ReadWritingGuide}} Write the test (an E2ETest class, or MobileAppTest or WinAppTest for a mobile or Windows target) while you walk the flow, adding each step to the file as you take it, and run it with dotnet test. To fix a failing NUnit test, open_session {test: "Namespace.Class.Method"} runs it from the config's testAssembly in a session and stops on the screen where it failed. Resources e2e://guide and e2e://guide/{topic} hold the guides.
        """;

    private const string GuideUri = "e2e://guide";

    private const string Markdown = "text/markdown";

    /// <summary>How long the server waits for the protocol to close before it exits anyway.</summary>
    private static readonly TimeSpan CloseGrace = TimeSpan.FromSeconds(2);

    /// <summary>Serves until the client disconnects or <paramref name="cancellationToken"/> is cancelled; returns the exit code.</summary>
    public static async Task<int> ServeAsync(ServeOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        McpServer? server = null;
        using var host = new SessionHost(
            new SessionHostOptions
            {
                LocateConfig = configPath => Config.LocateProjectConfig(options.Cwd, configPath ?? options.ConfigPath),
                LoadEngineConfig = session =>
                    Task.Run(() => Config.LoadEngineConfig(options.Cwd, options.ConfigPath, session)),
                Headed = options.Headed,
                DefaultTarget = options.Target,
                MaxSessions = options.MaxSessions,
                Secrets = options.Secrets,
                WithholdOutput = options.Output is { } output
                    ? load => output.WithholdDuringAsync(load)
                    : static load => load(),
                Log = (level, message) => Log(server, options, ParseLevel(level), message),
                OnSessionEnd = summary =>
                    options.OnSessionEnd?.Invoke(
                        summary,
                        server?.ClientInfo is { } client ? new McpClient(client.Name, client.Version) : null
                    ),
            }
        );
        var specs = host.ToolSpecs();
        var serverOptions = new McpServerOptions
        {
            ServerInfo = new Implementation
            {
                Name = "e2e",
                Title = "e2e",
                Version = options.Version,
            },
            ServerInstructions = Instructions,
            Capabilities = new ServerCapabilities
            {
                Tools = new(),
                Resources = new(),
                Logging = new(),
            },
            Handlers = new McpServerHandlers
            {
                ListToolsHandler = (_, _) =>
                    ValueTask.FromResult(new ListToolsResult { Tools = [.. specs.Select(ToTool)] }),
                CallToolHandler = (request, cancel) => CallAsync(specs, request.Params, options.Output, cancel),
                ListResourcesHandler = (_, _) => ValueTask.FromResult(ListGuide()),
                ListResourceTemplatesHandler = (_, _) => ValueTask.FromResult(ListGuideTemplates()),
                ReadResourceHandler = (request, _) => ValueTask.FromResult(ReadGuide(request.Params?.Uri)),
            },
        };

        // No logger factory: the SDK logs nothing, so nothing but the protocol reaches the protocol stream.
        var transport = new StreamServerTransport(options.Stdin, options.Stdout, "e2e");
        server = McpServer.Create(transport, serverOptions);
        var running = server.RunAsync(cancellationToken);
        Log(server, options, LoggingLevel.Info, "e2e mcp " + options.Version + " serving " + options.Cwd);
        try
        {
            // A blocking read on stdin ignores the token, so a signal stops the wait rather than the read.
            await running.WaitAsync(cancellationToken).ConfigureAwait(false);
            options.Log("[info] client disconnected; closing every session");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // A signal: the server shuts down as on a disconnect.
        }
        finally
        {
            try
            {
                var summary = await host.CloseAllAsync("server shutdown").ConfigureAwait(false);
                if (summary is not null)
                {
                    options.Log(summary);
                }
            }
#pragma warning disable CA1031 // The teardown of a session must not keep the server from exiting.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                options.Log("session teardown failed: " + Tools.CodedMessage(ex));
            }

            // Disposing waits for the stdin read too; a client that keeps stdin open must not hold the exit.
            await Task.WhenAny(DisposeAsync(server, transport), Task.Delay(CloseGrace, CancellationToken.None))
                .ConfigureAwait(false);
        }

        return 0;
    }

    private static async Task DisposeAsync(McpServer server, StreamServerTransport transport)
    {
        await server.DisposeAsync().ConfigureAwait(false);
        await transport.DisposeAsync().ConfigureAwait(false);
    }

    /// <summary>Logs a line for the operator, and for the client at the level it asked for.</summary>
    private static void Log(McpServer? server, ServeOptions options, LoggingLevel level, string message)
    {
        options.Log("[" + level.ToString().ToLowerInvariant() + "] " + message);
        if (server is null || (server.LoggingLevel is { } minimum && level < minimum))
        {
            return;
        }

        var notification = new LoggingMessageNotificationParams
        {
            Level = level,
            Logger = "e2e",
            Data = JsonSerializer.SerializeToElement(message),
        };
        _ = server
            .SendNotificationAsync(NotificationMethods.LoggingMessageNotification, notification)
            .ContinueWith(
                static task => _ = task.Exception,
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted,
                TaskScheduler.Default
            );
    }

    private static LoggingLevel ParseLevel(string level) =>
        level switch
        {
            "error" => LoggingLevel.Error,
            "warning" => LoggingLevel.Warning,
            _ => LoggingLevel.Info,
        };

    private static Tool ToTool(McpToolSpec spec)
    {
        return new Tool
        {
            Name = spec.Name,
            Description = spec.Description,
            InputSchema = spec.InputSchema,
            Annotations = new ToolAnnotations { ReadOnlyHint = spec.ReadOnly, OpenWorldHint = false },
        };
    }

    /// <summary>
    /// Checks the arguments against the tool's closed schema, then runs it. A refusal or a failure is an error
    /// result the agent can react to. Only a tool the server does not have is a protocol error, as upstream.
    /// </summary>
    private static async ValueTask<CallToolResult> CallAsync(
        IReadOnlyList<McpToolSpec> specs,
        CallToolRequestParams? request,
        McpOutput? output,
        CancellationToken cancellationToken
    )
    {
        var name = request?.Name ?? "";
        var spec = specs.FirstOrDefault(candidate => candidate.Name == name)
            ?? throw new McpProtocolException("Tool " + name + " not found", McpErrorCode.InvalidParams);
        var args = JsonSerializer.SerializeToElement(request?.Arguments ?? new Dictionary<string, JsonElement>());
        var issues = ArgumentSchema.Validate(spec.InputSchema, args);
        if (issues.Count > 0)
        {
            var text =
                "Input validation error: Invalid arguments for tool "
                + name
                + ": "
                + string.Join(", ", issues.Select(issue => issue.ToString()));
            return new CallToolResult { Content = [new TextContentBlock { Text = text }], IsError = true };
        }

        try
        {
            return output is null
                ? await spec.Call(args, cancellationToken).ConfigureAwait(false)
                : await output.DuringCallAsync(() => spec.Call(args, cancellationToken)).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Any failure is the agent's to read, as a test would have reported it.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            return Tools.ErrorResult(ex);
        }
    }

    /// <summary>The skill as resources, for clients that read context without a tool call.</summary>
    private static ListResourcesResult ListGuide()
    {
        var guide = new Resource
        {
            Uri = GuideUri,
            Name = "guide",
            Title = "e2e guide",
            Description = "How to set up e2e, write tests, use agent steps, run them, and read a failing run",
            MimeType = Markdown,
        };
        return new ListResourcesResult
        {
            Resources =
            [
                guide,
                .. Skill
                    .Topics()
                    .Select(topic => new Resource
                    {
                        Uri = GuideUri + "/" + topic,
                        Name = topic,
                        MimeType = Markdown,
                    }),
            ],
        };
    }

    private static ListResourceTemplatesResult ListGuideTemplates()
    {
        var template = new ResourceTemplate
        {
            UriTemplate = GuideUri + "/{topic}",
            Name = "guide-topic",
            Title = "e2e guide topic",
            Description = "One topic of the guide: " + string.Join(", ", Skill.Topics()),
            MimeType = Markdown,
        };
        return new ListResourceTemplatesResult { ResourceTemplates = [template] };
    }

    private static ReadResourceResult ReadGuide(string? uri)
    {
        string text;
        if (uri == GuideUri)
        {
            text = Skill.ReadGuide(null) ?? "The skill is not part of this installation.";
        }
        else if (
            uri is not null
            && uri.StartsWith(GuideUri + "/", StringComparison.Ordinal)
            && !uri[(GuideUri.Length + 1)..].Contains('/', StringComparison.Ordinal)
        )
        {
            var topic = Uri.UnescapeDataString(uri[(GuideUri.Length + 1)..]);
            text = Skill.ReadGuide(topic)
                ?? throw new McpProtocolException(
                    "UNKNOWN_TOPIC: unknown topic \"" + topic + "\"; topics: " + string.Join(", ", Skill.Topics()),
                    McpErrorCode.ResourceNotFound
                );
        }
        else
        {
            throw new McpProtocolException("Resource " + uri + " not found", McpErrorCode.ResourceNotFound);
        }

        return new ReadResourceResult
        {
            Contents =
            [
                new TextResourceContents
                {
                    Uri = uri,
                    MimeType = Markdown,
                    Text = text,
                },
            ],
        };
    }
}
