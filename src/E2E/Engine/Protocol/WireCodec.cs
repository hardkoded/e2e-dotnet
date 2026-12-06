// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace E2E.Engine.Protocol;

/// <summary>
/// The JSON an engine member's arguments and results take on the wire. Upstream's types are JSON already (<c>LocatorAction</c>,
/// <c>PointerAction</c>, <c>LocatorExpression</c>, <c>TextPattern</c>), so it has no counterpart: this is the .NET-only mapping between the
/// port's types and upstream's wire shapes, which a server written in another language reads. The server decodes with it and the client encodes.
/// </summary>
internal static class WireCodec
{
    private const string AsciiWord = "a-zA-Z0-9_";
    private static readonly Lazy<CaseFolds> Folds = new(CaseFolds.Build);

    private static readonly TimeSpan RegexTimeout = TimeSpan.FromSeconds(5);

    /// <summary>Options for the records that cross as they are: camelCase, absent for null.</summary>
    internal static JsonSerializerOptions Json { get; } =
        new(JsonSerializerDefaults.Web)
        {
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            Converters =
            {
                new JsonStringEnumConverter(JsonNamingPolicy.CamelCase),
                new LaunchArgumentValueConverter(),
            },
        };

    internal static T Read<T>(JsonNode? node) =>
        node.Deserialize<T>(Json) ?? throw new JsonException($"expected a {typeof(T).Name}, got null");

    internal static JsonNode? Write<T>(T value) => JsonSerializer.SerializeToNode(value, Json);

    /// <summary>A captured state keeps its <c>data</c> member even when it is null: the state contract requires the field.</summary>
    internal static JsonObject EncodeState(EngineState state)
    {
        var wire = new JsonObject
        {
            ["format"] = state.Format,
            ["version"] = state.Version,
            ["data"] = state.Data?.DeepClone(),
        };
        if (state.ExpiresAt is not null)
        {
            wire["expiresAt"] = state.ExpiresAt;
        }

        return wire;
    }

    private static string Camel(string name) => char.ToLowerInvariant(name[0]) + name[1..];

    private static T ParseEnum<T>(JsonNode? node, string what)
        where T : struct, Enum =>
        Enum.TryParse<T>(Text(node), ignoreCase: true, out var value)
            ? value
            : throw new JsonException($"unknown {what} \"{Text(node)}\"");

    private static string? Text(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    private static string Required(JsonNode? node, string name) =>
        Text(node?[name]) ?? throw new JsonException($"\"{name}\" must be a string");

    private static bool Flag(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<bool>(out var flag) && flag;

    private static TimeSpan? Duration(JsonNode? ms) => ms is null ? null : TimeSpan.FromMilliseconds((double)ms);

    /// <summary>The wire form of a duration: milliseconds.</summary>
    private static JsonNode? Milliseconds(TimeSpan? duration) =>
        duration is { } value ? JsonValue.Create(value.TotalMilliseconds) : null;

    // --- text patterns ---------------------------------------------------------------------------------------------

    /// <summary>A text match as upstream's <c>TextPattern</c>: <c>exact</c> rides on a string, the flags on a regular expression.</summary>
    internal static JsonObject EncodeTextPattern(TextMatch match, bool exact)
    {
        if (match.Pattern is not { } pattern)
        {
            return new JsonObject
            {
                ["kind"] = "string",
                ["value"] = match.Text,
                ["exact"] = exact,
            };
        }

        var flags = "";
        if ((pattern.Options & RegexOptions.IgnoreCase) != 0)
        {
            flags += "i";
        }

        if ((pattern.Options & RegexOptions.Multiline) != 0)
        {
            flags += "m";
        }

        if ((pattern.Options & RegexOptions.Singleline) != 0)
        {
            flags += "s";
        }

        return new JsonObject
        {
            ["kind"] = "regexp",
            ["source"] = pattern.ToString(),
            ["flags"] = flags,
        };
    }

    internal static (TextMatch Match, bool Exact) DecodeTextPattern(JsonNode? node)
    {
        switch (Required(node, "kind"))
        {
            case "string":
                return (TextMatch.FromString(Required(node, "value")), node?["exact"] is null || Flag(node["exact"]));
            case "regexp":
                var options = RegexOptions.None;
                var source = Required(node, "source");
                foreach (var flag in Required(node, "flags"))
                {
                    // A .NET regular expression reads UTF-16 code units, so `u` and `v` (code point semantics) cannot be honored: refuse
                    // them rather than match something other than what the client asked for.
                    if (flag is 'u' or 'v')
                    {
                        throw new JsonException($"the regular expression flag \"{flag}\" has no .NET equivalent");
                    }

                    // JavaScript's sticky flag matches only at the start index: \G anchors a .NET match there.
                    if (flag == 'y')
                    {
                        source = $@"\G(?:{source})";
                    }

                    options |= flag switch
                    {
                        'i' => RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
                        'm' => RegexOptions.Multiline,
                        's' => RegexOptions.Singleline,
                        _ => RegexOptions.None,
                    };
                }

                return (
                    TextMatch.FromRegex(
                        new Regex(
                            ToAsciiShorthands(source, (options & RegexOptions.IgnoreCase) != 0),
                            options,
                            RegexTimeout
                        )
                    ),
                    true
                );
            default:
                throw new JsonException($"unknown text pattern \"{Required(node, "kind")}\"");
        }
    }

    /// <summary>
    /// JavaScript's <c>\d</c>, <c>\w</c> and <c>\b</c> are ASCII only; .NET's match Unicode digits and letters. <c>RegexOptions.ECMAScript</c>
    /// cannot be combined with <c>s</c>, so the shorthands are rewritten to ASCII classes, inside character classes too. With
    /// <paramref name="ignoreCaseFlag"/> it also keeps .NET's case folding to ECMAScript's <c>Canonicalize</c>: .NET folds U+212A with k, U+017F
    /// with s, U+212B with U+00E5 and U+2126 with U+03C9, which JavaScript's non-unicode <c>i</c> flag does not (see <see cref="CaseFolds"/>).
    /// </summary>
    private static string ToAsciiShorthands(string source, bool ignoreCaseFlag)
    {
        var result = new StringBuilder(source.Length);
        var ignoreCase = ignoreCaseFlag;
        var scopes = new Stack<bool>();
        for (var i = 0; i < source.Length; i++)
        {
            var c = source[i];
            if (c == '(')
            {
                scopes.Push(ignoreCase);
                var colon = ModifierEnd(source, i);
                if (colon > 0)
                {
                    // `(?i:` and `(?-i:` switch case folding on or off inside the group.
                    var flags = source[(i + 2)..colon];
                    var dash = flags.IndexOf('-');
                    var on = dash < 0 ? flags : flags[..dash];
                    var off = dash < 0 ? "" : flags[(dash + 1)..];
                    ignoreCase = on.Contains('i') || (ignoreCase && !off.Contains('i'));
                    result.Append(source, i, colon - i + 1);
                    i = colon;
                    continue;
                }
            }

            if (c == ')')
            {
                ignoreCase = scopes.Count > 0 ? scopes.Pop() : ignoreCase;
                result.Append(c);
            }
            else if (c == '[')
            {
                result.Append(RewriteClass(source, ref i, ignoreCase));
            }
            else if (ignoreCase && IsGroupNameStart(source, i))
            {
                // A group name is not pattern text: copy it through its `>`.
                var end = source.IndexOf('>', i);
                end = end < 0 ? source.Length - 1 : end;
                result.Append(source, i, end - i + 1);
                i = end;
            }
            else if (ignoreCase && Folds.Value.Group(c) is { } literalGroup)
            {
                // A letter .NET folds beyond JavaScript's `i` flag: match exactly the characters that share its Canonicalize value.
                result.Append("(?-i:[").Append(literalGroup).Append("])");
            }
            else if (c == '\\' && i + 1 < source.Length)
            {
                var next = source[++i];
                if (ignoreCase && next == 'k' && i + 1 < source.Length && source[i + 1] == '<')
                {
                    // A named backreference: copy its name through the `>`.
                    var end = source.IndexOf('>', i);
                    end = end < 0 ? source.Length - 1 : end;
                    result.Append("\\").Append(source, i, end - i + 1);
                    i = end;
                    continue;
                }

                if (ignoreCase && next == 'c' && i + 1 < source.Length && char.IsAsciiLetter(source[i + 1]))
                {
                    // A control escape: its letter is not pattern text.
                    result.Append("\\c").Append(source[++i]);
                    continue;
                }

                if (
                    ignoreCase
                    && EscapedCharacter(source, i) is { } escaped
                    && Folds.Value.Group(escaped.Value) is { } escapedGroup
                )
                {
                    // `\u212B` or `\xE5` spells a letter the same way a literal does.
                    result.Append("(?-i:[").Append(escapedGroup).Append("])");
                    i += escaped.Length - 1;
                    continue;
                }

                // With `i`, the word class must not fold: Kelvin sign would join [a-z] through k.
                var word = ignoreCase ? $"(?-i:[{AsciiWord}])" : $"[{AsciiWord}]";
                var notWord = ignoreCase ? $"(?-i:[^{AsciiWord}])" : $"[^{AsciiWord}]";
                result.Append(
                    next switch
                    {
                        'd' => "[0-9]",
                        'w' => word,
                        'D' => "[^0-9]",
                        'W' => notWord,
                        'b' => $"(?:(?<={word})(?!{word})|(?<!{word})(?={word}))",
                        'B' => $"(?:(?<={word})(?={word})|(?<!{word})(?!{word}))",
                        _ => $"\\{next}",
                    }
                );
            }
            else
            {
                result.Append(c);
            }
        }

        return result.ToString();
    }

    /// <summary>
    /// Rewrites one JavaScript character class starting at <paramref name="i"/> (the <c>[</c>) and leaves <paramref name="i"/> on its closing
    /// <c>]</c>. A negated shorthand (<c>\D</c>, <c>\W</c>) cannot sit in a .NET class as ASCII, so the class becomes an alternation.
    /// </summary>
    private static string RewriteClass(string source, ref int i, bool ignoreCase)
    {
        var negated = i + 1 < source.Length && source[i + 1] == '^';
        var j = i + (negated ? 2 : 1);
        var rest = new StringBuilder();
        var notDigit = false;
        var notWord = false;
        var closed = false;
        for (; j < source.Length; j++)
        {
            var c = source[j];
            if (c == ']')
            {
                closed = true;
                break;
            }

            if (c == '\\' && j + 1 < source.Length)
            {
                var next = source[++j];
                var literalHyphenFollows = j + 1 < source.Length && source[j + 1] == '-';
                switch (next)
                {
                    case 'd':
                        rest.Append("0-9");
                        break;
                    case 'w':
                        rest.Append(AsciiWord);
                        break;
                    case 'D':
                        notDigit = true;
                        break;
                    case 'W':
                        notWord = true;
                        break;
                    case 'B':
                        // `\B` has no meaning in a class: a literal B.
                        rest.Append('B');
                        break;
                    default:
                        rest.Append('\\').Append(next);
                        literalHyphenFollows = false;
                        break;
                }

                // After a class escape a hyphen is a literal in JavaScript; escaped, .NET reads it the same way.
                if (literalHyphenFollows && next is 'd' or 'w' or 'D' or 'W' or 'B')
                {
                    rest.Append("\\-");
                    j++;
                }

                continue;
            }

            // An unescaped `[` is a literal in JavaScript; .NET reads `-[` as class subtraction.
            rest.Append(c == '[' ? "\\[" : c);
        }

        if (!closed)
        {
            // Let the Regex constructor report the unterminated class.
            var unterminated = source[i..];
            i = source.Length - 1;
            return unterminated;
        }

        i = j;
        var set = rest.ToString();
        var rewritten = (negated, notDigit, notWord) switch
        {
            (false, false, false) when set.Length == 0 => "(?!)",
            (true, false, false) when set.Length == 0 => @"[\s\S]",
            (false, false, false) => $"[{set}]",
            (true, false, false) => $"[^{set}]",
            (false, _, _) => "(?:" + string.Join("|", Alternatives(set, notDigit, notWord)) + ")",
            (true, _, _) =>
                $"(?:{(notDigit ? "(?=[0-9])" : "")}{(notWord ? $"(?=[{AsciiWord}])" : "")}{(set.Length == 0 ? @"[\s\S]" : $"[^{set}]")})",
        };
        if (!ignoreCase)
        {
            return rewritten;
        }

        // .NET's case folding differs from ECMAScript's Canonicalize for a few characters. Compare what the class matches with .NET's
        // folding against what it matches case-sensitively, widened by Canonicalize, which is what JavaScript matches.
        var exact = new Regex(rewritten, RegexOptions.None, RegexTimeout);
        var folded = new Regex(rewritten, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, RegexTimeout);
        var excluded = new StringBuilder();
        var included = new StringBuilder();
        foreach (var character in Folds.Value.Affected)
        {
            var text = character.ToString();

            // JavaScript canonicalizes both sides before it compares; a negated class is the complement of that, so every peer must pass.
            var matchesInJavaScript = negated
                ? Folds.Value.Peers(character).All(peer => exact.IsMatch(peer.ToString()))
                : Folds.Value.Peers(character).Any(peer => exact.IsMatch(peer.ToString()));

            var matchesInDotNet = folded.IsMatch(text);
            if (matchesInDotNet && !matchesInJavaScript)
            {
                excluded.Append(EscapeForClass(character));
            }
            else if (matchesInJavaScript && !matchesInDotNet)
            {
                included.Append(EscapeForClass(character));
            }
        }

        var result = excluded.Length > 0 ? $"(?-i:(?![{excluded}])){rewritten}" : rewritten;
        return included.Length > 0 ? $"(?:{result}|(?-i:[{included}]))" : $"(?:{result})";
    }

    private static string EscapeForClass(char c) => $"\\u{(int)c:X4}";

    /// <summary>A <c>\uXXXX</c> or <c>\xXX</c> escape whose letter (<c>u</c> or <c>x</c>) is at <paramref name="letter"/>.</summary>
    private static (char Value, int Length)? EscapedCharacter(string source, int letter)
    {
        var digits = source[letter] switch
        {
            'u' => 4,
            'x' => 2,
            _ => 0,
        };
        if (digits == 0 || letter + digits >= source.Length)
        {
            return null;
        }

        return int.TryParse(
            source.AsSpan(letter + 1, digits),
            System.Globalization.NumberStyles.AllowHexSpecifier,
            System.Globalization.CultureInfo.InvariantCulture,
            out var code
        )
            ? ((char)code, digits + 1)
            : null;
    }

    /// <summary>The index of the <c>:</c> that ends a <c>(?flags:</c> modifier group starting at <paramref name="i"/>, or -1 when it is not one.</summary>
    private static int ModifierEnd(string source, int i)
    {
        if (i + 1 >= source.Length || source[i + 1] != '?')
        {
            return -1;
        }

        for (var j = i + 2; j < source.Length; j++)
        {
            if (source[j] == ':')
            {
                return j;
            }

            if (source[j] is not ('i' or 'm' or 's' or 'x' or '-'))
            {
                return -1;
            }
        }

        return -1;
    }

    private static bool IsGroupNameStart(string source, int i) =>
        source[i] == '('
        && i + 2 < source.Length
        && source[i + 1] == '?'
        && source[i + 2] == '<'
        && i + 3 < source.Length
        && source[i + 3] is not '=' and not '!';

    private static IEnumerable<string> Alternatives(string set, bool notDigit, bool notWord)
    {
        if (notDigit)
        {
            yield return "[^0-9]";
        }

        if (notWord)
        {
            yield return $"[^{AsciiWord}]";
        }

        if (set.Length > 0)
        {
            yield return $"[{set}]";
        }
    }

    /// <summary>
    /// ECMAScript <c>Canonicalize</c> for a non-unicode <c>i</c> regular expression: the character's upper case, unless that maps a non-ASCII
    /// character to ASCII. .NET's <c>IgnoreCase | CultureInvariant</c> folds more: U+212A with k, U+017F with s, U+212B with U+00E5, U+2126 with
    /// U+03C9 and so on. This finds every character whose fold differs, so the decoder can pin them. Characters whose upper case is several
    /// characters in JavaScript (U+1FB3) have a single-character mapping in .NET and are not told apart.
    /// </summary>
    private sealed class CaseFolds
    {
        private readonly Dictionary<char, List<char>> _groups;

        private CaseFolds(HashSet<char> affected, Dictionary<char, List<char>> groups)
        {
            Affected = affected;
            _groups = groups;
        }

        /// <summary>The characters whose .NET fold can differ from JavaScript's.</summary>
        internal IReadOnlyCollection<char> Affected { get; }

        internal static CaseFolds Build()
        {
            var affected = new HashSet<char>();
            for (var code = 0; code <= char.MaxValue; code++)
            {
                var c = (char)code;
                var lower = char.ToLowerInvariant(c);
                if (lower != c && Canonicalize(lower) != Canonicalize(c))
                {
                    affected.Add(c);
                    affected.Add(lower);
                    affected.Add(char.ToUpperInvariant(lower));
                }
            }

            var keys = new HashSet<char>();
            foreach (var c in affected)
            {
                keys.Add(Canonicalize(c));
            }

            var groups = new Dictionary<char, List<char>>();
            for (var code = 0; code <= char.MaxValue; code++)
            {
                var c = (char)code;
                var key = Canonicalize(c);
                if (!keys.Contains(key))
                {
                    continue;
                }

                affected.Add(c);

                if (!groups.TryGetValue(key, out var group))
                {
                    groups[key] = group = [];
                }

                group.Add(c);
            }

            return new CaseFolds(affected, groups);
        }

        internal static char Canonicalize(char c)
        {
            var upper = char.ToUpperInvariant(c);
            return c >= 128 && upper < 128 ? c : upper;
        }

        /// <summary>The characters JavaScript matches as <paramref name="c"/>, as class text, or <see langword="null"/> when .NET folds <paramref name="c"/> like JavaScript.</summary>
        internal string? Group(char c) => Affected.Contains(c) ? string.Concat(Peers(c).Select(EscapeForClass)) : null;

        internal IEnumerable<char> Peers(char c) => _groups[Canonicalize(c)];
    }

    // --- locator expressions ---------------------------------------------------------------------------------------

    /// <summary>The port's flat expression as upstream's nested one: <c>query</c> (with <c>scope</c>), <c>filter</c>, <c>index</c>, <c>selector</c>, <c>frame</c>, <c>union</c>.</summary>
    internal static JsonObject EncodeExpression(LocatorExpression expression)
    {
        switch (expression.Kind)
        {
            case "filter":
                var filter = new JsonObject { ["kind"] = "filter", ["source"] = EncodeExpression(expression.Source!) };
                if (expression.HasText is { } hasText)
                {
                    filter["hasText"] = EncodeTextPattern(hasText, expression.HasTextExact);
                }

                if (expression.HasNotText is { } hasNotText)
                {
                    filter["hasNotText"] = EncodeTextPattern(hasNotText, expression.HasNotTextExact);
                }

                if (expression.Has is { } has)
                {
                    filter["has"] = EncodeExpression(has);
                }

                if (expression.HasNot is { } hasNot)
                {
                    filter["hasNot"] = EncodeExpression(hasNot);
                }

                return filter;
            case "index":
                return new JsonObject
                {
                    ["kind"] = "index",
                    ["source"] = EncodeExpression(expression.Source!),
                    ["index"] = expression.Index == LocatorExpression.LastIndex ? "last" : expression.Index,
                };
            case "selector":
            {
                var selector = new JsonObject { ["kind"] = "selector", ["selector"] = expression.Selector };
                if (expression.Parent is not null)
                {
                    selector["scope"] = EncodeExpression(expression.Parent);
                }

                return selector;
            }
            case "frame":
                return new JsonObject
                {
                    ["kind"] = "frame",
                    ["selector"] = expression.Selector,
                    ["source"] = EncodeExpression(expression.Source!),
                };
            case "union":
                return new JsonObject
                {
                    ["kind"] = "union",
                    ["left"] = EncodeExpression(expression.Left!),
                    ["right"] = EncodeExpression(expression.Right!),
                };
        }

        var query = new JsonObject();
        if (expression.Kind == "role")
        {
            query["kind"] = "role";
            query["value"] = EncodeTextPattern(TextMatch.FromString(expression.Role!), exact: true);
            if (expression.Value is { } name)
            {
                query["name"] = EncodeTextPattern(name, expression.Exact);
            }

            var states = new JsonObject();
            foreach (
                var (key, state) in new (string, bool?)[]
                {
                    ("checked", expression.Checked),
                    ("disabled", expression.Disabled),
                    ("selected", expression.Selected),
                    ("expanded", expression.Expanded),
                    ("pressed", expression.Pressed),
                }
            )
            {
                if (state is { } value)
                {
                    states[key] = value;
                }
            }

            if (states.Count > 0)
            {
                query["states"] = states;
            }

            if (expression.Level is { } level)
            {
                query["level"] = level;
            }
        }
        else
        {
            query["kind"] = expression.Kind == "testid" ? "testId" : expression.Kind;
            query["value"] = EncodeTextPattern(expression.Value!, expression.Kind == "testid" || expression.Exact);
        }

        if (expression.Visible)
        {
            query["visible"] = true;
        }

        var wire = new JsonObject { ["kind"] = "query", ["query"] = query };
        if (expression.Parent is { } parent)
        {
            wire["scope"] = EncodeExpression(parent);
        }

        return wire;
    }

    internal static LocatorExpression DecodeExpression(JsonNode? node)
    {
        switch (Required(node, "kind"))
        {
            case "filter":
                var filter = new LocatorExpression { Kind = "filter", Source = DecodeExpression(node!["source"]) };
                if (node["hasText"] is { } hasText)
                {
                    var (match, exact) = DecodeTextPattern(hasText);
                    filter = filter with { HasText = match, HasTextExact = exact };
                }

                if (node["hasNotText"] is { } hasNotText)
                {
                    var (match, exact) = DecodeTextPattern(hasNotText);
                    filter = filter with { HasNotText = match, HasNotTextExact = exact };
                }

                return filter with
                {
                    Has = node["has"] is { } has ? DecodeExpression(has) : null,
                    HasNot = node["hasNot"] is { } hasNot ? DecodeExpression(hasNot) : null,
                };
            case "index":
                return new LocatorExpression
                {
                    Kind = "index",
                    Source = DecodeExpression(node!["source"]),
                    Index = Text(node["index"]) switch
                    {
                        "first" => 0,
                        "last" => LocatorExpression.LastIndex,
                        _ => (int)node["index"]!,
                    },
                };
            case "selector":
                return new LocatorExpression
                {
                    Kind = "selector",
                    Selector = Required(node, "selector"),
                    Parent = node!["scope"] is null ? null : DecodeExpression(node["scope"]),
                };
            case "frame":
                return new LocatorExpression
                {
                    Kind = "frame",
                    Selector = Required(node, "selector"),
                    Source = DecodeExpression(node!["source"]),
                };
            case "union":
                return new LocatorExpression
                {
                    Kind = "union",
                    Left = DecodeExpression(node!["left"]),
                    Right = DecodeExpression(node["right"]),
                };
            case "query":
                break;
            default:
                throw new JsonException($"unknown locator expression \"{Required(node, "kind")}\"");
        }

        var query = node!["query"] ?? throw new JsonException("a query expression needs a query");
        var parent = node["scope"] is { } scope ? DecodeExpression(scope) : null;
        var visible = Flag(query["visible"]);
        var kind = Required(query, "kind");
        if (kind == "role")
        {
            var states = query["states"];
            TextMatch? name = null;
            var exact = true;
            if (query["name"] is { } wireName)
            {
                (name, exact) = DecodeTextPattern(wireName);
            }

            return new LocatorExpression
            {
                Kind = "role",
                Parent = parent,
                Role = DecodeTextPattern(query["value"]).Match.Text,
                Value = name,
                Exact = exact,
                Visible = visible,
                Checked = states?["checked"] is { } c ? (bool)c : null,
                Disabled = states?["disabled"] is { } d ? (bool)d : null,
                Selected = states?["selected"] is { } s ? (bool)s : null,
                Expanded = states?["expanded"] is { } e ? (bool)e : null,
                Pressed = states?["pressed"] is { } p ? (bool)p : null,
                Level = query["level"] is { } level ? (int)level : null,
            };
        }

        var (value, valueExact) = DecodeTextPattern(query["value"]);
        return new LocatorExpression
        {
            Kind = kind == "testId" ? "testid" : kind,
            Parent = parent,
            Value = value,
            Exact = valueExact,
            Visible = visible,
        };
    }

    // --- actions ---------------------------------------------------------------------------------------------------

    private static JsonNode? EncodeModifiers(IReadOnlyList<KeyModifier>? modifiers) =>
        modifiers is null
            ? null
            : new JsonArray([.. modifiers.Select(modifier => JsonValue.Create(modifier.ToString()))]);

    private static IReadOnlyList<KeyModifier>? DecodeModifiers(JsonNode? node) =>
        node is JsonArray array ? [.. array.Select(item => ParseEnum<KeyModifier>(item, "key modifier"))] : null;

    /// <summary>
    /// A locator action as upstream's <c>LocatorAction</c>. File payload bytes cross as base64, through <see cref="Protocol.EncodeLocatorAction"/>.
    /// </summary>
    internal static JsonObject EncodeLocatorAction(LocatorAction action)
    {
        var wire = new JsonObject { ["kind"] = EngineActionKinds.Of(action) };
        switch (action)
        {
            case LocatorAction.SetInputFilePayloads:
                wire["files"] = Write(((WireSetInputFilePayloads)Protocol.EncodeLocatorAction(action)).Files);
                break;
            case LocatorAction.Tap(var modifiers):
                wire["modifiers"] = EncodeModifiers(modifiers);
                break;
            case LocatorAction.DoubleTap(var modifiers):
                wire["modifiers"] = EncodeModifiers(modifiers);
                break;
            case LocatorAction.MultiTap(var count, var modifiers):
                wire["count"] = count;
                wire["modifiers"] = EncodeModifiers(modifiers);
                break;
            case LocatorAction.SecondaryTap(var modifiers):
                wire["modifiers"] = EncodeModifiers(modifiers);
                break;
            case LocatorAction.LongPress(var duration):
                wire["durationMs"] = Milliseconds(duration);
                break;
            case LocatorAction.Fill(var value, var sensitive):
                wire["value"] = value;
                wire["sensitive"] = sensitive;
                break;
            case LocatorAction.Press(var key):
                wire["key"] = key;
                break;
            case LocatorAction.Select(var text, var option):
                wire["value"] =
                    text is not null ? text
                    : option is null ? null
                    : option.Label is not null ? new JsonObject { ["label"] = option.Label }
                    : option.Value is not null ? new JsonObject { ["value"] = option.Value }
                    : new JsonObject { ["index"] = option.Index };
                break;
            case LocatorAction.SetInputFiles(var paths):
                wire["paths"] = new JsonArray([.. paths.Select(path => JsonValue.Create(path))]);
                break;
            case LocatorAction.DragTo(var target):
                wire["target"] = Write(target);
                break;
            case LocatorAction.Swipe(var direction, var momentum):
                wire["direction"] = Camel(direction.ToString());
                wire["momentum"] = momentum is { } fling ? Camel(fling.ToString()) : null;
                break;
            case LocatorAction.ScrollTo(var edge):
                wire["edge"] = Camel(edge.ToString());
                break;
        }

        return wire;
    }

    internal static LocatorAction DecodeLocatorAction(JsonNode? node)
    {
        var kind = Required(node, "kind");
        switch (kind)
        {
            case "setInputFilePayloads":
                return Protocol.DecodeLocatorAction(Read<WireSetInputFilePayloads>(node));
            case "tap":
                return new LocatorAction.Tap(DecodeModifiers(node!["modifiers"]));
            case "doubleTap":
                return new LocatorAction.DoubleTap(DecodeModifiers(node!["modifiers"]));
            case "multiTap":
                return new LocatorAction.MultiTap(
                    node?["count"] is JsonValue count && count.TryGetValue<long>(out var times)
                        ? times
                        : throw new JsonException("\"count\" must be an integer"),
                    DecodeModifiers(node!["modifiers"])
                );
            case "secondaryTap":
                return new LocatorAction.SecondaryTap(DecodeModifiers(node!["modifiers"]));
            case "longPress":
                return new LocatorAction.LongPress(Duration(node!["durationMs"]));
            case "fill":
                return new LocatorAction.Fill(Required(node, "value"), Flag(node!["sensitive"]));
            case "press":
                return new LocatorAction.Press(Required(node, "key"));
            case "selectOption":
                return node!["value"] switch
                {
                    JsonValue text when text.TryGetValue<string>(out var label) => new LocatorAction.Select(label),
                    { } option => new LocatorAction.Select(Read<SelectOption>(option)),
                    _ => throw new JsonException("selectOption needs a value"),
                };
            case "setInputFiles":
                return new LocatorAction.SetInputFiles(Read<string[]>(node!["paths"]));
            case "check":
                return new LocatorAction.Check();
            case "uncheck":
                return new LocatorAction.Uncheck();
            case "clear":
                return new LocatorAction.Clear();
            case "focus":
                return new LocatorAction.Focus();
            case "blur":
                return new LocatorAction.Blur();
            case "hover":
                return new LocatorAction.Hover();
            case "scrollIntoView":
                return new LocatorAction.ScrollIntoView();
            case "dragTo":
                return new LocatorAction.DragTo(Read<NodeRef>(node!["target"]));
            case "swipe":
                return new LocatorAction.Swipe(
                    ParseEnum<ScrollDirection>(node!["direction"], "scroll direction"),
                    node["momentum"] is { } momentum ? ParseEnum<Momentum>(momentum, "momentum") : null
                );
            case "scrollTo":
                return new LocatorAction.ScrollTo(ParseEnum<ScrollEdge>(node!["edge"], "scroll edge"));
            default:
                throw new JsonException($"unknown locator action \"{kind}\"");
        }
    }

    /// <summary>A pointer action as upstream's <c>PointerAction</c>.</summary>
    internal static JsonObject EncodePointerAction(PointerAction action)
    {
        var wire = new JsonObject { ["kind"] = EngineActionKinds.Of(action) };
        switch (action)
        {
            case PointerAction.LongPress(var duration):
                wire["durationMs"] = Milliseconds(duration);
                break;
            case PointerAction.DragTo(var target):
                wire["target"] = Write(target);
                break;
            case PointerAction.Swipe(var direction, var momentum):
                wire["direction"] = Camel(direction.ToString());
                wire["momentum"] = momentum is { } fling ? Camel(fling.ToString()) : null;
                break;
            case PointerAction.SwipeTo(var target, var duration):
                wire["target"] = Write(target);
                wire["durationMs"] = Milliseconds(duration);
                break;
        }

        return wire;
    }

    internal static PointerAction DecodePointerAction(JsonNode? node)
    {
        var kind = Required(node, "kind");
        return kind switch
        {
            "tap" => new PointerAction.Tap(),
            "doubleTap" => new PointerAction.DoubleTap(),
            "secondaryTap" => new PointerAction.SecondaryTap(),
            "hover" => new PointerAction.Hover(),
            "longPress" => new PointerAction.LongPress(Duration(node!["durationMs"])),
            "dragTo" => new PointerAction.DragTo(Read<Point>(node!["target"])),
            "swipe" => new PointerAction.Swipe(
                ParseEnum<ScrollDirection>(node!["direction"], "scroll direction"),
                node["momentum"] is { } momentum ? ParseEnum<Momentum>(momentum, "momentum") : null
            ),
            "swipeTo" => new PointerAction.SwipeTo(Read<Point>(node!["target"]), Duration(node["durationMs"])),
            _ => throw new JsonException($"unknown pointer action \"{kind}\""),
        };
    }

    // --- video -----------------------------------------------------------------------------------------------------

    internal static JsonNode EncodeVideoSegments(IReadOnlyList<VideoSegment> segments) =>
        new JsonArray([
            .. segments.Select(segment =>
                segment switch
                {
                    VideoFile file => (JsonNode)new JsonObject { ["path"] = file.Path, ["startedAt"] = file.StartedAt },
                    VideoLink link => new JsonObject
                    {
                        ["url"] = link.Url,
                        ["mediaType"] = link.MediaType,
                        ["startedAt"] = link.StartedAt,
                    },
                    _ => throw new JsonException($"unknown video segment {segment.GetType().Name}"),
                }
            ),
        ]);

    internal static IReadOnlyList<VideoSegment> DecodeVideoSegments(JsonNode? node) =>
        [
            .. (node as JsonArray ?? throw new JsonException("video segments must be an array")).Select(segment =>
                segment?["url"] is not null
                    ? (VideoSegment)
                        new VideoLink
                        {
                            Url = Required(segment, "url"),
                            MediaType = Required(segment, "mediaType"),
                            StartedAt = Required(segment, "startedAt"),
                        }
                    : new VideoFile { Path = Required(segment, "path"), StartedAt = Required(segment, "startedAt") }
            ),
        ];
}

/// <summary>
/// A <see cref="LaunchArgumentValue"/> as upstream's <c>LaunchArgumentValue</c> is on the wire: a plain JSON string, number, boolean, or array of strings.
/// .NET-only: C# has no union type, so the holder needs a converter where upstream's JSON needs none.
/// </summary>
internal sealed class LaunchArgumentValueConverter : JsonConverter<LaunchArgumentValue>
{
    public override LaunchArgumentValue Read(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options
    )
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.String:
                return reader.GetString()!;
            case JsonTokenType.Number:
                return reader.GetDouble();
            case JsonTokenType.True:
                return true;
            case JsonTokenType.False:
                return false;
            case JsonTokenType.StartArray:
                var items = new List<string>();
                while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
                {
                    if (reader.TokenType != JsonTokenType.String)
                    {
                        throw new JsonException("a launch argument list holds only strings");
                    }

                    items.Add(reader.GetString()!);
                }

                return items;
            default:
                throw new JsonException("a launch argument value is a string, number, boolean, or list of strings");
        }
    }

    public override void Write(Utf8JsonWriter writer, LaunchArgumentValue value, JsonSerializerOptions options)
    {
        switch (value.Kind)
        {
            case LaunchArgumentValueKind.String:
                writer.WriteStringValue(value.Text);
                break;
            case LaunchArgumentValueKind.Number:
                writer.WriteNumberValue(value.Number!.Value);
                break;
            case LaunchArgumentValueKind.Boolean:
                writer.WriteBooleanValue(value.Flag!.Value);
                break;
            default:
                writer.WriteStartArray();
                foreach (var item in value.Items!)
                {
                    writer.WriteStringValue(item);
                }

                writer.WriteEndArray();
                break;
        }
    }
}
