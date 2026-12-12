// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.Json;
using E2E.Engine;
using WebDriverBiDi.Script;

namespace E2E.Bidi;

/// <summary>
/// <c>context.evaluate</c>: the test's code run in the page behind a boundary that separates what the code threw from a failure of the
/// transport, and brings the result back as JSON text, as <c>@e2e-dev/web</c> does. Port of upstream's <c>packages/bidi/src/evaluation.ts</c>.
/// .NET-only holder name: C# has no free functions. The boundary's pieces are the web engine's (<see cref="E2E.Engine.Evaluation"/>); the
/// rest is the protocol's way of passing the argument and reading the answer.
/// </summary>
internal static class Evaluation
{
    /// <summary>
    /// The page-side error boundary, as the function declaration <c>script.callFunction</c> runs with the argument as a protocol value
    /// (<see cref="LocalValueOf"/>). The source is one expression: a function it evaluates to is called with the argument, any other value
    /// is the result. The boundary resolves to JSON text, so a page that deleted or replaced a global the protocol's serializer needs still
    /// returns its result; <see cref="DecodeEvaluation"/> reads it. Upstream's <c>evaluationDeclaration</c>.
    /// </summary>
    public static string EvaluationDeclaration(string source, bool hasArgument)
    {
        ArgumentNullException.ThrowIfNull(source);
        return $$$"""
            async (arg) => {
              const report = (ok, key, text) => `{"ok":${ok}${text === undefined ? '' : `,"${key}":${text}`}}`;
              const encode = ({{{E2E.Engine.Evaluation.PageValueEncoder}}})();
              let value;
              try {
                value = await ((result) => typeof result === 'function' ? result({{{(
                hasArgument ? "arg" : ""
            )}}}) : result)(({{{source}}}
            ));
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
                if (cause !== null && typeof cause === 'object' && typeof cause.invalid === 'string') return report(false, 'invalid', encode(cause.invalid));
                return '{"ok":false,"message":"evaluate result cannot be read"}';
              }
            }
            """;
    }

    /// <summary>
    /// The result of the boundary <see cref="EvaluationDeclaration"/> compiled, from the JSON text it resolved to; throws what the page
    /// threw. Upstream's <c>decodeEvaluation</c>.
    /// </summary>
    public static JsonElement? DecodeEvaluation(string? text) => E2E.Engine.Evaluation.DecodeEvaluation(text);

    /// <summary>
    /// A JSON value (checked by the caller) as a BiDi local value: how a JSON argument crosses the protocol, so the page needs no
    /// <c>JSON</c> of its own to read it. Upstream's <c>localValue</c>.
    /// </summary>
    public static LocalValue LocalValueOf(JsonElement? value)
    {
        if (value is not { } json || json.ValueKind == JsonValueKind.Undefined)
        {
            return LocalValue.Undefined;
        }

        switch (json.ValueKind)
        {
            case JsonValueKind.Null:
                return LocalValue.Null;
            case JsonValueKind.String:
                return LocalValue.String(json.GetString()!);
            case JsonValueKind.Number:
                var number = json.GetDouble();
                return number == 0 && double.IsNegative(number) ? LocalValue.NegativeZero : LocalValue.Number(number);
            case JsonValueKind.True:
                return LocalValue.Boolean(true);
            case JsonValueKind.False:
                return LocalValue.Boolean(false);
            case JsonValueKind.Array:
                return LocalValue.Array(json.EnumerateArray().Select(item => LocalValueOf(item)).ToList());
            default:
                return LocalValue.Object(
                    json.EnumerateObject()
                        .ToDictionary(
                            property => property.Name,
                            property => LocalValueOf(property.Value),
                            StringComparer.Ordinal
                        )
                );
        }
    }
}
