// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Cli.Session;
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

    /// <summary>
    /// How a config file loads, where code declares what the file cannot hold: services (<see cref="E2EConfig.WithService"/>). .NET-only:
    /// upstream's <c>e2e mcp</c> imports <c>e2e.config.ts</c>, which declares them; the port's CLI reads <c>e2e.config.json</c>, and a host
    /// that owns a code config hands the server its own loader. Null reads the file.
    /// </summary>
    public Func<string, Task<E2EConfig>>? LoadConfig { get; init; }

    public required string Version { get; init; }

    public required Stream Stdin { get; init; }

    /// <summary>The protocol stream: nothing else may write to it.</summary>
    public required Stream Stdout { get; init; }

    /// <summary>Diagnostics for the operator, normally stderr.</summary>
    public required Action<string> Log { get; init; }

    /// <summary>What user code in this process prints: held while a config loads, and its unfinished lines released once no tool call is in flight.</summary>
    public SessionOutput? Output { get; init; }

    /// <summary>Every secret value the process knows; the one <see cref="Output"/> redacts with.</summary>
    public SecretLedger? Secrets { get; init; }
}

/// <summary>
/// The <c>e2e mcp</c> server: a live session on the app for a coding agent, with the skill as resources,
/// served over one stdio transport. The tool list is four tools and never changes: the session's own
/// vocabulary is a catalog behind <c>call</c>. Streams are injected, so the CLI hands it the process's and a
/// test hands it pipes.
/// </summary>
internal static class Server
{
    public const string Instructions = $$$"""
        e2e-dotnet is the .NET port of the e2e end-to-end test framework. This server drives an app live: an e2e project's app (its e2e.config.json), or, with no project, the app open_session names by engine.
        To use a desktop app on this computer for the user (open it, click, type, read a result), no project is needed: open_session {engine: {package: "@e2e-dev/desktop", options: {platform: "macos"}}, app: {bundleId: "<app>"}} (platform "windows" on Windows). The session reads the app's controls as text, so it needs no screenshot, and in most apps it works in the background, leaving the user's pointer and keyboard free.
        open_session returns a session ID and the session's tools. call {tool, args} runs one of those tools; call {tool: "observe"} lists the screen. close_session when done.
        Several sessions can be open at once, so each parallel agent can open its own browser or device. Pass the session ID from open_session to tools, call, and close_session.
        {{{SessionHost.ReadWritingGuide}}} When you write one, write it (an E2ETest class, or MobileAppTest or WinAppTest for a mobile or Windows target) while you walk the flow, adding each step to the file as you take it, and run it with dotnet test. To fix a failing NUnit test, open_session {test: "Namespace.Class.Method"} runs it from the config's testAssembly in a session and stops on the screen where it failed. Resources e2e://guide and e2e://guide/{topic} hold the guides.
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
                LoadConfig = options.LoadConfig ?? (path => Task.Run(() => E2EConfig.Load(path))),
                LocateConfig = configPath =>
                    Config.LocateProjectConfig(options.Cwd, configPath ?? options.ConfigPath, SessionGateway.Mcp),
                LoadEngineConfig = session =>
                    Task.Run(() =>
                        Config.LoadEngineConfig(options.Cwd, options.ConfigPath, session, SessionGateway.Mcp)
                    ),
                Headed = options.Headed,
                DefaultTarget = options.Target,
                MaxSessions = options.MaxSessions,
                Secrets = options.Secrets,
                WithholdOutput = options.Output is { } output
                    ? load => output.WithholdDuringAsync(load)
                    : static load => load(),
                TrackWork = options.Output is { } trackedOutput ? trackedOutput.TrackWork : null,
                Log = (level, message) => Log(server, options, ParseLevel(level), message),
            }
        );
        var specs = McpTools.McpToolSpecs(host);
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
        var stdin = new EndOfInputStream(options.Stdin);
        var transport = new StreamServerTransport(stdin, options.Stdout, "e2e");
        server = McpServer.Create(transport, serverOptions);
        var running = server.RunAsync(cancellationToken);
        Log(server, options, LoggingLevel.Info, "e2e mcp " + options.Version + " serving " + options.Cwd);
        try
        {
            // A blocking read on stdin ignores the token, so a signal stops the wait rather than the read.
            // The protocol task also waits for the handlers in flight, and an open_session that is still starting services is one: the end of
            // stdin closes the sessions, which is what cancels it.
            var ended = await Task.WhenAny(running, stdin.Ended).WaitAsync(cancellationToken).ConfigureAwait(false);
            if (ended == running)
            {
                await running.ConfigureAwait(false);
            }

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

    /// <summary>A stream that says when its reader reached the end: the client closed its end of stdin. .NET-only: the SDK's protocol task ends only after the handlers in flight do.</summary>
    private sealed class EndOfInputStream(Stream inner) : Stream
    {
        private readonly TaskCompletionSource _ended = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Ended => _ended.Task;

        public override bool CanRead => inner.CanRead;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) =>
            Seen(inner.Read(buffer, offset, count), count);

        public override int Read(Span<byte> buffer) => Seen(inner.Read(buffer), buffer.Length);

        public override async Task<int> ReadAsync(
            byte[] buffer,
            int offset,
            int count,
            CancellationToken cancellationToken
        ) =>
            Seen(await inner.ReadAsync(buffer.AsMemory(offset, count), cancellationToken).ConfigureAwait(false), count);

        public override async ValueTask<int> ReadAsync(
            Memory<byte> buffer,
            CancellationToken cancellationToken = default
        ) => Seen(await inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false), buffer.Length);

        public override void Flush() { }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
            }

            base.Dispose(disposing);
        }

        private int Seen(int read, int requested)
        {
            if (read == 0 && requested > 0)
            {
                _ended.TrySetResult();
            }

            return read;
        }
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
            Annotations = new ToolAnnotations { ReadOnlyHint = spec.ReadOnly, OpenWorldHint = spec.OpenWorld },
        };
    }

    /// <summary>
    /// Checks the arguments against the tool's closed schema, then runs it. A refusal or a failure is an error
    /// result the agent can react to. Only a tool the server does not have is a protocol error, as upstream.
    /// </summary>
    private static async ValueTask<CallToolResult> CallAsync(
        IReadOnlyList<McpToolSpec> specs,
        CallToolRequestParams? request,
        SessionOutput? output,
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
