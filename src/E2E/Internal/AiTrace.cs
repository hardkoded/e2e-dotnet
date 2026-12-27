// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace E2E.Internal;

// AI trace recording for E2E_AI_TRACE, the port's counterpart of `e2e run --ai-trace`: every model round trip a test makes, as local OTLP
// JSON (upstream core internal/ai-trace.ts for the attribution, @e2e-dev/otel for the recorder, run/ai-trace.ts for the collector).
// Each attempt groups its steps, model calls and tools as spans, in the GenAI semantic conventions. This is local only, not telemetry.
//
// Upstream's recorder is an AI SDK telemetry integration. The port has no AI SDK, so AiTraceModel feeds the same events to the recorder
// from the model seam, and the recorder keeps upstream's event methods. Attribution comes from an async-local scope that the step
// recorder enters per step, so no model call site needs to know it is traced.

/// <summary>What the run layer knows about the code that is calling the model.</summary>
internal sealed record AiTraceScope
{
    [JsonPropertyName("test")]
    public required string Test { get; init; }

    [JsonPropertyName("testId")]
    public required string TestId { get; init; }

    [JsonPropertyName("target")]
    public required string Target { get; init; }

    /// <summary>The configured agent the attempt runs as.</summary>
    [JsonPropertyName("agent")]
    public required string Agent { get; init; }

    /// <summary>Zero-based attempt index.</summary>
    [JsonPropertyName("attempt")]
    public required int Attempt { get; init; }

    [JsonPropertyName("api")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Api { get; init; }

    [JsonPropertyName("label")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Label { get; init; }
}

/// <summary>How an attempt or a step settled: upstream's <c>Verdict</c>.</summary>
internal sealed record AiTraceVerdict(string Status, string? ErrorCode = null, string? ErrorMessage = null);

/// <summary>Shared timing and verdict for an attempt or step. Each recorder owns its spans (upstream's <c>ActiveScope</c>).</summary>
internal sealed class AiTraceActiveScope(AiTraceScope scope, AiTraceActiveScope? parent = null, long? startMs = null)
{
    public AiTraceScope Scope { get; } = scope;

    public AiTraceActiveScope? Parent { get; } = parent;

    public long StartMs { get; } = startMs ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    public long? EndMs { get; set; }

    /// <summary>Read once the scope has settled; a step's verdict is read live from its record.</summary>
    public Func<AiTraceVerdict?>? Verdict { get; set; }
}

/// <param name="CallId">The id of the model call.</param>
/// <param name="OperationId">The AI SDK operation: <c>ai.generateText</c> or <c>ai.streamText</c>.</param>
/// <param name="FunctionId">The SDK function id, which names a generation made outside a scope.</param>
/// <param name="GenerationKey">
/// Calls that share a key are the steps of one generation. The port's agent loop makes one model call per turn, where the AI SDK makes
/// one <c>generateText</c> call for all of them.
/// </param>
internal sealed record AiTraceStartEvent(
    string CallId,
    string OperationId,
    string? FunctionId = null,
    object? GenerationKey = null
);

internal sealed record AiTraceStepStartEvent(
    string CallId,
    int StepNumber,
    string? Provider,
    string ModelId,
    object? Instructions,
    IReadOnlyList<object?> Messages,
    object? ToolChoice = null
);

internal sealed record AiTraceModelCallStartEvent(
    string CallId,
    object? Instructions = null,
    IReadOnlyList<object?>? Messages = null,
    IReadOnlyList<IReadOnlyDictionary<string, object?>>? Tools = null,
    object? ToolChoice = null
);

internal sealed record AiTraceModelCallEndEvent(string CallId, double? ResponseTimeMs = null);

internal sealed record AiTraceResponse(
    string? Id = null,
    string? ModelId = null,
    object? Timestamp = null,
    IReadOnlyList<object?>? Messages = null
);

internal sealed record AiTraceStepEndEvent(
    string CallId,
    int StepNumber,
    object? Content,
    object? FinishReason,
    object? Usage,
    AiTraceResponse Response,
    object? ProviderMetadata = null
);

/// <summary>
/// What the decide operation's start reports (the port's shape of the AI SDK's <c>DecideStartEvent</c>): the call id, the
/// decision model, the shared state, and the questions.
/// </summary>
internal sealed record AiTraceDecideStartEvent(
    string CallId,
    string Provider,
    string ModelId,
    IReadOnlyList<object?> State,
    IReadOnlyDictionary<string, object?>? Questions
);

/// <summary>What the decision model call's start reports (the port's shape of the AI SDK's <c>DecisionModelCallStartEvent</c>).</summary>
internal sealed record AiTraceDecisionModelCallStartEvent(
    string CallId,
    string Provider,
    string ModelId,
    IReadOnlyList<object?> State,
    IReadOnlyDictionary<string, object?>? Questions
);

/// <summary>What the decision model call's end reports (the port's shape of the AI SDK's <c>DecisionModelCallEndEvent</c>).</summary>
internal sealed record AiTraceDecisionModelCallEndEvent(
    string CallId,
    string? ResponseId,
    string? ModelId,
    object? Usage,
    IReadOnlyDictionary<string, object?>? Answers,
    object? ProviderMetadata
);

/// <summary>What the decide operation's end reports (the port's shape of the AI SDK's <c>DecideEndEvent</c>).</summary>
internal sealed record AiTraceDecideEndEvent(string CallId, IReadOnlyDictionary<string, object?>? Answers);

internal sealed record AiTraceEndEvent(string CallId);

/// <param name="CallId">The generation that failed.</param>
/// <param name="Error">What the provider threw.</param>
/// <param name="StatusCode">The HTTP status of a provider rejection, when it had one (upstream's <c>error.statusCode</c>).</param>
/// <param name="ErrorType">The kind of exception, as the SDK names it (upstream's <c>exception.type</c>).</param>
internal sealed record AiTraceErrorEvent(
    string? CallId,
    object? Error,
    int? StatusCode = null,
    string? ErrorType = null
);

/// <summary>Upstream's <c>withAiTraceScope</c> and <c>withAiTraceStep</c>: the attribution of the model calls made inside.</summary>
internal static class AiTraceScopes
{
    private static readonly AsyncLocal<AiTraceActiveScope?> Storage = new();

    /// <summary>The scope of the calling async context, when inside an attempt.</summary>
    public static AiTraceActiveScope? Current => Storage.Value;

    /// <summary>
    /// Runs <paramref name="work"/> with <paramref name="active"/> as the attribution for every model call inside. The change stays with
    /// this call and what it starts, because the helper is <c>async</c>: the caller's own context is restored when the call yields.
    /// </summary>
    public static async Task<T> WithAiTraceScope<T>(AiTraceActiveScope active, Func<Task<T>> work)
    {
        Storage.Value = active;
        return await work().ConfigureAwait(false);
    }

    /// <summary>
    /// Runs <paramref name="work"/> as one attempt: keeps the verdict <paramref name="verdict"/> reads from its result, and a failed
    /// verdict when it throws, and ends the scope when it settles. Upstream's <c>withAiTraceScope</c>.
    /// </summary>
    public static async Task<T> WithAiTraceScope<T>(
        AiTraceScope scope,
        Func<Task<T>> work,
        Func<T, AiTraceVerdict?>? verdict = null
    )
    {
        var active = new AiTraceActiveScope(scope);
        try
        {
            var result = await WithAiTraceScope(active, work).ConfigureAwait(false);
            if (verdict is not null)
            {
                var settled = verdict(result);
                active.Verdict = () => settled;
            }

            return result;
        }
        catch
        {
            var failed = new AiTraceVerdict("failed");
            active.Verdict = () => failed;
            throw;
        }
        finally
        {
            active.EndMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        }
    }

    /// <summary>
    /// Narrows the current attempt scope to one public API step, whose verdict is read from <paramref name="verdict"/> once the step is
    /// over. Outside an attempt scope there is nothing to narrow, and the work runs as is.
    /// </summary>
    public static Task<T> WithAiTraceStep<T>(
        string api,
        string label,
        Func<Task<T>> work,
        Func<AiTraceVerdict?>? verdict = null,
        Action<AiTraceActiveScope>? created = null
    )
    {
        if (Storage.Value is not { } parent)
        {
            return work();
        }

        var active = new AiTraceActiveScope(parent.Scope with { Api = api, Label = label }, parent.Parent ?? parent)
        {
            Verdict = verdict,
        };
        created?.Invoke(active);
        // Not an async method, as upstream's withAiTraceStep is not one: no extra state-machine frame sits in a failure's stack, so
        // the report names the step's call site, and no finally turn lets a poll that cut the step return first and report it as not awaited.
        var previous = Storage.Value;
        Storage.Value = active;
        Task<T> pending;
        try
        {
            pending = work();
        }
        catch (Exception cause)
        {
            Storage.Value = previous;
            active.EndMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            return Task.FromException<T>(cause);
        }

        Storage.Value = previous;
        _ = pending.ContinueWith(
            static (_, state) => ((AiTraceActiveScope)state!).EndMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            active,
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default
        );
        return pending;
    }
}

/// <summary>
/// What a recorder drains: complete OTLP resources, as <c>@e2e-dev/otel</c>'s <c>AiTraceSnapshot</c>. A failed batch invalidates the
/// whole file.
/// </summary>
internal sealed record AiTraceDocument
{
    public IReadOnlyList<JsonNode> ResourceSpans { get; init; } = [];

    public bool Failed { get; init; }
}

/// <summary>Concatenates complete OTLP resources in arrival order. Upstream's <c>AiTraceCollector</c>.</summary>
internal sealed class AiTraceCollector
{
    private readonly Lock _gate = new();
    private readonly List<JsonNode> _resourceSpans = [];
    private bool _failed;

    public void Merge(AiTraceDocument snapshot)
    {
        lock (_gate)
        {
            if (snapshot.Failed)
            {
                _failed = true;
            }
            else
            {
                _resourceSpans.AddRange(snapshot.ResourceSpans);
            }
        }
    }

    /// <summary>The document to write: one <c>TracesData</c>.</summary>
    public AiTraceDocument Document()
    {
        lock (_gate)
        {
            return _failed
                ? throw new InvalidOperationException("could not serialize the AI trace")
                : new AiTraceDocument { ResourceSpans = [.. _resourceSpans.Select(node => node.DeepClone())] };
        }
    }

    public int Size
    {
        get
        {
            lock (_gate)
            {
                return _resourceSpans.Count;
            }
        }
    }
}

internal static class AiTrace
{
    /// <summary>Longest step label quoted in a run name before truncation.</summary>
    internal const int MaxLabelChars = 80;

    internal static readonly JsonSerializerOptions Options = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new BinaryNoteConverter(), new MemoryNoteConverter(), new BigIntegerConverter() },
    };

    // The sessions of a test process write one document per file, which is rewritten whole. A rewrite costs the size of the whole
    // document, so a busy process rewrites it at most every FlushInterval and once more when it exits.
    private static readonly ConcurrentDictionary<string, TraceFile> Files = new(StringComparer.Ordinal);
    private static readonly TimeSpan FlushInterval = TimeSpan.FromSeconds(2);
    private static int _exitHooked;

    /// <summary>JSON with binary views omitted and every string and key redacted once serialization has exposed its value. Upstream's <c>stringify</c>.</summary>
    public static string Stringify(object? value, Func<string, string>? redact = null)
    {
        if (redact is null)
        {
            return JsonSerializer.Serialize(value, Options);
        }

        return Redacted(JsonSerializer.SerializeToNode(value, Options), redact)?.ToJsonString(Options) ?? "null";
    }

    /// <summary>
    /// The trace file of this process under <paramref name="outputDirectory"/>. A test run may use several processes (one per test
    /// project), so each writes its own file instead of racing for <c>ai-trace.json</c>.
    /// </summary>
    public static string PathFor(string outputDirectory) =>
        Path.Combine(
            outputDirectory,
            "ai-trace-" + Environment.ProcessId.ToString(CultureInfo.InvariantCulture) + ".json"
        );

    /// <summary>
    /// The trace file of this process under <paramref name="outputDirectory"/> once it exists, else null. Only a file this process collected into counts: the name
    /// carries the process id, which a later process may reuse, so a file on disk alone says nothing about this run. Pending records are written first, so the
    /// file a reporter is told of holds every session so far. Upstream's <c>aiTracePath</c> of <c>FinishedRun</c>.
    /// </summary>
    public static string? WrittenPath(string outputDirectory)
    {
        var path = PathFor(outputDirectory);
        if (!Files.TryGetValue(path, out var file))
        {
            return null;
        }

        file.FlushQuietly();
        return file.Failure is null && File.Exists(path) ? path : null;
    }

    /// <summary>
    /// The run error of a trace file under <paramref name="outputDirectory"/> that could not be written, else null. It reads the failure
    /// known so far and writes nothing, so a report written after each session does not defeat <see cref="FlushInterval"/>. The failure
    /// of upstream's <c>writeAiTrace</c> (<c>run/runner.ts</c>).
    /// </summary>
    public static ReportError? WriteFailure(string outputDirectory) =>
        Files.TryGetValue(PathFor(outputDirectory), out var file) && file.Failure is { } reason
            ? new ReportError("REPORT_WRITE_FAILED", "the AI trace could not be written: " + reason, "report")
            {
                Category = "infrastructure",
            }
            : null;

    /// <summary>Takes everything the recorder holds and adds it to the process's document for <paramref name="path"/>, which is written soon after.</summary>
    public static void Collect(AiTraceRecorder recorder, string path)
    {
        var snapshot = recorder.Drain(all: true);
        recorder.Dispose();
        if (snapshot.ResourceSpans.Count == 0 && !snapshot.Failed)
        {
            return;
        }

        if (Interlocked.Exchange(ref _exitHooked, 1) == 0)
        {
            AppDomain.CurrentDomain.ProcessExit += (_, _) => FlushAll();
        }

        var file = Files.GetOrAdd(path, static key => new TraceFile(key));
        file.Merge(snapshot);
        file.Flush(force: false);
    }

    // A process that exits cleanly writes what the interval held back. A file that cannot be written is the trace's loss, not the run's.
    private static void FlushAll()
    {
        foreach (var file in Files.Values)
        {
            try
            {
                file.Flush(force: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                E2E.OutputCapture.Error.WriteLine(
                    "[e2e] could not write the AI trace " + file.Path + ": " + ex.Message
                );
            }
        }
    }

    private static JsonNode? Redacted(JsonNode? node, Func<string, string> redact)
    {
        switch (node)
        {
            case JsonObject record:
                var copy = new JsonObject();
                foreach (var (key, entry) in record)
                {
                    copy[redact(key)] = Redacted(entry, redact);
                }

                return copy;
            case JsonArray list:
                return new JsonArray([.. list.Select(item => Redacted(item, redact))]);
            case JsonValue value when value.TryGetValue<string>(out var text):
                return JsonValue.Create(redact(text));
            default:
                return node?.DeepClone();
        }
    }

    private sealed class TraceFile(string path)
    {
        private readonly Lock _gate = new();
        private long _written;
        private bool _dirty;
        private Timer? _pending;

        public string Path { get; } = path;

        // A snapshot that could not be serialized fails the file for good; a write that failed, until a later one succeeds.
        private volatile string? _serializationFailure;
        private volatile string? _writeFailure;

        /// <summary>Why the file is not what was collected, else null: no file is reported for it while this is set.</summary>
        public string? Failure => _serializationFailure ?? _writeFailure;

        public void Merge(AiTraceDocument snapshot)
        {
            // Known before the write, which may be held back: the report written after this session says so.
            if (snapshot.Failed)
            {
                _serializationFailure = "could not serialize the AI trace";
            }

            Collector.Merge(snapshot);
        }

        public void FlushQuietly()
        {
            try
            {
                Flush(force: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                E2E.OutputCapture.Error.WriteLine("[e2e] could not write the AI trace " + Path + ": " + ex.Message);
            }
        }

        public AiTraceCollector Collector { get; } = new();

        public void Flush(bool force)
        {
            lock (_gate)
            {
                if (!force)
                {
                    _dirty = true;
                }

                if (!_dirty)
                {
                    return;
                }

                if (!force && _written != 0 && Stopwatch.GetElapsedTime(_written) is var since && since < FlushInterval)
                {
                    // One pending write at a time: a process that is killed before it exits still leaves the last sessions' records.
                    _pending ??= new Timer(_ => FlushQuietly(), null, FlushInterval - since, Timeout.InfiniteTimeSpan);
                    return;
                }

                _pending?.Dispose();
                _pending = null;

                try
                {
                    Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
                    // One line: an OTLP JSON file holds one `TracesData` per line.
                    var document = new JsonObject
                    {
                        ["resourceSpans"] = new JsonArray([.. Collector.Document().ResourceSpans]),
                    };
                    AtomicWrite.WriteFileAtomic(Path, document.ToJsonString(Options) + "\n");
                    _writeFailure = null;
                    _dirty = false;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    _writeFailure = ex.Message;
                    throw;
                }
                catch (InvalidOperationException ex)
                {
                    // A trace that could not be serialized is withheld whole: the earlier file would omit the failed session, so
                    // it goes too, and it must not fail the run that asked for it.
                    E2E.OutputCapture.Error.WriteLine("[e2e] could not write the AI trace " + Path + ": " + ex.Message);
                    _serializationFailure = ex.Message;
                    _dirty = false;
                    _pending?.Dispose();
                    _pending = null;
                    File.Delete(Path);
                }
                finally
                {
                    _written = Stopwatch.GetTimestamp();
                }
            }
        }
    }

    private sealed class BinaryNoteConverter : JsonConverter<byte[]>
    {
        public override byte[] Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            throw new NotSupportedException();

        public override void Write(Utf8JsonWriter writer, byte[] value, JsonSerializerOptions options) =>
            writer.WriteStringValue(
                "[binary " + value.Length.ToString(CultureInfo.InvariantCulture) + " bytes omitted]"
            );
    }

    private sealed class MemoryNoteConverter : JsonConverter<ReadOnlyMemory<byte>>
    {
        public override ReadOnlyMemory<byte> Read(
            ref Utf8JsonReader reader,
            Type typeToConvert,
            JsonSerializerOptions options
        ) => throw new NotSupportedException();

        public override void Write(Utf8JsonWriter writer, ReadOnlyMemory<byte> value, JsonSerializerOptions options) =>
            writer.WriteStringValue(
                "[binary " + value.Length.ToString(CultureInfo.InvariantCulture) + " bytes omitted]"
            );
    }

    private sealed class BigIntegerConverter : JsonConverter<BigInteger>
    {
        public override BigInteger Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            throw new NotSupportedException();

        public override void Write(Utf8JsonWriter writer, BigInteger value, JsonSerializerOptions options) =>
            writer.WriteStringValue(value.ToString(CultureInfo.InvariantCulture));
    }
}
