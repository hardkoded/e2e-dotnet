// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Cli.Session.Daemon;
using E2E.Cli.SessionTools;
using E2E.Internal;

namespace E2E.Cli.Session;

/// <summary>
/// The <c>e2e session</c> CLI command (<c>open</c>, <c>list</c>, <c>tools</c>, <c>call</c>, <c>close</c>, and hidden
/// <c>__serve</c>). Upstream's <c>cli/session-command.ts</c> and <c>cli/session.ts</c>.
/// </summary>
internal static class SessionCommand
{
    private const int CloseAllReplyTimeoutMs = 30_000;

    private const string Usage = """
        Usage: e2e session <command> [options]

        Commands:
          open    Open a live session on a target or an engine package
          list    List currently open sessions
          tools   List tools for an open session or inspect one tool schema
          call    Run one tool in an open session
          close   Close one session or every open session

        Open a live app session in a background daemon, inspect the tools available for its config and engine, invoke tools one call at a time, and close the session when done.
        """;

    private const string OpenUsage = """
        Usage: e2e session open [options]

        Start a live session (booting the scope daemon if one is not running) and print the session ID, available tools, and first screen. In a project without an e2e config file, pass --engine with --url or --app.

        Options:
          --config <path>        config file (default: the nearest e2e.config.json)
          --target <name>        target name from the config; required when the config declares several
          --headed               show the UI while the session is open, when the engine supports it
          --path <urlPath>       page to open against the app URL or a device app.linkBase, e.g. /settings
          --test <spec>          run one test first (e.g. Namespace.Class.Method) and stop on the screen where it ended
          --engine <pkg-or-json> only without a config file: engine package name ("@e2e-dev/web") or JSON factory call
          --app <json>           with --engine: target app object as JSON (e.g. '{"url":"http://localhost:3000"}')
          --url <url>            with --engine: shorthand for app.url
          --json                 print the response as JSON
        """;

    private const string ListUsage = """
        Usage: e2e session list [options]

        Show open sessions for the current project or working directory, or across every live daemon with --all.

        Options:
          --config <path>  config file (default: the nearest e2e.config.json)
          --all            list open sessions across all directories on this machine
          --json           print the session list as JSON
        """;

    private const string ToolsUsage = """
        Usage: e2e session tools [tool] [options]

        Print every tool available in the session, or pass a tool name to print its full description and JSON Schema.

        Options:
          --session <id>   session ID from e2e session open; optional while one session is open
          --config <path>  config file (default: the nearest e2e.config.json)
          --json           print the tool catalog or contract as JSON
        """;

    private const string CallUsage = """
        Usage: e2e session call <tool> [args] [options]

        Validate arguments against the tool schema, run the tool inside the live session, and print its redacted result.

        Options:
          --session <id>         session ID from e2e session open; optional while one session is open
          --config <path>        config file (default: the nearest e2e.config.json)
          --file <field=path>    read UTF-8 text from path (or "-" for stdin) into args.<field>; repeatable
          --out <path>           file path to save an inline image returned by the tool (e.g. screenshot)
          --json                 print the tool result as JSON
        """;

    private const string CloseUsage = """
        Usage: e2e session close [options]

        Close a session, or every open session with --all, which stops the daemon.

        Options:
          --session <id>   session ID from e2e session open; optional while one session is open
          --config <path>  config file (default: the nearest e2e.config.json)
          --all            close every open session and stop the daemon
          --json           print the response as JSON
        """;

    private const string ServeUsage = """
        Usage: e2e session __serve --scope <path> [--log <path>] [--config <path>]

        Hidden entry point run by the detached background session daemon.
        """;

    private static string Version => ModelHttp.PackageVersion();

    /// <summary>Runs one <c>e2e session</c> command and returns its exit code.</summary>
    public static async Task<int> RunAsync(
        string[] args,
        TextWriter stdout,
        TextWriter stderr,
        TextReader stdin,
        bool interactive,
        CancellationToken cancellationToken,
        string? cwd
    )
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(stdout);
        ArgumentNullException.ThrowIfNull(stderr);
        ArgumentNullException.ThrowIfNull(stdin);
        if (args.Length == 0)
        {
            await stderr.WriteLineAsync(Usage).ConfigureAwait(false);
            return 1;
        }

        if (args[0] is "-h" or "--help" or "help")
        {
            await stdout.WriteLineAsync(Usage).ConfigureAwait(false);
            return 0;
        }

        var command = args[0];
        var rest = args.Skip(1).ToArray();
        var json = HasJson(rest);
        if (rest.Contains("--help") || rest.Contains("-h"))
        {
            var help = command switch
            {
                "open" => OpenUsage,
                "list" => ListUsage,
                "tools" => ToolsUsage,
                "call" => CallUsage,
                "close" => CloseUsage,
                "__serve" => ServeUsage,
                _ => Usage,
            };
            await stdout.WriteLineAsync(help).ConfigureAwait(false);
            return 0;
        }

        var working = Path.GetFullPath(cwd ?? Environment.CurrentDirectory);
        try
        {
            return command switch
            {
                "open" => await OpenAsync(rest, stdout, stderr, working, json, interactive, cancellationToken)
                    .ConfigureAwait(false),
                "list" => await ListAsync(rest, stdout, stderr, working, json, interactive, cancellationToken)
                    .ConfigureAwait(false),
                "tools" => await ToolsAsync(rest, stdout, stderr, working, json, cancellationToken)
                    .ConfigureAwait(false),
                "call" => await CallAsync(rest, stdout, stderr, stdin, working, json, cancellationToken)
                    .ConfigureAwait(false),
                "close" => await CloseAsync(rest, stdout, stderr, working, json, cancellationToken)
                    .ConfigureAwait(false),
                "__serve" => await ServeAsync(rest, stdout, stderr, working, cancellationToken).ConfigureAwait(false),
                _ => throw new UsageException("unknown command '" + command + "'"),
            };
        }
        catch (UsageException error)
        {
            return await WriteUsageErrorAsync(stdout, stderr, json, error.Message).ConfigureAwait(false);
        }
    }

    private static bool HasJson(string[] args)
    {
        foreach (var arg in args)
        {
            if (arg == "--")
            {
                break;
            }

            if (arg == "--json")
            {
                return true;
            }
        }

        return false;
    }

    private sealed class UsageException(string message) : Exception(message);

    private static async Task<int> WriteUsageErrorAsync(
        TextWriter stdout,
        TextWriter stderr,
        bool json,
        string diagnostic
    )
    {
        var message = Secrecy.RedactError(diagnostic.Trim());
        if (message.StartsWith("error: ", StringComparison.Ordinal))
        {
            message = message["error: ".Length..];
        }

        if (json)
        {
            var obj = new JsonObject
            {
                ["ok"] = false,
                ["code"] = "INVALID_ARGUMENT",
                ["category"] = "configuration",
                ["message"] = message,
            };
            await WriteJsonAsync(stdout, obj).ConfigureAwait(false);
        }
        else
        {
            await stderr.WriteLineAsync(message).ConfigureAwait(false);
        }

        return 2;
    }

    private static async Task WriteJsonAsync(TextWriter stdout, JsonObject value)
    {
        await stdout.WriteLineAsync(value.ToJsonString(Tools.Json)).ConfigureAwait(false);
    }

    private static async Task<int> RunSessionCommandAsync(
        bool json,
        TextWriter stdout,
        TextWriter stderr,
        CancellationToken cancellationToken,
        Func<CancellationToken, Task<int>> body
    )
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        using var sigint = PosixSignalRegistration.Create(PosixSignal.SIGINT, context =>
        {
            context.Cancel = true;
            linked.Cancel();
        });
        using var sigterm = PosixSignalRegistration.Create(PosixSignal.SIGTERM, context =>
        {
            context.Cancel = true;
            linked.Cancel();
        });
        try
        {
            return await body(linked.Token).ConfigureAwait(false);
        }
        catch (Exception cause)
        {
            var interrupted = linked.IsCancellationRequested;
            var (code, category, message) =
                interrupted ? ("INTERRUPTED", "interrupted", "interrupted")
                : cause is SessionErrorException sessionError
                    ? (sessionError.Code, sessionError.Category, sessionError.Message)
                : cause is OperationCanceledException ? ("CANCELLED", "infrastructure", "operation cancelled")
                : Classify(cause);
            var redacted = Secrecy.RedactError(message);
            if (json)
            {
                await WriteJsonAsync(
                        stdout,
                        new JsonObject
                        {
                            ["ok"] = false,
                            ["code"] = code,
                            ["category"] = category,
                            ["message"] = redacted,
                        }
                    )
                    .ConfigureAwait(false);
            }
            else
            {
                await stderr.WriteLineAsync(code + ": " + redacted).ConfigureAwait(false);
            }

            return ErrorSerializer.ExitCodeForCategory(category);
        }
    }

    private static (string Code, string Category, string Message) Classify(Exception cause)
    {
        var classified = ErrorSerializer.Classify(cause);
        return (classified.Code, classified.Category, classified.Message);
    }

    private sealed class ParsedFlags
    {
        public List<string> Positional { get; } = [];

        public Dictionary<string, string> Values { get; } = new(StringComparer.Ordinal);

        public Dictionary<string, bool> Switches { get; } = new(StringComparer.Ordinal);

        public Dictionary<string, List<string>> Lists { get; } = new(StringComparer.Ordinal);
    }

    private sealed record FlagSpec(string Name, bool TakesValue, string Display, bool Repeatable = false);

    private static ParsedFlags ParseFlags(string[] args, params FlagSpec[] specs)
    {
        var byName = specs.ToDictionary(spec => spec.Name, StringComparer.Ordinal);
        var parsed = new ParsedFlags();
        var afterDoubleDash = false;
        for (var index = 0; index < args.Length; index++)
        {
            var token = args[index];
            if (afterDoubleDash)
            {
                parsed.Positional.Add(token);
                continue;
            }

            if (token == "--")
            {
                afterDoubleDash = true;
                continue;
            }

            if (token == "-")
            {
                parsed.Positional.Add(token);
                continue;
            }

            if (token.StartsWith("--", StringComparison.Ordinal))
            {
                var eq = token.IndexOf('=', StringComparison.Ordinal);
                var name = eq == -1 ? token : token[..eq];
                var inlineValue = eq == -1 ? null : token[(eq + 1)..];
                if (!byName.TryGetValue(name, out var spec))
                {
                    throw new UsageException("unknown option '" + name + "'");
                }

                if (!spec.TakesValue)
                {
                    if (inlineValue is not null)
                    {
                        throw new UsageException("option '" + spec.Display + "' does not take an argument");
                    }

                    parsed.Switches[spec.Name] = true;
                    continue;
                }

                string value;
                if (inlineValue is not null)
                {
                    value = inlineValue;
                }
                else if (index + 1 < args.Length)
                {
                    value = args[++index];
                }
                else
                {
                    throw new UsageException("option '" + spec.Display + "' argument missing");
                }

                if (spec.Repeatable)
                {
                    if (!parsed.Lists.TryGetValue(spec.Name, out var list))
                    {
                        list = [];
                        parsed.Lists[spec.Name] = list;
                    }

                    list.Add(value);
                }
                else
                {
                    parsed.Values[spec.Name] = value;
                }

                continue;
            }

            if (token.StartsWith('-') && token.Length > 1)
            {
                throw new UsageException("unknown option '" + token + "'");
            }

            parsed.Positional.Add(token);
        }

        return parsed;
    }

    private static void RequireNonEmpty(string label, string? value)
    {
        if (value is not null && value.Trim().Length == 0)
        {
            throw new ConfigurationException("INVALID_ARGUMENT", label + " must not be empty");
        }
    }

    private static async Task<int> OpenAsync(
        string[] args,
        TextWriter stdout,
        TextWriter stderr,
        string cwd,
        bool json,
        bool interactive,
        CancellationToken cancellationToken
    )
    {
        var parsed = ParseFlags(
            args,
            new FlagSpec("--config", true, "--config <path>"),
            new FlagSpec("--target", true, "--target <name>"),
            new FlagSpec("--headed", false, "--headed"),
            new FlagSpec("--path", true, "--path <urlPath>"),
            new FlagSpec("--test", true, "--test <spec>"),
            new FlagSpec("--engine", true, "--engine <pkg-or-json>"),
            new FlagSpec("--app", true, "--app <json>"),
            new FlagSpec("--url", true, "--url <url>"),
            new FlagSpec("--json", false, "--json")
        );
        if (parsed.Positional.Count > 0)
        {
            throw new UsageException("unexpected argument '" + parsed.Positional[0] + "'");
        }

        return await RunSessionCommandAsync(json, stdout, stderr, cancellationToken, async signal =>
            {
                var engineRaw = Value(parsed, "--engine");
                var url = Value(parsed, "--url");
                var appRaw = Value(parsed, "--app");
                var config = Value(parsed, "--config");
                var target = Value(parsed, "--target");
                var path = Value(parsed, "--path");
                var test = Value(parsed, "--test");
                if (url is not null && engineRaw is null)
                {
                    throw new ConfigurationException("INVALID_ARGUMENT", "e2e session open: --url requires --engine");
                }

                var engine = engineRaw is null ? null : SessionArgs.ParseEngineOption(engineRaw);
                var app = SessionArgs.ParseAppOptions(appRaw, url, cwd);
                var resolvedConfig = config is null ? null : Path.GetFullPath(config, cwd);
                var openOptions = new OpenSessionOptions
                {
                    Target = target,
                    Config = resolvedConfig,
                    Headed = parsed.Switches.ContainsKey("--headed") ? true : null,
                    Path = path,
                    Test = test,
                    Engine = engine,
                    App = app,
                };
                var hints = SessionHints.For(SessionGateway.Cli);
                OpenSessionSchema.Validate(openOptions, hints);
                ValidateOpenValues(openOptions, hints);
                if (engine is not null)
                {
                    Config.RefuseEngineWithConfig(cwd, null, SessionGateway.Cli);
                }

                var scopeInfo = DaemonSocket.ResolveSessionScope(cwd, resolvedConfig);
                var options =
                    scopeInfo.ConfigPath is null || resolvedConfig is null
                        ? openOptions
                        : new OpenSessionOptions
                        {
                            Target = openOptions.Target,
                            Config = scopeInfo.ConfigPath,
                            Headed = openOptions.Headed,
                            Path = openOptions.Path,
                            Test = openOptions.Test,
                            Engine = openOptions.Engine,
                            App = openOptions.App,
                        };
                var reply = await DaemonClient
                    .OpenOnDaemonAsync(
                        new OpenOnDaemonOptions
                        {
                            Version = Version,
                            Cwd = cwd,
                            Scope = scopeInfo.Scope,
                            ConfigPath = scopeInfo.ConfigPath,
                            Signal = signal,
                            OnReused = meta =>
                            {
                                if (!json)
                                {
                                    _ = stderr.WriteLineAsync(
                                        $"Using running session daemon (pid {meta.Pid}, started with its initial environment)."
                                    );
                                }
                            },
                            OnNotice = (level, message) =>
                            {
                                if (!json)
                                {
                                    _ = stderr.WriteLineAsync($"[{level}] {message}");
                                }
                            },
                        },
                        options
                    )
                    .ConfigureAwait(false);
                if (json)
                {
                    var data = new JsonObject
                    {
                        ["ok"] = true,
                        ["sessionId"] = reply.SessionId,
                        ["target"] = reply.Target,
                    };
                    if (reply.Platform is not null)
                    {
                        data["platform"] = reply.Platform;
                    }

                    if (reply.Engine is not null)
                    {
                        data["engine"] = new JsonObject
                        {
                            ["name"] = reply.Engine.Name,
                            ["version"] = reply.Engine.Version,
                        };
                    }

                    data["headed"] = reply.Headed;
                    if (reply.OutputDir is not null)
                    {
                        data["outputDir"] = reply.OutputDir;
                    }

                    data["text"] = reply.Text;
                    await WriteJsonAsync(stdout, data).ConfigureAwait(false);
                }
                else
                {
                    await stdout.WriteLineAsync(reply.Text).ConfigureAwait(false);
                }

                return 0;
            })
            .ConfigureAwait(false);
    }

    private static void ValidateOpenValues(OpenSessionOptions options, SessionHints hints)
    {
        void Check(string name, string? value)
        {
            if (value is not null && value.Trim().Length == 0)
            {
                throw new ConfigurationException(
                    "INVALID_ARGUMENT",
                    hints.OpenName + ": " + name + ": Too small: expected string to have >=1 characters"
                );
            }
        }

        Check("target", options.Target);
        Check("config", options.Config);
        Check("path", options.Path);
        Check("test", options.Test);
        if (options.App is { ValueKind: JsonValueKind.Object } app && app.TryGetProperty("url", out var url))
        {
            if (url.ValueKind == JsonValueKind.String && url.GetString()!.Length == 0)
            {
                throw new ConfigurationException(
                    "INVALID_ARGUMENT",
                    hints.OpenName + ": app.url: Too small: expected string to have >=1 characters"
                );
            }
        }
    }

    private static string? Value(ParsedFlags parsed, string name) =>
        parsed.Values.TryGetValue(name, out var value) ? value : null;

    private static async Task<int> ListAsync(
        string[] args,
        TextWriter stdout,
        TextWriter stderr,
        string cwd,
        bool json,
        bool interactive,
        CancellationToken cancellationToken
    )
    {
        var parsed = ParseFlags(
            args,
            new FlagSpec("--config", true, "--config <path>"),
            new FlagSpec("--all", false, "--all"),
            new FlagSpec("--json", false, "--json")
        );
        if (parsed.Positional.Count > 0)
        {
            throw new UsageException("unexpected argument '" + parsed.Positional[0] + "'");
        }

        var config = Value(parsed, "--config");
        var all = parsed.Switches.ContainsKey("--all");
        if (all && config is not null)
        {
            throw new UsageException("option '--config <path>' cannot be used with option '--all'");
        }

        return await RunSessionCommandAsync(json, stdout, stderr, cancellationToken, async signal =>
            {
                IReadOnlyList<ListedSession> sessions;
                IReadOnlyList<SkippedDaemon> skipped = [];
                if (all)
                {
                    var result = await DaemonClient.ListAllSessionsAsync(Version, null, signal).ConfigureAwait(false);
                    sessions = result.Sessions;
                    skipped = result.Skipped;
                }
                else
                {
                    var meta = await DaemonClient
                        .ResolveLiveDaemonAsync(cwd, Version, config, null, null, signal)
                        .ConfigureAwait(false);
                    sessions = meta is null
                        ? []
                        : await DaemonClient.ListDaemonSessionsAsync(meta, Version, signal).ConfigureAwait(false);
                }

                if (json)
                {
                    var data = new JsonObject
                    {
                        ["ok"] = true,
                        ["sessions"] = new JsonArray([.. sessions.Select(SessionToJson)]),
                    };
                    if (skipped.Count > 0)
                    {
                        data["skipped"] = new JsonArray([
                            .. skipped.Select(daemon =>
                                (JsonNode)
                                    new JsonObject
                                    {
                                        ["version"] = daemon.Version,
                                        ["scope"] = daemon.Scope,
                                        ["reason"] = daemon.Reason,
                                    }
                            ),
                        ]);
                    }

                    await WriteJsonAsync(stdout, data).ConfigureAwait(false);
                }
                else
                {
                    await stdout
                        .WriteLineAsync(SessionArgs.FormatSessionTable(sessions, color: interactive, scope: all))
                        .ConfigureAwait(false);
                    foreach (var daemon in skipped)
                    {
                        await stderr
                            .WriteLineAsync(
                                $"Warning: skipped the session daemon for {daemon.Scope} (e2e {daemon.Version}): {daemon.Reason}"
                            )
                            .ConfigureAwait(false);
                    }
                }

                return 0;
            })
            .ConfigureAwait(false);
    }

    private static JsonObject SessionToJson(ListedSession session)
    {
        var obj = new JsonObject
        {
            ["id"] = session.Id,
            ["kind"] = session.Kind,
            ["target"] = session.Target,
        };
        if (session.Platform is not null)
        {
            obj["platform"] = session.Platform;
        }

        if (session.Engine is not null)
        {
            obj["engine"] = new JsonObject { ["name"] = session.Engine.Name, ["version"] = session.Engine.Version };
        }

        obj["headed"] = session.Headed;
        obj["actions"] = session.Actions;
        obj["openedAt"] = session.OpenedAt;
        obj["lastActivityAt"] = session.LastActivityAt;
        if (session.OutputDir is not null)
        {
            obj["outputDir"] = session.OutputDir;
        }

        obj["scope"] = session.Scope;
        return obj;
    }

    private static JsonObject ToolContractToJson(ToolContract tool) =>
        new()
        {
            ["name"] = tool.Name,
            ["description"] = tool.Description,
            ["signature"] = tool.Signature,
            ["readOnly"] = tool.ReadOnly,
            ["project"] = tool.Project,
            ["inputSchema"] = JsonNode.Parse(tool.InputSchema.GetRawText()),
        };

    private static async Task<int> ToolsAsync(
        string[] args,
        TextWriter stdout,
        TextWriter stderr,
        string cwd,
        bool json,
        CancellationToken cancellationToken
    )
    {
        var parsed = ParseFlags(
            args,
            new FlagSpec("--session", true, "--session <id>"),
            new FlagSpec("--config", true, "--config <path>"),
            new FlagSpec("--json", false, "--json")
        );
        if (parsed.Positional.Count > 1)
        {
            throw new UsageException(
                "too many arguments for 'tools'. Expected 1 argument but got " + parsed.Positional.Count + "."
            );
        }

        var tool = parsed.Positional.Count == 1 ? parsed.Positional[0] : null;
        var session = Value(parsed, "--session");
        var config = Value(parsed, "--config");
        return await RunSessionCommandAsync(json, stdout, stderr, cancellationToken, async signal =>
            {
                RequireNonEmpty("--session", session);
                RequireNonEmpty("tool name", tool);
                var meta = await DaemonClient
                    .RequireLiveDaemonAsync(cwd, Version, config, session, null, signal)
                    .ConfigureAwait(false);
                var reply = await DaemonClient
                    .SendDaemonRequestAsync(
                        meta,
                        Version,
                        new ToolsRequest(session, tool),
                        new RequestOptions { Signal = signal }
                    )
                    .ConfigureAwait(false);
                var catalog = ((CatalogReply)reply).Catalog;
                if (json)
                {
                    var data = new JsonObject
                    {
                        ["ok"] = true,
                        ["sessionId"] = catalog.SessionId,
                        ["target"] = catalog.Target,
                    };
                    if (catalog is CatalogInfo.List list)
                    {
                        data["tools"] = new JsonArray([.. list.Tools.Select(ToolContractToJson)]);
                    }
                    else if (catalog is CatalogInfo.Detail detail)
                    {
                        data["tool"] = ToolContractToJson(detail.Tool);
                    }

                    await WriteJsonAsync(stdout, data).ConfigureAwait(false);
                }
                else
                {
                    await stdout.WriteLineAsync(catalog.Text).ConfigureAwait(false);
                }

                return 0;
            })
            .ConfigureAwait(false);
    }

    private static async Task<int> CallAsync(
        string[] args,
        TextWriter stdout,
        TextWriter stderr,
        TextReader stdin,
        string cwd,
        bool json,
        CancellationToken cancellationToken
    )
    {
        var parsed = ParseFlags(
            args,
            new FlagSpec("--session", true, "--session <id>"),
            new FlagSpec("--config", true, "--config <path>"),
            new FlagSpec("--file", true, "--file <field=path>", Repeatable: true),
            new FlagSpec("--out", true, "--out <path>"),
            new FlagSpec("--json", false, "--json")
        );
        if (parsed.Positional.Count == 0)
        {
            throw new UsageException("missing required argument 'tool'");
        }

        if (parsed.Positional.Count > 2)
        {
            throw new UsageException(
                "too many arguments for 'call'. Expected 2 arguments but got " + parsed.Positional.Count + "."
            );
        }

        var tool = parsed.Positional[0];
        var positionalArgs = parsed.Positional.Count > 1 ? parsed.Positional[1] : null;
        var session = Value(parsed, "--session");
        var config = Value(parsed, "--config");
        var outPath = Value(parsed, "--out");
        var files = parsed.Lists.TryGetValue("--file", out var givenFiles) ? givenFiles : [];

        return await RunSessionCommandAsync(json, stdout, stderr, cancellationToken, async signal =>
            {
                RequireNonEmpty("tool name", tool);
                RequireNonEmpty("--session", session);
                RequireNonEmpty("--out", outPath);
                var toolArgs = await SessionArgs
                    .ParseCallArgsAsync(
                        positionalArgs,
                        files,
                        async (filePath, token) =>
                        {
                            var info = new FileInfo(filePath);
                            if (!info.Exists)
                            {
                                throw new IOException("ENOENT: no such file or directory, stat '" + filePath + "'");
                            }

                            if ((info.Attributes & FileAttributes.Directory) != 0)
                            {
                                throw new ConfigurationException(
                                    "INVALID_ARGUMENT",
                                    "--file requires a regular file ("
                                        + filePath
                                        + " is not a regular file); use --file <field>=- to read from stdin"
                                );
                            }

                            return await File.ReadAllTextAsync(filePath, token).ConfigureAwait(false);
                        },
                        async token => await stdin.ReadToEndAsync(token).ConfigureAwait(false),
                        signal
                    )
                    .ConfigureAwait(false);
                var meta = await DaemonClient
                    .RequireLiveDaemonAsync(cwd, Version, config, session, null, signal)
                    .ConfigureAwait(false);
                var reply = (CalledReply)
                    await DaemonClient
                        .SendDaemonRequestAsync(
                            meta,
                            Version,
                            new CallRequest(session, tool, toolArgs),
                            new RequestOptions { Signal = signal }
                        )
                        .ConfigureAwait(false);

                string? fallbackDir = null;
                string ResolveFallbackDir() => fallbackDir ??= DaemonSocket.EnsureSessionDir();
                var imageParts = reply.Content.Count(part => part.Type == "image");
                var imageIndex = 0;
                Exception? saveError = null;
                var textLines = new List<string>();
                var jsonContent = new JsonArray();
                foreach (var part in reply.Content)
                {
                    if (part.Type == "text")
                    {
                        var text = part.Text ?? "";
                        textLines.Add(text);
                        jsonContent.Add(new JsonObject { ["type"] = "text", ["text"] = text });
                    }
                    else
                    {
                        SavedImage saved;
                        try
                        {
                            var needsFallback = outPath is null && reply.OutputDir is null;
                            saved = SessionArgs.SaveImagePart(
                                part,
                                outPath,
                                imageIndex++,
                                imageParts,
                                reply.SessionId,
                                reply.OutputDir,
                                needsFallback ? ResolveFallbackDir() : "",
                                cwd
                            );
                        }
                        catch (Exception cause)
                        {
                            saveError ??= cause;
                            textLines.Add(Secrecy.RedactError(Tools.CodedMessage(cause)));
                            continue;
                        }

                        var displaySaved = saved with { Path = Secrecy.RedactError(saved.Path) };
                        textLines.Add(SessionArgs.FormatSavedImageLine(displaySaved));
                        jsonContent.Add(
                            new JsonObject
                            {
                                ["type"] = "image",
                                ["mimeType"] = displaySaved.MimeType,
                                ["path"] = displaySaved.Path,
                                ["bytes"] = displaySaved.Bytes,
                            }
                        );
                    }
                }

                (string Code, string Category)? failure = null;
                if (reply.IsError == true)
                {
                    failure = (reply.ErrorCode ?? "ERROR", reply.ErrorCategory ?? "test");
                }
                else if (saveError is not null)
                {
                    var classified = Classify(saveError);
                    failure = (classified.Code, classified.Category);
                }
                if (json && failure is { } failed)
                {
                    await WriteJsonAsync(
                            stdout,
                            new JsonObject
                            {
                                ["ok"] = false,
                                ["code"] = failed.Code,
                                ["category"] = failed.Category,
                                ["message"] = textLines.Count > 0 ? string.Join('\n', textLines) : "tool call failed",
                                ["sessionId"] = reply.SessionId,
                                ["content"] = jsonContent.DeepClone(),
                            }
                        )
                        .ConfigureAwait(false);
                }
                else if (json)
                {
                    await WriteJsonAsync(
                            stdout,
                            new JsonObject
                            {
                                ["ok"] = true,
                                ["sessionId"] = reply.SessionId,
                                ["content"] = jsonContent.DeepClone(),
                            }
                        )
                        .ConfigureAwait(false);
                }
                else if (textLines.Count > 0)
                {
                    var stream = failure is not null ? stderr : stdout;
                    await stream.WriteLineAsync(string.Join('\n', textLines)).ConfigureAwait(false);
                }

                return failure is { } value ? ErrorSerializer.ExitCodeForCategory(value.Category) : 0;
            })
            .ConfigureAwait(false);
    }

    private static async Task<int> CloseAsync(
        string[] args,
        TextWriter stdout,
        TextWriter stderr,
        string cwd,
        bool json,
        CancellationToken cancellationToken
    )
    {
        var parsed = ParseFlags(
            args,
            new FlagSpec("--session", true, "--session <id>"),
            new FlagSpec("--config", true, "--config <path>"),
            new FlagSpec("--all", false, "--all"),
            new FlagSpec("--json", false, "--json")
        );
        if (parsed.Positional.Count > 0)
        {
            throw new UsageException("unexpected argument '" + parsed.Positional[0] + "'");
        }

        var session = Value(parsed, "--session");
        var config = Value(parsed, "--config");
        var all = parsed.Switches.ContainsKey("--all");
        if (all && session is not null)
        {
            throw new UsageException("option '--session <id>' cannot be used with option '--all'");
        }

        return await RunSessionCommandAsync(json, stdout, stderr, cancellationToken, async signal =>
            {
                RequireNonEmpty("--session", session);
                var meta = await DaemonClient
                    .ResolveLiveDaemonAsync(cwd, Version, config, session, null, signal)
                    .ConfigureAwait(false);
                if (meta is null)
                {
                    if (session is not null)
                    {
                        throw new ConfigurationException(
                            "NO_SESSION",
                            "session \"" + session + "\" is not open; no matching session daemon is running"
                        );
                    }

                    const string text = "No session is open.";
                    if (json)
                    {
                        await WriteJsonAsync(
                                stdout,
                                new JsonObject
                                {
                                    ["ok"] = true,
                                    ["closed"] = false,
                                    ["text"] = text,
                                }
                            )
                            .ConfigureAwait(false);
                    }
                    else
                    {
                        await stdout.WriteLineAsync(text).ConfigureAwait(false);
                    }

                    return 0;
                }

                var reply = (ClosedReply)
                    await DaemonClient
                        .SendDaemonRequestAsync(
                            meta,
                            Version,
                            new CloseRequest(session, all),
                            new RequestOptions { Signal = signal, ReplyTimeoutMs = all ? CloseAllReplyTimeoutMs : null }
                        )
                        .ConfigureAwait(false);
                if (json)
                {
                    await WriteJsonAsync(
                            stdout,
                            new JsonObject
                            {
                                ["ok"] = true,
                                ["closed"] = reply.Closed,
                                ["text"] = reply.Text,
                            }
                        )
                        .ConfigureAwait(false);
                }
                else
                {
                    await stdout.WriteLineAsync(reply.Text).ConfigureAwait(false);
                }

                return 0;
            })
            .ConfigureAwait(false);
    }

    private static async Task<int> ServeAsync(
        string[] args,
        TextWriter stdout,
        TextWriter stderr,
        string cwd,
        CancellationToken cancellationToken
    )
    {
        var parsed = ParseFlags(
            args,
            new FlagSpec("--scope", true, "--scope <path>"),
            new FlagSpec("--log", true, "--log <path>"),
            new FlagSpec("--config", true, "--config <path>")
        );
        var scope = Value(parsed, "--scope");
        if (scope is null || scope.Trim().Length == 0)
        {
            throw new UsageException("required option '--scope <path>' not specified");
        }

        var log = Value(parsed, "--log");
        var config = Value(parsed, "--config");
        try
        {
            return await SessionDaemon
                .ServeSessionDaemonAsync(
                    new ServeSessionOptions
                    {
                        Cwd = cwd,
                        Scope = scope,
                        ConfigPath = config,
                        Version = Version,
                        LogPath = log,
                        Signal = cancellationToken,
                    }
                )
                .ConfigureAwait(false);
        }
        catch (Exception cause)
        {
            var (_, category, message) = Classify(cause);
            var line = "e2e session: " + Secrecy.RedactError(message) + "\n";
            if (log is not null)
            {
                try
                {
                    var logOptions = new FileStreamOptions
                    {
                        Mode = FileMode.Append,
                        Access = FileAccess.Write,
                        Share = FileShare.ReadWrite,
                    };
                    if (!OperatingSystem.IsWindows())
                    {
                        logOptions.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
                    }

                    using var stream = new FileStream(log, logOptions);
                    using var writer = new StreamWriter(stream);
                    await writer.WriteAsync(line).ConfigureAwait(false);
                }
#pragma warning disable CA1031 // Falling back to stderr is what the log write failing leaves.
                catch (Exception)
#pragma warning restore CA1031
                {
                    await stderr.WriteAsync(line).ConfigureAwait(false);
                }
            }
            else
            {
                await stderr.WriteAsync(line).ConfigureAwait(false);
            }

            return ErrorSerializer.ExitCodeForCategory(category);
        }
    }
}
