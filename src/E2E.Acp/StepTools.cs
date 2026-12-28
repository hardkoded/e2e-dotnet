// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using E2E.Engine;
using Json.Schema;

namespace E2E.Acp;

/// <summary>
/// The tools a session offers (upstream's <c>tools.ts</c>): the built-in agent's action tools (<see cref="AgentTools.CreateGrammarTools"/>)
/// and its verdict tool (<see cref="AgentTools.CreateVerdictTool"/>). An ACP
/// session lists its tools once, while e2e builds them per step, so the session lists them from its first step and each call runs the
/// active step's own tool of that name. Every action goes through the step's actions, where the runner authorizes, counts, and records it,
/// so steps replay from the cache as the built-in agent's do.
/// </summary>
internal static class StepTools
{
    // Upstream's TYPE_SECRET: the session lists the tool once, for every step, so the description sends the agent to the step message.
    private const string TypeSecret =
        "Fill one declared secret into an input by its name; the plaintext never passes through you. A password fills only a password field; a generic-secret fills any editable input. The step message lists the secrets it declares.";

    private const string StepEnded = "The step has ended. Wait for the next instruction.";

    /// <summary>Upstream's <c>VERIFY_WHEN_RECORDED</c>, named apart from <see cref="VerifyWhenRecorded"/>.</summary>
    private const string VerifyWhenRecordedLead =
        "Leave out unless the step's message says the step is recorded for replay: any other step ignores it. On a recorded step:";

    /// <summary>The session's tools, listed from its first step. Upstream's <c>stepTools</c>.</summary>
    public static IReadOnlyList<ServedTool> Create(
        StepSlot slot,
        StepExecutorContext first,
        IReadOnlyDictionary<string, AgentTool> offered
    )
    {
        var tools = new List<ServedTool>();
        // The tools an assertion offers change nothing in the app (upstream's `name in readOnlyTools`); the listing is of an act's, the widest.
        var readOnlyTools = AgentTools
            .CreateGrammarTools(first, new GrammarToolsOptions { Kind = ExecutorStepKind.Assert, VerifyOnly = false })
            .Select(tool => tool.Definition.Name)
            .ToHashSet(StringComparer.Ordinal);
        var widest = new GrammarToolsOptions
        {
            Kind = ExecutorStepKind.Act,
            Secrets = [new ExecutorSecret("secret", "password")],
            InputParams = [],
            VerifyOnly = false,
        };
        var actions = AgentTools.CreateGrammarTools(first, widest);
        foreach (var listed in actions)
        {
            var name = listed.Definition.Name;
            var readOnly = readOnlyTools.Contains(name);
            var verifies = name is "observe" or "screenshot";
            tools.Add(
                new ServedTool(
                    name,
                    () => Redact(first, name == "type_secret" ? TypeSecret : listed.Definition.Description),
                    ListedSchema(name, listed.Definition.Parameters, first),
                    readOnly,
                    true,
                    (arguments, token) => GuardedAsync(slot, name, async active =>
                        {
                            if (!readOnly && active.Context.Step.Kind == ExecutorStepKind.Assert)
                            {
                                throw new InvalidOperationException(
                                    "this step is an assertion: read the screen and conclude, do not change it"
                                );
                            }

                            RefuseWhenVerifyOnly(active, verifies);

                            // One action at a time, in the order they arrived, as the runner's queue runs them: a call batched behind the verdict meets it.
                            await active.Gate.WaitAsync(token).ConfigureAwait(false);
                            try
                            {
                                return ResultOf(
                                    await RunAsync(
                                            active,
                                            name,
                                            ValidatedFor(active, name, listed.Definition.Parameters, arguments),
                                            token
                                        )
                                        .ConfigureAwait(false)
                                );
                            }
                            finally
                            {
                                active.Gate.Release();
                            }
                        })
                )
            );
        }

        var reserved = actions
            .Select(tool => tool.Definition.Name)
            .Append(VerdictTool.Name)
            .ToHashSet(StringComparer.Ordinal);
        foreach (var name in offered.Keys.Where(reserved.Contains))
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"the {name} tool name is reserved for the agent's own tools"
            );
        }

        foreach (var (name, defined) in offered)
        {
            // Scoped to another platform: no step of this attempt gets it.
            if (!defined.AppliesTo(first.Target.Platform))
            {
                continue;
            }

            if (Unlistable(defined.InputSchema) is { } unlisted)
            {
                throw new ConfigurationException(
                    "INVALID_CONFIG",
                    $"the {name} tool cannot be listed to an ACP agent: {unlisted}"
                );
            }
        }

        foreach (var project in AgentTools.CreateProjectTools(first, offered, widest))
        {
            var name = project.Definition.Name;
            var readOnly = !offered[name].Mutates;
            tools.Add(
                new ServedTool(
                    name,
                    () => Redact(first, project.Definition.Description),
                    ListedSchema(name, project.Definition.Parameters, first),
                    readOnly,
                    true,
                    (arguments, token) => GuardedAsync(slot, name, async active =>
                        {
                            if (!readOnly && active.Context.Step.Kind == ExecutorStepKind.Assert)
                            {
                                throw new InvalidOperationException(
                                    "this step is an assertion: read the screen and conclude, do not change it"
                                );
                            }

                            RefuseWhenVerifyOnly(active, readOnly);
                            await active.Gate.WaitAsync(token).ConfigureAwait(false);
                            try
                            {
                                var result = await RunAsync(
                                        active,
                                        name,
                                        ValidatedFor(active, name, project.Definition.Parameters, arguments),
                                        token
                                    )
                                    .ConfigureAwait(false);
                                // An extension's tool is the project's code, and what it throws or returns may quote a secret.
                                return new ToolResult(
                                    Redact(active.Context, result.Content),
                                    result.Pixels is { } pixels
                                        ? (Convert.ToBase64String(pixels.Data), pixels.MediaType)
                                        : null,
                                    result.Failed
                                );
                            }
                            finally
                            {
                                active.Gate.Release();
                            }
                        })
                )
            );
        }

        var verdict = AgentTools.CreateVerdictTool(ExecutorStepKind.Act, new VerdictToolOptions { Checks = true }).Tool;
        tools.Add(
            new ServedTool(
                verdict.Name,
                () => Redact(first, verdict.Description),
                ListedSchema(verdict.Name, VerifyWhenRecorded(verdict.Parameters), first),
                true,
                false,
                (arguments, token) => GuardedAsync(slot, verdict.Name, active =>
                    {
                        var input = Validated(
                            verdict.Parameters,
                            RecordsChecks(active.Context) ? arguments : WithoutVerify(arguments)
                        );
                        var answer = active.Conclusion.Execute(CallOf(verdict.Name, input));
                        return Task.FromResult(
                            new ToolResult(
                                active.Conclusion.Concluded
                                    ? $"{answer.Content} Wait for the next instruction."
                                    : answer.Content,
                                IsError: answer.Failed
                            )
                        );
                    })
            )
        );
        return [.. tools.Select(tool => Transcribed(slot, tool))];
    }

    /// <summary>Whether a passed verdict of the step is saved with replay checks. Upstream's <c>recordsChecks</c>.</summary>
    public static bool RecordsChecks(StepExecutorContext context) =>
        context.RecordChecks is not null && context.Step.Kind == ExecutorStepKind.Act;

    /// <summary>Upstream's <c>serve</c> check: a step that only verifies runs no tool that changes anything, scrolling included.</summary>
    private static void RefuseWhenVerifyOnly(ActiveStep active, bool verifies)
    {
        if (!verifies && active.Context.VerifyOnly)
        {
            throw new InvalidOperationException(
                "this step only verifies what already ran: read the screen and conclude, do not change it"
            );
        }
    }

    /// <summary>The listed <c>complete_step</c> schema, saying that only a recorded step reads <c>verify</c>. Upstream's <c>verifyWhenRecorded</c>.</summary>
    private static JsonElement VerifyWhenRecorded(JsonElement schema)
    {
        var listed = JsonObject.Create(schema)!;
        if (listed["properties"]?["verify"] is not JsonObject verify)
        {
            return schema;
        }

        verify["description"] = $"{VerifyWhenRecordedLead} {verify["description"]?.GetValue<string>()}";
        return JsonSerializer.SerializeToElement(listed);
    }

    /// <summary>The arguments without <c>verify</c>, which a step that is not recorded ignores. Upstream's <c>withoutVerify</c>.</summary>
    private static JsonElement WithoutVerify(JsonElement arguments)
    {
        if (arguments.ValueKind != JsonValueKind.Object || !arguments.TryGetProperty("verify", out _))
        {
            return arguments;
        }

        // Written as sent: a repeated name, or a string holding half an emoji, must not fail a call over a field it ignores.
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            foreach (var property in arguments.EnumerateObject().Where(property => property.Name != "verify"))
            {
                writer.WritePropertyName(property.Name);
                writer.WriteRawValue(property.Value.GetRawText());
            }

            writer.WriteEndObject();
        }

        using var kept = JsonDocument.Parse(stream.ToArray());
        return kept.RootElement.Clone();
    }

    // Upstream's MAX_CALL_CHARS, MAX_REPLY_CHARS, MAX_TRANSCRIPT_CHARS and MAX_NOTE_CHARS.
    private const int MaxCallChars = 400;
    private const int MaxReplyChars = 600;
    private const int MaxTranscriptChars = 262_144;
    private const int MaxNoteChars = MaxTranscriptChars / 2;

    // Compact and unescaped, as upstream's JSON.stringify writes the arguments, so the redactor meets a value as written.
    private static readonly JsonSerializerOptions TranscriptJson = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>
    /// Adds a line to the step's transcript and attaches what there is, so a step cut short mid-turn keeps it. Upstream's
    /// <c>note</c>.
    /// </summary>
    public static void Note(ActiveStep active, string line) =>
        active.Append(Clip(line, MaxNoteChars), transcript =>
            active.Context.AttachTranscript(Clip(transcript, MaxTranscriptChars))
        );

    /// <summary>
    /// The arguments as the transcript shows them. A lone surrogate, such as half an emoji, cannot be written again, so
    /// they are shown as the agent sent them.
    /// </summary>
    private static string ArgumentText(JsonElement arguments)
    {
        try
        {
            return JsonSerializer.Serialize(arguments, TranscriptJson);
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException or ArgumentException)
        {
            return arguments.GetRawText();
        }
    }

    /// <summary>Redacted before it is cut: a cut can split a secret in two. Upstream's <c>clip</c>.</summary>
    private static string Clip(string text, int max) => TurnLog.Truncate(ProviderKeys.RedactSecrets(text), max);

    /// <summary><paramref name="tool"/>, writing each call and its reply to the active step's transcript. Upstream's <c>transcribed</c>.</summary>
    private static ServedTool Transcribed(StepSlot slot, ServedTool tool) =>
        tool with
        {
            RunAsync = async (arguments, token) =>
            {
                if (slot.Active is not { } active)
                {
                    return await tool.RunAsync(arguments, token).ConfigureAwait(false);
                }

                var call = Redact(active.Context, ArgumentText(arguments));
                Note(active, $"tool call: {tool.Name}({Clip(call, MaxCallChars)})");
                var result = await tool.RunAsync(arguments, token).ConfigureAwait(false);
                var shown = result.Image is { } image
                    ? $"{result.Text}\n[screenshot, {Convert.FromBase64String(image.Data).Length.ToString(CultureInfo.InvariantCulture)} bytes]"
                    : result.Text;
                Note(
                    active,
                    $"[{tool.Name}] {(result.IsError ? "error: " : "")}{Clip(Redact(active.Context, shown), MaxReplyChars)}"
                );
                return result;
            },
        };

    /// <summary>
    /// Why an MCP server cannot list a tool with this input schema, with what to do about it; null when it can. Upstream's <c>unlistable</c>.
    /// The name check of upstream (a name like a property of every object) has no .NET form: the port's server keeps its tools in a dictionary.
    /// </summary>
    public static string? Unlistable(JsonObject schema)
    {
        try
        {
            InputJsonSchema(schema);
            return null;
        }
        catch (InvalidOperationException error)
        {
            return $"{error.Message}: give it an inputSchema with \"type\": \"object\"";
        }
    }

    /// <summary>
    /// The schema as the tool list shows it: the <c>description</c>, <c>title</c> and <c>$comment</c> of its JSON Schema masked with what the
    /// run knows each time the agent lists its tools, as the built-in agent masks them in a model request. Upstream's <c>listedSchema</c>.
    /// </summary>
    private static Func<JsonElement> ListedSchema(string name, JsonElement parameters, StepExecutorContext first)
    {
        var subject = $"the input schema of tool {JsonSerializer.Serialize(name)}";
        // Upstream's listedSchema preflights the mask with an identity redactor, so a schema nested too deep fails here, at tool-list build time.
        ToolDefinitions.MaskSchemaDescriptions(parameters, text => text, subject);
        return () => ToolDefinitions.MaskSchemaDescriptions(parameters, text => Redact(first, text), subject);
    }

    /// <summary>The JSON Schema an MCP server lists for a schema: an object, or a root with no type, which it lists as one. Upstream's <c>inputJsonSchema</c>.</summary>
    private static JsonObject InputJsonSchema(JsonObject schema)
    {
        if (
            schema["type"] is { } type
            && !(type is JsonValue value && value.TryGetValue<string>(out var name) && name == "object")
        )
        {
            throw new InvalidOperationException($"its inputSchema describes {type.ToJsonString()}, not an object");
        }

        if (!ObjectShaped(schema, schema, []))
        {
            throw new InvalidOperationException("its inputSchema is not an object, or a union of objects");
        }

        return schema;
    }

    /// <summary>
    /// Whether a JSON Schema takes only objects: one, a union or intersection of them, or a reference to one in the root's <c>$defs</c> or
    /// <c>definitions</c>. A reference this cannot follow, or one back to a schema it is checking, does not count. Upstream's <c>objectShaped</c>.
    /// </summary>
    private static bool ObjectShaped(JsonNode? json, JsonObject root, HashSet<string> following)
    {
        if (json is not JsonObject node)
        {
            return false;
        }

        var type = node["type"];
        if (
            type is JsonValue single && single.TryGetValue<string>(out var typeName) && typeName == "object"
            || type is JsonArray { Count: 1 } list
                && list[0] is JsonValue only
                && only.TryGetValue<string>(out var item)
                && item == "object"
        )
        {
            return true;
        }

        if (type is not null)
        {
            return false;
        }

        if (node["$ref"] is JsonValue refValue && refValue.TryGetValue<string>(out var reference))
        {
            var local = LocalReference.Match(reference);
            if (!local.Success || following.Contains(reference))
            {
                return false;
            }

            var defs = root[local.Groups[1].Value] as JsonObject;
            return ObjectShaped(defs?[local.Groups[2].Value], root, [.. following, reference]);
        }

        if (new[] { "properties", "patternProperties", "additionalProperties", "required" }.Any(node.ContainsKey))
        {
            return true;
        }

        var members = new[] { "anyOf", "oneOf", "allOf" }
            .SelectMany(key => node[key] is JsonArray array ? array : [])
            .ToList();
        return members.Count > 0 && members.All(member => ObjectShaped(member, root, following));
    }

    private static readonly Regex LocalReference = new(
        @"^#/(\$defs|definitions)/([^/~%]+)\z",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1)
    );

    /// <summary>The step's first screen, whole: the first look of its action tools, which later results report changes against. Upstream's <c>openingScreen</c>.</summary>
    public static async Task<string> OpeningScreenAsync(ActiveStep active, CancellationToken cancellationToken) =>
        (
            await RunAsync(active, "observe", JsonSerializer.SerializeToElement(new { }), cancellationToken)
                .ConfigureAwait(false)
        ).Content;

    /// <summary>
    /// What the step message says about the listed tools the active step does not offer: the ones that work when they are the
    /// fewer, else the ones that do not. Null when the step offers them all. Upstream's <c>toolsNote</c>.
    /// </summary>
    public static string? ToolsNote(ActiveStep active, IReadOnlyList<ServedTool> listed)
    {
        var own = ToolsOf(active);
        var names = listed.Select(tool => tool.Name).Where(name => name != VerdictTool.Name).ToList();
        var missing = names.Where(name => !own.ContainsKey(name)).ToList();
        if (missing.Count == 0)
        {
            return null;
        }

        var offered = names.Where(own.ContainsKey).ToList();
        if (offered.Count < missing.Count)
        {
            return $"Only these tools work in this step: {string.Join(", ", offered.Append(VerdictTool.Name))}.";
        }

        var named = missing.Select(name => Undeclared(name) is { } why ? $"{name} ({why})" : name);
        return $"Not offered in this step: {string.Join(", ", named)}.";
    }

    /// <summary>The verdict the agent concluded the step with, if it did. Upstream's <c>verdictOf</c>.</summary>
    public static StepVerdict? VerdictOf(ActiveStep active) => active.Conclusion.Verdict;

    /// <summary>Whether the step takes no more actions: concluded, halted by a runtime error, or stopped for a tool of the agent's own.</summary>
    private static bool Stopped(ActiveStep active) =>
        active.Conclusion.Concluded || active.Halted is not null || active.Denied is not null;

    /// <summary>The active step's action tools, built once per step so its screens report changes against the one before.</summary>
    private static IReadOnlyDictionary<string, ToolLoopTool> ToolsOf(ActiveStep active) => active.Tools.Value;

    /// <summary>The action tools of a step. The guard runs when a call's turn comes, so a call batched behind the verdict or a stop is skipped.</summary>
    internal static IReadOnlyDictionary<string, ToolLoopTool> BuildTools(
        ActiveStep active,
        IReadOnlyDictionary<string, AgentTool> extra
    ) =>
        AgentTools
            .GrammarTools(
                active.Context,
                GuardedExtra(active, extra),
                new GrammarToolsOptions { Guard = body => Stopped(active) ? Task.FromResult(StepEnded) : body() }
            )
            .ToDictionary(tool => tool.Definition.Name, StringComparer.Ordinal);

    /// <summary>
    /// The extra tools with the guard around each body: the runner queues a mutating one behind the action in flight, and the guard runs
    /// when its turn comes, so a call batched behind the verdict or a stop is skipped. Upstream's <c>guardedExtra</c>.
    /// </summary>
    private static Dictionary<string, AgentTool> GuardedExtra(
        ActiveStep active,
        IReadOnlyDictionary<string, AgentTool> extra
    ) =>
        extra.ToDictionary(
            pair => pair.Key,
            pair =>
            {
                var tool = pair.Value;
                return new AgentTool(
                    tool.Description,
                    tool.InputSchema,
                    tool.Mutates,
                    (input, context, token) =>
                        Stopped(active)
                            ? Task.FromResult<JsonNode?>(JsonValue.Create(StepEnded))
                            : tool.RunResultAsync(input, context, token),
                    tool.Platforms,
                    // The tool's own rendering stays with it, so the runner redacts and shows what it makes of the result (an image included).
                    tool.HasModelOutput
                        ? (input, result) =>
                            result is JsonValue value && value.TryGetValue<string>(out var text) && text == StepEnded
                                ? new AgentToolModelOutput.Text(text)
                                : tool.ToModelOutput(input, result)
                        : null
                )
                {
                    IsHarness = tool.IsHarness,
                };
            },
            StringComparer.Ordinal
        );

    private static async Task<ToolLoopResult> RunAsync(
        ActiveStep active,
        string name,
        JsonElement arguments,
        CancellationToken cancellationToken
    )
    {
        if (!ToolsOf(active).TryGetValue(name, out var tool))
        {
            throw new InvalidOperationException(Unavailable(name));
        }

        return await tool.ExecuteAsync(CallOf(name, arguments), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Runs a tool body against the active step. A runtime error ends the turn; anything else goes back to the agent as the call's error.</summary>
    private static async Task<ToolResult> GuardedAsync(
        StepSlot slot,
        string name,
        Func<ActiveStep, Task<ToolResult>> body
    )
    {
        ActiveStep? active = null;
        try
        {
            active = Current(slot);
            return await body(active).ConfigureAwait(false);
        }
        catch (E2EException error) when (active is not null && StepExecutors.IsRuntimeHardStop(error))
        {
            active.Halted = error;
            slot.Halt();
            return new ToolResult(
                $"The step has ended ({error.Code}). Stop and wait for the next instruction.",
                IsError: true
            );
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            // Redacted whole, before the first line is taken: an extension's tool is the project's code, and its error may quote a secret.
            var said = active is null ? error.Message : Redact(active.Context, error.Message);
            return new ToolResult($"{name} failed: {said.Split('\n')[0]}", IsError: true);
        }
    }

    /// <summary>
    /// <paramref name="text"/> with what the step's own redactor covers, and every provider key known now. Upstream's <c>redactStepText</c>
    /// (<c>provider-keys.ts</c>).
    /// </summary>
    internal static string Redact(StepExecutorContext context, string text) =>
        ProviderKeys.RedactStepText(context, text);

    /// <summary>
    /// <see cref="Validated"/> for a tool of the step. A session lists the tools of earlier steps of its attempt too: one this step does not
    /// offer runs none of its code, its schema's included, so the availability check comes first (upstream's <c>serve</c>).
    /// </summary>
    private static JsonElement ValidatedFor(
        ActiveStep active,
        string name,
        JsonElement schema,
        JsonElement arguments
    ) =>
        ToolsOf(active).ContainsKey(name)
            ? Validated(schema, arguments)
            : throw new InvalidOperationException(Unavailable(name));

    /// <summary>
    /// The arguments as the tool's schema accepts them. Validated here, not by the MCP server, so the call's error is masked like any other.
    /// Upstream's <c>validated</c>: a call that fails its schema never runs, and the agent reads <c>invalid input: path: message</c>.
    /// </summary>
    internal static JsonElement Validated(JsonElement schema, JsonElement arguments)
    {
        EvaluationResults results;
        try
        {
            results = JsonSchema
                .FromText(schema.GetRawText())
                .Evaluate(arguments, new EvaluationOptions { OutputFormat = OutputFormat.List });
        }
        catch (Exception error) when (error is JsonSchemaException or InvalidOperationException or ArgumentException)
        {
            throw new InvalidOperationException("invalid input: " + error.Message);
        }

        if (results.IsValid)
        {
            return arguments;
        }

        var issues = new List<string>();
        foreach (var detail in (results.Details ?? []).Where(detail => !detail.IsValid && detail.Errors is not null))
        {
            // A JSON Pointer escapes "~" and "/" in a name as "~0" and "~1"; an empty segment is a property named "".
            var location = detail.InstanceLocation.ToString();
            var path = string.Join(
                ".",
                location
                    .Split('/')
                    .Skip(1)
                    .Select(segment =>
                        segment
                            .Replace("~1", "/", StringComparison.Ordinal)
                            .Replace("~0", "~", StringComparison.Ordinal)
                    )
            );
            foreach (var message in detail.Errors!.Values)
            {
                // The root pointer is "", and a property named "" is "/": only the first is no path.
                issues.Add(location.Length == 0 ? message : $"{path}: {message}");
            }
        }

        if (issues.Count == 0)
        {
            issues.Add("the input does not match the tool's schema");
        }

        throw new InvalidOperationException("invalid input: " + string.Join("; ", issues));
    }

    private static ActiveStep Current(StepSlot slot)
    {
        var active = slot.Active;
        if (active is null || Stopped(active))
        {
            throw new InvalidOperationException("No step is active. Wait for the next instruction.");
        }

        return active;
    }

    private static string Unavailable(string name) => Undeclared(name) ?? $"{name} is not available in this step";

    private static string? Undeclared(string name) =>
        name switch
        {
            "type_param" => "this step declares no fresh inputs",
            "type_secret" => "this step declares no secrets",
            _ => null,
        };

    private static ModelToolCall CallOf(string name, JsonElement arguments) =>
        new()
        {
            Id = name + "-" + Guid.NewGuid().ToString("N"),
            Name = name,
            Arguments = arguments,
        };

    /// <summary>A rendered screen as an MCP result: its text, and the screenshot as an image when it carries one.</summary>
    private static ToolResult ResultOf(ToolLoopResult output) =>
        new(
            output.Content,
            output.Pixels is { } pixels ? (Convert.ToBase64String(pixels.Data), pixels.MediaType) : null,
            output.Failed
        );
}

/// <summary>The step a session serves now. Upstream's <c>ActiveStep</c>.</summary>
internal sealed class ActiveStep
{
    private readonly Lock _gate = new();
    private readonly Lock _transcriptGate = new();
    private readonly List<string> _transcript = [];
    private Exception? _halted;
    private string? _denied;

    public ActiveStep(StepExecutorContext context, IReadOnlyDictionary<string, AgentTool> extra)
    {
        Context = context;
        Conclusion = AgentTools.CreateVerdictTool(
            context.Step.Kind,
            new VerdictToolOptions { RecordChecks = context.RecordChecks }
        );
        Tools = new Lazy<IReadOnlyDictionary<string, ToolLoopTool>>(
            () => StepTools.BuildTools(this, extra),
            LazyThreadSafetyMode.ExecutionAndPublication
        );
    }

    public StepExecutorContext Context { get; }

    /// <summary>The step's <c>complete_step</c>, which holds its verdict once the agent concludes. Upstream's <c>conclusion</c>.</summary>
    public VerdictTool Conclusion { get; }

    /// <summary>Runs one action at a time.</summary>
    public SemaphoreSlim Gate { get; } = new(1, 1);

    /// <summary>The step's own action tools and the extra ones it offers, built on its first look; its screens report changes against the one before.</summary>
    public Lazy<IReadOnlyDictionary<string, ToolLoopTool>> Tools { get; }

    /// <summary>A runtime error a tool hit; the turn is cancelled and the step rethrows it.</summary>
    public Exception? Halted
    {
        get
        {
            lock (_gate)
            {
                return _halted;
            }
        }
        set
        {
            lock (_gate)
            {
                _halted ??= value;
            }
        }
    }

    /// <summary>A tool of the agent's own that ran without asking; the turn is cancelled and the step fails.</summary>
    public string? Denied
    {
        get
        {
            lock (_gate)
            {
                return _denied;
            }
        }
    }

    /// <summary>
    /// Adds a line to the transcript and hands the whole of it to <paramref name="attach"/>, one line at a time, so the last
    /// attach holds every line. Upstream's <c>transcript</c>.
    /// </summary>
    public void Append(string line, Action<string> attach)
    {
        lock (_transcriptGate)
        {
            _transcript.Add(line);
            attach(string.Join('\n', _transcript));
        }
    }

    /// <summary>Notes the first tool of the agent's own that ran.</summary>
    public void Deny(string title)
    {
        lock (_gate)
        {
            _denied ??= title;
        }
    }
}

/// <summary>Where the tools find the active step, and how a tool ends the turn early. Upstream's <c>StepSlot</c>.</summary>
internal sealed class StepSlot(Func<Task> halt)
{
    private ActiveStep? _active;
    private Task _halted = Task.CompletedTask;

    public ActiveStep? Active
    {
        get => Volatile.Read(ref _active);
        set => Volatile.Write(ref _active, value);
    }

    /// <summary>Called when a tool hit a runtime error: cancels the agent's turn.</summary>
    public void Halt() => Volatile.Write(ref _halted, halt());

    /// <summary>Completes once the cancel that <see cref="Halt"/> sent has reached the agent.</summary>
    public Task Halted => Volatile.Read(ref _halted);
}
