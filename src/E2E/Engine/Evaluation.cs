// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Buffers;
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using E2E.Internal;

namespace E2E.Engine;

/// <summary>Separates exceptions thrown by trusted page code from failures of the evaluation transport (upstream's <c>evaluation.ts</c>).</summary>
internal static class Evaluation
{
    /// <summary>
    /// The source of a function that builds, in the page, the encoder of an evaluation result into JSON text (upstream's
    /// <c>pageValueEncoder</c>). Called before the caller's code runs, it takes the intrinsics it needs from literals, so code that
    /// deletes or replaces <c>Array</c>, <c>Object</c>, or <c>JSON</c> cannot reach it. Only JSON passes: <c>null</c>, booleans, finite
    /// numbers, strings, arrays, and plain objects. Anything else throws <c>{ invalid }</c> with the reason. An array is written as
    /// <c>[0,[item,...]]</c>, an object as <c>[1,[key,value,...]]</c>, and one the result reaches again as <c>[2,at]</c>, the number
    /// of its first appearance, so a shared object is sent once; <see cref="DecodeEvaluation"/> reads it.
    /// </summary>
    public const string PageValueEncoder = """
        () => {
          const { getOwnPropertyDescriptor, getPrototypeOf, hasOwn, keys, prototype: objectPrototype } = ({}).constructor;
          const { isArray } = [].constructor;
          const ownData = (prototype, name) => {
            const descriptor = getOwnPropertyDescriptor(prototype, name);
            return descriptor && hasOwn(descriptor, 'value') ? descriptor.value : undefined;
          };
          const source = ownData(getPrototypeOf(() => {}), 'toString');
          const hasFrameMethod = (prototype, name) => {
            const method = ownData(prototype, name);
            if (typeof method !== 'function' || typeof source !== 'function') return false;
            const functionPrototype = getPrototypeOf(method);
            if (typeof functionPrototype !== 'function' || getPrototypeOf(functionPrototype) !== prototype) return false;
            const frameSource = ownData(functionPrototype, 'toString');
            if (typeof frameSource !== 'function' || getPrototypeOf(frameSource) !== functionPrototype || source.call(frameSource) !== source.call(source)) return false;
            const local = ownData(objectPrototype, name);
            return typeof local === 'function' && source.call(method) === source.call(local);
          };
          const charCodeAt = ''.charCodeAt;
          const hex = '0123456789abcdef';
          const invalid = (reason) => ({ invalid: reason });
          const quote = (text) => {
            let out = '"';
            for (let i = 0; i < text.length; i++) {
              const code = charCodeAt.call(text, i);
              const escape = code === 34 || code === 92 || code < 32 || code === 0x2028 || code === 0x2029 || (code >= 0xd800 && code <= 0xdfff);
              out += escape ? `\\u${hex[code >> 12]}${hex[(code >> 8) & 15]}${hex[(code >> 4) & 15]}${hex[code & 15]}` : text[i];
            }
            return `${out}"`;
          };
          const ancestors = [];
          let seen;
          const unshared = () => ({ __proto__: null });
          let started = unshared();
          let written = 0;
          const writtenAt = (value) => {
            try {
              const at = seen?.get(value);
              return typeof at === 'number' && started[at] === value ? at : undefined;
            } catch {
              seen = undefined;
              return undefined;
            }
          };
          const start = (value) => {
            started[written] = value;
            try {
              seen?.set(value, written);
            } catch {
              seen = undefined;
            }
            written += 1;
          };
          const encode = (value) => {
            if (value === null) return 'null';
            switch (typeof value) {
              case 'string':
                return quote(value);
              case 'boolean':
                return value ? 'true' : 'false';
              case 'number':
                if (value !== value || value === Infinity || value === -Infinity) throw invalid('contains a non-finite number');
                return value === 0 && 1 / value < 0 ? '-0' : `${value}`;
              case 'object':
                break;
              default:
                throw invalid(`must be JSON-safe, found ${typeof value}`);
            }
            const array = isArray(value);
            const prototype = getPrototypeOf(value);
            if (!array && prototype !== null && prototype !== objectPrototype) {
              if (typeof prototype !== 'object' || getPrototypeOf(prototype) !== null) throw invalid('must be JSON-safe');
              if (!hasFrameMethod(prototype, 'valueOf') && !hasFrameMethod(prototype, 'hasOwnProperty') && !hasFrameMethod(prototype, 'toString')) throw invalid('must be JSON-safe');
            }
            for (let i = 0; i < ancestors.length; i++) {
              if (ancestors[i] === value) throw invalid('contains a cycle');
            }
            const at = writtenAt(value);
            if (at !== undefined) return `[2,${at}]`;
            start(value);
            ancestors[ancestors.length] = value;
            let text = '';
            if (array) {
              for (let i = 0; i < value.length; i++) text += `${i === 0 ? '' : ','}${encode(value[i])}`;
              text = `[0,[${text}]]`;
            } else {
              const names = keys(value);
              for (let i = 0; i < names.length; i++) text += `${i === 0 ? '' : ','}${quote(names[i])},${encode(value[names[i]])}`;
              text = `[1,[${text}]]`;
            }
            ancestors.length -= 1;
            return text;
          };
          return (root) => {
            if (root === undefined) return undefined;
            ancestors.length = 0;
            started = unshared();
            written = 0;
            try {
              seen = new Map();
            } catch {
              seen = undefined;
            }
            return encode(root);
          };
        }
        """;

    /// <summary>
    /// Compiles the page-side error boundary around one expression: a function it evaluates to is called with the
    /// argument, any other value is the result. The page code runs inside a try, so an exception it throws comes
    /// back as data, apart from the browser's own failures. The boundary resolves to JSON text, a primitive the caller takes
    /// back without Playwright serializing it in the page, so a page that deleted or replaced a global the serializer needs still
    /// returns its result; <see cref="DecodeEvaluation"/> reads it. <paramref name="argument"/>, when given, is the argument's
    /// JavaScript literal (<see cref="LoneSurrogateLiteral"/>), used instead of the value the function is called with.
    /// </summary>
    public static string CompileEvaluation(string expression, bool hasArg, string? argument = null) =>
        $$"""
            function () {
              return (async (encode, run) => {
                const report = (ok, key, text) => '{"ok":' + ok + (text === undefined ? '' : ',"' + key + '":' + text) + '}';
                let value;
                try {
                  value = await run();
                } catch (cause) {
                  let message;
                  try {
                    message = typeof cause?.message === 'string' ? cause.message : `${cause}`;
                  } catch {
                    message = 'Page evaluation threw an unprintable value';
                  }
                  return report(false, 'message', encode(message));
                }
                try {
                  return report(true, 'value', encode(value));
                } catch (cause) {
                  if (cause !== null && typeof cause === 'object' && typeof cause.invalid === 'string') {
                    return report(false, 'invalid', encode(cause.invalid));
                  }
                  return '{"ok":false,"message":"evaluate result cannot be read"}';
                }
              })(({{PageValueEncoder}})(), async () => ((result) => typeof result === 'function' ? result({{(
                hasArg ? argument ?? "arguments[0]" : "undefined"
            )}}) : result)(({{expression}}
              )));
            }
            """;

    private static readonly JsonSerializerOptions s_argumentOptions = new()
    {
        Encoder = LoneSurrogateJavaScriptEncoder.Escaping,
        MaxDepth = MaxTypedDepth,
        Converters =
        {
            new LoneSurrogateJsonElementConverter(),
            new LoneSurrogateJsonNodeConverter(),
            new JavaScriptNumberConverter<double>(),
            new JavaScriptNumberConverter<float>(),
        },
    };

    // Writes NaN and the infinities as the JavaScript literals, which the argument's literal can hold and JSON cannot.
    private sealed class JavaScriptNumberConverter<T> : JsonConverter<T>
        where T : struct, IFloatingPoint<T>
    {
        public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            throw new NotSupportedException();

        public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options)
        {
            if (T.IsFinite(value))
            {
                writer.WriteNumberValue(double.CreateChecked(value));
                return;
            }

            writer.WriteRawValue(value.ToString(null, CultureInfo.InvariantCulture), skipInputValidation: true);
        }
    }

    /// <summary>
    /// .NET-only: the JavaScript literal of an argument that holds a lone surrogate, or null when it holds none. Playwright's
    /// serializer writes U+FFFD for one in a string, and fails on one in a <see cref="JsonElement"/>, so such an argument is written
    /// into the source of the function instead. A literal needs no built-in of the page. Each key is computed, so <c>__proto__</c>
    /// stays a property. Unlike Playwright's serializer, the other values beside the surrogate arrive as <c>System.Text.Json</c>
    /// writes them: a <see cref="DateTime"/> as a string, a <c>byte[]</c> as base64. An argument it cannot write is left to Playwright.
    /// </summary>
    internal static string? LoneSurrogateLiteral(object? argument)
    {
        string json;
        try
        {
            json = JsonSerializer.Serialize(argument, s_argumentOptions);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException)
        {
            return null;
        }

        if (!LoneSurrogateJavaScriptEncoder.HoldsLoneSurrogateEscape(json))
        {
            return null;
        }

        var literal = new StringBuilder(json.Length);
        for (var i = 0; i < json.Length; i++)
        {
            if (json[i] != '"')
            {
                literal.Append(json[i]);
                continue;
            }

            var end = i + 1;
            while (json[end] != '"')
            {
                end += json[end] == '\\' ? 2 : 1;
            }

            var next = end + 1;
            while (next < json.Length && char.IsWhiteSpace(json[next]))
            {
                next++;
            }

            var key = next < json.Length && json[next] == ':';
            literal.Append(key ? "[" : "").Append(json, i, end - i + 1).Append(key ? "]" : "");
            i = end;
        }

        return literal.ToString();
    }

    // .NET-only: a typed target's deserialization recurses once per nesting level, and a .NET stack overflow cannot be
    // caught, so a result nested deeper than MaxTypedDepth is refused for a typed target (issue #4300).
    internal const int MaxTypedDepth = 512;

    /// <summary>
    /// Options that read an evaluation result into a caller's type. A .NET-only concern: JavaScript strings are UTF-16 and may hold a
    /// lone surrogate, which <c>System.Text.Json</c> refuses to read as a <see cref="string"/>, so strings are read leniently.
    /// A result nests as deep as the page allows, like upstream's JSON, so these options read it without a depth limit.
    /// </summary>
    public static readonly JsonSerializerOptions ResultOptions = new(JsonDefaults.Options)
    {
        MaxDepth = int.MaxValue,
        Converters = { new LoneSurrogateStringConverter() },
    };

    /// <summary>Options that read an evaluation result into a typed target, bounded at <see cref="MaxTypedDepth"/>.</summary>
    public static readonly JsonSerializerOptions TypedResultOptions = new(JsonDefaults.Options)
    {
        MaxDepth = MaxTypedDepth,
        Converters = { new LoneSurrogateStringConverter() },
    };

    /// <summary>Whether <paramref name="targetType"/> reads a result as JSON, without a depth limit.</summary>
    private static bool ReadsAsJson(Type targetType) =>
        targetType == typeof(JsonElement) || targetType == typeof(object) || targetType == typeof(JsonNode);

    /// <summary>The options that read an evaluation result element into <paramref name="targetType"/>.</summary>
    public static JsonSerializerOptions OptionsFor(Type targetType) =>
        ReadsAsJson(targetType) ? ResultOptions : TypedResultOptions;

    internal sealed class LoneSurrogateStringConverter : JsonConverter<string>
    {
        public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType is JsonTokenType.Null)
            {
                return null;
            }

            if (reader.TokenType is not JsonTokenType.String)
            {
                throw new JsonException("The JSON value is not a string.");
            }

            try
            {
                return reader.GetString();
            }
            catch (InvalidOperationException)
            {
                // A lone surrogate escape, such as the six characters backslash-u-d-8-0-0: unescape the raw text by hand.
                return Unescape(
                    reader.HasValueSequence
                        ? Encoding.UTF8.GetString(reader.ValueSequence)
                        : Encoding.UTF8.GetString(reader.ValueSpan)
                );
            }
        }

        public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) =>
            writer.WriteStringValue(value);

        internal static string Unescape(string raw)
        {
            var text = new StringBuilder(raw.Length);
            for (var i = 0; i < raw.Length; i++)
            {
                if (raw[i] != '\\' || i + 1 >= raw.Length)
                {
                    text.Append(raw[i]);
                    continue;
                }

                var next = raw[++i];
                switch (next)
                {
                    case 'b':
                        text.Append('\b');
                        break;
                    case 'f':
                        text.Append('\f');
                        break;
                    case 'n':
                        text.Append('\n');
                        break;
                    case 'r':
                        text.Append('\r');
                        break;
                    case 't':
                        text.Append('\t');
                        break;
                    case 'u'
                        when i + 4 < raw.Length
                            && int.TryParse(
                                raw.AsSpan(i + 1, 4),
                                NumberStyles.AllowHexSpecifier,
                                CultureInfo.InvariantCulture,
                                out var code
                            ):
                        text.Append((char)code);
                        i += 4;
                        break;
                    default:
                        text.Append(next);
                        break;
                }
            }

            return text.ToString();
        }
    }

    // A page's error text may hold a lone surrogate too; GetString refuses it, so read the raw text.
    private static string ReadText(JsonElement element)
    {
        try
        {
            return element.GetString()!;
        }
        catch (InvalidOperationException)
        {
            var raw = element.GetRawText();
            return LoneSurrogateStringConverter.Unescape(raw[1..^1]);
        }
    }

    /// <summary>The most values a result may hold, counting a shared object at each place it appears (upstream's <c>MAX_RESULT_VALUES</c>).</summary>
    private const long MaxResultValues = 1L << 28;

    // .NET-only: JsonElement cannot hold two references to one object, so a shared object is written at each place. These bound a
    // result that holds one: its text, about the longest string a page could return, and its tokens (values, keys, and closing
    // brackets), since JsonDocument's table of them runs out of array before 89,478,485.
    private const long MaxResultBytes = 1L << 29;

    private const long MaxResultTokens = 1L << 26;

    // A page's result nests as deep as its own stack allows; JsonDocument reads and writes it without recursion.
    private static readonly JsonDocumentOptions s_wireOptions = new() { MaxDepth = int.MaxValue };

    private static TestException Unreadable(Exception? cause = null)
    {
        const string message = "page evaluation returned an unreadable result";
        return cause is null ? new("EVALUATE_FAILED", message) : new("EVALUATE_FAILED", message, cause);
    }

    /// <summary>One array or object of the page's result (upstream's <c>DecodeFrame</c>): its items, or its keys and values in turn.</summary>
    private sealed class DecodeFrame(bool list, JsonElement body)
    {
        public bool IsList { get; } = list;

        public JsonElement.ArrayEnumerator Body = body.EnumerateArray();

        /// <summary>The primitives, keys, and nested frames in order.</summary>
        public List<object> Parts { get; } = [];

        public long Values { get; set; } = 1;

        /// <summary>The length of the JSON text, with every shared object written out.</summary>
        public long Length { get; set; } = 2;

        /// <summary>The <see cref="JsonDocument"/> tokens of that text.</summary>
        public long Tokens { get; set; } = 2;

        public bool Complete { get; set; }
    }

    private static bool TryGetIndex(JsonElement element, out int index)
    {
        index = 0;
        return element.ValueKind is JsonValueKind.Number && element.TryGetInt32(out index) && index >= 0;
    }

    // Upstream's decodeValue. It builds the graph of the result and counts it before any of it is written out.
    private static JsonElement DecodeValue(JsonElement wire)
    {
        List<DecodeFrame> built = [];
        Stack<DecodeFrame> open = new();
        var shared = false;

        static void Count(DecodeFrame? frame, long values, long length, long tokens)
        {
            if (frame is null)
            {
                return;
            }

            frame.Values += values;
            frame.Length += length + 1;
            frame.Tokens += tokens;
            if (frame.Values > MaxResultValues)
            {
                throw new TestException(
                    "INVALID_ARGUMENT",
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"evaluate result holds more than {MaxResultValues} values, counting a shared object at each place it appears"
                    )
                );
            }
        }

        object Decode(JsonElement node)
        {
            var parent = open.TryPeek(out var top) ? top : null;
            if (node.ValueKind is not JsonValueKind.Array)
            {
                Count(parent, 1, JsonMarshal.GetRawUtf8Value(node).Length, 1);
                return node;
            }

            if (node.GetArrayLength() != 2 || !TryGetIndex(node[0], out var kind))
            {
                throw Unreadable();
            }

            var body = node[1];
            if (kind == 2)
            {
                if (!TryGetIndex(body, out var at) || at >= built.Count || !built[at].Complete)
                {
                    throw Unreadable();
                }

                shared = true;
                Count(parent, built[at].Values, built[at].Length, built[at].Tokens);
                return built[at];
            }

            if (body.ValueKind is not JsonValueKind.Array || kind is not (0 or 1))
            {
                throw Unreadable();
            }

            var frame = new DecodeFrame(kind == 0, body);
            built.Add(frame);
            open.Push(frame);
            return frame;
        }

        var root = Decode(wire);
        while (open.TryPeek(out var frame))
        {
            if (!frame.Body.MoveNext())
            {
                frame.Complete = true;
                open.Pop();
                Count(open.TryPeek(out var parent) ? parent : null, frame.Values, frame.Length, frame.Tokens);
                continue;
            }

            if (!frame.IsList)
            {
                var key = frame.Body.Current;
                if (key.ValueKind is not JsonValueKind.String || !frame.Body.MoveNext())
                {
                    throw Unreadable();
                }

                frame.Parts.Add(key);
                frame.Length += JsonMarshal.GetRawUtf8Value(key).Length + 1;
                frame.Tokens++;
            }

            // The part is taken before the nested frame it may open moves to the top.
            frame.Parts.Add(Decode(frame.Body.Current));
        }

        if (root is JsonElement primitive)
        {
            return primitive.Clone();
        }

        var top = (DecodeFrame)root;
        if (shared && (top.Length > MaxResultBytes || top.Tokens > MaxResultTokens))
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"evaluate result holds a shared object and takes more than {MaxResultBytes} bytes or {MaxResultTokens} JSON tokens, counting a shared object at each place it appears"
                )
            );
        }

        using var document = JsonDocument.Parse(WriteValue(top), s_wireOptions);
        return document.RootElement.Clone();
    }

    // .NET-only: the JSON text of the graph, with each primitive as the page wrote it, so a lone surrogate and -0 stay.
    private static ReadOnlyMemory<byte> WriteValue(DecodeFrame root)
    {
        var text = new ArrayBufferWriter<byte>();
        Stack<(DecodeFrame Frame, int Next)> open = new();

        void Write(object part)
        {
            if (part is DecodeFrame frame)
            {
                text.Write(frame.IsList ? "["u8 : "{"u8);
                open.Push((frame, 0));
                return;
            }

            text.Write(JsonMarshal.GetRawUtf8Value((JsonElement)part));
        }

        Write(root);
        while (open.TryPop(out var current))
        {
            var (frame, at) = current;
            if (at >= frame.Parts.Count)
            {
                text.Write(frame.IsList ? "]"u8 : "}"u8);
                continue;
            }

            if (at > 0)
            {
                text.Write(","u8);
            }

            if (!frame.IsList)
            {
                Write(frame.Parts[at]);
                text.Write(":"u8);
                at++;
            }

            open.Push((frame, at + 1));
            Write(frame.Parts[at]);
        }

        return text.WrittenMemory;
    }

    /// <summary>The result of the boundary <see cref="CompileEvaluation"/> compiled, from the JSON text it resolved to; throws what the page threw.</summary>
    public static JsonElement? DecodeEvaluation(string? text)
    {
        JsonDocument report;
        try
        {
            report = JsonDocument.Parse(text ?? "", s_wireOptions);
        }
        catch (JsonException ex)
        {
            throw Unreadable(ex);
        }

        using (report)
        {
            var root = report.RootElement;
            if (root.GetProperty("ok").GetBoolean())
            {
                return root.TryGetProperty("value", out var value) ? DecodeValue(value) : null;
            }

            if (root.TryGetProperty("invalid", out var invalid))
            {
                throw new TestException("INVALID_ARGUMENT", "evaluate result " + ReadText(invalid));
            }

            throw new TestException("EVALUATE_FAILED", ReadText(root.GetProperty("message")));
        }
    }
}
