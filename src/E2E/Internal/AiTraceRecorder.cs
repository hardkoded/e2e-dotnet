// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Specialized;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace E2E.Internal;

/// <summary>One span of an AI trace, kept as objects until the recorder drains and redacts it.</summary>
internal sealed class AiTraceSpan
{
    public const int Internal = 1;

    public const int Client = 3;

    public const int Ok = 0;

    public const int Error = 2;

    public required string TraceId { get; init; }

    public required string SpanId { get; init; }

    public string? ParentSpanId { get; init; }

    public required string Name { get; set; }

    public required int Kind { get; init; }

    public required long StartNano { get; init; }

    public long? EndNano { get; set; }

    public int StatusCode { get; set; }

    public string? StatusMessage { get; set; }

    /// <summary>Strings, whole numbers, doubles, booleans and string arrays: the forms OTLP attributes carry.</summary>
    public OrderedDictionary<string, object> Attributes { get; } = new(StringComparer.Ordinal);

    public List<(string Name, long TimeNano, OrderedDictionary<string, object> Attributes)> Events { get; } = [];

    public bool Ended { get; set; }

    public void Set(string key, object? value)
    {
        if (value is not null)
        {
            Attributes[key] = value;
        }
    }

    public void Fail(string? message, string? errorType = null)
    {
        StatusCode = Error;
        StatusMessage ??= message;
        if (errorType is not null)
        {
            Attributes["error.type"] = errorType;
        }
    }
}

/// <summary>
/// Collects one session's model calls as OTLP spans. <see cref="AiTraceModel"/> feeds it; <see cref="Drain"/> hands the completed spans to
/// the collector. Upstream's <c>AiTraceRecorder</c> of <c>@e2e-dev/otel</c>, with the AI SDK telemetry callbacks as methods.
/// </summary>
internal sealed class AiTraceRecorder(Func<string, string>? redact = null)
{
    private const string ScopeName = "@e2e-dev/otel";

    // Uses the attempt's live ledger at serialization time, including secrets resolved during a tool call (upstream's constructor argument).
    private readonly Func<string, string> _redact = redact ?? (static text => text);
    private readonly Lock _gate = new();
    private readonly Dictionary<string, CallState> _calls = new(StringComparer.Ordinal);

    // The decide operations, by call id: the root span of the operation and, while its model call runs, the span of that call.
    private readonly Dictionary<string, DecideCall> _decides = new(StringComparer.Ordinal);

    // Late work can still refer to a scope after its span has been drained.
    private readonly Dictionary<AiTraceActiveScope, AiTraceSpan> _scopeSpans = new(ReferenceEqualityComparer.Instance);
    private readonly List<AiTraceActiveScope> _scopes = [];

    // The model calls of one agent loop are the steps of one generation, as the steps of one generateText call are.
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, Generation> _keyed = [];
    private readonly Dictionary<string, AiTraceSpan> _open = new(StringComparer.Ordinal);
    private readonly List<AiTraceSpan> _ended = [];
    private readonly List<Generation> _deferred = [];

    /// <summary>.NET-only test seam, run as a drain starts to serialize, in place of upstream's mock of <c>JsonTraceSerializer.serializeRequest</c>.</summary>
    internal static readonly AsyncLocal<Action?> BeforeSerialize = new();

    // The tool a generation is being made from, carried by async context so tools that execute in parallel each see only their own ancestry.
    private readonly AsyncLocal<AiTraceSpan?> _tool = new();
    private bool _disposed;

    /// <summary>Stops recording: a disposed recorder ignores every later event.</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
        }
    }

    /// <summary>True while any span has started and not yet ended; useful in tests.</summary>
    public bool Pending
    {
        get
        {
            lock (_gate)
            {
                return _open.Count > 0;
            }
        }
    }

    /// <summary>
    /// Returns every span ended since the previous drain as OTLP resources, after ending the scopes that settled. Open spans stay until
    /// they end, so a step that finishes after a unit boundary is never reported half-written; <c>all</c> at shutdown takes them as
    /// they are, marked aborted.
    /// </summary>
    public AiTraceDocument Drain(bool all = false)
    {
        lock (_gate)
        {
            try
            {
                foreach (var active in _scopes.ToList())
                {
                    if (!all && active.EndMs is null)
                    {
                        continue;
                    }

                    _scopes.Remove(active);
                    EndScope(active);
                }

                if (all)
                {
                    foreach (var span in _open.Values.ToList())
                    {
                        Abort(span, "run ended before this did");
                        End(span);
                    }

                    _calls.Clear();
                    _decides.Clear();
                }

                BeforeSerialize.Value?.Invoke();
                var spans = _ended.Select(Redacted).ToList();
                if (spans.Count == 0)
                {
                    return new AiTraceDocument();
                }

                return new AiTraceDocument { ResourceSpans = [Resource(spans)] };
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException or ArgumentException)
            {
                // Neither raw spans nor a serialization error containing their contents can leave the recorder.
                return new AiTraceDocument { Failed = true };
            }
            finally
            {
                _ended.Clear();
            }
        }
    }

    /// <summary>
    /// Ends a keyed generation once its loop is over: its turns stay open across a drain until then, and the loop calls this from its
    /// exit, including on error. A keyed generation under a step scope also ends with that scope if its loop never ends it.
    /// </summary>
    public void EndGeneration(object key)
    {
        ArgumentNullException.ThrowIfNull(key);
        lock (_gate)
        {
            if (!_keyed.TryGetValue(key, out var generation))
            {
                return;
            }

            _keyed.Remove(key);
            _deferred.Remove(generation);
            EndGeneration(generation);
        }
    }

    /// <summary>
    /// Runs a tool as an <c>execute_tool</c> span of the step that asked for it, so a generation the tool makes is attributed to that
    /// span. Upstream's <c>executeTool</c> with the tool span the SDK opens around it.
    /// </summary>
    public async Task<T> ExecuteTool<T>(
        string callId,
        string toolCallId,
        string toolName,
        object? arguments,
        Func<Task<T>> execute,
        Func<T, object?> result
    )
    {
        ArgumentNullException.ThrowIfNull(execute);
        AiTraceSpan? span = null;
        lock (_gate)
        {
            if (!_disposed && _calls.TryGetValue(callId, out var state))
            {
                span = Start(
                    "execute_tool " + toolName,
                    AiTraceSpan.Internal,
                    state.Step ?? state.Generation.Span,
                    AiTraceScopes.Current
                );
                span.Set("gen_ai.operation.name", "execute_tool");
                span.Set("gen_ai.tool.name", toolName);
                span.Set("gen_ai.tool.call.id", toolCallId);
                span.Set("gen_ai.tool.type", "function");
                span.Set("gen_ai.tool.call.arguments", AiTrace.Stringify(arguments));
            }
        }

        if (span is null)
        {
            return await execute().ConfigureAwait(false);
        }

        _tool.Value = span;
        try
        {
            var value = await execute().ConfigureAwait(false);
            lock (_gate)
            {
                if (result(value) is { } output)
                {
                    span.Set("gen_ai.tool.call.result", AiTrace.Stringify(output));
                }
            }

            return value;
        }
        catch (Exception ex)
        {
            lock (_gate)
            {
                span.Fail(ex.Message, ex.GetType().Name);
                span.Events.Add(("exception", NowNano(), ExceptionAttributes(ex.GetType().Name, ex.Message)));
            }

            throw;
        }
        finally
        {
            lock (_gate)
            {
                End(span);
            }
        }
    }

    public void OnStart(AiTraceStartEvent start)
    {
        if (
            !string.Equals(start.OperationId, "ai.generateText", StringComparison.Ordinal)
            && !string.Equals(start.OperationId, "ai.streamText", StringComparison.Ordinal)
        )
        {
            return;
        }

        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            var tool = _tool.Value;
            var active = AiTraceScopes.Current;
            Generation generation;
            if (start.GenerationKey is { } key && _keyed.TryGetValue(key, out var existing))
            {
                generation = existing;
                Reopen(generation);
            }
            else
            {
                var parent = tool ?? (active is null ? null : ScopeSpan(active));
                generation = new Generation(
                    Start("invoke_agent", AiTraceSpan.Client, parent, active),
                    start.FunctionId,
                    Keyed: start.GenerationKey is not null
                );
                generation.Span.Set("gen_ai.operation.name", "invoke_agent");
                if (start.GenerationKey is { } newKey)
                {
                    _keyed.Add(newKey, generation);
                    if (tool is null && active is { Scope.Api: not null })
                    {
                        // The loop's turns end one by one, but the generation ends with the loop or the step, so no drain can export it
                        // between turns.
                        generation.Scope = active;
                        _deferred.Add(generation);
                    }
                }
            }

            _calls[start.CallId] = new CallState(generation);
        }
    }

    public void OnStepStart(AiTraceStepStartEvent start)
    {
        lock (_gate)
        {
            if (_disposed || !_calls.TryGetValue(start.CallId, out var state))
            {
                return;
            }

            var generation = state.Generation;
            generation.Steps++;
            state.Provider = start.Provider;
            state.ModelId = start.ModelId;
            state.Instructions = start.Instructions;
            state.Messages = start.Messages;
            state.ToolChoice = start.ToolChoice;
            if (!generation.Named)
            {
                generation.Named = true;
                generation.Span.Name = "invoke_agent " + (generation.FunctionId ?? start.ModelId);
                generation.Span.Set("gen_ai.provider.name", start.Provider);
                generation.Span.Set("gen_ai.request.model", start.ModelId);
                if (generation.FunctionId is not null && !generation.Span.Attributes.ContainsKey("gen_ai.agent.name"))
                {
                    generation.Span.Set("gen_ai.agent.name", generation.FunctionId);
                }
            }

            state.Step = Start(
                "step " + generation.Steps.ToString(CultureInfo.InvariantCulture),
                AiTraceSpan.Internal,
                generation.Span,
                AiTraceScopes.Current
            );
        }
    }

    /// <summary>
    /// The request as actually sent: after the history is prepared, with the tool definitions carrying their JSON schemas. This
    /// supersedes the step-start view, which predates per-step message compaction and tool filtering.
    /// </summary>
    public void OnLanguageModelCallStart(AiTraceModelCallStartEvent start)
    {
        lock (_gate)
        {
            if (_disposed || !_calls.TryGetValue(start.CallId, out var state) || state.Step is null)
            {
                return;
            }

            var instructions = start.Messages is null ? state.Instructions : start.Instructions;
            var messages = start.Messages ?? state.Messages ?? [];
            var chat = Start("chat " + state.ModelId, AiTraceSpan.Client, state.Step, AiTraceScopes.Current);
            state.Chat = chat;
            chat.Set("gen_ai.operation.name", "chat");
            chat.Set("gen_ai.provider.name", state.Provider);
            chat.Set("gen_ai.request.model", state.ModelId);
            if (instructions is string { Length: > 0 } text)
            {
                chat.Set(
                    "gen_ai.system_instructions",
                    AiTrace.Stringify(new List<object?> { Message("text", ("content", text)) })
                );
            }

            var input = AiTrace.Stringify(AiTraceContent.GenAiMessages(AiTraceContent.TraceMessages(messages) ?? []));
            chat.Set("gen_ai.input.messages", input);
            if (!state.Generation.HasInput)
            {
                state.Generation.HasInput = true;
                state.Generation.Span.Set("gen_ai.input.messages", input);
            }

            if (start.Tools is { Count: > 0 } tools)
            {
                chat.Set("gen_ai.tool.definitions", AiTrace.Stringify(tools.Select(ToolDefinition).ToList()));
            }

            var toolChoice = start.ToolChoice ?? state.ToolChoice;
            if (toolChoice is not null)
            {
                chat.Set("ai.prompt.toolChoice", AiTrace.Stringify(toolChoice));
            }
        }
    }

    public void OnLanguageModelCallEnd(AiTraceModelCallEndEvent end)
    {
        lock (_gate)
        {
            if (!_disposed && _calls.TryGetValue(end.CallId, out var state) && state.Chat is not null)
            {
                // Published with the step's output, usage and finish reason, at the time the model answered.
                state.ChatEndNano = NowNano();
            }
        }
    }

    public void OnDecideStart(AiTraceDecideStartEvent start)
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            var parent = _tool.Value ?? (AiTraceScopes.Current is null ? null : ScopeSpan(AiTraceScopes.Current));
            var span = Start("decide " + start.ModelId, AiTraceSpan.Client, parent, AiTraceScopes.Current);
            span.Set("gen_ai.operation.name", "decide");
            span.Set("gen_ai.provider.name", start.Provider);
            span.Set("gen_ai.request.model", start.ModelId);
            span.Set("ai.decision.state", AiTrace.Stringify(AiTraceContent.TraceDecisionState(start.State)));
            if (start.Questions is not null)
            {
                span.Set("ai.decision.questions", AiTrace.Stringify(start.Questions));
            }

            _decides[start.CallId] = new DecideCall { RootSpan = span };
        }
    }

    public void OnDecisionModelCallStart(AiTraceDecisionModelCallStartEvent start)
    {
        lock (_gate)
        {
            if (_disposed || !_decides.TryGetValue(start.CallId, out var call))
            {
                return;
            }

            var span = Start("decide " + start.ModelId, AiTraceSpan.Client, call.RootSpan, AiTraceScopes.Current);
            span.Set("gen_ai.operation.name", "decide");
            span.Set("gen_ai.provider.name", start.Provider);
            span.Set("gen_ai.request.model", start.ModelId);
            span.Set("ai.decision.state", AiTrace.Stringify(AiTraceContent.TraceDecisionState(start.State)));
            if (start.Questions is not null)
            {
                span.Set("ai.decision.questions", AiTrace.Stringify(start.Questions));
            }

            call.ChildSpan = span;
        }
    }

    public void OnDecisionModelCallEnd(AiTraceDecisionModelCallEndEvent end)
    {
        lock (_gate)
        {
            if (!_decides.TryGetValue(end.CallId, out var call) || call.ChildSpan is not { } child)
            {
                return;
            }

            if (end.ResponseId is not null)
            {
                child.Set("gen_ai.response.id", end.ResponseId);
            }

            if (end.ModelId is not null)
            {
                child.Set("gen_ai.response.model", end.ModelId);
            }

            SetUsage(child, end.Usage);
            if (end.Answers is not null)
            {
                child.Set("ai.decision.answers", AiTrace.Stringify(end.Answers));
            }

            if (end.ProviderMetadata is not null)
            {
                child.Set("ai.response.providerMetadata", AiTrace.Stringify(end.ProviderMetadata));
            }

            End(child);
            call.ChildSpan = null;
        }
    }

    public void OnDecideEnd(AiTraceDecideEndEvent end)
    {
        lock (_gate)
        {
            if (!_decides.TryGetValue(end.CallId, out var call) || call.RootSpan is not { } root)
            {
                return;
            }

            if (end.Answers is not null)
            {
                root.Set("ai.decision.answers", AiTrace.Stringify(end.Answers));
            }

            End(root);
            _decides.Remove(end.CallId);
        }
    }

    public void OnStepEnd(AiTraceStepEndEvent end)
    {
        lock (_gate)
        {
            if (_disposed || !_calls.TryGetValue(end.CallId, out var state))
            {
                return;
            }

            var finish = end.FinishReason as string;
            var reason = finish switch
            {
                "tool-calls" => "tool_call",
                "content-filter" => "content_filter",
                _ => finish,
            };
            var failed = string.Equals(finish, "error", StringComparison.Ordinal);
            if (failed)
            {
                state.Generation.Span.Fail(null, "_OTHER");
            }

            if (state.Chat is { } chat)
            {
                chat.Set("gen_ai.response.model", end.Response.ModelId);
                chat.Set("gen_ai.response.id", end.Response.Id);
                if (finish is not null)
                {
                    chat.Set("gen_ai.response.finish_reasons", new[] { finish });
                }

                SetUsage(chat, end.Usage);
                var parts = end.Content is IReadOnlyList<object?> content ? content : [];
                // The model response's source parts are citations: they are written on the chat span as
                // ai.response.sources, not as message parts.
                var (keptParts, sources) = AiTraceContent.SplitSources(parts);
                if (sources.Count > 0)
                {
                    chat.Set("ai.response.sources", AiTrace.Stringify(AiTraceContent.TraceSources(sources)));
                }

                var output = AiTrace.Stringify(
                    AiTraceContent.GenAiMessages(
                        AiTraceContent.TraceMessages([Message(null, ("role", "assistant"), ("content", keptParts))])
                            ?? [],
                        reason
                    )
                );
                chat.Set("gen_ai.output.messages", output);
                state.Generation.Span.Set("gen_ai.output.messages", output);
                if (end.ProviderMetadata is not null)
                {
                    chat.Set("ai.response.providerMetadata", AiTrace.Stringify(end.ProviderMetadata));
                }

                if (failed)
                {
                    chat.Fail(null, "_OTHER");
                }

                End(chat, state.ChatEndNano);
            }

            state.Generation.Add(end.Usage);
            if (state.Step is { } step)
            {
                if (failed)
                {
                    step.Fail(null, "_OTHER");
                }

                End(step);
            }
        }
    }

    public void OnEnd(AiTraceEndEvent end)
    {
        lock (_gate)
        {
            if (!_calls.Remove(end.CallId, out var state))
            {
                return;
            }

            // Steps that never reported an end (aborted mid-flight) close here so nothing dangles once the generation itself is over.
            foreach (var span in new[] { state.Chat, state.Step })
            {
                if (span is { Ended: false })
                {
                    Abort(span, "the generation ended before this did");
                    End(span);
                }
            }

            if (!state.Generation.Keyed)
            {
                EndGeneration(state.Generation);
            }
        }
    }

    public void OnError(AiTraceErrorEvent error)
    {
        if (error.CallId is not { } callId)
        {
            return;
        }

        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            var message = error.Error switch
            {
                null => "unknown error",
                Exception cause => cause.Message,
                var other => Convert.ToString(other, CultureInfo.InvariantCulture) ?? "unknown error",
            };
            var type = error.StatusCode?.ToString(CultureInfo.InvariantCulture) ?? error.ErrorType ?? "_OTHER";

            if (_decides.Remove(callId, out var decide))
            {
                // A decide call that failed: end its model call span, then its operation span.
                if (decide.ChildSpan is { } child)
                {
                    child.Set("http.response.status_code", error.StatusCode is { } status ? (long)status : null);
                    child.Fail(message, type);
                    End(child);
                }

                if (decide.RootSpan is { } root)
                {
                    root.Set("http.response.status_code", error.StatusCode is { } status ? (long)status : null);
                    root.Fail(message, type);
                    End(root);
                }

                return;
            }

            if (!_calls.Remove(callId, out var state))
            {
                return;
            }

            if (state.Chat is { } chat)
            {
                chat.Set("http.response.status_code", error.StatusCode is { } status ? (long)status : null);
                chat.Fail(message, type);
                chat.Events.Add(("exception", NowNano(), ExceptionAttributes(error.ErrorType ?? "_OTHER", message)));
                End(chat);
            }

            foreach (var span in new[] { state.Step, state.Generation.Span })
            {
                span?.Set("http.response.status_code", error.StatusCode is { } status ? (long)status : null);
                span?.Fail(message, type);
            }

            if (state.Step is { } step)
            {
                End(step);
            }

            if (!state.Generation.Keyed)
            {
                EndGeneration(state.Generation);
            }
        }
    }

    internal static string Iso(DateTimeOffset at) =>
        at.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    private static long NowNano() => ToNano(DateTimeOffset.UtcNow);

    private static long ToNano(DateTimeOffset at) => (at.UtcTicks - DateTimeOffset.UnixEpoch.UtcTicks) * 100;

    private static string RandomHex(int bytes) =>
        Convert.ToHexString(RandomNumberGenerator.GetBytes(bytes)).ToLowerInvariant();

    private static OrderedDictionary<string, object> ExceptionAttributes(string type, string message) =>
        new(StringComparer.Ordinal) { ["exception.type"] = type, ["exception.message"] = message };

    private static Dictionary<string, object?> Message(string? type, params (string Key, object? Value)[] fields)
    {
        var value = new Dictionary<string, object?>(StringComparer.Ordinal);
        if (type is not null)
        {
            value["type"] = type;
        }

        foreach (var (key, field) in fields)
        {
            value[key] = field;
        }

        return value;
    }

    private static Dictionary<string, object?> ToolDefinition(IReadOnlyDictionary<string, object?> tool)
    {
        var definition = new Dictionary<string, object?>(StringComparer.Ordinal) { ["type"] = "function" };
        definition["name"] = tool.GetValueOrDefault("name");
        if (tool.TryGetValue("description", out var description) && description is not null)
        {
            definition["description"] = description;
        }

        if (tool.TryGetValue("inputSchema", out var schema) && schema is not null)
        {
            definition["inputSchema"] = schema;
        }

        return definition;
    }

    // The same attribution goes on the scope and on the spans a model call creates inside it.
    private static IEnumerable<(string Key, object Value)> Attribution(AiTraceActiveScope? active)
    {
        if (active is null)
        {
            yield break;
        }

        var scope = active.Scope;
        yield return ("gen_ai.agent.name", scope.Agent);
        yield return ("e2e.test.title", scope.Test);
        yield return ("e2e.test.id", scope.TestId);
        yield return ("e2e.test.attempt", (long)scope.Attempt);
        yield return ("e2e.target", scope.Target);
        if (scope.Api is not null)
        {
            yield return ("e2e.step.api", scope.Api);
            yield return ("e2e.step.label", scope.Label ?? "");
        }
    }

    // Redact the whole label before truncating it for display.
    private string ScopeDisplayName(AiTraceActiveScope active)
    {
        var scope = active.Scope;
        if (scope.Api is not null)
        {
            var label = _redact(scope.Label ?? "");
            return label.Length == 0
                ? scope.Api
                : scope.Api
                    + " "
                    + JsonSerializer.Serialize(
                        label.Length <= AiTrace.MaxLabelChars ? label : label[..AiTrace.MaxLabelChars] + "…",
                        AiTrace.Options
                    );
        }

        var parts = new List<string> { scope.Test };
        if (!string.Equals(scope.Agent, "default", StringComparison.Ordinal))
        {
            parts.Add("as " + scope.Agent);
        }

        if (scope.Attempt > 0)
        {
            parts.Add("attempt " + (scope.Attempt + 1).ToString(CultureInfo.InvariantCulture));
        }

        return string.Join(" · ", parts);
    }

    private static void SetUsage(AiTraceSpan span, object? usage)
    {
        if (usage is not IReadOnlyDictionary<string, object?> record)
        {
            return;
        }

        SetCount(span, "gen_ai.usage.input_tokens", record.GetValueOrDefault("inputTokens"));
        SetCount(span, "gen_ai.usage.output_tokens", record.GetValueOrDefault("outputTokens"));
        if (record.GetValueOrDefault("inputTokenDetails") is IReadOnlyDictionary<string, object?> input)
        {
            SetCount(span, "gen_ai.usage.cache_read.input_tokens", input.GetValueOrDefault("cacheReadTokens"));
            SetCount(span, "gen_ai.usage.cache_write.input_tokens", input.GetValueOrDefault("cacheWriteTokens"));
            SetCount(span, "ai.usage.inputTokenDetails.noCacheTokens", input.GetValueOrDefault("noCacheTokens"));
        }
    }

    private static void SetCount(AiTraceSpan span, string key, object? value)
    {
        // OTLP encodes an integer as an int64, so a number outside it is left out, as upstream's attributes() does (Math.abs(value) < 2 ** 63).
        switch (value)
        {
            case int or long:
                span.Attributes[key] = Convert.ToInt64(value, CultureInfo.InvariantCulture);
                break;
            case double number when double.IsFinite(number) && Math.Abs(number) < 9223372036854775808.0:
                span.Attributes[key] = number == Math.Floor(number) ? (object)(long)number : number;
                break;
        }
    }

    private AiTraceSpan Start(string name, int kind, AiTraceSpan? parent, AiTraceActiveScope? active)
    {
        var span = new AiTraceSpan
        {
            TraceId = parent?.TraceId ?? RandomHex(16),
            SpanId = RandomHex(8),
            ParentSpanId = parent?.SpanId,
            Name = name,
            Kind = kind,
            StartNano = NowNano(),
        };
        foreach (var (key, value) in Attribution(active))
        {
            span.Attributes[key] = value;
        }

        _open[span.SpanId] = span;
        return span;
    }

    private void End(AiTraceSpan span, long? endNano = null)
    {
        if (span.Ended)
        {
            return;
        }

        span.Ended = true;
        span.EndNano = Math.Max(span.StartNano, endNano ?? NowNano());
        _open.Remove(span.SpanId);
        if (!_disposed)
        {
            _ended.Add(span);
        }
    }

    // Mark spans left open when the run was cut short.
    private static void Abort(AiTraceSpan span, string message)
    {
        span.Attributes["error.type"] = "aborted";
        span.StatusCode = AiTraceSpan.Error;
        span.StatusMessage = message;
    }

    // A failed turn that the loop asked again is not the generation's verdict, and a generation the loop has not ended stays open.
    private void Reopen(Generation generation)
    {
        var span = generation.Span;
        if (span.Ended)
        {
            if (!_ended.Remove(span))
            {
                return;
            }

            span.Ended = false;
            span.EndNano = null;
            _open[span.SpanId] = span;
        }

        if (span.StatusCode == AiTraceSpan.Error)
        {
            span.StatusCode = AiTraceSpan.Ok;
            span.StatusMessage = null;
            span.Attributes.Remove("error.type");
            span.Attributes.Remove("http.response.status_code");
        }
    }

    private void EndGeneration(Generation generation, long? endNano = null)
    {
        if (generation.Scope is not null && endNano is null)
        {
            return;
        }

        var span = generation.Span;
        if (span.Ended)
        {
            return;
        }

        span.Set("gen_ai.usage.input_tokens", generation.InputTokens);
        span.Set("gen_ai.usage.output_tokens", generation.OutputTokens);
        End(span, endNano);
    }

    /// <summary>A replayed step makes no model call and never gets here.</summary>
    private AiTraceSpan ScopeSpan(AiTraceActiveScope active)
    {
        if (_scopeSpans.TryGetValue(active, out var existing))
        {
            return existing;
        }

        var parent = active.Parent is null ? null : ScopeSpan(active.Parent);
        var span = new AiTraceSpan
        {
            TraceId = parent?.TraceId ?? RandomHex(16),
            SpanId = RandomHex(8),
            ParentSpanId = parent?.SpanId,
            Name = "",
            Kind = AiTraceSpan.Internal,
            StartNano = active.StartMs * 1_000_000,
        };
        foreach (var (key, value) in Attribution(active))
        {
            span.Attributes[key] = value;
        }

        _open[span.SpanId] = span;
        _scopeSpans[active] = span;
        _scopes.Add(active);
        return span;
    }

    // Read the verdict only once the scope has settled.
    private void EndScope(AiTraceActiveScope active)
    {
        var span = ScopeSpan(active);
        span.Name = ScopeDisplayName(active);
        var endMs = active.EndMs;
        var end = Math.Max(active.StartMs, endMs ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) * 1_000_000;
        foreach (var generation in _deferred.Where(generation => ReferenceEquals(generation.Scope, active)).ToList())
        {
            _deferred.Remove(generation);
            if (!generation.Span.Ended)
            {
                if (endMs is null)
                {
                    Abort(generation.Span, "run ended before this did");
                }

                EndGeneration(generation, end);
            }
        }

        if (endMs is null)
        {
            Abort(span, "run ended before this did");
        }
        else if (
            active.Verdict?.Invoke() is { } verdict
            && !string.Equals(verdict.Status, "passed", StringComparison.Ordinal)
            && !string.Equals(verdict.Status, "skipped", StringComparison.Ordinal)
        )
        {
            span.Attributes["error.type"] = verdict.ErrorCode ?? verdict.Status;
            var message = _redact(verdict.ErrorMessage ?? verdict.Status).Split('\n', 2)[0];
            span.StatusCode = AiTraceSpan.Error;
            span.StatusMessage = message;
        }

        End(span, end);
    }

    // The span as it is written: derived fields first, then every name and value redacted, so no raw field is added afterwards.
    private JsonObject Redacted(AiTraceSpan span)
    {
        var json = new JsonObject { ["traceId"] = span.TraceId, ["spanId"] = span.SpanId };
        if (span.ParentSpanId is { } parent)
        {
            json["parentSpanId"] = parent;
        }

        var attributes = new JsonArray();
        var taken = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (key, value) in span.Attributes)
        {
            if (ToAttribute(key, value, taken) is { } attribute)
            {
                attributes.Add(attribute);
            }
        }

        json["name"] = _redact(span.Name);
        json["kind"] = span.Kind;
        json["startTimeUnixNano"] = span.StartNano.ToString(CultureInfo.InvariantCulture);
        json["endTimeUnixNano"] = (span.EndNano ?? span.StartNano).ToString(CultureInfo.InvariantCulture);
        json["attributes"] = attributes;
        if (span.Events.Count > 0)
        {
            json["events"] = new JsonArray([
                .. span.Events.Select(entry =>
                {
                    var eventAttributes = new JsonArray();
                    var eventTaken = new HashSet<string>(StringComparer.Ordinal);
                    foreach (var (key, value) in entry.Attributes)
                    {
                        if (ToAttribute(key, value, eventTaken) is { } attribute)
                        {
                            eventAttributes.Add(attribute);
                        }
                    }

                    return (JsonNode)
                        new JsonObject
                        {
                            ["timeUnixNano"] = entry.TimeNano.ToString(CultureInfo.InvariantCulture),
                            ["name"] = _redact(entry.Name),
                            ["attributes"] = eventAttributes,
                        };
                }),
            ]);
        }

        var status = new JsonObject();
        if (span.StatusCode != AiTraceSpan.Ok)
        {
            if (span.StatusMessage is { Length: > 0 } message)
            {
                status["message"] = _redact(message);
            }

            status["code"] = span.StatusCode;
        }

        json["status"] = status;
        return json;
    }

    // Keep only the scalar and array forms the recorder emits.
    private JsonObject? ToAttribute(string key, object value, HashSet<string> taken)
    {
        JsonObject? any;
        switch (value)
        {
            case string text:
                any = new JsonObject
                {
                    ["stringValue"] = AiTraceContent.RedactedContent(key, text, _redact) ?? _redact(text),
                };
                break;
            case bool flag:
                any = new JsonObject { ["boolValue"] = flag };
                break;
            case long whole when BigInteger.Abs(whole) < BigInteger.Pow(2, 63):
                any = Number(AiTraceContent.RedactedNumber(whole, _redact));
                break;
            case double fractional when double.IsFinite(fractional) && Math.Abs(fractional) < Math.Pow(2, 63):
                any = Number(AiTraceContent.RedactedNumber(fractional, _redact));
                break;
            case string[] list:
                any = new JsonObject
                {
                    ["arrayValue"] = new JsonObject
                    {
                        ["values"] = new JsonArray([
                            .. list.Select(item => (JsonNode)new JsonObject { ["stringValue"] = _redact(item) }),
                        ]),
                    },
                };
                break;
            default:
                return null;
        }

        return new JsonObject { ["key"] = AiTraceContent.UniqueName(taken, _redact(key)), ["value"] = any };
    }

    private static JsonObject Number(object value) =>
        value switch
        {
            long whole => new JsonObject { ["intValue"] = whole },
            double fractional => new JsonObject { ["doubleValue"] = fractional },
            _ => new JsonObject { ["stringValue"] = (string)value },
        };

    private static JsonObject Resource(List<JsonObject> spans) =>
        new()
        {
            ["resource"] = new JsonObject
            {
                ["attributes"] = new JsonArray(
                    new JsonObject
                    {
                        ["key"] = "service.name",
                        ["value"] = new JsonObject { ["stringValue"] = "e2e" },
                    }
                ),
            },
            ["scopeSpans"] = new JsonArray(
                new JsonObject
                {
                    ["scope"] = new JsonObject
                    {
                        ["name"] = ScopeName,
                        ["version"] = typeof(AiTraceRecorder).Assembly.GetName().Version?.ToString(3) ?? "0.0.0",
                    },
                    ["spans"] = new JsonArray([.. spans.Select(span => (JsonNode)span)]),
                }
            ),
        };

    /// <summary>One generation: the model calls of one step (or one nested call), shared by every generation made under the same step scope.</summary>
    private sealed class Generation(AiTraceSpan span, string? functionId, bool Keyed)
    {
        public AiTraceSpan Span { get; } = span;

        public string? FunctionId { get; } = functionId;

        /// <summary>True for a generation shared by keyed turns: it stays open until its loop or step ends it.</summary>
        public bool Keyed { get; } = Keyed;

        public bool Named { get; set; }

        /// <summary>The step scope a keyed generation also ends with when its loop never ends it.</summary>
        public AiTraceActiveScope? Scope { get; set; }

        public bool HasInput { get; set; }

        public int Steps { get; set; }

        public long? InputTokens { get; private set; }

        public long? OutputTokens { get; private set; }

        public void Add(object? usage)
        {
            if (usage is not IReadOnlyDictionary<string, object?> record)
            {
                return;
            }

            InputTokens = Sum(InputTokens, record.GetValueOrDefault("inputTokens"));
            OutputTokens = Sum(OutputTokens, record.GetValueOrDefault("outputTokens"));
        }

        private static long? Sum(long? total, object? value) =>
            value is int or long ? (total ?? 0) + Convert.ToInt64(value, CultureInfo.InvariantCulture) : total;
    }

    /// <summary>A decide call: the span of the operation, and while its model call runs the span of that call.</summary>
    private sealed class DecideCall
    {
        public required AiTraceSpan RootSpan { get; init; }

        public AiTraceSpan? ChildSpan { get; set; }
    }

    private sealed class CallState(Generation generation)
    {
        public Generation Generation { get; } = generation;

        public AiTraceSpan? Step { get; set; }

        public AiTraceSpan? Chat { get; set; }

        public long? ChatEndNano { get; set; }

        public string? Provider { get; set; }

        public string ModelId { get; set; } = "";

        public object? Instructions { get; set; }

        public IReadOnlyList<object?>? Messages { get; set; }

        public object? ToolChoice { get; set; }
    }
}
