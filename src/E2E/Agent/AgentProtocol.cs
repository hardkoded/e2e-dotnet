// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;

namespace E2E;

/// <summary>
/// The three answers a judgment can give (upstream's <c>JudgmentVerdict</c>). <see cref="Holds"/> and <see cref="Fails"/> are
/// product verdicts. <see cref="Inconclusive"/> says the observation does not carry enough evidence to decide either way; the
/// runner treats it as a failure, never as a pass, because a judge that guesses when the screen is silent is how a broken flow
/// stays green.
/// </summary>
internal enum JudgmentVerdict
{
    Holds,
    Fails,
    Inconclusive,
}

/// <summary>Upstream's judgment <c>verify</c> pick: an observed node and the property of it a recorded assertion checks.</summary>
internal sealed record JudgmentPick(string Node, string Check);

/// <summary>An <c>agent-judgment-2</c> response that passed <see cref="AgentProtocol.ValidateJudgmentResponse"/> (upstream's <c>JudgmentResponse</c>).</summary>
internal sealed record JudgmentResponse(
    JudgmentVerdict Verdict,
    string Explanation,
    IReadOnlyList<JudgmentPick>? Verify = null
)
{
    public const string ProtocolVersion = "agent-judgment-2";
}

/// <summary>
/// An extraction answer (upstream's <c>ExtractResponse</c>). <c>found: false</c> is the model's outlet for data the screen does not
/// show: without it a required field can only be filled with a placeholder or an invented value that the caller's type then accepts.
/// </summary>
internal sealed record ExtractResponse(bool Found, JsonNode? Value, string? Missing);

/// <summary>Upstream's <c>ProtocolValidation&lt;T&gt;</c>: a value that matched the grammar, or the issue that says why not.</summary>
internal readonly record struct ProtocolValidation<T>(bool Ok, T? Value, string? Issue)
{
    public static ProtocolValidation<T> Success(T value) => new(true, value, null);

    public static ProtocolValidation<T> Fail(string issue) => new(false, default, issue);
}

/// <summary>
/// Upstream's <c>agent/protocol.ts</c>: the closed <c>agent-protocol-1</c> response grammar of a judgment. It mirrors
/// <c>schema/agent-judgment-v2.schema.json</c>; the schema wins on any divergence, and <c>AgentJudgmentSchema/AgentJudgment2Tests</c>
/// holds both to the same answers. Validation is runner-owned: a response that does not match exactly is a policy error before
/// any engine dispatch.
/// </summary>
internal static class AgentProtocol
{
    private const int ExplanationMaxLength = 8192;

    /// <summary>The name a provider is asked to give the judgment structured output (upstream's <c>schemaName</c> of the judgment call).</summary>
    public const string JudgmentSchemaName = "agent-judgment-2";

    /// <summary>The <c>agent.extract</c> response grammar's name, sent as the structured-output name (upstream's <c>EXTRACT_SCHEMA_NAME</c>).</summary>
    public const string ExtractSchemaName = "agent-extract-2";

    /// <summary>The <c>explore-plan-1</c> response grammar's name, sent as the structured-output name (upstream's <c>planSchemaName</c> of the planner call).</summary>
    public const string PlanSchemaName = "explore-plan-1";

    /// <summary>Where the caller's shape moves when it refers to its own root, so <c>#</c> refs still reach it inside the envelope (upstream's <c>EXTRACT_VALUE_DEFINITION</c>).</summary>
    private const string ExtractValueDefinition = "extractValue";

    private static readonly string[] JudgmentVerdicts = ["holds", "fails", "inconclusive"];

    private static readonly string[] AssertProperties = ["exact", "checked", "unchecked"];

    /// <summary>
    /// The provider schema of a live judgment: the explanation comes before the verdict on purpose, so providers that emit structured
    /// output in schema order make the model reason before it decides.
    /// </summary>
    public static JsonElement LiveJudgmentSchema { get; } =
        JsonSerializer.SerializeToElement(
            new JsonObject
            {
                ["type"] = "object",
                ["additionalProperties"] = false,
                ["required"] = new JsonArray("protocolVersion", "explanation", "verdict"),
                ["properties"] = new JsonObject
                {
                    ["protocolVersion"] = new JsonObject
                    {
                        ["type"] = "string",
                        ["enum"] = new JsonArray(JudgmentResponse.ProtocolVersion),
                    },
                    ["explanation"] = new JsonObject { ["type"] = "string", ["maxLength"] = ExplanationMaxLength },
                    ["verdict"] = new JsonObject
                    {
                        ["type"] = "string",
                        ["enum"] = new JsonArray([
                            .. JudgmentVerdicts.Select(verdict => (JsonNode)JsonValue.Create(verdict)!),
                        ]),
                    },
                },
            }
        );

    /// <summary>
    /// Upstream's <c>JUDGMENT_SCHEMA</c>: the provider schema of a judgment that records checks, with a required <c>verify</c> array.
    /// </summary>
    public static JsonElement JudgmentSchema { get; } =
        JsonSerializer.SerializeToElement(
            new JsonObject
            {
                ["type"] = "object",
                ["additionalProperties"] = false,
                ["required"] = new JsonArray("protocolVersion", "explanation", "verdict", "verify"),
                ["properties"] = new JsonObject
                {
                    ["protocolVersion"] = new JsonObject
                    {
                        ["type"] = "string",
                        ["enum"] = new JsonArray(JudgmentResponse.ProtocolVersion),
                    },
                    ["explanation"] = new JsonObject { ["type"] = "string", ["maxLength"] = ExplanationMaxLength },
                    ["verify"] = new JsonObject
                    {
                        ["type"] = "array",
                        ["maxItems"] = 6,
                        ["items"] = new JsonObject
                        {
                            ["type"] = "object",
                            ["additionalProperties"] = false,
                            ["required"] = new JsonArray("node", "check"),
                            ["properties"] = new JsonObject
                            {
                                ["node"] = new JsonObject
                                {
                                    ["type"] = "string",
                                    ["minLength"] = 1,
                                    ["maxLength"] = 240,
                                },
                                ["check"] = new JsonObject
                                {
                                    ["type"] = "string",
                                    ["enum"] = new JsonArray([
                                        .. AssertProperties.Select(name => (JsonNode)JsonValue.Create(name)!),
                                    ]),
                                },
                            },
                        },
                    },
                    ["verdict"] = new JsonObject
                    {
                        ["type"] = "string",
                        ["enum"] = new JsonArray([
                            .. JudgmentVerdicts.Select(verdict => (JsonNode)JsonValue.Create(verdict)!),
                        ]),
                    },
                },
            }
        );

    /// <summary>
    /// The provider schema of an extraction: the caller's shape wrapped in the <c>agent-extract-2</c> envelope (upstream's
    /// <c>extractSchema</c>). Every property is required and the value is nullable rather than optional, which strict structured-output
    /// providers need. The shape's definitions move to the root, where its <c>$ref</c>s point; a shape that refers to its own root
    /// (<c>$ref: "#"</c>, a recursive type) moves there too, and those refs follow it, or they would name the envelope.
    /// </summary>
    public static JsonElement ExtractSchema(JsonNode shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        var value = shape.DeepClone();
        JsonNode? definitions = null;
        JsonNode? defs = null;
        if (value is JsonObject body)
        {
            definitions = body["definitions"];
            defs = body["$defs"];
            _ = body.Remove("definitions");
            _ = body.Remove("$defs");
        }

        var definitionMembers = Members(definitions).Concat(Members(defs)).ToList();
        var selfReferencing = RefersToRoot(value) || definitionMembers.Any(pair => RefersToRoot(pair.Value));
        var name = ExtractValueDefinition;
        var taken = definitionMembers.Select(pair => pair.Key).ToHashSet(StringComparer.Ordinal);
        for (var suffix = 2; taken.Contains(name); suffix++)
        {
            name = ExtractValueDefinition + suffix.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        var target = "#/definitions/" + name;
        JsonNode? Moved(JsonNode? node) =>
            selfReferencing && node is not null ? RetargetRootRefs(node, target) : node?.DeepClone();
        var hoisted = new JsonObject();
        foreach (var (key, member) in Members(definitions))
        {
            hoisted[key] = Moved(member);
        }

        if (selfReferencing)
        {
            hoisted[name] = Moved(value);
        }

        var schema = new JsonObject
        {
            ["type"] = "object",
            ["additionalProperties"] = false,
            ["required"] = new JsonArray("found", "value", "missing"),
            ["properties"] = new JsonObject
            {
                ["found"] = new JsonObject
                {
                    ["type"] = "boolean",
                    ["description"] = "false only when the observation cannot answer the instruction",
                },
                ["value"] = new JsonObject
                {
                    ["anyOf"] = new JsonArray(
                        selfReferencing ? new JsonObject { ["$ref"] = target } : value,
                        new JsonObject { ["type"] = "null" }
                    ),
                    ["description"] = "the extracted data; null when not found",
                },
                ["missing"] = new JsonObject
                {
                    ["type"] = new JsonArray("string", "null"),
                    ["description"] = "when not found, what the observation lacks; null otherwise",
                },
            },
        };
        if (hoisted.Count > 0)
        {
            schema["definitions"] = hoisted;
        }

        if (defs is not null)
        {
            schema["$defs"] = Moved(defs);
        }

        return JsonSerializer.SerializeToElement(schema);
    }

    /// <summary>
    /// Validates the envelope only. The value inside is the caller's to judge: its type is the only authority over extracted data
    /// (upstream's <c>validateExtractResponse</c>).
    /// </summary>
    public static ProtocolValidation<ExtractResponse> ValidateExtractResponse(JsonNode? value)
    {
        var record = AsClosedRecord(value, ["found", "value", "missing"]);
        if (record is null || !record.ContainsKey("found"))
        {
            return ProtocolValidation<ExtractResponse>.Fail(
                "response is not an agent-extract-2 object with found, value, and missing"
            );
        }

        var found = record["found"] is JsonValue flag && flag.TryGetValue<bool>(out var truth) ? truth : (bool?)null;
        if (found == true)
        {
            return ProtocolValidation<ExtractResponse>.Success(new ExtractResponse(true, record["value"], null));
        }

        if (found != false)
        {
            return ProtocolValidation<ExtractResponse>.Fail("found must be true or false");
        }

        if (!record.ContainsKey("missing") || record["missing"] is null)
        {
            return ProtocolValidation<ExtractResponse>.Success(new ExtractResponse(false, null, null));
        }

        var missing = AsBoundedString(record["missing"], 0, ExplanationMaxLength);
        return missing is null
            ? ProtocolValidation<ExtractResponse>.Fail("missing must be a bounded string or null")
            : ProtocolValidation<ExtractResponse>.Success(
                new ExtractResponse(false, null, missing.Trim().Length == 0 ? null : missing)
            );
    }

    /// <summary>
    /// Pass the whole answer to the plan schema after accounting for the call. An executor may still wrap a plan in the old
    /// envelope. A not-found answer has no plan, so it goes through the same repair round as any invalid plan (upstream's
    /// <c>planResponse</c>).
    /// </summary>
    public static ProtocolValidation<JsonNode?> PlanResponse(JsonNode? value)
    {
        if (value is JsonObject { } record && record.ContainsKey("found"))
        {
            var legacy = ValidateExtractResponse(value);
            if (legacy.Ok && legacy.Value is { Found: true } envelope)
            {
                return ProtocolValidation<JsonNode?>.Success(envelope.Value);
            }
        }

        return ProtocolValidation<JsonNode?>.Success(value);
    }

    public static ProtocolValidation<JudgmentResponse> ValidateJudgmentResponse(JsonNode? value)
    {
        var record = AsClosedRecord(value, ["protocolVersion", "verdict", "explanation", "verify"]);
        if (record is null)
        {
            return ProtocolValidation<JudgmentResponse>.Fail("response is not an agent-judgment-2 object");
        }

        if (
            !string.Equals(
                StringOf(record["protocolVersion"]),
                JudgmentResponse.ProtocolVersion,
                StringComparison.Ordinal
            )
        )
        {
            return ProtocolValidation<JudgmentResponse>.Fail("unknown protocolVersion");
        }

        IReadOnlyList<JudgmentPick>? picks = null;
        if (record.TryGetPropertyValue("verify", out var verify))
        {
            if (verify is not JsonArray array || array.Count > 6)
            {
                return ProtocolValidation<JudgmentResponse>.Fail(
                    "verify must list up to six observed nodes and their properties"
                );
            }

            var read = new List<JudgmentPick>();
            foreach (var item in array)
            {
                var pick = AsClosedRecord(item, ["node", "check"]);
                var node =
                    pick?["node"] is JsonValue nodeValue && nodeValue.TryGetValue<string>(out var id) ? id : null;
                if (
                    pick is null
                    || string.IsNullOrEmpty(node)
                    || node.EnumerateRunes().Count() > 240
                    || !AssertProperties.Contains(StringOf(pick["check"]), StringComparer.Ordinal)
                )
                {
                    return ProtocolValidation<JudgmentResponse>.Fail(
                        "verify must list up to six observed nodes and their properties"
                    );
                }

                read.Add(new JudgmentPick(node, StringOf(pick["check"])!));
            }

            picks = read;
        }

        var index = Array.IndexOf(JudgmentVerdicts, StringOf(record["verdict"]));
        if (index < 0)
        {
            return ProtocolValidation<JudgmentResponse>.Fail(
                "verdict must be \"holds\", \"fails\", or \"inconclusive\""
            );
        }

        var explanation = AsBoundedString(record["explanation"], 0, ExplanationMaxLength);
        if (explanation is null)
        {
            return ProtocolValidation<JudgmentResponse>.Fail("explanation must be a bounded string");
        }

        return ProtocolValidation<JudgmentResponse>.Success(
            new JudgmentResponse((JudgmentVerdict)index, explanation, picks)
        );
    }

    private static IEnumerable<KeyValuePair<string, JsonNode?>> Members(JsonNode? node) =>
        node is JsonObject record ? record : [];

    // Whether a schema holds a $ref into its own root other than through its definitions (upstream's refersToRoot).
    private static bool RefersToRoot(JsonNode? node) =>
        node switch
        {
            JsonObject record => record.Any(pair =>
                string.Equals(pair.Key, "$ref", StringComparison.Ordinal)
                    ? StringOf(pair.Value) is { } reference && IsRootRef(reference)
                    : RefersToRoot(pair.Value)
            ),
            JsonArray array => array.Any(RefersToRoot),
            _ => false,
        };

    // "#" and pointers into the root's own body, not into its definitions (upstream's isRootRef).
    private static bool IsRootRef(string reference) =>
        string.Equals(reference, "#", StringComparison.Ordinal)
        || (
            reference.StartsWith("#/", StringComparison.Ordinal)
            && !reference.StartsWith("#/definitions/", StringComparison.Ordinal)
            && !reference.StartsWith("#/$defs/", StringComparison.Ordinal)
        );

    // The schema with every root ref pointed at target instead, the rest of the pointer kept (upstream's retargetRootRefs).
    private static JsonNode? RetargetRootRefs(JsonNode? node, string target)
    {
        switch (node)
        {
            case JsonObject record:
                var copy = new JsonObject();
                foreach (var (key, member) in record)
                {
                    copy[key] =
                        string.Equals(key, "$ref", StringComparison.Ordinal)
                        && StringOf(member) is { } reference
                        && IsRootRef(reference)
                            ? JsonValue.Create(target + reference[1..])
                            : RetargetRootRefs(member, target);
                }

                return copy;
            case JsonArray array:
                return new JsonArray([.. array.Select(member => RetargetRootRefs(member, target))]);
            default:
                return node?.DeepClone();
        }
    }

    /// <summary>The text of a string value, or null for anything else.</summary>
    private static string? StringOf(JsonNode? node) =>
        node is JsonValue scalar && scalar.TryGetValue<string>(out var text) ? text : null;

    /// <summary>Accepts an object whose keys are exactly within the allowed set.</summary>
    private static JsonObject? AsClosedRecord(JsonNode? value, string[] allowed)
    {
        if (value is not JsonObject record)
        {
            return null;
        }

        return record.Any(pair => !allowed.Contains(pair.Key, StringComparer.Ordinal)) ? null : record;
    }

    private static string? AsBoundedString(JsonNode? value, int min, int max)
    {
        var text = StringOf(value);
        if (text is null)
        {
            return null;
        }

        var length = CodePointLength(text);
        return length < min || length > max ? null : text;
    }

    /// <summary>
    /// Counts code points, the unit JSON Schema <c>maxLength</c> measures. <c>Length</c> counts UTF-16 units, so an explanation
    /// with astral characters would fail here while the schema accepts it. <see cref="System.Text.Rune"/> enumeration pairs
    /// surrogates and counts a lone one as a single code point, as Ajv's <c>ucs2length</c> does.
    /// </summary>
    private static int CodePointLength(string value)
    {
        var count = 0;
        foreach (var _ in value.EnumerateRunes())
        {
            count++;
        }

        return count;
    }
}
