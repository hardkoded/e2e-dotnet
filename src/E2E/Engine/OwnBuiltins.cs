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

    /// <summary>Upstream's <c>withOwnBuiltins(source)</c>.</summary>
    public static string WithOwnBuiltins(string source)
    {
        return s_wrapped.GetOrAdd(source, static text =>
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
            var arguments = string.Join(", ", names.Select(name => "globalThis." + name));
            return "((" + parameters + ") => (" + text + "))(" + arguments + ")";
        });
    }
}
