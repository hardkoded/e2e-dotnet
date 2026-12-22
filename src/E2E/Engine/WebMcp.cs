// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Playwright;

namespace E2E.Engine;

/// <summary>Hints a page gives about one of its WebMCP tools.</summary>
public sealed record WebMcpAnnotations
{
    /// <summary>The tool changes no state.</summary>
    public bool? ReadOnly { get; init; }

    /// <summary>The tool's output may carry third-party content.</summary>
    public bool? UntrustedContent { get; init; }

    /// <summary>The tool takes a consequential action, such as placing an order.</summary>
    public bool? Consequential { get; init; }
}

/// <summary>A tool a page registered through WebMCP, as the page describes it. Upstream's <c>WebMcpTool</c> (<c>web/src/webmcp.ts</c>).</summary>
public sealed record WebMcpTool
{
    /// <summary>The tool's name.</summary>
    public required string Name { get; init; }

    /// <summary>What the page says the tool does; empty when it gave none.</summary>
    public required string Description { get; init; }

    /// <summary>JSON Schema of the tool's input, when the page gave one.</summary>
    public JsonElement? InputSchema { get; init; }

    /// <summary>Hints the page gives about the tool, when it gave any.</summary>
    public WebMcpAnnotations? Annotations { get; init; }
}

/// <summary>One tool call the page is asked to make (upstream's <c>PageCall</c>).</summary>
internal sealed record WebMcpPageCall(string Name, JsonElement Input);

/// <summary>How a call ended in the page: the tool threw, resolved with something JSON cannot hold, or gave a result, as its text.</summary>
internal abstract record WebMcpPageOutcome
{
    /// <summary>The tool threw; the text is its message.</summary>
    public sealed record Threw(string Message) : WebMcpPageOutcome;

    /// <summary>The tool resolved with something JSON cannot hold.</summary>
    public sealed record Unserializable(string Message) : WebMcpPageOutcome;

    /// <summary>The tool's result, as text.</summary>
    public sealed record Text(string Value) : WebMcpPageOutcome;
}

/// <summary>What a page with WebMCP answered: its tools, and the outcome of a call when one was asked for and the page still registers the tool (upstream's <c>ReadyAnswer</c>).</summary>
internal sealed record WebMcpReadyAnswer(IReadOnlyList<WebMcpTool> Tools, WebMcpPageOutcome? Outcome);

/// <summary>The page the step's tab shows, asked within one turn on it (upstream's <c>WebMcpTab</c>).</summary>
internal interface IWebMcpTab
{
    /// <summary>The page's tools, read again once a document the page loaded on its own has loaded.</summary>
    Task<WebMcpReadyAnswer> ListAsync(string label);

    /// <summary>The page's answer to <paramref name="call"/>; a document a tool sends the page to loads before a failure is thrown.</summary>
    Task<WebMcpReadyAnswer> CallAsync(string label, WebMcpPageCall call);
}

/// <summary>
/// <c>screen.webMcp</c>: the tools a tab's page registers through WebMCP, listed and called from test code, and the launch settings that turn
/// WebMCP on (upstream <c>web/src/webmcp.ts</c>). Read it from <see cref="WebScreenMembers.WebMcp"/>.
/// </summary>
/// <remarks>
/// The engine talks to the page's own <c>modelContext</c> from one in-page function, so everything the page answers (the tools, a missing tool, a
/// tool that threw) comes back as data. A call that rejects on the engine's side is then never the tool's own failure: the page navigated,
/// closed, or ran out of time. A result is read from its text, the one form every browser can give. WebMCP hands a result to its caller as
/// text, which is all Chromium gives; Firefox gives the value, so the page function writes that text itself.
/// </remarks>
public sealed class WebMcp
{
    /// <summary>The Chromium argument that turns WebMCP on; also named in the error <c>screen.webMcp</c> gives without it.</summary>
    private const string LaunchArgument = "--enable-features=WebMCP";

    /// <summary>
    /// How deep the JSON of a tool's schema, input, or result may nest. <c>JSON.parse</c> has no depth limit, and <see cref="JsonDocument"/> stops at 64
    /// by default, which would turn a deeply nested result into text (.NET-only).
    /// </summary>
    private static readonly JsonDocumentOptions ParseOptions = new() { MaxDepth = 1100 };

    /// <summary>The write limit: <c>ToJsonString</c> stops at 1000 by default, and the call envelope adds a few levels to an input parsed up to <see cref="ParseOptions"/> deep (.NET-only).</summary>
    private static readonly JsonSerializerOptions WriteOptions = new() { MaxDepth = 1200 };

    /// <summary>The input of a call that gave none: an empty object.</summary>
    private static readonly JsonElement EmptyInput = JsonSerializer.SerializeToElement(new JsonObject());

    private readonly IPageMembers _engine;
    private readonly PageMembers _owner;

    internal WebMcp(IPageMembers engine, PageMembers owner)
    {
        _engine = engine;
        _owner = owner;
    }

    /// <summary>
    /// Returns the tools the page has registered now. A listing cut off by the page loading another document on its own is read again once
    /// that document has loaded. Upstream's <c>listTools</c>.
    /// </summary>
    /// <exception cref="EngineException"><c>UNSUPPORTED_CAPABILITY</c>: the page has no WebMCP, because the browser runs without it or the page is not a secure context.</exception>
    public Task<IReadOnlyList<WebMcpTool>> ListToolsAsync(CancellationToken cancellationToken = default) =>
        _owner.RunAsync("webMcp.listTools", "", cancellationToken, async (operation, token) =>
        {
            const string label = "screen.webMcp.listTools";
            var answer = await _engine
                .RunWebMcpAsync(label, (tab, _) => tab.ListAsync(label), WebErrors.Translate, operation, token)
                .ConfigureAwait(false);
            return answer.Tools;
        });

    /// <summary>
    /// Calls one tool with <paramref name="input"/>, a JSON object (an empty one when left out or <c>null</c>), and resolves with what its
    /// <c>execute</c> resolved to, usually an object with a <c>content</c> array; a result with <c>isError: true</c> comes back as it is, and a
    /// tool that resolves with nothing gives JSON <c>null</c>. Upstream's <c>callTool</c>.
    /// </summary>
    /// <exception cref="TestException">
    /// <c>INVALID_ARGUMENT</c>: <paramref name="name"/> is empty, or <paramref name="input"/> is not a JSON object. <c>ACTION_FAILED</c>: the page
    /// registers no tool of that name (the message names the ones it does), or the tool throws or resolves with something JSON cannot hold.
    /// </exception>
    /// <exception cref="EngineException">
    /// <c>ACTION_MAY_HAVE_COMMITTED</c>: the call ended before the tool answered, because the tool navigated the page or the time ran out; the
    /// tool may have run. <c>UNSUPPORTED_CAPABILITY</c>: the page has no WebMCP.
    /// </exception>
    public Task<JsonElement> CallToolAsync(
        string name,
        JsonElement? input = null,
        CancellationToken cancellationToken = default
    ) => _owner.RunAsync("webMcp.callTool", name ?? "", cancellationToken, async (operation, token) =>
        {
            const string label = "screen.webMcp.callTool";
            if (string.IsNullOrEmpty(name))
            {
                throw new TestException("INVALID_ARGUMENT", label + ": name must be a non-empty string");
            }

            // The browsers refuse any other input before the tool runs, each in its own words.
            if (input is { ValueKind: not (JsonValueKind.Object or JsonValueKind.Null or JsonValueKind.Undefined) })
            {
                throw new TestException(
                    "INVALID_ARGUMENT",
                    label + ": input must be an object, got " + KindOf(input.Value.ValueKind)
                );
            }

            var call = new WebMcpPageCall(
                name,
                input is { ValueKind: JsonValueKind.Object } given ? given : EmptyInput
            );

            // Only a failure after the call went to the page can have run the tool; one before it is a plain failure.
            var called = false;
            var answer = await _engine
                .RunWebMcpAsync(
                    label,
                    async (tab, budget) =>
                    {
                        var listed = await tab.ListAsync(label).ConfigureAwait(false);
                        if (!listed.Tools.Any(tool => tool.Name == name))
                        {
                            throw MissingTool(label, name, listed.Tools);
                        }

                        // The listing can resolve after the deadline abandoned this call; a tool must not run with nobody waiting.
                        budget.ThrowIfExpired();
                        called = true;
                        return await tab.CallAsync(label, call).ConfigureAwait(false);
                    },
                    (cause, operationLabel) =>
                        called
                            ? TranslateUnanswered(cause, operationLabel, name)
                            : WebErrors.Translate(cause, operationLabel),
                    operation,
                    token
                )
                .ConfigureAwait(false);

            // The page dropped the tool between the listing and the call.
            return answer.Outcome switch
            {
                null => throw MissingTool(label, name, answer.Tools),
                WebMcpPageOutcome.Threw threw => throw new TestException(
                    "ACTION_FAILED",
                    $"{label}: the tool {Quote(name)} failed: {threw.Message}"
                ),
                WebMcpPageOutcome.Unserializable unserializable => throw new TestException(
                    "ACTION_FAILED",
                    $"{label}: the tool {Quote(name)} ran, and its result has no JSON form: {unserializable.Message}"
                ),
                WebMcpPageOutcome.Text text => ResultOf(text.Value),
                _ => throw new InvalidOperationException("unknown WebMCP outcome"),
            };
        });

    /// <summary>
    /// How each browser is launched with WebMCP: an argument on Chromium, two preferences on Firefox, where the second lets a test read and call the
    /// tools. WebKit has no WebMCP, which the engine's options refuse before a launch (upstream <c>webmcpLaunch</c>).
    /// </summary>
    internal static BrowserLaunchOptions Launch(BrowserName browser) =>
        browser == BrowserName.Firefox
            ? new BrowserLaunchOptions
            {
                Preferences = new Dictionary<string, object>
                {
                    ["dom.modelcontext.enabled"] = true,
                    ["dom.modelcontext.testing.enabled"] = true,
                },
            }
            : new BrowserLaunchOptions
            {
                Args = ["--enable-features=" + string.Join(',', [.. PlaywrightChromiumFeatures(), "WebMCP"])],
            };

    /// <summary>
    /// The features Playwright enables in the Chromium it launches (its <c>enabledFeatures</c>, which it does not export). Chromium keeps only the
    /// last <c>--enable-features</c> switch, so the WebMCP one repeats them; without that, turning WebMCP on would turn these off (upstream
    /// <c>playwrightChromiumFeatures</c>).
    /// </summary>
    internal static IReadOnlyList<string> PlaywrightChromiumFeatures() =>
        [
            .. string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PLAYWRIGHT_LEGACY_SCREENSHOT"))
                ? (string[])["CDPScreenshotNewSurface"]
                : [],
            "SkipListAccountsWithoutGaiaCookies",
        ];

    /// <summary>
    /// Runs in the page: lists the tools of this frame and, given a call, calls one. Self-contained, because it crosses to the page
    /// as source text. It answers with JSON text (upstream's <c>askModelContext</c>).
    /// </summary>
    internal const string AskModelContext = """
        async (callJson) => {
          const call = callJson === null ? null : JSON.parse(callJson);
          const holders = [document, navigator];
          let modelContext;
          for (const holder of holders) {
            if (modelContext === undefined && 'modelContext' in holder && holder.modelContext != null) modelContext = holder.modelContext;
          }
          // A browser that only lets a page register tools gives a test nothing to list or call them with.
          const context = modelContext;
          if (context?.getTools === undefined || (context.invokeTool === undefined && context.executeTool === undefined)) {
            return JSON.stringify({ state: isSecureContext ? 'absent' : 'insecure' });
          }
          // Chromium lists the tools of every frame, each with its `window`; Firefox lists this frame's.
          const own = (await context.getTools()).filter((tool) => {
            if ('source' in tool) return tool.source === window;
            return !('window' in tool) || tool.window === window;
          });
          const tools = own.map((tool) => {
            let inputSchema;
            try {
              // A schema is JSON; Chromium before 156 hands it over as text.
              inputSchema = JSON.parse(typeof tool.inputSchema === 'string' ? tool.inputSchema : JSON.stringify(tool.inputSchema));
            } catch {
              inputSchema = undefined;
            }
            const annotations = {
              ...(tool.annotations?.readOnlyHint === true ? { readOnly: true } : {}),
              ...(tool.annotations?.untrustedContentHint === true ? { untrustedContent: true } : {}),
              ...(tool.annotations?.consequentialHint === true ? { consequential: true } : {}),
            };
            return {
              name: tool.name,
              description: tool.description ?? '',
              ...(inputSchema === undefined || inputSchema === null ? {} : { inputSchema }),
              ...(Object.keys(annotations).length === 0 ? {} : { annotations }),
            };
          });
          const tool = call === null ? undefined : own.find((candidate) => candidate.name === call.name);
          if (call === null || tool === undefined) return JSON.stringify({ state: 'ready', tools });
          const messageOf = (cause) => {
            try {
              return String(cause instanceof Error ? cause.message : cause);
            } catch {
              // A thrown value with no text form, such as an object without a prototype.
              return 'the tool threw a value that has no text';
            }
          };
          // The text Chromium gives for a result: JSON for an object, the text itself for a string, and how the value prints otherwise.
          // A function has no text there; neither has a symbol here, which Chromium 159 crashes on.
          const textOf = (value) => {
            if (typeof value === 'function' || typeof value === 'symbol') return 'undefined';
            if (typeof value !== 'object' || value === null) return String(value);
            const json = JSON.stringify(value);
            return typeof json === 'string' ? json : 'undefined';
          };
          let resolved;
          let text;
          try {
            if (context.invokeTool !== undefined) {
              resolved = await context.invokeTool(call.name, call.input);
            } else {
              try {
                resolved = await context.executeTool?.(tool, call.input);
              } catch (cause) {
                // Chromium before 156 takes the input as JSON text, and refuses an object before the tool runs.
                if (!messageOf(cause).includes('Failed to parse input')) throw cause;
                resolved = await context.executeTool?.(tool, JSON.stringify(call.input));
              }
              // `executeTool` answers with the text already.
              if (typeof resolved === 'string') text = resolved;
            }
          } catch (cause) {
            return JSON.stringify({ state: 'ready', tools, outcome: { threw: messageOf(cause) } });
          }
          try {
            return JSON.stringify({ state: 'ready', tools, outcome: { text: text ?? textOf(resolved) } });
          } catch (cause) {
            return JSON.stringify({ state: 'ready', tools, outcome: { unserializable: messageOf(cause) } });
          }
        }
        """;

    /// <summary>The answer of a page with WebMCP; refuses one without it, or one that is no secure context (upstream's <c>webMcpAnswer</c>).</summary>
    internal static WebMcpReadyAnswer WebMcpAnswer(string answer, string label)
    {
        using var document = JsonDocument.Parse(answer, ParseOptions);
        var root = document.RootElement;
        switch (root.GetProperty("state").GetString())
        {
            case "ready":
                break;
            case "insecure":
                throw new EngineException(
                    EngineErrorCodes.UnsupportedCapability,
                    label
                        + ": this page has no WebMCP because it is not a secure context; serve it on https: or localhost",
                    retryable: false
                );
            default:
                throw new EngineException(
                    EngineErrorCodes.UnsupportedCapability,
                    label
                        + ": this browser runs without WebMCP; set web({ WebMcp = true }), or start a browser the engine attaches to with "
                        + LaunchArgument,
                    retryable: false
                );
        }

        var tools = root.GetProperty("tools").EnumerateArray().Select(ToolOf).ToArray();
        WebMcpPageOutcome? outcome = null;
        if (root.TryGetProperty("outcome", out var raw))
        {
            outcome =
                raw.TryGetProperty("threw", out var threw) ? new WebMcpPageOutcome.Threw(threw.GetString() ?? "")
                : raw.TryGetProperty("unserializable", out var unserializable)
                    ? new WebMcpPageOutcome.Unserializable(unserializable.GetString() ?? "")
                : new WebMcpPageOutcome.Text(raw.GetProperty("text").GetString() ?? "");
        }

        return new WebMcpReadyAnswer(tools, outcome);
    }

    private static WebMcpTool ToolOf(JsonElement tool)
    {
        WebMcpAnnotations? annotations = null;
        if (tool.TryGetProperty("annotations", out var hints))
        {
            annotations = new WebMcpAnnotations
            {
                ReadOnly = hints.TryGetProperty("readOnly", out _) ? true : null,
                UntrustedContent = hints.TryGetProperty("untrustedContent", out _) ? true : null,
                Consequential = hints.TryGetProperty("consequential", out _) ? true : null,
            };
        }

        return new WebMcpTool
        {
            Name = tool.GetProperty("name").GetString() ?? "",
            Description = tool.GetProperty("description").GetString() ?? "",
            InputSchema = tool.TryGetProperty("inputSchema", out var schema) ? schema.Clone() : null,
            Annotations = annotations,
        };
    }

    /// <summary>The JSON text of the call the page is asked to make.</summary>
    internal static string CallJson(WebMcpPageCall call) =>
        new JsonObject
        {
            ["name"] = call.Name,
            ["input"] = JsonNode.Parse(call.Input.GetRawText(), documentOptions: ParseOptions),
        }.ToJsonString(WriteOptions);

    private static string Quote(string name) => JsonSerializer.Serialize(name);

    private static string KindOf(JsonValueKind kind) =>
        kind switch
        {
            JsonValueKind.Array => "an array",
            JsonValueKind.String => "a string",
            JsonValueKind.Number => "a number",
            _ => "a boolean",
        };

    private static TestException MissingTool(string label, string name, IReadOnlyList<WebMcpTool> tools)
    {
        var available =
            tools.Count == 0
                ? "The page registers no WebMCP tools."
                : "Available tools: " + string.Join(", ", tools.Select(tool => tool.Name)) + ".";
        return new TestException("ACTION_FAILED", $"{label}: No WebMCP tool named {Quote(name)}. {available}");
    }

    /// <summary>
    /// A call that went to the page and ended with no answer from the tool, because the tool sent the page elsewhere or the time ran out: whether
    /// the tool ran is unknown, so the call must not be repeated blindly. Everything else is left to the default translation (upstream's
    /// <c>translateUnanswered</c>).
    /// </summary>
    private static Exception TranslateUnanswered(Exception cause, string label, string tool)
    {
        EngineException Unanswered(string text) =>
            new(EngineErrorCodes.ActionMayHaveCommitted, $"{label}: {text}", retryable: false, cause);

        if (cause is System.TimeoutException || cause is EngineException { Code: EngineErrorCodes.OperationTimeout })
        {
            return Unanswered($"the tool {Quote(tool)} did not answer in time; it may have run");
        }

        if (cause is not E2EException && WebErrors.IsNavigationRace(cause))
        {
            return Unanswered($"the page navigated before the tool {Quote(tool)} answered; the tool may have run");
        }

        return WebErrors.Translate(cause, label);
    }

    /// <summary>A tool's result, read from the text the page gave for it: the JSON it holds, or the text itself (upstream's <c>resultOf</c>).</summary>
    private static JsonElement ResultOf(string text)
    {
        // A tool that resolves with nothing has no JSON form; `null` is the one JSON value that says so.
        if (text == "undefined")
        {
            return JsonSerializer.SerializeToElement<string?>(null);
        }

        try
        {
            using var parsed = JsonDocument.Parse(text, ParseOptions);
            return parsed.RootElement.Clone();
        }
        catch (JsonException)
        {
            return JsonSerializer.SerializeToElement(text);
        }
    }
}
