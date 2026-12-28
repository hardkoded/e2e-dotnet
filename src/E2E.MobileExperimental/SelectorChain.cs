// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using E2E.MobileExperimental.Core;

namespace E2E.MobileExperimental;

/// <summary>Upstream's <c>SelectorChain</c>: the positions a selector matches among the candidates.</summary>
internal delegate IReadOnlyList<int> SelectorChain(
    IReadOnlyList<RawNode> nodes,
    Platform platform,
    Func<int, bool> isCandidate
);

/// <summary>Upstream's <c>selector-chain.ts</c>.</summary>
internal static partial class SelectorChains
{
    private static readonly TimeSpan s_patternTimeout = TimeSpan.FromSeconds(1);

    /// <summary>Upstream's <c>TEXT_KEYS</c>.</summary>
    private static readonly Dictionary<string, string> s_textKeys = new(StringComparer.Ordinal)
    {
        ["id"] = "id",
        ["identifier"] = "id",
        ["role"] = "role",
        ["text"] = "text",
        ["label"] = "label",
        ["value"] = "value",
        ["placeholder"] = "placeholder",
        ["appname"] = "appname",
        ["windowtitle"] = "windowtitle",
    };

    /// <summary>Upstream's <c>FLAG_KEYS</c>.</summary>
    private static readonly HashSet<string> s_flagKeys =
    [
        "visible",
        "hidden",
        "editable",
        "selected",
        "checked",
        "focused",
        "enabled",
        "hittable",
    ];

    private static readonly HashSet<string> s_textEntryKinds = ["text-field", "text-view", "search", "combobox"];

    private static readonly HashSet<string> s_tabSubroles = ["_UITabButton", "UITabBarButton"];

    private static readonly string[] s_packages =
    [
        "android.widget.",
        "android.view.",
        "android.webkit.",
        "androidx.",
        "com.google.android.",
        "com.android.",
    ];

    private static readonly Dictionary<string, string> s_plainSpellings = Kinds(
        ("element", [""]),
        ("text-view", ["textview", "textarea"]),
        ("navigation-bar", ["navigationbar"]),
        ("tab-bar", ["tabbar"]),
        ("button", ["imagebutton"]),
        ("text", ["statictext", "checkedtextview"]),
        ("text-field", ["textbox", "textfield", "edittext"]),
        ("image", ["imageview"]),
        ("group", ["framelayout", "linearlayout", "relativelayout", "constraintlayout", "viewgroup", "view"]),
        ("list", ["listview", "recyclerview"]),
        ("collection", ["collectionview"]),
        ("search", ["searchfield"]),
        ("activity-indicator", ["activityindicator"]),
        ("progress-indicator", ["progressindicator"]),
        ("segmented-control", ["segmentedcontrol"]),
        ("menu-item", ["menuitem"]),
        ("scroll-area", ["scrollarea", "scrollview", "nestedscrollview"])
    );

    private static readonly Dictionary<string, string> s_describedKinds = Kinds(
        ("link", ["link"]),
        ("alert", ["alert"]),
        ("checkbox", ["checkbox"]),
        ("combobox", ["combo box"]),
        ("menu", ["menu"]),
        ("menu-bar", ["menu bar"]),
        ("menu-item", ["menu item"]),
        ("progress-indicator", ["progress bar"]),
        ("radio", ["radio button"]),
        ("radiogroup", ["radio group"]),
        ("scrollbar", ["scroll bar"]),
        ("spinbutton", ["spin button"]),
        ("switch", ["switch"]),
        ("tab", ["tab"]),
        ("tab-bar", ["tab list"]),
        ("timer", ["timer"]),
        ("toolbar", ["tool bar"]),
        ("heading", ["heading", "header"])
    );

    private static readonly Dictionary<string, string> s_classKinds = Kinds(
        ("button", ["button", "imagebutton", "materialbutton", "appcompatbutton", "voicedictationbutton"]),
        ("text", ["statictext", "text", "label", "checkedtextview", "rctparagraphcomponentview"]),
        (
            "text-field",
            [
                "textbox",
                "textfield",
                "securetextfield",
                "edittext",
                "reactedittext",
                "textinputedittext",
                "appcompatedittext",
                "autocompletetextview",
                "multiautocompletetextview",
            ]
        ),
        ("text-view", ["textview", "textarea"]),
        ("search", ["searchfield", "searchview", "searchbox", "search"]),
        ("switch", ["switch", "switchcompat", "switchmaterial", "togglebutton"]),
        ("checkbox", ["checkbox", "materialcheckbox"]),
        ("radio", ["radio", "radiobutton"]),
        ("slider", ["slider", "seekbar", "appcompatseekbar"]),
        ("combobox", ["combobox", "spinner"]),
        ("spinbutton", ["spinbutton", "stepper", "numberpicker"]),
        ("tab", ["tab", "bottomnavigationitemview", "tablayout$tabview"]),
        ("tab-bar", ["tabbar", "tablist", "tablayout", "tabwidget", "tabhost", "bottomnavigationview"]),
        ("segmented-control", ["segmentedcontrol"]),
        ("image", ["image", "img", "imageview"]),
        ("group", ["group", "view", "viewgroup", "framelayout", "linearlayout", "relativelayout", "constraintlayout"]),
        ("list", ["list", "listview", "abslistview", "recyclerview", "gridview"]),
        ("list-item", ["listitem"]),
        ("collection", ["collectionview"]),
        ("scroll-area", ["scrollview", "horizontalscrollview", "nestedscrollview", "scrollarea"]),
        ("tree-item", ["treeitem"]),
        ("navigation-bar", ["navigationbar"]),
        ("menu", ["menu", "menulistpopup"]),
        ("menu-bar", ["menubar"]),
        ("menu-item", ["menuitem", "menubaritem"]),
        ("alert", ["alert", "alertdialog"]),
        ("dialog", ["dialog", "bottomsheetdialog"]),
        ("activity-indicator", ["activityindicator"]),
        ("progress-indicator", ["progressindicator", "progressbar"]),
        ("status", ["statusbar", "status"]),
        ("keyboard", ["keyboard", "softinputwindow"]),
        ("key", ["key", "keyboard$key"]),
        ("title-bar", ["titlebar"]),
        ("date-editor", ["dateeditor"])
    );

    /// <summary>Reads a selector; a <see cref="FormatException"/> says why it is not one.</summary>
    public static SelectorChain ParseChain(string raw)
    {
        ArgumentNullException.ThrowIfNull(raw);
        var alternatives = SplitAlternatives(raw).Select(ParseAlternative).ToList();
        return (nodes, platform, isCandidate) =>
        {
            foreach (var terms in alternatives)
            {
                var found = Enumerable
                    .Range(0, nodes.Count)
                    .Where(position =>
                        isCandidate(position) && terms.TrueForAll(term => Holds(nodes, position, term, platform))
                    )
                    .ToList();
                if (found.Count > 0)
                {
                    return found;
                }
            }

            return [];
        };
    }

    private static (List<(char Char, bool Literal)> Chars, char? Open) Scan(string text)
    {
        var chars = new List<(char, bool)>(text.Length);
        char? inside = null;
        var escaped = false;
        for (var at = 0; at < text.Length; at++)
        {
            var c = text[at];
            var wasInside = inside is not null;
            if (!escaped)
            {
                if (inside == c)
                {
                    inside = null;
                }
                else if (!wasInside && OpensQuote(c, text[..at]))
                {
                    inside = c;
                }
            }

            escaped = c == '\\' && !escaped;
            chars.Add((c, wasInside || inside is not null));
        }

        return (chars, inside);
    }

    private static bool OpensQuote(char c, string before) =>
        c is '"' or '\'' || (c == '/' && FollowsMatchOperator().IsMatch(before));

    private static List<string> SplitAlternatives(string raw)
    {
        var (chars, _) = Scan(raw);
        var parts = new List<StringBuilder> { new() };
        for (var at = 0; at < chars.Count; at++)
        {
            var (c, literal) = chars[at];
            if (!literal && c == '|' && at + 1 < chars.Count && chars[at + 1].Char == '|')
            {
                at++;
                parts.Add(new StringBuilder());
            }
            else
            {
                parts[^1].Append(c);
            }
        }

        var texts = parts.ConvertAll(part => part.ToString());
        if (texts.Count == 1 && string.IsNullOrWhiteSpace(texts[0]))
        {
            throw new FormatException("it is empty");
        }

        if (texts.Exists(string.IsNullOrWhiteSpace))
        {
            throw new FormatException("a || has nothing on one side");
        }

        return texts;
    }

    private static List<Term> ParseAlternative(string text)
    {
        var (chars, open) = Scan(text);
        if (open is not null)
        {
            throw new FormatException($"a {open} is never closed");
        }

        var words = new List<StringBuilder> { new() };
        foreach (var (c, literal) in chars)
        {
            if (!literal && char.IsWhiteSpace(c))
            {
                words.Add(new StringBuilder());
            }
            else
            {
                words[^1].Append(c);
            }
        }

        var terms = new List<Term>();
        var joined = true;
        foreach (var word in words.Select(word => word.ToString()).Where(word => word.Length > 0))
        {
            if (word == "&&")
            {
                if (joined)
                {
                    throw new FormatException("a && has no term before it");
                }

                joined = true;
                continue;
            }

            joined = false;
            terms.Add(ParseTerm(word));
        }

        return joined ? throw new FormatException("a && has no term after it") : terms;
    }

    private static Term ParseTerm(string word)
    {
        var split = word.IndexOf('=', StringComparison.Ordinal);
        if (split == -1)
        {
            var key = Lower(word);
            return s_flagKeys.Contains(key)
                ? new Term(key, Is: true)
                : throw new FormatException($"{LocatorExpect.Quote(word)} is not a term, which is key=value");
        }

        var spelled = Lower(word[..split]);
        var value = word[(split + 1)..];
        var matches = spelled.EndsWith('~');
        var name = matches ? spelled[..^1] : spelled;
        var text = s_textKeys.GetValueOrDefault(name);
        if (text is null && !s_flagKeys.Contains(name))
        {
            throw new FormatException($"{LocatorExpect.Quote(name)} is not a selector key");
        }

        if (value.Length == 0)
        {
            throw new FormatException($"{name} has no value");
        }

        if (text is not null)
        {
            return matches
                ? new Term(text, Pattern: ParsePattern(value))
                : new Term(text, ComparedText: Normalize(Unquote(value)));
        }

        if (matches)
        {
            throw new FormatException($"{name} is true or false, so it takes no pattern");
        }

        var flag = Lower(Unquote(value));
        return flag is "true" or "false"
            ? new Term(name, Is: flag == "true")
            : throw new FormatException($"{name} is true or false, not {value}");
    }

    private static Regex ParsePattern(string value)
    {
        var slashed = Slashed().Match(value);
        var pattern = (slashed.Success ? slashed.Groups[1].Value : Quoted(value))
            ?? throw new FormatException($"{value} is not a pattern: write /pattern/ or a quoted one");
        var flags = slashed.Success ? slashed.Groups[2].Value : "";
        var options = RegexOptions.CultureInvariant;
        foreach (var flag in flags)
        {
            options |= flag switch
            {
                'i' => RegexOptions.IgnoreCase,
                'm' => RegexOptions.Multiline,
                's' => RegexOptions.Singleline,
                'u' => RegexOptions.None,
                _ => throw new FormatException(
                    $"{LocatorExpect.Quote(flag.ToString())} is not a pattern flag; use i, m, s, or u"
                ),
            };
        }

        try
        {
            return new Regex(
                FromJavaScript(
                    pattern,
                    flags.Contains('m', StringComparison.Ordinal),
                    flags.Contains('s', StringComparison.Ordinal)
                ),
                options,
                s_patternTimeout
            );
        }
        catch (ArgumentException cause)
        {
            throw new FormatException($"the pattern {value} does not compile: {cause.Message}", cause);
        }
    }

    /// <summary>
    /// .NET-only: a JavaScript pattern's source with the constructs .NET reads differently spelled out. <c>\d</c> and <c>\w</c>
    /// are ASCII, <c>.</c> stops at every line terminator, and <c>$</c> does not match before a final newline.
    /// </summary>
    private static string FromJavaScript(string pattern, bool multiline, bool dotAll)
    {
        var translated = new StringBuilder(pattern.Length);
        var inClass = false;
        for (var at = 0; at < pattern.Length; at++)
        {
            var c = pattern[at];
            if (c == '\\' && at + 1 < pattern.Length)
            {
                var escaped = pattern[++at];
                translated.Append(
                    escaped switch
                    {
                        'd' => inClass ? "0-9" : "[0-9]",
                        'D' when !inClass => "[^0-9]",
                        'w' => inClass ? "A-Za-z0-9_" : "[A-Za-z0-9_]",
                        'W' when !inClass => "[^A-Za-z0-9_]",
                        _ => $"\\{escaped}",
                    }
                );
                continue;
            }

            if (inClass)
            {
                inClass = c != ']';
                translated.Append(c);
                continue;
            }

            inClass = c == '[';
            translated.Append(
                c switch
                {
                    '.' when !dotAll => @"[^\n\r\u2028\u2029]",
                    '$' when multiline => @"(?=[\n\r\u2028\u2029]|\z)",
                    '$' => @"\z",
                    '^' when multiline => @"(?<=\A|[\n\r\u2028\u2029])",
                    _ => c.ToString(),
                }
            );
        }

        return translated.ToString();
    }

    private static string? Quoted(string value)
    {
        var match = QuotedValue().Match(value);
        return match.Success ? match.Groups[2].Value : null;
    }

    private static string Unquote(string value) =>
        Quoted(value) is { } quoted ? Escape().Replace(quoted, Unescape) : value;

    private static string Unescape(Match match)
    {
        if (match.Groups[1].Success)
        {
            return (
                (char)int.Parse(match.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture)
            ).ToString();
        }

        var c = match.Groups[2].Value;
        return c switch
        {
            "b" => "\b",
            "f" => "\f",
            "n" => "\n",
            "r" => "\r",
            "t" => "\t",
            _ => c,
        };
    }

#pragma warning disable CA1308 // Upstream compares in lower case.
    private static string Lower(string text) => text.ToLowerInvariant();
#pragma warning restore CA1308

    private static string Normalize(string text) =>
        string.Join(' ', Lower(text).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static bool Holds(IReadOnlyList<RawNode> nodes, int position, Term term, Platform platform)
    {
        var node = nodes[position];
        if (term.Is is { } wanted)
        {
            return term.Key == "checked"
                ? node.Checked == (wanted ? Checked.True : Checked.False)
                : FlagOf(node, term.Key, platform) == wanted;
        }

        IReadOnlyList<string> texts =
            term.Key == "role" ? RolesOf(nodes, position, platform) : [TextOf(node, term.Key)];
        return texts.Any(text =>
            term.ComparedText is { } equals ? Normalize(text) == equals : term.Pattern!.IsMatch(text)
        );
    }

    private static bool FlagOf(RawNode node, string key, Platform platform)
    {
        var visible = node.Hittable || node.Rect is { Width: > 0, Height: > 0 };
        return key switch
        {
            "visible" => visible,
            "hidden" => !visible,
            "editable" => node.Enabled && (node.Editable ?? TakesText(node.Role, platform)),
            "selected" => node.Selected,
            "focused" => node.Focused,
            "enabled" => node.Enabled,
            _ => node.Hittable,
        };
    }

    private static string TextOf(RawNode node, string key) =>
        key switch
        {
            "id" => node.Identifier ?? "",
            "text" => new[] { node.Label, node.Value, node.Identifier }.FirstOrDefault(text =>
                !string.IsNullOrWhiteSpace(text)
            ) ?? "",
            "label" => node.Label ?? "",
            "value" => node.Value ?? "",
            "placeholder" => node.Placeholder ?? "",
            "appname" => node.AppName ?? "",
            _ => node.WindowTitle ?? "",
        };

    private static string RoleOrElement(RawNode node) => node.Role.Length == 0 ? "Element" : node.Role;

    private static IReadOnlyList<string> RolesOf(IReadOnlyList<RawNode> nodes, int position, Platform platform)
    {
        var role = RoleOrElement(nodes[position]);
        return [KindOf(nodes, position, platform), PlainSpelling(role), ShortClass(role)];
    }

    private static string KindOf(IReadOnlyList<RawNode> nodes, int position, Platform platform)
    {
        var node = nodes[position];
        var kind = ClassKind(nodes, position, platform);
        if (node.Editable == true)
        {
            return kind is not null && s_textEntryKinds.Contains(kind) ? kind : "text-field";
        }

        if (node.Heading)
        {
            return "heading";
        }

        var described = node.RoleDescription is null
            ? null
            : s_describedKinds.GetValueOrDefault(Normalize(node.RoleDescription));
        return described ?? kind ?? PlainSpelling(RoleOrElement(node));
    }

    private static string? ClassKind(IReadOnlyList<RawNode> nodes, int position, Platform platform)
    {
        var node = nodes[position];
        var full = FoldedRole(RoleOrElement(node));
        var name = platform == Platform.Android ? full[(full.LastIndexOf('.') + 1)..] : full;
        var kind = platform == Platform.Android && name == "textview" ? "text" : s_classKinds.GetValueOrDefault(name);
        return
            kind == "button"
            && ((node.Subrole is not null && s_tabSubroles.Contains(node.Subrole)) || SitsInTabs(nodes, position))
            ? "tab"
            : kind;
    }

    private static bool SitsInTabs(IReadOnlyList<RawNode> nodes, int position)
    {
        var button = nodes[position];
        if (FoldedRole(button.Role) != "button")
        {
            return false;
        }

        var depth = button.Depth;
        for (var at = position - 1; at >= 0; at--)
        {
            var node = nodes[at];
            if (node.Depth >= depth)
            {
                continue;
            }

            depth = node.Depth;
            var role = FoldedRole(node.Role);
            if (role is "tabbar" or "segmentedcontrol")
            {
                return true;
            }

            if (role is not ("other" or "group"))
            {
                return false;
            }
        }

        return false;
    }

    private static string FoldedRole(string role) => Lower(role.Trim());

    private static string ShortClass(string role)
    {
        var name = FoldedRole(role);
        return name[(name.LastIndexOf('.') + 1)..];
    }

    private static bool TakesText(string role, Platform platform)
    {
        var name = ShortClass(role);
        if (name.Length == 0 || (platform == Platform.Ios && name == "search"))
        {
            return true;
        }

        string[] fields =
            platform == Platform.Android
                ? ["edittext", "autocompletetextview"]
                : ["textfield", "securetextfield", "searchfield", "textview", "textarea"];
        return fields.Any(field => name.Contains(field, StringComparison.Ordinal));
    }

    private static string PlainSpelling(string role)
    {
        var android = AndroidClass().IsMatch(role);
        var name = Lower(role);
        if (name.Contains('.', StringComparison.Ordinal))
        {
            foreach (var prefix in s_packages)
            {
                if (name.StartsWith(prefix, StringComparison.Ordinal))
                {
                    name = name[prefix.Length..];
                }
            }

            if (android)
            {
                name = name[(name.LastIndexOf('.') + 1)..];
            }
        }

        return android && name == "textview" ? "text" : s_plainSpellings.GetValueOrDefault(name, name);
    }

    private static Dictionary<string, string> Kinds(params (string Kind, string[] Spellings)[] names) =>
        names
            .SelectMany(entry => entry.Spellings.Select(spelling => (spelling, entry.Kind)))
            .ToDictionary(pair => pair.spelling, pair => pair.Kind, StringComparer.Ordinal);

    [GeneratedRegex(@"(?:^|\s|\|\|)\p{L}+~=\z")]
    private static partial Regex FollowsMatchOperator();

    [GeneratedRegex(@"\A/([\s\S]*)/([^/]*)\z")]
    private static partial Regex Slashed();

    [GeneratedRegex("""\A(["'])([\s\S]*)\1\z""")]
    private static partial Regex QuotedValue();

    [GeneratedRegex("""\\(?:u([0-9a-fA-F]{4})|([bfnrt"'\\/]))""")]
    private static partial Regex Escape();

    [GeneratedRegex(@"\A(?:android|androidx|com)\.")]
    private static partial Regex AndroidClass();

    // Upstream's `Term`: a text compared whole, a pattern, or a flag.
    private sealed record Term(string Key, string? ComparedText = null, Regex? Pattern = null, bool? Is = null);
}
