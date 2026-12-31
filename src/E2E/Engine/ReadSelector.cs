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

    /// <summary>Playwright selector engine name of <see cref="CollectSelectorEngineSource"/>. .NET-only.</summary>
    public const string CollectSelectorEngine = "e2e-collect";

    /// <summary>
    /// Whether <paramref name="expression"/> filters on <c>checked</c> or <c>selected</c> with a raw <c>role=</c> selector that Playwright
    /// can match away from the page's main world, in a part or inside a quoted nested selector body. Where <c>e2e-read</c> runs in the main
    /// world (Firefox, WebKit, a plain Playwright Chromium page), such a locator must not end in it: a main-world engine in a chain moves the
    /// whole query there, where Playwright's role selector reads those states through getters the page may define on a control. An
    /// expression that needs a main-world engine anyway, a semantic query, keeps <c>e2e-read</c> and filters those states through
    /// <see cref="NativeStateSelector"/> instead. .NET-only: upstream's Chromium engine matches these selectors itself, through the native
    /// getters.
    /// </summary>
    public static bool FiltersNativeState(LocatorExpression expression) =>
        HasStateRoleSelector(expression) && !HasQuery(expression);

    /// <summary>
    /// Whether <paramref name="expression"/> can be projected without our main-world engines, so Playwright matches it in its utility world,
    /// past getters the page or a named form control defines, and past a built-in the page replaced on Firefox and WebKit. A <c>*</c>
    /// capture that anything follows is only refused by <c>e2e-read</c>, which the main-world path ends in. A capture in the last part of
    /// the whole selector chain captures what the query already answers, so it is read off the page too (#4669); this holds wherever
    /// the chain ends, including a base that <c>Filter</c>, <c>Or</c> or a position wraps. .NET-only.
    /// </summary>
    public static bool ReadsOffPage(LocatorExpression expression) => NoCapture(expression, terminal: true);

    /// <summary>
    /// <paramref name="expression"/> without the <c>*</c> of each capture that ends its selector chain, which captures what the query
    /// already answers (<see cref="ReadsOffPage"/>): with <c>e2e-collect</c> appended it would no longer be last. .NET-only.
    /// </summary>
    public static LocatorExpression WithoutLastCapture(LocatorExpression expression)
    {
        var stripped = expression with
        {
            Source = expression.Source is { } source ? WithoutLastCapture(source) : null,
            Left = expression.Left is { } left ? WithoutLastCapture(left) : null,
            Right = expression.Right is { } right ? WithoutLastCapture(right) : null,
        };
        if (
            expression is not { Kind: "custom", Type: "selector" }
            || expression.CustomValue?.AsString() is not { } selector
        )
        {
            return stripped;
        }

        var last = WebLocators.SelectorParts(selector)[^1];
        return last.TrimStart().StartsWith('*')
            ? stripped with
            {
                CustomValue = selector.Remove(selector.Length - last.TrimStart().Length, 1),
            }
            : stripped;
    }

    // Whether no selector in the expression has a capture that something follows. A selector's parent is earlier in its chain, so a
    // capture in the parent's last part is followed by this selector; a filter's has and hasNot are their own locators.
    private static bool NoCapture(LocatorExpression expression, bool terminal)
    {
        if (expression is { Kind: "custom", Type: "selector" } && expression.CustomValue?.AsString() is { } selector)
        {
            var parts = WebLocators.SelectorParts(selector);
            var checkedParts = terminal ? parts.Count - 1 : parts.Count;
            for (var i = 0; i < checkedParts; i++)
            {
                if (parts[i].TrimStart().StartsWith('*'))
                {
                    return false;
                }
            }
        }

        if (expression.Parent is { } parent && !NoCapture(parent, terminal: false))
        {
            return false;
        }

        foreach (
            var (child, ownTerminal) in new[]
            {
                (expression.Source, terminal),
                (expression.Left, terminal),
                (expression.Right, terminal),
                (expression.Has, true),
                (expression.HasNot, true),
            }
        )
        {
            if (child is not null && !NoCapture(child, ownTerminal))
            {
                return false;
            }
        }

        return true;
    }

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
    /// <paramref name="selector"/> with the <c>name</c> filter of each raw <c>role=</c> part moved into a
    /// <see cref="RoleNameSelectorEngine"/> part after it: Playwright computes a role's name with its own accessible-name code, which
    /// does not read a <c>display: contents</c> child's shadow text (e2e-inc/e2e#4150) and reads a form's name through
    /// <c>form.ariaLabelledByElements</c>, a property a control named so shadows (e2e-inc/e2e#3958). The port's reader does both, as
    /// upstream's Chromium engine does. A quoted nested selector body is rewritten the same way. .NET-only.
    /// </summary>
    public static string WithRoleName(string selector)
    {
        var parts = WebLocators.SelectorParts(selector);
        var changed = false;
        for (var i = 0; i < parts.Count; i++)
        {
            var part = WithRoleNameQuoted(parts[i]);
            if (part != parts[i])
            {
                parts[i] = part;
                changed = true;
            }

            var head = RoleSelectorHead().Match(parts[i]);
            if (!head.Success || head.Groups["capture"].Length > 0)
            {
                continue;
            }

            var rest = parts[i][head.Length..];
            var attributes = ParseRoleAttributes(rest);
            var names = attributes?.Where(attribute => attribute.Name == "name").ToList();
            if (attributes is null || names is not { Count: 1 })
            {
                continue;
            }

            var name = names[0];
            if (!name.HasValue || (!name.IsRegex && !name.IsQuoted && name.Value is "true" or "false"))
            {
                continue;
            }

            var includeHidden = attributes.Any(attribute =>
                attribute.Name == "include-hidden" && (!attribute.HasValue || attribute.Value == "true")
            );
            var internalRole = head.Groups["prefix"].Value == "internal:";
            var caseSensitive = name.Flags?.ToLowerInvariant() != "i";
            var op = name.Op;
            if (internalRole && !caseSensitive && op == "=")
            {
                op = "*=";
            }

            var body = name.IsRegex
                ? new RoleNameSelectorBody(
                    head.Groups["role"].Value,
                    null,
                    name.Value,
                    name.Flags,
                    "=",
                    true,
                    includeHidden
                )
                : new RoleNameSelectorBody(
                    head.Groups["role"].Value,
                    name.Value,
                    null,
                    null,
                    op,
                    caseSensitive,
                    includeHidden
                );
            var remaining = rest.Remove(name.Start, name.Length);
            parts[i] =
                head.Value + remaining.TrimEnd() + " >> " + RoleNameSelector(body) + (i < parts.Count - 1 ? " " : "");
            changed = true;
        }

        return changed ? string.Join(">>", parts) : selector;
    }

    // A part with each quoted nested selector body rewritten by <see cref="WithRoleName"/>. Playwright reads an internal:has, and,
    // or, chain body as a JSON string, so its quotes and backslashes are decoded before the rewrite and encoded again after it.
    private static string WithRoleNameQuoted(string part)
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
            string rewritten;
            if (value.Quote == "\"")
            {
                string? body;
                try
                {
                    body = JsonSerializer.Deserialize<string>("\"" + value.Content + "\"");
                }
                catch (JsonException)
                {
                    // Not a JSON string: rewrite what is written, as the other nested bodies are.
                    body = null;
                }

                if (body is not null)
                {
                    var next = WithRoleName(body);
                    result.Append(JsonSerializer.Serialize(next, Json));
                    copied = value.Index + value.Length;
                    continue;
                }
            }

            rewritten = WithRoleName(value.Content);
            result.Append(value.Quote).Append(EscapeQuote(rewritten, value.Quote[0])).Append(value.Quote);
            copied = value.Index + value.Length;
        }

        result.Append(part, copied, part.Length - copied);
        return result.ToString();
    }

    /// <summary>
    /// <c>readerFor(selector)</c> for a selector engine that declares <c>readerOf</c>. Playwright calls <c>queryAll</c> once for each root
    /// of one query (for a part after another one, each match before it), so those calls share a reader, and with it one label index,
    /// as upstream reads once per query. No reader outlives its query. .NET-only.
    /// </summary>
    internal const string ReaderPerQuery = """
          // A query is synchronous: its readers are dropped at the next microtask, before the page or a later query runs. A native
          // await takes that microtask, past a queueMicrotask or a then the page replaced.
          let readers;
          const dropReaders = async () => {
            await null;
            readers = undefined;
          };
          // One reader for each selector body: what a reader memoizes may depend on the body's options.
          const readerFor = (selector) => {
            if (readers === undefined) {
              readers = Object.create(null);
              dropReaders();
            }
            return (readers[selector] ??= readerOf());
          };
        """;

    /// <summary>Playwright selector engine name of <see cref="RoleNameSelectorEngineSource"/>. .NET-only.</summary>
    public const string RoleNameSelectorEngine = "e2e-role-name";

    /// <summary>
    /// The selector that keeps the elements whose accessible name matches <paramref name="body"/>'s pattern, read by the reader's native
    /// getters. .NET-only: Playwright's role selector reads a name past a display:contents shadow host or a shadowed
    /// <c>ariaLabelledByElements</c> differently from upstream's Chromium engine.
    /// </summary>
    private static string RoleNameSelector(RoleNameSelectorBody body) =>
        RoleNameSelectorEngine + "=" + JsonSerializer.Serialize(body, Json);

    /// <summary>
    /// The selector that keeps the elements of <paramref name="role"/> whose accessible name matches <paramref name="name"/> with the
    /// role query's exactness, as a semantic role query reads it. .NET-only.
    /// </summary>
    public static string RoleNameSelector(string role, TextMatch name, bool exact, bool includeHidden)
    {
        var body = name.Pattern is { } regex
            ? new RoleNameSelectorBody(role, null, regex.ToString(), RegexFlags(regex), "=", true, includeHidden)
            : new RoleNameSelectorBody(
                role,
                Regex.Replace(name.Text!, "[\u200b\u00ad]", ""),
                null,
                null,
                exact ? "=" : "*=",
                exact,
                includeHidden,
                Glyphless: true
            );
        return RoleNameSelector(body);
    }

    // The JavaScript flags of a .NET Regex that Playwright can carry, as RegexForSelector writes them. Internal for the label engine.
    internal static string RegexFlags(Regex pattern)
    {
        var flags = new StringBuilder();
        if ((pattern.Options & RegexOptions.IgnoreCase) != 0)
        {
            flags.Append('i');
        }

        if ((pattern.Options & RegexOptions.Multiline) != 0)
        {
            flags.Append('m');
        }

        if ((pattern.Options & RegexOptions.Singleline) != 0)
        {
            flags.Append('s');
        }

        return flags.ToString();
    }

    /// <summary>
    /// The engine behind <c>e2e-role-name=&lt;json&gt;</c>: a match of the role selector before it passes when the reader's accessible name
    /// for the body's role matches the body's pattern, read through the reader's native getters and one label source, as upstream's
    /// Chromium role engine reads it (<c>chromium/in-page/node-ops.ts</c> <c>queryRole</c>). The role selector before it already held the
    /// element to its role and states; this engine applies its <c>name</c> filter in the same task, in the world the query runs in.
    /// .NET-only.
    /// </summary>
    public static readonly string RoleNameSelectorEngineSource = $$"""
        () => {
        {{PageScript.IsolatedClosedShadowHelpersSource}}
          const readerOf = () => {
        {{ReadSemantics.PlainAttributeKey}}
        {{ReadSemantics.Prelude}}
            return { matchedNameOf };
          };
        {{ReaderPerQuery}}
          const normalize = (text) => text.replace(/[\u200b\u00ad]/gu, "").trim().replace(/\s+/gu, " ");
          const queryAll = (root, selector) => {
            if (root.nodeType !== 1) return [];
            const reader = readerFor(selector);
            const body = JSON.parse(selector);
            const includeHidden = body.includeHidden === true;
            const name = normalize(reader.matchedNameOf(root, body.role, includeHidden, body.glyphless === true) ?? "");
            if (body.patternSource !== undefined) {
              const pattern = new RegExp(body.patternSource, body.patternFlags ?? "");
              return pattern.test(name) ? [root] : [];
            }
            const value = normalize(body.value ?? "");
            const hay = body.caseSensitive === false ? name.toUpperCase() : name;
            const needle = body.caseSensitive === false ? value.toUpperCase() : value;
            switch (body.op) {
              case "*=":
                return hay.includes(needle) ? [root] : [];
              case "^=":
                return hay.startsWith(needle) ? [root] : [];
              case "$=":
                return hay.endsWith(needle) ? [root] : [];
              case "~=":
                return hay.split(/\s+/gu).includes(needle) ? [root] : [];
              case "|=":
                return hay === needle || hay.startsWith(needle + "-") ? [root] : [];
              default:
                return hay === needle ? [root] : [];
            }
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
            while (i < rest.Length && (char.IsLetterOrDigit(rest[i]) || rest[i] == '-' || rest[i] == '_'))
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
                attributes.Add(new RoleAttribute(start, i - start, name, null, null, "=", false, false, false));
                continue;
            }

            string op;
            if (i < rest.Length && rest[i] is '~' or '^' or '$' or '*' or '|')
            {
                if (i + 1 >= rest.Length || rest[i + 1] != '=')
                {
                    return null;
                }

                op = rest[i..(i + 2)];
                i += 2;
            }
            else if (i < rest.Length && rest[i] == '=')
            {
                op = "=";
                i++;
            }
            else
            {
                return null;
            }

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
            var quoted = false;
            if (rest[i] is '"' or '\'')
            {
                quoted = true;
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
                var regexFlags = new StringBuilder();
                while (i < rest.Length && char.IsLetter(rest[i]))
                {
                    regexFlags.Append(rest[i++]);
                }

                value = source.ToString();
                flags = regexFlags.ToString();
                if (op != "=")
                {
                    return null;
                }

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
            attributes.Add(new RoleAttribute(start, i - start, name, value, flags, op, isRegex, quoted, true));
        }
    }

    private static bool IsUnquotedRoleValueChar(char c) =>
        c >= '\x80'
        || c is (>= '0' and <= '9') or (>= 'A' and <= 'Z') or (>= 'a' and <= 'z') or '_' or '-' or '+' or '.';

    private sealed record RoleAttribute(
        int Start,
        int Length,
        string Name,
        string? Value,
        string? Flags,
        string Op,
        bool IsRegex,
        bool IsQuoted,
        bool HasValue
    );

    [GeneratedRegex(
        @"^\s*(?<capture>\*?)(?<prefix>(?:internal:)?)role\s*=\s*(?<role>[^\[\s]+)",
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

    // A JavaScript condition, true in a main world that recorded a closed shadow root and has no bridge to the utility world.
    private static string UnbridgedClosedShadowRoots =>
        $$"""
            ((() => {
              const roots = globalThis[Symbol.for("{{DocumentScripts.ClosedShadowRootsKey}}")];
              // A record the engine's isolated reader keeps (hooked) or a bridge receiver keeps (receiver) lives in this world, where the
              // selector engines and the reads can search it; only the main world's own record without a bridge is out of reach.
              return roots !== undefined
                && (roots.count ?? 0) > 0
                && roots.receiver !== true
                && roots.hooked !== true
                && !(Symbol.for("{{DocumentScripts.ClosedShadowRootsBridgeKey}}") in globalThis);
            })())
            """;

    /// <summary>
    /// Whether the document it is evaluated in recorded a closed shadow root that the utility world cannot search: one recorded without
    /// <see cref="DocumentScripts.ClosedShadowRootsBridgeInitScript"/>, as in a document older than that script. .NET-only.
    /// </summary>
    public static readonly string HasClosedShadowRootsFrameFunction = $$"""() => {{UnbridgedClosedShadowRoots}}""";

    /// <summary>
    /// The engine behind <c>e2e-collect=&lt;json&gt;</c>, for the matches of a utility-world query where <c>e2e-read</c> runs in the main
    /// world (Firefox and WebKit; on Chromium it reads in the query itself). It reads each root in the task that matches it, as
    /// <c>e2e-read</c> does, but as a content script, so no getter or built-in the page defines answers. Playwright for .NET evaluates
    /// no function in that world, so the reads leave it as the text of a detached element: the body's <c>take</c> form returns that
    /// element, holding <c>{ bridged, reads }</c> for the token. A locator that unions it with the query (<c>Or</c>) reads the matches
    /// in one call, the matching part answering nothing; <c>keep</c> makes it answer its roots, for a caller that needs handles and
    /// takes the reads in a second call. <c>bridged</c> says this world hears of the document's closed shadow roots. .NET-only:
    /// upstream evaluates <c>takeReadsFunction</c> in its isolated world.
    /// </summary>
    public static readonly string CollectSelectorEngineSource = $$"""
        () => {
        {{PageScript.IsolatedClosedShadowHelpersSource}}
          const readerOf = () => {
        {{ReadSemantics.EscapedAttributeKey}}
        {{ReadSemantics.Prelude}}
        {{ReadSemantics.NodeMode}}
            return nodeOf;
          };
        {{ReaderPerQuery}}
          const collected = new Map();
          const queryAll = (root, selector) => {
            const body = JSON.parse(selector);
            if (body.take === true) {
              const carrier = document.createElement("e2e-reads");
              const bridged = roots !== undefined && (roots.bridged === true || roots.hooked === true);
              carrier.textContent = JSON.stringify({ bridged, reads: collected.get(body.token) ?? [] });
              collected.delete(body.token);
              return [carrier];
            }
            if (root.nodeType !== 1) return [];
            let reads = collected.get(body.token);
            if (reads === undefined) {
              // A locate abandoned between its two calls never takes its reads: keep the latest ones only.
              if (collected.size >= 32) collected.delete(collected.keys().next().value);
              collected.set(body.token, (reads = []));
            }
            reads.push(readerFor(selector)(root, body.testIdAttribute));
            return body.keep === true ? [root] : [];
          };
          return { queryAll, query: (root, selector) => queryAll(root, selector)[0] ?? null };
        }
        """;

    /// <summary>The <c>e2e-collect</c> selector of one locate, under its <paramref name="token"/>. .NET-only.</summary>
    public static string Collect(string token, string testIdAttribute, bool keep = false, bool take = false) =>
        CollectSelectorEngine
        + "="
        + JsonSerializer.Serialize(new CollectSelectorBody(token, testIdAttribute, keep, take), Json);

    // Where the engine records reads on an element: a Map from locate token to read under a registry symbol, like the observation's ref
    // stamp: no attribute, nothing a key listing shows, not removable by application code, and gone with the element. The take function
    // below repeats the literal, since a page function cannot import it (upstream's READS_KEY).
    private const string ReadsKey = "e2e.locate.reads";

    /// <summary>
    /// The engine behind <c>e2e-read=&lt;json&gt;</c>: each query root is a match of the locator before it, returned as is after the reader's
    /// node read of it is recorded under the body's token. The reader is embedded as source because a selector engine is one self-contained
    /// page function, and shared by the matches of one query only (<see cref="ReaderPerQuery"/>), so its memo caches never outlive it. It
    /// runs in the same world as the take function, so it finds what was recorded: the engine world on Chromium (as a content script), the
    /// main world elsewhere.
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
        {{ReaderPerQuery}}
          const key = Symbol.for({{JsonSerializer.Serialize(ReadsKey)}});
          const queryAll = (root, selector) => {
            if (root.nodeType !== 1) return [];
            const body = JSON.parse(selector);
            const read = readerFor(selector)(root, body.testIdAttribute);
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
    /// iframe. The reads are answered as <see cref="Transfer.EncodeJsonTransfer"/> sends them, with <c>base64</c> as its own, so a lone
    /// surrogate crosses the protocol. Upstream's <c>takeReadsFunction</c>.
    /// </summary>
    public const string TakeReadsFunction = $$"""
        (subject, arg) =>
          ({{Transfer.EncodeJsonTransfer}})((Array.isArray(subject) ? subject : (arg.elements ?? [])).map((element) => {
            const reads = element[Symbol.for("e2e.locate.reads")];
            const read = reads?.get(arg.token) ?? null;
            reads?.delete(arg.token);
            return read;
          }), arg.base64)
        """;

    // What the e2e-read selector body carries into the page: the locate's token and the reader's options (upstream's ReadSelectorBody).
    private sealed record ReadSelectorBody(string Token, string TestIdAttribute, string SecureFieldSelector);

    private sealed record CollectSelectorBody(string Token, string TestIdAttribute, bool Keep, bool Take);

    // What the e2e-role-name selector body carries into the page: the role whose accessible name to read, a string or regular-expression
    // pattern, the raw selector's operator and case sensitivity, and whether hidden content counts (upstream's queryRole options).
    private sealed record RoleNameSelectorBody(
        string Role,
        string? Value,
        string? PatternSource,
        string? PatternFlags,
        string Op,
        bool CaseSensitive,
        bool IncludeHidden,
        bool? Glyphless = null
    );
}
