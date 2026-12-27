// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Text.RegularExpressions;

namespace E2E.Engine;

/// <summary>
/// Upstream's <c>withOwnBuiltins</c> (<c>packages/web/src/chromium/own-builtins.ts</c>, e2e-inc/e2e#3818): binds every capitalized name
/// a script mentions to its native global, so top-level classes the page declares cannot shadow it.
/// </summary>
internal static class OwnBuiltins
{
    private static readonly Regex CapitalizedName = new(@"(?<![\w$])[A-Z][\w$]*", RegexOptions.CultureInvariant);

    private static readonly ConcurrentDictionary<string, string> s_wrapped = new(StringComparer.Ordinal);

    private static readonly ConcurrentDictionary<string, string> s_kept = new(StringComparer.Ordinal);

    /// <summary>The global <see cref="KeepBuiltinsInitScript"/> defines. A string key, as the page can replace <c>Symbol</c>.</summary>
    public const string KeptKey = "__e2eBuiltins";

    /// <summary>
    /// Init script that keeps every capitalized global a new document starts with, before any page script runs, for
    /// <see cref="WithKeptBuiltins"/>. It takes data properties only, so no getter runs. .NET-only: upstream reads Firefox and WebKit
    /// from an isolated world (e2e-inc/e2e#4280), which Playwright for .NET cannot run element functions in.
    /// </summary>
    public const string KeepBuiltinsInitScript = $$"""
        (() => {
          if (Object.prototype.hasOwnProperty.call(globalThis, "{{KeptKey}}")) return;
          const kept = Object.create(null);
          for (const name of Object.getOwnPropertyNames(globalThis)) {
            if (name < "A" || name >= "[") continue;
            const value = Object.getOwnPropertyDescriptor(globalThis, name).value;
            if (value !== undefined) kept[name] = value;
          }
          // The method too: a page can replace JSON.stringify on the JSON object kept above. A lowercase key, so no script binds it.
          kept.stringify = JSON.stringify;
          Object.defineProperty(globalThis, "{{KeptKey}}", { value: Object.freeze(kept), enumerable: false, configurable: false, writable: false });
        })();
        """;

    /// <summary>Upstream's <c>withOwnBuiltins(source)</c>.</summary>
    public static string WithOwnBuiltins(string source)
    {
        return s_wrapped.GetOrAdd(source, static text => Bind(text, name => "globalThis." + name));
    }

    /// <summary>
    /// <see cref="WithOwnBuiltins"/> for a script Playwright runs in the main world (Firefox and WebKit): each capitalized name binds to
    /// the value <see cref="KeepBuiltinsInitScript"/> kept, so a page that replaced a built-in (<c>window.Map = 1</c>) does not reach the
    /// script. A name not kept, and every name in a document without the record, binds to the current global. .NET-only.
    /// </summary>
    public static string WithKeptBuiltins(string source)
    {
        return s_kept.GetOrAdd(source, static text =>
        {
            return Bind(text, name => "globalThis." + KeptKey + "?." + name + " ?? globalThis." + name);
        });
    }

    private static string Bind(string text, Func<string, string> argument)
    {
        var names = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match match in CapitalizedName.Matches(text))
        {
            if (seen.Add(match.Value))
            {
                names.Add(match.Value);
            }
        }

        if (names.Count == 0)
        {
            return text;
        }

        var parameters = string.Join(", ", names);
        var arguments = string.Join(", ", names.Select(argument));
        return "((" + parameters + ") => (" + text + "))(" + arguments + ")";
    }
}
