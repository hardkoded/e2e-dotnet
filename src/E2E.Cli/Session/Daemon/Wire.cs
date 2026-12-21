// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Cli.SessionTools;

namespace E2E.Cli.Session.Daemon;

/// <summary>The protocol version of the session daemon wire; bump only on incompatible changes to the frames (upstream's <c>SESSION_PROTOCOL</c>).</summary>
internal static class SessionProtocol
{
    public const int Version = 1;
}

internal sealed record WireEngine(string Name, string Version);

internal sealed record WireSessionInfo(
    string Id,
    string Kind,
    string Target,
    string? Platform,
    WireEngine? Engine,
    bool Headed,
    int Actions,
    string OpenedAt,
    string LastActivityAt,
    string? OutputDir
);

internal sealed record WireContentPart(string Type, string? Text, string? Data, string? MimeType);

internal abstract record DaemonRequest(string Type);

internal sealed record OpenRequest(OpenSessionOptions Options) : DaemonRequest("open");

internal sealed record ListRequest() : DaemonRequest("list");

internal sealed record ToolsRequest(string? Session, string? Tool) : DaemonRequest("tools");

internal sealed record CallRequest(string? Session, string Tool, JsonObject Args) : DaemonRequest("call");

internal sealed record CloseRequest(string? Session, bool All) : DaemonRequest("close");

internal sealed record ClientEnvelope(int Protocol, string Version, string Token, DaemonRequest Request);

internal abstract record DaemonReply;

internal sealed record AcceptedReply : DaemonReply;

internal sealed record NoticeReply(string Level, string Message) : DaemonReply;

internal sealed record OpenedReply(
    string SessionId,
    string Target,
    string? Platform,
    WireEngine? Engine,
    bool Headed,
    string? OutputDir,
    string Text
) : DaemonReply;

internal sealed record SessionsReply(string Scope, IReadOnlyList<WireSessionInfo> Sessions) : DaemonReply;

internal sealed record CatalogReply(CatalogInfo Catalog) : DaemonReply;

internal sealed record CalledReply(
    string SessionId,
    string? OutputDir,
    string? ErrorCode,
    string? ErrorCategory,
    IReadOnlyList<WireContentPart> Content,
    bool? IsError
) : DaemonReply;

internal sealed record ClosedReply(bool Closed, string Text) : DaemonReply;

internal sealed record ErrorReply(string Category, string Code, string Message, bool Stopping = false) : DaemonReply;

/// <summary>
/// Line-delimited JSON protocol between the <c>e2e session</c> CLI client and its detached background daemon (upstream's
/// <c>session/daemon/wire.ts</c>). One command per authenticated connection: the client sends one envelope, the daemon replies
/// <c>accepted</c>, streams optional <c>notice</c> frames, and sends one terminal reply.
/// </summary>
internal static class Wire
{
    private static readonly HashSet<string> Categories = new(
        ["test", "configuration", "infrastructure", "interrupted", "internal"],
        StringComparer.Ordinal
    );

    private static readonly HashSet<string> Levels = new(["info", "warning", "error"], StringComparer.Ordinal);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string Encode(ClientEnvelope envelope)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        var request = new JsonObject { ["type"] = envelope.Request.Type };
        switch (envelope.Request)
        {
            case OpenRequest open:
                request["options"] = OptionsToJson(open.Options);
                break;
            case ListRequest:
                break;
            case ToolsRequest tools:
                if (tools.Session is not null)
                {
                    request["session"] = tools.Session;
                }

                if (tools.Tool is not null)
                {
                    request["tool"] = tools.Tool;
                }

                break;
            case CallRequest call:
                if (call.Session is not null)
                {
                    request["session"] = call.Session;
                }

                request["tool"] = call.Tool;
                request["args"] = call.Args.DeepClone();
                break;
            case CloseRequest close:
                if (close.Session is not null)
                {
                    request["session"] = close.Session;
                }

                if (close.All)
                {
                    request["all"] = true;
                }

                break;
            default:
                throw new InvalidOperationException("unknown daemon request " + envelope.Request.GetType().Name);
        }

        var root = new JsonObject
        {
            ["protocol"] = envelope.Protocol,
            ["version"] = envelope.Version,
            ["token"] = envelope.Token,
            ["request"] = request,
        };
        return root.ToJsonString(Json);
    }

    public static ClientEnvelope? ParseEnvelope(string line)
    {
        try
        {
            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            if (
                !root.TryGetProperty("protocol", out var protocolElement)
                || protocolElement.ValueKind != JsonValueKind.Number
                || !protocolElement.TryGetInt32(out var protocol)
                || protocol <= 0
            )
            {
                return null;
            }

            var version = RequiredString(root, "version", allowEmpty: false);
            var token = RequiredString(root, "token", allowEmpty: false);
            if (version is null || token is null || !root.TryGetProperty("request", out var requestElement))
            {
                return null;
            }

            var request = ParseRequest(requestElement);
            return request is null ? null : new ClientEnvelope(protocol, version, token, request);
        }
        catch (Exception cause)
            when (cause is JsonException or InvalidOperationException or FormatException or KeyNotFoundException)
        {
            return null;
        }
    }

    private static DaemonRequest? ParseRequest(JsonElement request)
    {
        if (request.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var type = RequiredString(request, "type", allowEmpty: false);
        switch (type)
        {
            case "open":
            {
                if (!request.TryGetProperty("options", out var optionsElement))
                {
                    return null;
                }

                var options = OptionsFromJson(optionsElement);
                return options is null ? null : new OpenRequest(options);
            }
            case "list":
                return new ListRequest();
            case "tools":
            {
                var session = OptionalNonEmptyString(request, "session");
                var tool = OptionalNonEmptyString(request, "tool");
                if (WasPresent(request, "session") && session is null)
                {
                    return null;
                }

                if (WasPresent(request, "tool") && tool is null)
                {
                    return null;
                }

                return new ToolsRequest(session, tool);
            }
            case "call":
            {
                var session = OptionalNonEmptyString(request, "session");
                if (WasPresent(request, "session") && session is null)
                {
                    return null;
                }

                var tool = RequiredString(request, "tool", allowEmpty: false);
                if (
                    tool is null
                    || !request.TryGetProperty("args", out var args)
                    || args.ValueKind != JsonValueKind.Object
                )
                {
                    return null;
                }

                return new CallRequest(session, tool, JsonNode.Parse(args.GetRawText())!.AsObject());
            }
            case "close":
            {
                var session = OptionalNonEmptyString(request, "session");
                if (WasPresent(request, "session") && session is null)
                {
                    return null;
                }

                var all = false;
                if (request.TryGetProperty("all", out var allElement))
                {
                    if (allElement.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                    {
                        return null;
                    }

                    all = allElement.GetBoolean();
                }

                return new CloseRequest(session, all);
            }
            default:
                return null;
        }
    }

    private static JsonObject OptionsToJson(OpenSessionOptions options)
    {
        var obj = new JsonObject();
        if (options.Target is not null)
        {
            obj["target"] = options.Target;
        }

        if (options.Config is not null)
        {
            obj["config"] = options.Config;
        }

        if (options.Headed is { } headed)
        {
            obj["headed"] = headed;
        }

        if (options.Path is not null)
        {
            obj["path"] = options.Path;
        }

        if (options.Test is not null)
        {
            obj["test"] = options.Test;
        }

        if (options.Engine is { } engine)
        {
            if (engine.Export is null && engine.Options is null)
            {
                obj["engine"] = engine.Package;
            }
            else
            {
                var engineObject = new JsonObject { ["package"] = engine.Package };
                if (engine.Export is not null)
                {
                    engineObject["export"] = engine.Export;
                }

                if (engine.Options is { } given)
                {
                    engineObject["options"] = JsonNode.Parse(given.GetRawText());
                }

                obj["engine"] = engineObject;
            }
        }

        if (options.App is { } app)
        {
            obj["app"] = JsonNode.Parse(app.GetRawText());
        }

        return obj;
    }

    private static OpenSessionOptions? OptionsFromJson(JsonElement options)
    {
        if (options.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        string? target = null;
        string? config = null;
        bool? headed = null;
        string? test = null;
        string? path = null;
        EngineRef? engine = null;
        JsonElement? app = null;
        foreach (var property in options.EnumerateObject())
        {
            switch (property.Name)
            {
                case "target":
                case "config":
                case "test":
                case "path":
                {
                    if (
                        property.Value.ValueKind != JsonValueKind.String
                        || property.Value.GetString() is not { Length: > 0 } text
                    )
                    {
                        return null;
                    }

                    switch (property.Name)
                    {
                        case "target":
                            target = text;
                            break;
                        case "config":
                            config = text;
                            break;
                        case "test":
                            test = text;
                            break;
                        default:
                            path = text;
                            break;
                    }

                    break;
                }
                case "headed":
                    if (property.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                    {
                        return null;
                    }

                    headed = property.Value.GetBoolean();
                    break;
                case "engine":
                {
                    if (property.Value.ValueKind == JsonValueKind.String)
                    {
                        if (property.Value.GetString() is not { Length: > 0 } package)
                        {
                            return null;
                        }

                        engine = new EngineRef(package);
                        break;
                    }

                    if (property.Value.ValueKind != JsonValueKind.Object)
                    {
                        return null;
                    }

                    string? packageName = null;
                    string? export = null;
                    JsonElement? engineOptions = null;
                    foreach (var engineProperty in property.Value.EnumerateObject())
                    {
                        switch (engineProperty.Name)
                        {
                            case "package":
                                if (
                                    engineProperty.Value.ValueKind != JsonValueKind.String
                                    || engineProperty.Value.GetString() is not { Length: > 0 } givenPackage
                                )
                                {
                                    return null;
                                }

                                packageName = givenPackage;
                                break;
                            case "export":
                                if (
                                    engineProperty.Value.ValueKind != JsonValueKind.String
                                    || engineProperty.Value.GetString() is not { Length: > 0 } givenExport
                                )
                                {
                                    return null;
                                }

                                export = givenExport;
                                break;
                            case "options":
                                if (engineProperty.Value.ValueKind != JsonValueKind.Object)
                                {
                                    return null;
                                }

                                engineOptions = engineProperty.Value.Clone();
                                break;
                            default:
                                return null;
                        }
                    }

                    if (packageName is null)
                    {
                        return null;
                    }

                    engine = new EngineRef(packageName, export, engineOptions);
                    break;
                }
                case "app":
                    if (property.Value.ValueKind != JsonValueKind.Object)
                    {
                        return null;
                    }

                    app = property.Value.Clone();
                    break;
                default:
                    return null;
            }
        }

        return new OpenSessionOptions
        {
            Target = target,
            Config = config,
            Headed = headed,
            Test = test,
            Path = path,
            Engine = engine,
            App = app,
        };
    }

    public static string EncodeReply(DaemonReply reply)
    {
        ArgumentNullException.ThrowIfNull(reply);
        var obj = new JsonObject();
        switch (reply)
        {
            case AcceptedReply:
                obj["type"] = "accepted";
                break;
            case NoticeReply notice:
                obj["type"] = "notice";
                obj["level"] = notice.Level;
                obj["message"] = notice.Message;
                break;
            case OpenedReply opened:
                obj["type"] = "opened";
                obj["sessionId"] = opened.SessionId;
                obj["target"] = opened.Target;
                if (opened.Platform is not null)
                {
                    obj["platform"] = opened.Platform;
                }

                if (opened.Engine is not null)
                {
                    obj["engine"] = EngineToJson(opened.Engine);
                }

                obj["headed"] = opened.Headed;
                if (opened.OutputDir is not null)
                {
                    obj["outputDir"] = opened.OutputDir;
                }

                obj["text"] = opened.Text;
                break;
            case SessionsReply sessions:
                obj["type"] = "sessions";
                obj["scope"] = sessions.Scope;
                obj["sessions"] = new JsonArray([.. sessions.Sessions.Select(SessionInfoToJson)]);
                break;
            case CatalogReply catalog:
                obj["type"] = "catalog";
                obj["catalog"] = CatalogToJson(catalog.Catalog);
                break;
            case CalledReply called:
                obj["type"] = "called";
                obj["sessionId"] = called.SessionId;
                if (called.OutputDir is not null)
                {
                    obj["outputDir"] = called.OutputDir;
                }

                if (called.ErrorCode is not null)
                {
                    obj["errorCode"] = called.ErrorCode;
                }

                if (called.ErrorCategory is not null)
                {
                    obj["errorCategory"] = called.ErrorCategory;
                }

                var resultObject = new JsonObject
                {
                    ["content"] = new JsonArray([
                        .. called.Content.Select(part =>
                            part.Type == "text"
                                ? (JsonNode)new JsonObject { ["type"] = "text", ["text"] = part.Text }
                                : new JsonObject
                                {
                                    ["type"] = "image",
                                    ["data"] = part.Data,
                                    ["mimeType"] = part.MimeType,
                                }
                        ),
                    ]),
                };
                if (called.IsError is { } isError)
                {
                    resultObject["isError"] = isError;
                }

                obj["result"] = resultObject;
                break;
            case ClosedReply closed:
                obj["type"] = "closed";
                obj["closed"] = closed.Closed;
                obj["text"] = closed.Text;
                break;
            case ErrorReply error:
                obj["type"] = "error";
                obj["category"] = error.Category;
                obj["code"] = error.Code;
                obj["message"] = error.Message;
                if (error.Stopping)
                {
                    obj["stopping"] = true;
                }

                break;
            default:
                throw new InvalidOperationException("unknown daemon reply " + reply.GetType().Name);
        }

        return obj.ToJsonString(Json);
    }

    public static DaemonReply? ParseReply(string line)
    {
        try
        {
            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            var type = RequiredString(root, "type", allowEmpty: false);
            switch (type)
            {
                case "accepted":
                    return new AcceptedReply();
                case "notice":
                {
                    var level = RequiredString(root, "level", allowEmpty: false);
                    var message = RequiredString(root, "message", allowEmpty: true);
                    return level is not null && Levels.Contains(level) && message is not null
                        ? new NoticeReply(level, message)
                        : null;
                }
                case "opened":
                {
                    var sessionId = RequiredString(root, "sessionId", allowEmpty: true);
                    var target = RequiredString(root, "target", allowEmpty: true);
                    var text = RequiredString(root, "text", allowEmpty: true);
                    if (sessionId is null || target is null || text is null)
                    {
                        return null;
                    }

                    var platform = OptionalString(root, "platform");
                    if (WasPresent(root, "platform") && platform is null)
                    {
                        return null;
                    }

                    if (!TryBool(root, "headed", out var headed) || !headed.HasValue)
                    {
                        return null;
                    }

                    var outputDir = OptionalString(root, "outputDir");
                    if (WasPresent(root, "outputDir") && outputDir is null)
                    {
                        return null;
                    }

                    var engine = ParseOptionalEngine(root);
                    if (WasPresent(root, "engine") && engine is null)
                    {
                        return null;
                    }

                    return new OpenedReply(sessionId, target, platform, engine, headed.Value, outputDir, text);
                }
                case "sessions":
                {
                    var scope = RequiredString(root, "scope", allowEmpty: true);
                    if (
                        scope is null
                        || !root.TryGetProperty("sessions", out var sessionsElement)
                        || sessionsElement.ValueKind != JsonValueKind.Array
                    )
                    {
                        return null;
                    }

                    var sessions = new List<WireSessionInfo>();
                    foreach (var item in sessionsElement.EnumerateArray())
                    {
                        var info = ParseSessionInfo(item);
                        if (info is null)
                        {
                            return null;
                        }

                        sessions.Add(info);
                    }

                    return new SessionsReply(scope, sessions);
                }
                case "catalog":
                {
                    if (!root.TryGetProperty("catalog", out var catalogElement))
                    {
                        return null;
                    }

                    var catalog = ParseCatalogReply(catalogElement);
                    return catalog is null ? null : new CatalogReply(catalog);
                }
                case "called":
                {
                    var sessionId = RequiredString(root, "sessionId", allowEmpty: true);
                    if (
                        sessionId is null
                        || !root.TryGetProperty("result", out var resultElement)
                        || resultElement.ValueKind != JsonValueKind.Object
                    )
                    {
                        return null;
                    }

                    var outputDir = OptionalString(root, "outputDir");
                    if (WasPresent(root, "outputDir") && outputDir is null)
                    {
                        return null;
                    }

                    var errorCode = OptionalString(root, "errorCode");
                    if (WasPresent(root, "errorCode") && errorCode is null)
                    {
                        return null;
                    }

                    var errorCategory = OptionalString(root, "errorCategory");
                    if (
                        WasPresent(root, "errorCategory")
                        && (errorCategory is null || !Categories.Contains(errorCategory))
                    )
                    {
                        return null;
                    }

                    if (
                        !resultElement.TryGetProperty("content", out var contentElement)
                        || contentElement.ValueKind != JsonValueKind.Array
                    )
                    {
                        return null;
                    }

                    var content = new List<WireContentPart>();
                    foreach (var part in contentElement.EnumerateArray())
                    {
                        var parsed = ParseContentPart(part);
                        if (parsed is null)
                        {
                            return null;
                        }

                        content.Add(parsed);
                    }

                    bool? isError = null;
                    if (resultElement.TryGetProperty("isError", out var isErrorElement))
                    {
                        if (isErrorElement.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                        {
                            return null;
                        }

                        isError = isErrorElement.GetBoolean();
                    }

                    return new CalledReply(sessionId, outputDir, errorCode, errorCategory, content, isError);
                }
                case "closed":
                {
                    if (!TryBool(root, "closed", out var closed) || !closed.HasValue)
                    {
                        return null;
                    }

                    var text = RequiredString(root, "text", allowEmpty: true);
                    return text is null ? null : new ClosedReply(closed.Value, text);
                }
                case "error":
                {
                    var category = RequiredString(root, "category", allowEmpty: false);
                    var code = RequiredString(root, "code", allowEmpty: false);
                    var message = RequiredString(root, "message", allowEmpty: true);
                    if (category is null || !Categories.Contains(category) || code is null || message is null)
                    {
                        return null;
                    }

                    var stopping = false;
                    if (root.TryGetProperty("stopping", out var stoppingElement))
                    {
                        if (stoppingElement.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                        {
                            return null;
                        }

                        stopping = stoppingElement.GetBoolean();
                    }

                    return new ErrorReply(category, code, message, stopping);
                }
                default:
                    return null;
            }
        }
        catch (Exception cause)
            when (cause is JsonException or InvalidOperationException or FormatException or KeyNotFoundException)
        {
            return null;
        }
    }

    private static JsonObject EngineToJson(WireEngine engine) =>
        new() { ["name"] = engine.Name, ["version"] = engine.Version };

    private static JsonObject SessionInfoToJson(WireSessionInfo session)
    {
        var obj = new JsonObject
        {
            ["id"] = session.Id,
            ["kind"] = session.Kind,
            ["target"] = session.Target,
            ["headed"] = session.Headed,
            ["actions"] = session.Actions,
            ["openedAt"] = session.OpenedAt,
            ["lastActivityAt"] = session.LastActivityAt,
        };
        if (session.Platform is not null)
        {
            obj["platform"] = session.Platform;
        }

        if (session.Engine is not null)
        {
            obj["engine"] = EngineToJson(session.Engine);
        }

        if (session.OutputDir is not null)
        {
            obj["outputDir"] = session.OutputDir;
        }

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

    private static JsonObject CatalogToJson(CatalogInfo catalog)
    {
        var obj = new JsonObject
        {
            ["sessionId"] = catalog.SessionId,
            ["target"] = catalog.Target,
            ["text"] = catalog.Text,
        };
        if (catalog is CatalogInfo.List list)
        {
            obj["kind"] = "list";
            obj["tools"] = new JsonArray([.. list.Tools.Select(ToolContractToJson)]);
        }
        else if (catalog is CatalogInfo.Detail detail)
        {
            obj["kind"] = "detail";
            obj["tool"] = ToolContractToJson(detail.Tool);
        }

        return obj;
    }

    private static WireSessionInfo? ParseSessionInfo(JsonElement item)
    {
        if (item.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var id = RequiredString(item, "id", allowEmpty: true);
        var kind = RequiredString(item, "kind", allowEmpty: false);
        var target = RequiredString(item, "target", allowEmpty: true);
        if (id is null || kind is not ("standalone" or "attached") || target is null)
        {
            return null;
        }

        var platform = OptionalString(item, "platform");
        if (WasPresent(item, "platform") && platform is null)
        {
            return null;
        }

        var engine = ParseOptionalEngine(item);
        if (WasPresent(item, "engine") && engine is null)
        {
            return null;
        }

        if (
            !TryBool(item, "headed", out var headed)
            || !headed.HasValue
            || !item.TryGetProperty("actions", out var actionsElement)
            || actionsElement.ValueKind != JsonValueKind.Number
            || !actionsElement.TryGetInt32(out var actions)
            || actions < 0
        )
        {
            return null;
        }

        var openedAt = RequiredString(item, "openedAt", allowEmpty: true);
        var lastActivityAt = RequiredString(item, "lastActivityAt", allowEmpty: true);
        if (openedAt is null || lastActivityAt is null)
        {
            return null;
        }

        var outputDir = OptionalString(item, "outputDir");
        if (WasPresent(item, "outputDir") && outputDir is null)
        {
            return null;
        }

        return new WireSessionInfo(
            id,
            kind,
            target,
            platform,
            engine,
            headed.Value,
            actions,
            openedAt,
            lastActivityAt,
            outputDir
        );
    }

    private static WireEngine? ParseOptionalEngine(JsonElement obj)
    {
        if (!obj.TryGetProperty("engine", out var engine))
        {
            return null;
        }

        if (engine.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var name = RequiredString(engine, "name", allowEmpty: true);
        var version = RequiredString(engine, "version", allowEmpty: true);
        return name is not null && version is not null ? new WireEngine(name, version) : null;
    }

    private static CatalogInfo? ParseCatalogReply(JsonElement catalog)
    {
        if (catalog.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var kind = RequiredString(catalog, "kind", allowEmpty: false);
        var sessionId = RequiredString(catalog, "sessionId", allowEmpty: true);
        var target = RequiredString(catalog, "target", allowEmpty: true);
        var text = RequiredString(catalog, "text", allowEmpty: true);
        if (sessionId is null || target is null || text is null)
        {
            return null;
        }

        switch (kind)
        {
            case "list":
            {
                if (
                    !catalog.TryGetProperty("tools", out var toolsElement)
                    || toolsElement.ValueKind != JsonValueKind.Array
                )
                {
                    return null;
                }

                var tools = new List<ToolContract>();
                foreach (var tool in toolsElement.EnumerateArray())
                {
                    var contract = ParseToolContract(tool);
                    if (contract is null)
                    {
                        return null;
                    }

                    tools.Add(contract);
                }

                return new CatalogInfo.List(sessionId, target, text, tools);
            }
            case "detail":
            {
                if (!catalog.TryGetProperty("tool", out var toolElement))
                {
                    return null;
                }

                var tool = ParseToolContract(toolElement);
                return tool is null ? null : new CatalogInfo.Detail(sessionId, target, text, tool);
            }
            default:
                return null;
        }
    }

    private static ToolContract? ParseToolContract(JsonElement tool)
    {
        if (tool.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var name = RequiredString(tool, "name", allowEmpty: true);
        var description = RequiredString(tool, "description", allowEmpty: true);
        var signature = RequiredString(tool, "signature", allowEmpty: true);
        if (name is null || description is null || signature is null)
        {
            return null;
        }

        if (
            !TryBool(tool, "readOnly", out var readOnly)
            || !readOnly.HasValue
            || !TryBool(tool, "project", out var project)
            || !project.HasValue
            || !tool.TryGetProperty("inputSchema", out var schema)
            || schema.ValueKind != JsonValueKind.Object
        )
        {
            return null;
        }

        return new ToolContract(name, description, signature, readOnly.Value, project.Value, schema.Clone());
    }

    private static WireContentPart? ParseContentPart(JsonElement part)
    {
        if (part.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var type = RequiredString(part, "type", allowEmpty: false);
        switch (type)
        {
            case "text":
            {
                var text = RequiredString(part, "text", allowEmpty: true);
                return text is null ? null : new WireContentPart("text", text, null, null);
            }
            case "image":
            {
                var data = RequiredString(part, "data", allowEmpty: true);
                var mimeType = RequiredString(part, "mimeType", allowEmpty: true);
                return data is null || mimeType is null ? null : new WireContentPart("image", null, data, mimeType);
            }
            default:
                return null;
        }
    }

    private static string? RequiredString(JsonElement obj, string name, bool allowEmpty)
    {
        if (!obj.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        var text = value.GetString();
        return text is null || (!allowEmpty && text.Length == 0) ? null : text;
    }

    private static string? OptionalString(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static string? OptionalNonEmptyString(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.String
        && value.GetString() is { Length: > 0 } text
            ? text
            : null;

    private static bool WasPresent(JsonElement obj, string name) => obj.TryGetProperty(name, out _);

    private static bool TryBool(JsonElement obj, string name, out bool? value)
    {
        value = null;
        if (!obj.TryGetProperty(name, out var element))
        {
            return true;
        }

        if (element.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            return false;
        }

        value = element.GetBoolean();
        return true;
    }
}
