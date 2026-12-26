// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace E2E.Engine;

/// <summary>
/// The selector engine that reads a locate's matches in the task that finds them (upstream's <c>web/src/read-selector.ts</c>). Appended
/// to a projected locator (<c>&lt;locator&gt; &gt;&gt; e2e-read=&lt;json&gt;</c>), it maps each match to itself and records the reader's
/// semantics for it on the element, so a page that replaces the match a frame later can never detach it between the query and the read:
/// both happen before the page runs again. A later protocol call takes those reads back from the very elements the query returned, as
/// values or as handles to pin.
/// </summary>
internal static partial class ReadSelector
{
    /// <summary>Playwright selector engine name; <c>e2e-read=&lt;json&gt;</c> reads every match under one locate's token (upstream's <c>READ_SELECTOR_ENGINE</c>).</summary>
    public const string ReadSelectorEngine = "e2e-read";

    // As JSON.stringify writes it: a quote or a backslash escaped, no other character (the default encoder also escapes < > & ' +).
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>
    /// The selector one locate appends to its projected locator, under a fresh token so concurrent locates of one element each take back
    /// their own read (upstream's <c>readSelector</c>). The body is JSON, kept whole by Playwright's selector parser like the
    /// <c>e2e-label</c> body.
    /// </summary>
    public static (string Selector, string Token) Create(string testIdAttribute, string secureFieldSelector)
    {
        var token = Guid.NewGuid().ToString();
        return (
            ReadSelectorEngine
                + "="
                + JsonSerializer.Serialize(new ReadSelectorBody(token, testIdAttribute, secureFieldSelector), Json),
            token
        );
    }

    /// <summary>
    /// Whether <paramref name="expression"/> filters on <c>checked</c> or <c>selected</c> with a raw <c>role=</c> selector that Playwright
    /// can match away from the page's main world, in a part or inside a quoted nested selector body. Such a locator must not end in
    /// <c>e2e-read</c>: a main-world engine in a chain moves the
    /// whole query there, where Playwright's role selector reads those states through getters the page may define on a control. An
    /// expression that needs a main-world engine anyway, a semantic query, keeps <c>e2e-read</c> and filters those states through
    /// <see cref="NativeStateSelector"/> instead. .NET-only: upstream's Chromium engine matches these selectors itself, through the native
    /// getters.
    /// </summary>
    public static bool FiltersNativeState(LocatorExpression expression) =>
        HasStateRoleSelector(expression) && !HasQuery(expression);

    /// <summary>
    /// Whether <paramref name="expression"/> can be projected without our main-world engines, so Playwright matches it in its utility world,
    /// past getters the page or a named form control defines. A <c>visible</c>, <c>displayValue</c>, or exact string label query runs an
    /// engine of ours in the main world, and a <c>*</c> capture is only refused by <c>e2e-read</c>. .NET-only.
    /// </summary>
    public static bool ReadsOffPage(LocatorExpression expression) =>
        !expression.Visible
        && expression.Kind != "displayValue"
        && !(expression is { Kind: "label", Exact: true, Value.Pattern: null })
        && !(
            expression is { Kind: "custom", Type: "selector" }
            && expression.CustomValue?.AsString() is { } selector
            && WebLocators.SelectorParts(selector).Any(part => part.TrimStart().StartsWith('*'))
        )
        && Children(expression).All(ReadsOffPage);

    private static bool HasStateRoleSelector(LocatorExpression expression) =>
        (
            expression is { Kind: "custom", Type: "selector" }
            && expression.CustomValue?.AsString() is { } selector
            && HasStateRoleSelectorInSelector(selector)
        ) || Children(expression).Any(HasStateRoleSelector);

    // Whether a selector string holds a raw role= state filter, in one of its parts or inside a quoted nested selector body.
    private static bool HasStateRoleSelectorInSelector(string selector) =>
        WebLocators.SelectorParts(selector).Any(HasStateRoleSelectorInPart);

    // Whether a selector part is a raw role= state filter, or holds one inside a quoted nested selector body.
    private static bool HasStateRoleSelectorInPart(string part) =>
        NativeStateRoleSelector().IsMatch(BlankValues(part))
        || NestedSelectorBodies(part).Any(quoted => HasStateRoleSelectorInSelector(quoted.Content));

    /// <summary>
    /// Whether <paramref name="expression"/> holds a semantic query, which is composed onto a main-world engine of ours, so Playwright's
    /// role selector reads the whole expression through the page's getters. .NET-only.
    /// </summary>
    // Every other kind is a query.
    public static bool HasQuery(LocatorExpression expression) =>
        expression.Kind is not ("custom" or "union" or "filter" or "index") || Children(expression).Any(HasQuery);

    private static IEnumerable<LocatorExpression> Children(LocatorExpression expression) =>
        new[]
        {
            expression.Parent,
            expression.Source,
            expression.Left,
            expression.Right,
            expression.Has,
            expression.HasNot,
        }.OfType<LocatorExpression>();

    // A selector part with its quoted and /regex/ values blanked at their own length, so a match found in it is at the same place in the
    // part. A quoted state name ("checked"=true), which Playwright takes, is no value and stays.
    private static string BlankValues(string part) =>
        QuotedValue()
            .Replace(part, quoted =>
                quoted.Value[1..^1] is "checked" or "selected" && part.AsSpan(0, quoted.Index).TrimEnd().EndsWith("[")
                    ? quoted.Value
                    : new string('_', quoted.Length)
            );

    [GeneratedRegex(
        @"^\s*\*?(internal:)?role\s*=.*\[\s*[""']?(checked|selected)[""']?\s*[=\]]",
        RegexOptions.Singleline,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex NativeStateRoleSelector();

    // A quoted or /regex/ attribute value of a role selector, which may spell a state filter without being one.
    [GeneratedRegex(
        @"""(?:\\.|[^""\\])*""|'(?:\\.|[^'\\])*'|(?<==\s*)/(?:\\.|\[(?:\\.|[^\]\\])*\]|[^/\\\[])*/",
        RegexOptions.None,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex QuotedValue();

    // A quoted value of a selector part: its span in the part, its quote, and its content without the quotes.
    private sealed record QuotedValueSpan(int Index, int Length, string Quote, string Content);

    private static IEnumerable<QuotedValueSpan> QuotedValues(string part)
    {
        foreach (Match match in QuotedValue().Matches(part))
        {
            if (match.Value[0] != '/' && BracketDepth(part, match.Index) == 0)
            {
                yield return new QuotedValueSpan(match.Index, match.Length, match.Value[..1], match.Value[1..^1]);
            }
        }
    }

    // The quoted values that are the body of a nested selector: internal:has= and internal:has-not= only, not text= or a role name.
    private static IEnumerable<QuotedValueSpan> NestedSelectorBodies(string part) =>
        QuotedValues(part).Where(quoted => NestedSelectorBodyPrefix().IsMatch(part[..quoted.Index]));

    [GeneratedRegex(
        @"(?:^|\s)internal:(?:has|has-not|and|or|chain)\s*=\s*\z",
        RegexOptions.None,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex NestedSelectorBodyPrefix();

    // The attribute-bracket depth of a position in a selector part, counting brackets outside quoted values.
    private static int BracketDepth(string part, int index)
    {
        var depth = 0;
        var quote = '\0';
        for (var i = 0; i < index; i++)
        {
            var c = part[i];
            if (quote != '\0')
            {
                if (c == quote)
                {
                    quote = '\0';
                }
            }
            else if (c is '"' or '\'')
            {
                quote = c;
            }
            else if (c == '[')
            {
                depth++;
            }
            else if (c == ']' && depth > 0)
            {
                depth--;
            }
        }

        return depth;
    }

    /// <summary>Playwright selector engine name of <see cref="NativeStateSelectorEngineSource"/>. .NET-only.</summary>
    public const string NativeStateSelectorEngine = "e2e-state";

    /// <summary>
    /// The selector that keeps the elements whose <c>checked</c> and <c>selected</c> states, read as Playwright's role selector reads them
    /// but through the native getters, equal the ones asked for; appended after a role selector that leaves those states out. A state is
    /// <c>true</c>, <c>false</c>, or, for <c>checked</c>, <c>"mixed"</c>. .NET-only: upstream's Chromium engine reads the states itself.
    /// </summary>
    public static string NativeStateSelector(IReadOnlyDictionary<string, object> states) =>
        NativeStateSelectorEngine + "=" + JsonSerializer.Serialize(states, Json);

    /// <summary>
    /// Whether Playwright's role selector takes the state <paramref name="key"/> (<c>checked</c> or <c>selected</c>) on
    /// <paramref name="role"/>. On any other role the state stays in the role selector, which refuses it. .NET-only.
    /// </summary>
    public static bool RoleTakesState(string role, string key) =>
        key == "checked"
            ? role
                is "checkbox"
                    or "menuitemcheckbox"
                    or "option"
                    or "radio"
                    or "switch"
                    or "menuitemradio"
                    or "treeitem"
            : role is "gridcell" or "option" or "row" or "tab" or "rowheader" or "columnheader" or "treeitem";

    /// <summary>
    /// <paramref name="selector"/> with the <c>checked</c> and <c>selected</c> filters of each raw <c>role=</c> part moved into a
    /// <see cref="NativeStateSelector"/> part after it, for a selector that matches in the page's main world; a state filter inside a
    /// quoted nested selector body is rewritten the same way, inside the quotes. A filter Playwright would refuse (another role,
    /// another value) stays where it is. .NET-only.
    /// </summary>
    public static string WithNativeState(string selector)
    {
        var parts = WebLocators.SelectorParts(selector);
        var changed = false;
        for (var i = 0; i < parts.Count; i++)
        {
            // A quoted nested selector body is rewritten as well: its own raw role state filters move into e2e-state.
            var part = WithNativeStateQuoted(parts[i]);
            if (part != parts[i])
            {
                parts[i] = part;
                changed = true;
            }

            var blanked = BlankValues(part);
            var head = RoleSelectorHead().Match(blanked);
            if (!head.Success)
            {
                continue;
            }

            var role = head.Groups["role"].Value;
            var states = new Dictionary<string, object>(StringComparer.Ordinal);
            var rest = new StringBuilder();
            var copied = 0;
            foreach (Match filter in StateFilter().Matches(blanked))
            {
                var key = filter.Groups["key"].Value;
                var value = filter.Groups["value"];
                object? state = (value.Success ? part.Substring(value.Index, value.Length) : "true") switch
                {
                    "true" => true,
                    "false" => false,
                    "mixed" or "\"mixed\"" or "'mixed'" when key == "checked" => "mixed",
                    _ => null,
                };
                if (state is null || !RoleTakesState(role, key))
                {
                    continue;
                }

                states[key] = state;
                rest.Append(part, copied, filter.Index - copied);
                copied = filter.Index + filter.Length;
            }

            if (states.Count == 0)
            {
                continue;
            }

            rest.Append(part, copied, part.Length - copied);
            parts[i] =
                rest.ToString().TrimEnd() + " >> " + NativeStateSelector(states) + (i < parts.Count - 1 ? " " : "");
            changed = true;
        }

        return changed ? string.Join(">>", parts) : selector;
    }

    // A part with each quoted nested selector body rewritten by <see cref="WithNativeState"/>.
    private static string WithNativeStateQuoted(string part)
    {
        var quoted = NestedSelectorBodies(part).ToList();
        if (quoted.Count == 0)
        {
            return part;
        }

        var result = new StringBuilder();
        var copied = 0;
        foreach (var value in quoted)
        {
            result.Append(part, copied, value.Index - copied);
            var rewritten = WithNativeState(value.Content);
            result.Append(value.Quote).Append(EscapeQuote(rewritten, value.Quote[0])).Append(value.Quote);
            copied = value.Index + value.Length;
        }

        result.Append(part, copied, part.Length - copied);
        return result.ToString();
    }

    private static string EscapeQuote(string text, char quote)
    {
        var result = new StringBuilder(text.Length);
        var slashes = 0;
        foreach (var c in text)
        {
            if (c == '\\')
            {
                slashes++;
                result.Append(c);
                continue;
            }

            if (c == quote && slashes % 2 == 0)
            {
                result.Append('\\');
            }

            result.Append(c);
            slashes = 0;
        }

        return result.ToString();
    }

    /// <summary>
    /// <paramref name="selector"/> with the <c>name</c> filter of each raw <c>role=form</c> part moved into a
    /// <see cref="FormNameSelector"/> part after it: Playwright computes the form's name through <c>form.ariaLabelledByElements</c>, which
    /// a control named <c>ariaLabelledByElements</c> shadows (e2e-inc/e2e#3958). A quoted string, an unquoted string and a regular
    /// expression are all read natively, as upstream's form-name read takes them; a filter inside a quoted nested selector body is
    /// rewritten the same way, inside the quotes. .NET-only.
    /// </summary>
    public static string WithFormName(string selector)
    {
        var parts = WebLocators.SelectorParts(selector);
        var changed = false;
        for (var i = 0; i < parts.Count; i++)
        {
            var part = WithFormNameQuoted(parts[i]);
            if (part != parts[i])
            {
                parts[i] = part;
                changed = true;
            }

            var head = FormRolePart().Match(part);
            if (!head.Success)
            {
                continue;
            }

            var rest = part[head.Length..];
            var attributes = ParseRoleAttributes(rest);
            var names = attributes?.Where(attribute => attribute.Name == "name").ToList();
            if (attributes is null || names is not { Count: 1 })
            {
                continue;
            }

            var name = names[0];
            if (name.Value is null)
            {
                continue;
            }

            var internalRole = head.Value.Contains("internal:", StringComparison.Ordinal);
            var flags = name.Flags?.ToLowerInvariant() ?? string.Empty;
            var op = name.Operator;
            if (name.IsRegex && op != "=")
            {
                // Playwright refuses an operator with a regular expression, so leave the selector as written for it to report.
                continue;
            }

            var remaining = rest.Remove(name.Start, name.Length);
            parts[i] =
                head.Value
                + remaining.TrimEnd()
                + " >> "
                + FormNameSelector(
                    name.Value,
                    name.IsRegex ? true : flags != "i",
                    name.IsRegex ? false : internalRole && flags == "i" && op == "=",
                    name.IsRegex ? name.Flags ?? string.Empty : null,
                    name.IsRegex || op == "=" ? null : op
                )
                + (i < parts.Count - 1 ? " " : "");
            changed = true;
        }

        return changed ? string.Join(">>", parts) : selector;
    }

    // A part with each quoted nested selector body rewritten by <see cref="WithFormName"/>.
    private static string WithFormNameQuoted(string part)
    {
        var quoted = NestedSelectorBodies(part).ToList();
        if (quoted.Count == 0)
        {
            return part;
        }

        var result = new StringBuilder();
        var copied = 0;
        foreach (var value in quoted)
        {
            result.Append(part, copied, value.Index - copied);
            var rewritten = WithFormName(UnescapeNestedBody(value.Content));
            result.Append(JsonSerializer.Serialize(rewritten, Json));
            copied = value.Index + value.Length;
        }

        result.Append(part, copied, part.Length - copied);
        return result.ToString();
    }

    // Unescapes the JSON string body of a quoted nested selector (internal:has= and its siblings), as Playwright's parseSelector reads it.
    private static string UnescapeNestedBody(string content)
    {
        if (!content.Contains('\\', StringComparison.Ordinal))
        {
            return content;
        }

        var result = new StringBuilder(content.Length);
        for (var i = 0; i < content.Length; i++)
        {
            if (content[i] != '\\' || i + 1 >= content.Length)
            {
                result.Append(content[i]);
                continue;
            }

            var next = content[++i];
            if (next == 'u' && i + 4 < content.Length)
            {
                var hex = content.AsSpan(i + 1, 4);
                if (int.TryParse(hex, System.Globalization.NumberStyles.HexNumber, null, out var code))
                {
                    result.Append((char)code);
                    i += 4;
                    continue;
                }
            }

            result.Append(
                next switch
                {
                    'n' => '\n',
                    'r' => '\r',
                    't' => '\t',
                    'b' => '\b',
                    'f' => '\f',
                    _ => next,
                }
            );
        }

        return result.ToString();
    }

    /// <summary>Whether <see cref="WithFormName"/> rewrites <paramref name="selector"/>. .NET-only.</summary>
    public static bool HasFormName(string selector) => WithFormName(selector) != selector;

    /// <summary>Playwright selector engine name of <see cref="FormNameSelectorEngineSource"/>. .NET-only.</summary>
    public const string FormNameSelectorEngine = "e2e-form-name";

    /// <summary>
    /// The selector that keeps the forms whose accessible name matches <paramref name="value"/> (a string, or a regular expression when
    /// <paramref name="regexFlags"/> is not null), read natively. .NET-only.
    /// </summary>
    private static string FormNameSelector(
        string value,
        bool caseSensitive,
        bool substring,
        string? regexFlags = null,
        string? op = null
    ) =>
        FormNameSelectorEngine
        + "="
        + JsonSerializer.Serialize(new FormNameSelectorBody(value, caseSensitive, substring, regexFlags, op), Json);

    /// <summary>
    /// The engine behind <c>e2e-form-name=&lt;json&gt;</c>: forms under the query root whose accessible name, read by the reader's native
    /// getters, matches the body's. A body with <c>regexFlags</c> tests the name with that regular expression, as upstream's role selector
    /// reads a name regex; a body with <c>op</c> compares the name with that operator. .NET-only: Playwright's role selector reads the name
    /// through the control-shadowed property.
    /// </summary>
    public const string FormNameSelectorEngineSource = $$"""
        () => {
        {{PageScript.ClosedShadowHelpersSource}}
          const readerOf = () => {
        {{ReadSemantics.PlainAttributeKey}}
        {{ReadSemantics.Prelude}}
            return { accessibleName, roleOf };
          };
          const normalize = (text) => text.replace(/[\u200b\u00ad]/gu, "").replace(/\s+/gu, " ").trim();
          const queryAll = (root, selector) => {
            const reader = readerOf();
            const body = JSON.parse(selector);
            const pattern = body.regexFlags === undefined ? null : new RegExp(body.value, body.regexFlags);
            const expected = pattern === null ? normalize(body.value) : "";
            const fold = body.caseSensitive ? expected : expected.toUpperCase();
            const matches = (name) => {
              if (pattern !== null) {
                pattern.lastIndex = 0;
                return pattern.test(name);
              }
              const hay = body.caseSensitive ? name : name.toUpperCase();
              if (body.op === "*=") return hay.includes(fold);
              if (body.op === "^=") return hay.startsWith(fold);
              if (body.op === "$=") return hay.endsWith(fold);
              if (body.op === "|=") return hay === fold || hay.startsWith(fold + "-");
              if (body.op === "~=") return hay.split(" ").includes(fold);
              return body.substring ? hay.includes(fold) : hay === fold;
            };
            const candidates = [];
            if (root.nodeType === 1) candidates.push(root);
            else {
              matchesIn(root, "form, [role]", candidates);
              for (const closed of closedRootsUnder(root, [])) matchesIn(closed, "form, [role]", candidates);
            }
            return candidates.filter((el) => {
              if (reader.roleOf(el) !== "form") return false;
              return matches(normalize(reader.accessibleName(el, "form", false) ?? ""));
            });
          };
          return { queryAll, query: (root, selector) => queryAll(root, selector)[0] ?? null };
        }
        """;

    private static List<RoleAttribute>? ParseRoleAttributes(string rest)
    {
        var attributes = new List<RoleAttribute>();
        var i = 0;
        while (true)
        {
            while (i < rest.Length && char.IsWhiteSpace(rest[i]))
            {
                i++;
            }

            if (i >= rest.Length)
            {
                return attributes;
            }

            if (rest[i] != '[')
            {
                return null;
            }

            var start = i++;
            while (i < rest.Length && char.IsWhiteSpace(rest[i]))
            {
                i++;
            }

            var nameStart = i;
            while (i < rest.Length && (char.IsLetterOrDigit(rest[i]) || rest[i] == '-'))
            {
                i++;
            }

            if (i == nameStart)
            {
                return null;
            }

            var name = rest[nameStart..i];
            while (i < rest.Length && char.IsWhiteSpace(rest[i]))
            {
                i++;
            }

            if (i < rest.Length && rest[i] == ']')
            {
                i++;
                attributes.Add(new RoleAttribute(start, i - start, name, null, null, false, null));
                continue;
            }

            var opStart = i;
            if (i < rest.Length && rest[i] == '=')
            {
                i++;
            }
            else if (i + 1 < rest.Length && rest[i] is '*' or '^' or '$' or '|' or '~' && rest[i + 1] == '=')
            {
                i += 2;
            }
            else
            {
                return null;
            }

            var op = rest[opStart..i];
            while (i < rest.Length && char.IsWhiteSpace(rest[i]))
            {
                i++;
            }

            if (i >= rest.Length)
            {
                return null;
            }

            string? value = null;
            string? flags = null;
            var isRegex = false;
            if (rest[i] is '"' or '\'')
            {
                var quote = rest[i++];
                var text = new StringBuilder();
                while (i < rest.Length && rest[i] != quote)
                {
                    if (rest[i] == '\\' && i + 1 < rest.Length)
                    {
                        i++;
                    }

                    text.Append(rest[i++]);
                }

                if (i >= rest.Length)
                {
                    return null;
                }

                i++;
                value = text.ToString();
                while (i < rest.Length && char.IsWhiteSpace(rest[i]))
                {
                    i++;
                }

                if (i < rest.Length && rest[i] is 'i' or 'I' or 's' or 'S')
                {
                    flags = rest[i++].ToString();
                    while (i < rest.Length && char.IsWhiteSpace(rest[i]))
                    {
                        i++;
                    }
                }
            }
            else if (rest[i] == '/')
            {
                isRegex = true;
                i++;
                var source = new StringBuilder();
                var inClass = false;
                while (i < rest.Length && (rest[i] != '/' || inClass))
                {
                    if (rest[i] == '\\' && i + 1 < rest.Length)
                    {
                        source.Append(rest[i++]);
                        source.Append(rest[i++]);
                        continue;
                    }

                    if (rest[i] == '[')
                    {
                        inClass = true;
                    }
                    else if (rest[i] == ']')
                    {
                        inClass = false;
                    }

                    source.Append(rest[i++]);
                }

                if (i >= rest.Length)
                {
                    return null;
                }

                i++;
                var flagsStart = i;
                while (i < rest.Length && char.IsLetter(rest[i]))
                {
                    i++;
                }

                value = source.ToString();
                flags = rest[flagsStart..i];
                while (i < rest.Length && char.IsWhiteSpace(rest[i]))
                {
                    i++;
                }
            }
            else
            {
                var valueStart = i;
                while (i < rest.Length && IsUnquotedRoleValueChar(rest[i]))
                {
                    i++;
                }

                if (i == valueStart)
                {
                    return null;
                }

                value = rest[valueStart..i];
                while (i < rest.Length && char.IsWhiteSpace(rest[i]))
                {
                    i++;
                }
            }

            if (i >= rest.Length || rest[i] != ']')
            {
                return null;
            }

            i++;
            attributes.Add(new RoleAttribute(start, i - start, name, value, flags, isRegex, op));
        }
    }

    private static bool IsUnquotedRoleValueChar(char c) =>
        c >= '\x80'
        || c is (>= '0' and <= '9') or (>= 'A' and <= 'Z') or (>= 'a' and <= 'z') or '_' or '-' or '+' or '.';

    [GeneratedRegex(@"^\s*\*?(?:internal:)?role\s*=\s*form\b", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex FormRolePart();

    private sealed record RoleAttribute(
        int Start,
        int Length,
        string Name,
        string? Value,
        string? Flags,
        bool IsRegex,
        string? Operator
    );

    [GeneratedRegex(
        @"^\s*\*?(internal:)?role\s*=\s*(?<role>[^\[\s]+)",
        RegexOptions.None,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex RoleSelectorHead();

    [GeneratedRegex(
        @"\[\s*(?<quote>[""']?)(?<key>checked|selected)\k<quote>\s*(=\s*(?<value>[^\]\s]+)\s*)?\]",
        RegexOptions.ExplicitCapture,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex StateFilter();

    /// <summary>
    /// The engine behind <c>e2e-state=&lt;json&gt;</c>: a match of the selector before it passes when its states equal the body's. Each state
    /// is read as Playwright's <c>getAriaChecked</c> and <c>getAriaSelected</c> read it, through the prototypes' own getters and methods, past
    /// ones the page defines on the element. The role selector before it has already held the element to a role that takes the state. It runs
    /// in the main world, where the semantic queries it follows run. .NET-only.
    /// </summary>
    public const string NativeStateSelectorEngineSource = """
        () => {
          // A page may delete a prototype's property before this runs: read the element's own then, so no other query fails with it.
          const getterOf = (prototype, name) => {
            const get = Object.getOwnPropertyDescriptor(prototype, name)?.get;
            return get === undefined ? (el) => el[name] : (el) => get.call(el);
          };
          const tagName = getterOf(Element.prototype, "tagName");
          const namespaceURI = getterOf(Element.prototype, "namespaceURI");
          const getAttribute = Element.prototype.getAttribute;
          const inputType = getterOf(HTMLInputElement.prototype, "type");
          const inputChecked = getterOf(HTMLInputElement.prototype, "checked");
          const indeterminate = getterOf(HTMLInputElement.prototype, "indeterminate");
          const optionSelected = getterOf(HTMLOptionElement.prototype, "selected");
          const isHtmlTag = (el, tag) =>
            namespaceURI(el) === "http://www.w3.org/1999/xhtml" && tagName(el).toUpperCase() === tag;
          const checkedOf = (el) => {
            if (isHtmlTag(el, "INPUT")) {
              if (indeterminate(el)) return "mixed";
              const type = inputType(el);
              if (type === "checkbox" || type === "radio") return inputChecked(el);
            }
            const checked = (getAttribute.call(el, "aria-checked") || "").toLowerCase();
            return checked === "mixed" ? "mixed" : checked === "true";
          };
          const selectedOf = (el) =>
            isHtmlTag(el, "OPTION")
              ? optionSelected(el)
              : (getAttribute.call(el, "aria-selected") || "").toLowerCase() === "true";
          const queryAll = (root, selector) => {
            if (root.nodeType !== 1) return [];
            const states = JSON.parse(selector);
            if (states.checked !== undefined && checkedOf(root) !== states.checked) return [];
            if (states.selected !== undefined && selectedOf(root) !== states.selected) return [];
            return [root];
          };
          return { queryAll, query: (root, selector) => queryAll(root, selector)[0] ?? null };
        }
        """;

    /// <summary>
    /// Reads elements a query already returned, for a locator that <see cref="FiltersNativeState"/>: the same reader as the engine's, run
    /// in the main world over the handles in <c>elements</c>, in one task. Evaluated on the first handle, so it runs in the frame the
    /// handles belong to.
    /// </summary>
    public static readonly string ReadElementsFunction = $$"""
        (first, arg) => {
          const readerOf = () => {
        {{ReadSemantics.EscapedAttributeKey}}
        {{ReadSemantics.Prelude}}
        {{ReadSemantics.NodeMode}}
            return nodeOf;
          };
          return arg.elements.map((element) => readerOf()(element, arg.testIdAttribute));
        }
        """;

    /// <summary>
    /// Whether the document of the element it is evaluated on recorded a closed shadow root, which only our main-world engines reach.
    /// </summary>
    public const string HasClosedShadowRootsFunction =
        """(elements) => elements.length > 0 && (globalThis[Symbol.for("e2e.closedShadowRoots")]?.count ?? 0) > 0""";

    /// <summary>The same check for a frame's main world, with no element argument (the CDP fallback of e2e-inc/e2e#3818). .NET-only.</summary>
    public const string HasClosedShadowRootsFrameFunction =
        """() => (globalThis[Symbol.for("e2e.closedShadowRoots")]?.count ?? 0) > 0""";

    /// <summary>
    /// <see cref="ReadElementsFunction"/> for the matches of a utility-world query: null, which sends the locate to the main-world path,
    /// when the document recorded a closed shadow root the query could not search, or the page removed a match between the query and
    /// this read. .NET-only.
    /// </summary>
    public static readonly string ReadOffPageFunction = $$"""
        (first, arg) => {
          if ((globalThis[Symbol.for("e2e.closedShadowRoots")]?.count ?? 0) > 0) return null;
          if (!arg.elements.every((element) => element.isConnected)) return null;
          // Each element keeps the mark e2e-read leaves on the ones it read.
          const key = Symbol.for({{JsonSerializer.Serialize(ReadsKey)}});
          for (const element of arg.elements) {
            if (!Object.prototype.hasOwnProperty.call(element, key)) {
              Object.defineProperty(element, key, { value: new Map(), enumerable: false, configurable: false, writable: false });
            }
          }
          return ({{ReadElementsFunction}})(first, arg);
        }
        """;

    // Where the engine records reads on an element: a Map from locate token to read under a registry symbol, like the observation's ref
    // stamp: no attribute, nothing a key listing shows, not removable by application code, and gone with the element. The take function
    // below repeats the literal, since a page function cannot import it (upstream's READS_KEY).
    private const string ReadsKey = "e2e.locate.reads";

    /// <summary>
    /// The engine behind <c>e2e-read=&lt;json&gt;</c>: each query root is a match of the locator before it, returned as is after the reader's
    /// node read of it is recorded under the body's token. The reader is embedded as source because a selector engine is one self-contained
    /// page function, and built for each query, as upstream calls the reader once per read, so its memo caches never outlive a query. It
    /// runs in the main world (not as a content script) so the take function, which Playwright evaluates there, finds what it recorded.
    /// Upstream's <c>READ_SELECTOR_ENGINE_SOURCE</c>.
    /// </summary>
    public static readonly string ReadSelectorEngineSource = $$"""
        () => {
          const readerOf = () => {
        {{ReadSemantics.EscapedAttributeKey}}
        {{ReadSemantics.Prelude}}
        {{ReadSemantics.NodeMode}}
            return nodeOf;
          };
          const key = Symbol.for({{JsonSerializer.Serialize(ReadsKey)}});
          const queryAll = (root, selector) => {
            if (root.nodeType !== 1) return [];
            const body = JSON.parse(selector);
            const read = readerOf()(root, body.testIdAttribute);
            if (!Object.prototype.hasOwnProperty.call(root, key)) {
              Object.defineProperty(root, key, { value: new Map(), enumerable: false, configurable: false, writable: false });
            }
            root[key].set(body.token, read);
            return [root];
          };
          return { queryAll, query: (root, selector) => queryAll(root, selector)[0] ?? null };
        }
        """;

    /// <summary>
    /// Takes back, in order, the reads the engine recorded under <c>token</c> and deletes them; null where none was recorded, which is a
    /// match the engine never saw: a <c>*</c> capture earlier in the selector returns an element the chain only passed through.
    /// <c>locator.evaluateAll</c> calls it with the matched elements. A caller pinning handles evaluates it on the first handle with every
    /// handle in <c>elements</c>, so it runs in the frame the handles belong to; <c>page.evaluate</c> would reject handles taken inside an
    /// iframe. Upstream's <c>takeReadsFunction</c>.
    /// </summary>
    public const string TakeReadsFunction = """
        (subject, arg) =>
          (Array.isArray(subject) ? subject : (arg.elements ?? [])).map((element) => {
            const reads = element[Symbol.for("e2e.locate.reads")];
            const read = reads?.get(arg.token) ?? null;
            reads?.delete(arg.token);
            return read;
          })
        """;

    // What the e2e-read selector body carries into the page: the locate's token and the reader's options (upstream's ReadSelectorBody).
    private sealed record ReadSelectorBody(string Token, string TestIdAttribute, string SecureFieldSelector);

    private sealed record FormNameSelectorBody(
        string Value,
        bool CaseSensitive,
        bool Substring,
        string? RegexFlags = null,
        string? Op = null
    );
}
