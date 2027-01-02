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
    /// Upstream's <c>plainData</c>: a value as the plain data that crosses the protocol: objects and arrays of primitives. A value with a
    /// <c>toJSON()</c> comes back as what it returns. A function or a symbol is left out, as is a reference back to an object that holds
    /// it, so a <c>BrowserWindow</c> or a timer comes back as the plain part of what it is rather than failing the call. A class instance
    /// that would come back with no fields (a <c>Map</c>, a <c>Set</c>, an <c>Error</c>, a DOM element) is refused, through
    /// <c>refuse</c>, which throws. Runs in the main process, sent as source text: self-contained.
    /// </summary>
    public const string PlainData = """
        function plainData(value, refuse = (reason) => { throw new TypeError(reason); }) {
          const holders = new Set();
          const plain = (raw, depth, at) => {
            if (typeof raw !== 'object' || raw === null) return shape(raw, depth, at);
            let toJSON;
            try {
              toJSON = raw.toJSON;
            } catch {
              // A getter that throws is no toJSON.
            }
            if (typeof toJSON !== 'function') return shape(raw, depth, at);
            if (holders.has(raw) || depth > 32) return undefined;
            const json = toJSON.call(raw);
            if (json === raw) return shape(raw, depth, at);
            holders.add(raw);
            try {
              return shape(json, depth, at);
            } finally {
              holders.delete(raw);
            }
          };
          const shape = (item, depth, at) => {
            if (typeof item === 'function' || typeof item === 'symbol') return undefined;
            if (typeof item === 'bigint') return item.toString();
            if (typeof item !== 'object' || item === null) return item;
            if (holders.has(item) || depth > 32) return undefined;
            const prototype = Object.getPrototypeOf(item);
            const instance = !Array.isArray(item) && prototype !== null && Object.getPrototypeOf(prototype) !== null;
            const tag = Object.prototype.toString.call(item);
            const keyed = /^\[object (Storage|DOMStringMap)\]$/.test(tag);
            const lossy = (Object.keys(item).length === 0 && !keyed) || /^\[object (Error|Map|Set)\]$/.test(tag);
            const reject = () => {
              if (at === undefined) return undefined;
              const maker = Object.getOwnPropertyDescriptor(prototype, 'constructor')?.value;
              const name = typeof maker === 'function' && maker.name !== '' ? maker.name : 'class instance';
              const kind = `${/^[AEIOU]/.test(name) ? 'an' : 'a'} ${name}`;
              return refuse(`${at === '' ? `is ${kind}` : `holds ${kind} at ${at}`}, which is not plain JSON. Return plain data: copy the fields you need into a plain object, or return nothing if you do not need the result`);
            };
            if (instance && lossy) return reject();
            const inner = instance ? undefined : at;
            holders.add(item);
            try {
              if (Array.isArray(item)) return item.map((entry, index) => plain(entry, depth + 1, inner === undefined ? undefined : `${inner}[${index}]`) ?? null);
              const out = {};
              for (const key of Object.keys(item)) {
                let read;
                try {
                  read = item[key];
                } catch {
                  // A getter that throws has no value to send.
                  continue;
                }
                const entry = plain(read, depth + 1, inner === undefined ? undefined : `${inner}.${key}`);
                // Defined, not assigned: a key named __proto__ is data too.
                if (entry !== undefined) Object.defineProperty(out, key, { value: entry, enumerable: true, writable: true, configurable: true });
              }
              if (instance && !keyed && Object.keys(out).length === 0) return reject();
              return out;
            } finally {
              holders.delete(item);
            }
          };
          return plain(value, 0, '');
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
    /// <see cref="EvaluateException"/> when the function throws, and <see cref="TestException"/> <c>INVALID_ARGUMENT</c>, naming
    /// <paramref name="api"/>, when its result cannot come back as plain data. The result is the protocol's JSON value (a <see cref="JsonElement"/>, null when there is none),
    /// or a <see cref="double"/> for a NaN, an infinity, or -0, which JSON cannot hold. Upstream's <c>callForPlainData</c>.
    /// </summary>
    public static async Task<object?> CallForPlainDataAsync(
        CdpSession session,
        string api,
        string objectId,
        string source,
        object? arg,
        IReadOnlyList<object>? leading = null,
        bool userGesture = false
    )
    {
        var refused = $"e2e-refused-{Guid.NewGuid()}:";
        var callArguments = new List<object>(leading ?? []) { arg is null ? new { } : new { value = arg } };
        var parameters = new Dictionary<string, object>
        {
            ["objectId"] = objectId,
            ["functionDeclaration"] =
                $"async function (...args) {{ return await ({Settle})(async () => ({PlainData})(await ({source})(...args), (reason) => {{ throw {JsonSerializer.Serialize(refused)} + reason; }})); }}",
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
            if (
                details.TryGetProperty("exception", out var exception)
                && exception.TryGetProperty("value", out var thrown)
                && thrown.ValueKind == JsonValueKind.String
                && thrown.GetString()!.StartsWith(refused, StringComparison.Ordinal)
            )
            {
                throw new TestException(
                    "INVALID_ARGUMENT",
                    $"{api}: the result {thrown.GetString()![refused.Length..]}"
                );
            }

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
