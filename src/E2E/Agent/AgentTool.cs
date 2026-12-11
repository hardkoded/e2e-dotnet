// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using Json.Schema;

namespace E2E;

/// <summary>
/// Builds a project tool from the <see cref="ServiceValues"/> tests get, so the tool can call the config's services: upstream's
/// <c>({ services }) =&gt; defineTool(...)</c> entry of an agent's <c>tools</c> (<c>AgentToolFactory</c>). It runs synchronously, possibly more than once,
/// and returns the tool; the tool's own execute function awaits the service. A throw, or a null return, is <c>INVALID_CONFIG</c>.
/// </summary>
/// <param name="services">The values of the config's services, the object tests get.</param>
public delegate AgentTool AgentToolFactory(ServiceValues services);

/// <summary>
/// A project tool the agent offers to the model beside its own: upstream's <c>defineTool</c>. It declares whether it
/// changes the application and which platforms it is offered on; the agent owns dispatch and accounting. The tool's
/// name is its key in <see cref="AgentOptions.Tools"/>.
/// </summary>
public sealed class AgentTool
{
    private readonly Func<JsonObject, AgentToolContext, CancellationToken, Task<JsonNode?>> _run;
    private readonly Func<JsonObject, JsonNode?, AgentToolModelOutput>? _toModelOutput;

    /// <param name="description">What the model is told the tool does.</param>
    /// <param name="inputSchema">The JSON schema of the tool's input.</param>
    /// <param name="mutates">Whether running the tool can change the application. A mutating tool takes an action slot and ends replay of the step.</param>
    /// <param name="executeAsync">Runs the tool with its input as the model wrote it, and answers what the model reads.</param>
    /// <param name="platforms">The engine platforms the tool is offered on. Null means every platform.</param>
    public AgentTool(
        string description,
        JsonObject inputSchema,
        bool mutates,
        Func<JsonObject, CancellationToken, Task<string>> executeAsync,
        IReadOnlyList<string>? platforms = null
    )
        : this(description, inputSchema, mutates, Ignoring(executeAsync), platforms) { }

    /// <summary>
    /// A tool that reaches the harness through <see cref="AgentToolContext"/>: upstream's <c>getToolContext</c>. It can look at
    /// the screen (a read-only tool only) and keep what it saw as a screenshot of the step.
    /// </summary>
    /// <param name="description">What the model is told the tool does.</param>
    /// <param name="inputSchema">The JSON schema of the tool's input.</param>
    /// <param name="mutates">Whether running the tool can change the application. A mutating tool takes an action slot and ends replay of the step.</param>
    /// <param name="executeAsync">Runs the tool with its input as the model wrote it and the context of the step, and answers what the model reads.</param>
    /// <param name="platforms">The engine platforms the tool is offered on. Null means every platform.</param>
    public AgentTool(
        string description,
        JsonObject inputSchema,
        bool mutates,
        Func<JsonObject, AgentToolContext, CancellationToken, Task<string>> executeAsync,
        IReadOnlyList<string>? platforms = null
    )
        : this(description, inputSchema, mutates, Texting(executeAsync), platforms) { }

    /// <summary>
    /// A tool that answers a structured value: upstream's <c>execute</c> returning an object, with an optional <c>toModelOutput</c>. A result
    /// is read by the model as its JSON, cut at 16 KiB, unless <paramref name="toModelOutput"/> renders it; it is redacted first, a number
    /// that spells a configured secret included. A read-only tool without a <c>toModelOutput</c> replays in a cached run: its result is
    /// compared with the recorded one, and the step hands over to the agent when it differs (under <c>cache.strict</c> it fails with
    /// <c>REPLAY_MISSING</c> instead). With a <c>toModelOutput</c>, the converter gets numbers unredacted and its rendered text is redacted before the model reads it.
    /// </summary>
    /// <param name="description">What the model is told the tool does.</param>
    /// <param name="inputSchema">The JSON schema of the tool's input.</param>
    /// <param name="mutates">Whether running the tool can change the application. A mutating tool takes an action slot and ends replay of the step.</param>
    /// <param name="executeAsync">Runs the tool with its input as the model wrote it and the context of the step, and answers its result.</param>
    /// <param name="platforms">The engine platforms the tool is offered on. Null means every platform.</param>
    /// <param name="toModelOutput">Renders the result for the model (text is redacted, numbers are not until the rendered text is) from the call's input and the result, upstream's <c>toModelOutput({ input, output })</c>. Null sends the result's JSON.</param>
    /// <param name="needsApproval">Decides per call whether the tool asks for approval, upstream's <c>needsApproval</c>. A tool that sets it is never replayed from a cache: the recording ends there as a gap.</param>
    public AgentTool(
        string description,
        JsonObject inputSchema,
        bool mutates,
        Func<JsonObject, AgentToolContext, CancellationToken, Task<JsonNode?>> executeAsync,
        IReadOnlyList<string>? platforms = null,
        Func<JsonObject, JsonNode?, AgentToolModelOutput>? toModelOutput = null,
        Func<JsonObject, CancellationToken, Task<bool>>? needsApproval = null
    )
    {
        ArgumentNullException.ThrowIfNull(description);
        ArgumentNullException.ThrowIfNull(inputSchema);
        ArgumentNullException.ThrowIfNull(executeAsync);
        if (platforms is not null && (platforms.Count == 0 || platforms.Any(string.IsNullOrEmpty)))
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                "platforms must be a non-empty list of platform names when present"
            );
        }

        Description = description;
        InputSchema = inputSchema;
        Mutates = mutates;
        _run = executeAsync;
        _toModelOutput = toModelOutput;
        NeedsApproval = needsApproval;
        Platforms = platforms?.ToArray();
    }

    public string Description { get; }

    public JsonObject InputSchema { get; }

    public bool Mutates { get; }

    /// <summary>Upstream's <c>needsApproval</c>: decides per call whether the tool asks for approval. Null means it never does.</summary>
    public Func<JsonObject, CancellationToken, Task<bool>>? NeedsApproval { get; }

    /// <summary>True for a tool the harness adds itself, such as the finding tool of <see cref="Explore"/>, which may take a name no project tool can.</summary>
    internal bool IsHarness { get; init; }

    /// <summary>The platforms the tool is offered on. Null means every platform.</summary>
    public IReadOnlyList<string>? Platforms { get; }

    /// <summary>
    /// Runs the tool with no step around it, and answers what the model would read: the text of a text result, the tool's own rendering, or
    /// the JSON of a structured one. A tool that reads its <see cref="AgentToolContext"/> fails there.
    /// </summary>
    public Func<JsonObject, CancellationToken, Task<string>> ExecuteAsync =>
        (input, cancellationToken) => RunAsync(input, AgentToolContext.Unavailable, cancellationToken);

    /// <summary>True when the tool is offered on <paramref name="platform"/>.</summary>
    public bool AppliesTo(string platform) => Platforms is null || Platforms.Contains(platform, StringComparer.Ordinal);

    /// <summary>
    /// Upstream's <c>replayCheck</c>: the check of a recorded input when a trace replay may run the tool again, else null: a read-only tool whose
    /// result reaches the model as it returned it (no <c>toModelOutput</c>) and that never asks for approval (no <c>needsApproval</c>). The check accepts a stored input only when the tool's
    /// <see cref="InputSchema"/> does, and judges a copy, so the input stays as stored; a schema that cannot judge the input rejects it. A tool that
    /// renders its result for the model ends replay as a gap, as a mutating one does.
    /// </summary>
    internal Func<JsonNode, Task<bool>>? ReplayCheck() =>
        Mutates || NeedsApproval is not null || HasModelOutput ? null : input => Task.FromResult(InputCheck(input));

    /// <summary>Upstream's <c>inputCheck</c>: whether <see cref="InputSchema"/> accepts a stored input, judging a copy; a schema that cannot judge it rejects it.</summary>
    private bool InputCheck(JsonNode input)
    {
        try
        {
            var schema = JsonSchema.FromText(InputSchema.ToJsonString());
            using var copy = JsonDocument.Parse(input.ToJsonString());
            return schema
                .Evaluate(copy.RootElement, new EvaluationOptions { OutputFormat = OutputFormat.Flag })
                .IsValid;
        }
        catch (Exception ex)
            when (ex is JsonException or JsonSchemaException or InvalidOperationException or ArgumentException)
        {
            return false;
        }
    }

    /// <summary>The tool's result as it returned it, before anything is redacted or rendered.</summary>
    internal Task<JsonNode?> RunResultAsync(
        JsonObject input,
        AgentToolContext context,
        CancellationToken cancellationToken
    ) => _run(input, context, cancellationToken);

    /// <summary>What the model reads of the tool's result.</summary>
    internal async Task<string> RunAsync(
        JsonObject input,
        AgentToolContext context,
        CancellationToken cancellationToken
    )
    {
        var result = await _run(input, context, cancellationToken).ConfigureAwait(false);
        return ToModelText(input, result);
    }

    /// <summary>
    /// Renders a result for the model (upstream's <c>toModelOutput</c>, else the AI SDK's own encoding of a result): text as it is, anything
    /// else as its compact JSON.
    /// </summary>
    internal AgentToolModelOutput ToModelOutput(JsonObject input, JsonNode? result) =>
        _toModelOutput is { } render ? render(input, result)
        : result is JsonValue value && value.TryGetValue<string>(out var text) ? new AgentToolModelOutput.Text(text)
        : new AgentToolModelOutput.Json(result);

    /// <summary>Whether the tool renders its own result.</summary>
    internal bool HasModelOutput => _toModelOutput is not null;

    private string ToModelText(JsonObject input, JsonNode? result) => ToModelOutput(input, result).ToText();

    private static Func<JsonObject, AgentToolContext, CancellationToken, Task<JsonNode?>> Texting(
        Func<JsonObject, AgentToolContext, CancellationToken, Task<string>> executeAsync
    )
    {
        ArgumentNullException.ThrowIfNull(executeAsync);
        return async (input, context, cancellationToken) =>
            JsonValue.Create(await executeAsync(input, context, cancellationToken).ConfigureAwait(false));
    }

    private static Func<JsonObject, AgentToolContext, CancellationToken, Task<string>> Ignoring(
        Func<JsonObject, CancellationToken, Task<string>> executeAsync
    )
    {
        ArgumentNullException.ThrowIfNull(executeAsync);
        return (input, _, cancellationToken) => executeAsync(input, cancellationToken);
    }
}

/// <summary>
/// What a project tool reaches of the step it runs in (upstream's <c>ToolContext</c>): a look at the screen, the rendered properties of a node,
/// and a screenshot kept as evidence of the step. A tool that changes the app may not look: it observes in a separate call.
/// </summary>
public sealed class AgentToolContext
{
    private readonly StepExecutorContext? _context;
    private readonly Func<ExecutorObserveOptions?, CancellationToken, Task<ExecutorObservation>>? _observe;
    private readonly Func<ExecutorTarget, ExecutorReadOptions, CancellationToken, Task<ExecutorReadResult>>? _read;
    private readonly Func<ExecutorPixels, string, CancellationToken, Task<string>>? _attach;
    private readonly bool _mutates;

    /// <param name="context">The context of the step the tool runs in.</param>
    /// <param name="mutates">Whether the tool changes the app. Such a tool cannot look at the screen.</param>
    public AgentToolContext(StepExecutorContext context, bool mutates)
    {
        ArgumentNullException.ThrowIfNull(context);
        _context = context;
        _mutates = mutates;
    }

    /// <summary>
    /// The context of a tool a live session serves over MCP (upstream's <c>createProjectTools(context, defined)</c> of the session catalog): it
    /// can look at the screen through <paramref name="observe"/>, read node properties through <paramref name="read"/> and keep a screenshot
    /// through <paramref name="attach"/>. A host that passes none of the last two refuses them with <c>POLICY_DENIED</c>.
    /// </summary>
    internal AgentToolContext(
        Func<ExecutorObserveOptions?, CancellationToken, Task<ExecutorObservation>> observe,
        bool mutates,
        Func<ExecutorTarget, ExecutorReadOptions, CancellationToken, Task<ExecutorReadResult>>? read = null,
        Func<ExecutorPixels, string, CancellationToken, Task<string>>? attach = null
    )
    {
        ArgumentNullException.ThrowIfNull(observe);
        _observe = observe;
        _mutates = mutates;
        _read = read;
        _attach = attach;
    }

    private AgentToolContext() { }

    /// <summary>The context of a tool run outside a step: every call fails.</summary>
    internal static AgentToolContext Unavailable { get; } = new();

    /// <summary>
    /// Upstream's <c>observe</c>. A mutating tool is refused with <c>POLICY_DENIED</c>. Over MCP the options are ignored: the answer is the whole screen as <see cref="ExecutorObservation.Text"/>.
    /// </summary>
    public Task<ExecutorObservation> ObserveAsync(
        ExecutorObserveOptions? options = null,
        CancellationToken cancellationToken = default
    )
    {
        if (_mutates)
        {
            throw new AgentException(
                "POLICY_DENIED",
                "only read-only tools may request observations; observe in a separate tool call",
                blocked: true
            );
        }

        return _observe is { } observe
            ? observe(options, cancellationToken)
            : Context.ObserveAsync(options, cancellationToken);
    }

    /// <summary>
    /// Upstream's <c>read</c>: reads allow-listed computed styles of a node in the newest observation, with no action slot. A mutating tool
    /// is refused with <c>POLICY_DENIED</c>, and so is an engine that cannot read (the mobile engine).
    /// </summary>
    public Task<ExecutorReadResult> ReadAsync(
        ExecutorTarget target,
        ExecutorReadOptions options,
        CancellationToken cancellationToken = default
    )
    {
        if (_mutates)
        {
            return Task.FromException<ExecutorReadResult>(
                new AgentException("POLICY_DENIED", "only read-only tools may read node properties", blocked: true)
            );
        }

        if (_observe is not null && _read is { } read)
        {
            return read(target, options, cancellationToken);
        }

        if (_observe is not null)
        {
            return Task.FromException<ExecutorReadResult>(
                new AgentException("POLICY_DENIED", "this tool host cannot read node properties", blocked: true)
            );
        }

        return Context.ReadAsync(target, options, cancellationToken);
    }

    /// <summary>Upstream's <c>attachScreenshot</c>: keeps pixels the tool saw as a screenshot of the step, and returns where it landed.</summary>
    public Task<string> AttachScreenshotAsync(
        ExecutorPixels pixels,
        string label,
        CancellationToken cancellationToken = default
    )
    {
        if (_observe is not null && _attach is { } attach)
        {
            return attach(pixels, label, cancellationToken);
        }

        if (_observe is not null)
        {
            return Task.FromException<string>(
                new AgentException("POLICY_DENIED", "this tool host cannot attach screenshots", blocked: true)
            );
        }

        return Context.AttachScreenshotAsync(pixels, label, cancellationToken);
    }

    private StepExecutorContext Context =>
        _context
        ?? throw new TestException(
            "INVALID_ARGUMENT",
            "this tool needs the observation context the built-in agent supplies"
        );
}

/// <summary>
/// What a project tool's <c>toModelOutput</c> hands the model (upstream's <c>ModelOutput</c>): text, JSON, or a list of text and media parts.
/// Each of text and JSON can be marked an error. The first inline image of a content output goes to the model beside the text; any other media is shown as a placeholder.
/// </summary>
public abstract record AgentToolModelOutput
{
    private protected AgentToolModelOutput() { }

    /// <summary>Text, or an error's text when <paramref name="IsError"/> is set (upstream's <c>text</c> and <c>error-text</c>).</summary>
    public sealed record Text(string Value, bool IsError = false) : AgentToolModelOutput;

    /// <summary>A value the model reads as JSON, or an error's value when <paramref name="IsError"/> is set (upstream's <c>json</c> and <c>error-json</c>).</summary>
    public sealed record Json(JsonNode? Value, bool IsError = false) : AgentToolModelOutput;

    /// <summary>Text and media parts (upstream's <c>content</c>).</summary>
    public sealed record Content(IReadOnlyList<AgentToolOutputPart> Parts) : AgentToolModelOutput;

    /// <summary>Whether the output is an error's: the step's failure streak counts it whatever its text says.</summary>
    public bool Failed => this is Text { IsError: true } or Json { IsError: true };

    /// <summary>The first inline image of a content output, which goes to the model beside its text (upstream's <c>imageOf</c> in the ACP tools).</summary>
    internal ExecutorPixels? FirstImage() =>
        this is Content content
        && content
            .Parts.OfType<AgentToolOutputPart.Media>()
            .FirstOrDefault(media => media.MediaType.StartsWith("image/", StringComparison.Ordinal))
            is { } image
        && TryDecode(image.Data) is { } bytes
            ? new ExecutorPixels(bytes, image.MediaType, 0, 0, 1, 0)
            : null;

    private static byte[]? TryDecode(string data)
    {
        try
        {
            return Convert.FromBase64String(data);
        }
        catch (FormatException)
        {
            return null;
        }
    }

    /// <summary>The text the model reads.</summary>
    internal string ToText() =>
        this switch
        {
            Text text => text.Value,
            Json json => json.Value is null ? "null" : json.Value.ToJsonString(ToolOutput.CompactJson),
            Content content => string.Join(
                "\n",
                content.Parts.Select(part =>
                    part switch
                    {
                        AgentToolOutputPart.Text text => text.Value,
                        AgentToolOutputPart.Media media => "[" + media.MediaType + " not shown to the model]",
                        _ => "",
                    }
                )
            ),
            _ => "",
        };
}

/// <summary>One part of an <see cref="AgentToolModelOutput.Content"/> output.</summary>
public abstract record AgentToolOutputPart
{
    private protected AgentToolOutputPart() { }

    /// <summary>Text.</summary>
    public sealed record Text(string Value) : AgentToolOutputPart;

    /// <summary>Media as base64 data, such as a PNG.</summary>
    public sealed record Media(string Data, string MediaType) : AgentToolOutputPart;
}
