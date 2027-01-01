// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine.Cdp;
using E2E.Internal;
using CdpSession = E2E.Engine.Cdp.Session;

namespace E2E.Electron;

/// <summary>What a function run in the app threw: its own failure, not the engine's. Upstream's <c>EvaluateError</c>.</summary>
public sealed class EvaluateException(string message) : Exception(message);

/// <summary>
/// Test code run inside the app, in its main process or in a window's page: the function sent as source text, its argument as a protocol
/// value, and what it returns brought back as plain data. Port of upstream's <c>evaluate.ts</c>. .NET-only holder name: C# has no free
/// functions. Not ported: <c>functionSource</c>, which prints a JavaScript function's source; a .NET caller passes the source text itself.
/// </summary>
public static class Evaluate
{
    /// <summary>
    /// Upstream's <c>plainData</c>: a value as the plain data that crosses the protocol: objects and arrays of primitives. A function or a
    /// symbol is left out, as is a reference back to an object that holds it, so a <c>BrowserWindow</c> or a timer comes back as the plain
    /// part of what it is rather than failing the call. Runs in the main process, sent as source text: self-contained.
    /// </summary>
    public const string PlainData = """
        function plainData(value) {
          const holders = new Set();
          const plain = (item, depth) => {
            if (typeof item === 'function' || typeof item === 'symbol') return undefined;
            if (typeof item === 'bigint') return item.toString();
            if (typeof item !== 'object' || item === null) return item;
            if (item instanceof Date) return item.toJSON();
            if (holders.has(item) || depth > 32) return undefined;
            holders.add(item);
            try {
              if (Array.isArray(item)) return item.map((entry) => plain(entry, depth + 1) ?? null);
              const out = {};
              for (const key of Object.keys(item)) {
                let entry;
                try {
                  entry = plain(item[key], depth + 1);
                } catch {
                  // A getter that throws has no value to send.
                }
                // Defined, not assigned: a key named __proto__ is data too.
                if (entry !== undefined) Object.defineProperty(out, key, { value: entry, enumerable: true, writable: true, configurable: true });
              }
              return out;
            } finally {
              holders.delete(item);
            }
          };
          return plain(value, 0);
        }
        """;

    /// <summary>
    /// Refuses an argument that is not plain JSON, in the caller's name: it crosses the protocol as a value, where a function or a
    /// non-finite number would be changed rather than refused. Upstream's <c>checkJsonArgument</c>.
    /// </summary>
    public static void CheckJsonArgument(object? arg, string caller) =>
        JsonValueValidation.ValidateJsonValue(arg, $"{caller} argument");

    /// <summary>
    /// Calls the function <paramref name="source"/> on the remote object <paramref name="objectId"/> with <paramref name="leading"/> and then
    /// <paramref name="arg"/>, awaits it, and returns its result as plain data (<see cref="PlainData"/>). Throws
    /// <see cref="EvaluateException"/> when the function throws. The result is the protocol's JSON value (a <see cref="JsonElement"/>, null when there is none),
    /// or a <see cref="double"/> for a NaN, an infinity, or -0, which JSON cannot hold. Upstream's <c>callForPlainData</c>.
    /// </summary>
    public static async Task<object?> CallForPlainDataAsync(
        CdpSession session,
        string objectId,
        string source,
        object? arg,
        IReadOnlyList<object>? leading = null,
        bool userGesture = false
    )
    {
        var callArguments = new List<object>(leading ?? []) { arg is null ? new { } : new { value = arg } };
        var parameters = new Dictionary<string, object>
        {
            ["objectId"] = objectId,
            ["functionDeclaration"] =
                $"async function (...args) {{ return ({PlainData})(await ({Settle})(() => ({source})(...args))); }}",
            ["arguments"] = callArguments,
            ["returnByValue"] = true,
            ["awaitPromise"] = true,
        };
        if (userGesture)
        {
            parameters["userGesture"] = true;
        }

        var response = await session.SendAsync("Runtime.callFunctionOn", parameters).ConfigureAwait(false);
        if (response.TryGetProperty("exceptionDetails", out var details))
        {
            throw new EvaluateException(DescribeException(details));
        }

        var result = response.GetProperty("result");
        // NaN, an infinity, and -0 have no JSON: the protocol names them instead.
        if (result.TryGetProperty("unserializableValue", out var unserializable))
        {
            // JavaScript's Number(text): anything but these four (a bigint's "12n") is NaN.
            return unserializable.GetString() switch
            {
                "Infinity" => double.PositiveInfinity,
                "-Infinity" => double.NegativeInfinity,
                "-0" => -0.0,
                _ => double.NaN,
            };
        }

        return result.TryGetProperty("value", out var value) ? value.Clone() : null;
    }

    /// <summary>
    /// Runs the function and throws what it threw again as its message: the protocol reports a thrown string by value, so
    /// <see cref="DescribeException"/> reads every line of it, and of a plain object's <c>message</c>. Upstream's <c>settle</c>.
    /// </summary>
    private const string Settle = """
        async function settle(run) {
          try {
            return await run();
          } catch (cause) {
            let message = 'the function threw a value that cannot be printed';
            try {
              const own = cause?.message;
              message = cause instanceof Error || typeof own !== 'string' ? String(cause) : own;
            } catch {
              // The default message stands.
            }
            throw message;
          }
        }
        """;

    /// <summary>What a thrown value says of itself: a thrown string whole, else the first line. Upstream's <c>describeException</c>.</summary>
    public static string DescribeException(JsonElement details)
    {
        var text = details.TryGetProperty("text", out var t) ? t.GetString() ?? "" : "";
        if (!details.TryGetProperty("exception", out var exception))
        {
            return text;
        }

        if (exception.TryGetProperty("value", out var message) && message.ValueKind == JsonValueKind.String)
        {
            return message.GetString() ?? "";
        }

        if (
            exception.TryGetProperty("description", out var description)
            && description.ValueKind == JsonValueKind.String
        )
        {
            var value = description.GetString() ?? "";
            var end = value.IndexOf('\n', StringComparison.Ordinal);
            return end < 0 ? value : value[..end];
        }

        return exception.TryGetProperty("value", out var thrown) ? $"{text} {thrown}" : text;
    }
}
