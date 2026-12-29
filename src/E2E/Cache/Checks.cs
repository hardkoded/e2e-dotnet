// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Internal;

namespace E2E;

/// <summary>
/// One condition a cached step must meet on the final screen before its replay passes. It finds its element by exactly one of
/// <see cref="TestId"/>, <see cref="Role"/> or <see cref="Text"/>. Upstream's <c>ReplayCheck</c> (<c>cache/checks.ts</c>).
/// </summary>
public sealed record ReplayCheck
{
    /// <summary>Test ID of the element.</summary>
    public string? TestId { get; init; }

    /// <summary>Role of the element, narrowed by <see cref="Name"/> when present.</summary>
    public string? Role { get; init; }

    /// <summary>Accessible name. Only valid with <see cref="Role"/>.</summary>
    public string? Name { get; init; }

    /// <summary>Exact visible text of the element.</summary>
    public string? Text { get; init; }

    /// <summary>Test ID of the one container to search in.</summary>
    public string? WithinTestId { get; init; }

    /// <summary>Label the <see cref="WithinTestId"/> container must show, so a reused row does not match.</summary>
    public string? WithinLabel { get; init; }

    /// <summary>Label that container showed before the action, when the action changed it.</summary>
    public string? BeforeLabel { get; init; }

    /// <summary>Condition to test. <c>pattern</c> accepts one <c>{positive}</c> or <c>{integer}</c> slot in <see cref="Expected"/>.</summary>
    public string Check { get; init; } = "";

    /// <summary>Expected text, value, pattern or count. Required by <c>exact</c>, <c>contains</c>, <c>pattern</c>, <c>value</c> and <c>count</c>.</summary>
    public string? Expected { get; init; }

    internal JsonObject ToJson()
    {
        var json = new JsonObject { ["check"] = Check };
        if (TestId is not null)
        {
            json["testId"] = TestId;
        }

        if (Role is not null)
        {
            json["role"] = Role;
        }

        if (Name is not null)
        {
            json["name"] = Name;
        }

        if (Text is not null)
        {
            json["text"] = Text;
        }

        if (WithinTestId is not null)
        {
            json["withinTestId"] = WithinTestId;
        }

        if (WithinLabel is not null)
        {
            json["withinLabel"] = WithinLabel;
        }

        if (BeforeLabel is not null)
        {
            json["beforeLabel"] = BeforeLabel;
        }

        if (Expected is not null)
        {
            json["expected"] = Expected;
        }

        return json;
    }
}

/// <summary>
/// Upstream's <c>ReadChecksOptions</c>: whether credential-shaped text is rejected, the step's own fresh values that are allowed, and where
/// the first broken rule is reported. A problem starts at the check: <c>[1].expected: must be a quoted string</c>.
/// </summary>
internal sealed record ReadChecksOptions(
    bool CheckCredentials = true,
    IReadOnlyList<string>? Exempt = null,
    Action<string>? Invalid = null
)
{
    public IReadOnlyList<string> ExemptValues => Exempt ?? [];
}

/// <summary>Upstream's <c>CheckProblem</c>: the rule a check breaks, and the field that breaks it.</summary>
internal sealed record CheckProblem(string Rule, string? Field = null);

/// <summary>Upstream's <c>RowTap</c>: a row a replay's tap came from, and the button it tapped.</summary>
internal sealed record RowTap(SemanticNode Row, string Id, string? Path);

/// <summary>
/// Upstream's <c>cache/checks.ts</c>: the recorded replay checks, their validation, binding to tapped rows, and evaluation against a screen.
/// The port's prepared nodes are redacted already, as upstream's <c>RedactedNode</c> are.
/// </summary>
internal static partial class Checks
{
    /// <summary>Upstream's <c>REPLAY_PREDICATES</c>, in upstream's order.</summary>
    public static readonly IReadOnlyList<string> ReplayPredicates =
    [
        "visible",
        "hidden",
        "checked",
        "unchecked",
        "exact",
        "contains",
        "pattern",
        "value",
        "count",
    ];

    /// <summary>Upstream's <c>MAX_VERIFY_CHECKS</c>: the most checks one recording holds.</summary>
    public const int MaxVerifyChecks = 6;

    private const int MaxFieldChars = 240;

    private static readonly HashSet<string> Fields =
    [
        "testId",
        "role",
        "name",
        "text",
        "withinTestId",
        "withinLabel",
        "beforeLabel",
        "check",
        "expected",
    ];

    private static readonly TimeSpan PatternTimeout = TimeSpan.FromSeconds(2);

    private sealed record NumericSlot(string Prefix, string Suffix, bool Positive);

    private static readonly Regex SlotSplit = new(
        @"\{(positive|integer)\}",
        RegexOptions.CultureInvariant,
        PatternTimeout
    );
    private static readonly Regex Letter = new(@"\p{L}", RegexOptions.CultureInvariant, PatternTimeout);
    private static readonly Regex ParameterBrace = new(
        @"\{\{param:[^{}]+\}\}",
        RegexOptions.CultureInvariant,
        PatternTimeout
    );

    // Upstream's GROUPED and LAKHS: thousands separators (one kind per number), and Indian grouping.
    private const string Grouped = @"[0-9]{1,3}([,.' ])[0-9]{3}(?:\1[0-9]{3})*";
    private const string Lakhs = @"[0-9]{1,2}(?:,[0-9]{2})+,[0-9]{3}";
    private static readonly Regex DecimalNumber = new(
        @"\A(?:[0-9]+(?:[.,][0-9]+)?|" + Grouped + @"(?:(?!\1)[.,][0-9]+)?|" + Lakhs + @"(?:\.[0-9]+)?)\z",
        RegexOptions.CultureInvariant,
        PatternTimeout
    );
    private static readonly Regex NonZeroDigit = new(@"[1-9]", RegexOptions.CultureInvariant, PatternTimeout);
    private static readonly Regex IntegerNumber = new(
        @"\A(?:[0-9]+|" + Grouped + "|" + Lakhs + @")\z",
        RegexOptions.CultureInvariant,
        PatternTimeout
    );
    private static readonly Regex ParamMask = new(
        @"\{\{param:.*?\}\}",
        RegexOptions.Singleline | RegexOptions.CultureInvariant,
        PatternTimeout
    );
    private static readonly Regex WhitespaceSplit = new(@"\s+", RegexOptions.CultureInvariant, PatternTimeout);
    private static readonly Regex HasDigit = new(@"[0-9]", RegexOptions.CultureInvariant, PatternTimeout);
    private static readonly Regex HasAsciiLetter = new(@"[A-Za-z]", RegexOptions.CultureInvariant, PatternTimeout);
    private static readonly Regex Email = new(
        @"\A[A-Za-z0-9_.+-]+@[A-Za-z0-9_.-]+\.[A-Za-z]+\z",
        RegexOptions.CultureInvariant,
        PatternTimeout
    );
    private static readonly Regex Money = new(
        @"\A\$[0-9,.]+\/[A-Za-z]+\z",
        RegexOptions.CultureInvariant,
        PatternTimeout
    );
    private static readonly Regex Quarter = new(
        @"\A[A-Za-z]+-[0-9]{4}-Q[1-4]\z",
        RegexOptions.CultureInvariant,
        PatternTimeout
    );
    private static readonly Regex RecordId = new(
        @"\A[A-Z]?[a-z]+(?:-[a-z]+)*(?:-[0-9]+)+\z",
        RegexOptions.CultureInvariant,
        PatternTimeout
    );
    private static readonly Regex KnownToken = new(
        @"\A(?:sk_|gh[a-z]_|eyJ)",
        RegexOptions.CultureInvariant,
        PatternTimeout
    );
    private static readonly Regex SpecialCharacter = new(@"[!#$%&*+?]", RegexOptions.CultureInvariant, PatternTimeout);
    private static readonly Regex Upper = new(@"[A-Z]", RegexOptions.CultureInvariant, PatternTimeout);
    private static readonly Regex Lower = new(@"[a-z]", RegexOptions.CultureInvariant, PatternTimeout);
    private static readonly Regex WordThenAt = new(@"[A-Za-z0-9_]@", RegexOptions.CultureInvariant, PatternTimeout);
    private static readonly Regex DigitAround = new(
        @"[0-9][^0-9]+[0-9]",
        RegexOptions.CultureInvariant,
        PatternTimeout
    );
    private static readonly Regex WordOrDashWhole = new(
        @"\A[A-Za-z0-9_-]+\z",
        RegexOptions.CultureInvariant,
        PatternTimeout
    );
    private static readonly Regex RegexSpecial = new(
        @"[\\^$.*+?()\[\]{}|]",
        RegexOptions.CultureInvariant,
        PatternTimeout
    );

    private static readonly Regex VolatileTimestamp = new(
        @"\b[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}(?::[0-9]{2}(?:\.[0-9]+)?)?(?:Z|[+-][0-9]{2}(?::?[0-9]{2})?)?",
        RegexOptions.ECMAScript | RegexOptions.CultureInvariant,
        PatternTimeout
    );

    private static readonly Regex VolatileDuration = new(
        @"\b[0-9]+\s*(?:ms|s|secs?|seconds?|m|mins?|minutes?|h|hrs?|hours?|d|days?)\b",
        RegexOptions.ECMAScript | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        PatternTimeout
    );

    private static readonly Regex VolatileClockTime = new(
        Dates.ClockTime + @"(?:\s*[ap]\.?m\b\.?)?",
        RegexOptions.ECMAScript | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        PatternTimeout
    );

    private static NumericSlot? NumericSlotOf(string pattern)
    {
        var parts = SlotSplit.Split(TextRules.Normalize(pattern));
        if (parts.Length != 3)
        {
            return null;
        }

        var (prefix, slot, suffix) = (parts[0], parts[1], parts[2]);
        if (!Letter.IsMatch(prefix + suffix))
        {
            return null;
        }

        var rest = ParameterBrace.Replace(prefix + suffix, "");
        if (rest.Contains('{') || rest.Contains('}'))
        {
            return null;
        }

        return new NumericSlot(prefix, suffix, slot == "positive");
    }

    /// <summary>Upstream's <c>matchesPattern</c>: whether a node's whole text fits a pattern with one <c>{positive}</c> or <c>{integer}</c> slot.</summary>
    public static bool MatchesPattern(string expected, string text)
    {
        var slot = NumericSlotOf(expected);
        var actual = TextRules.Normalize(text);
        if (
            slot is null
            || !actual.StartsWith(slot.Prefix, StringComparison.Ordinal)
            || !actual.EndsWith(slot.Suffix, StringComparison.Ordinal)
        )
        {
            return false;
        }

        var start = slot.Prefix.Length;
        var end = actual.Length - slot.Suffix.Length;
        var number = end <= start ? "" : actual[start..end];
        return slot.Positive
            ? DecimalNumber.IsMatch(number) && NonZeroDigit.IsMatch(number)
            : IntegerNumber.IsMatch(number);
    }

    /// <summary>Upstream's <c>resemblesCredential</c>: whether a check's text looks like a password, token or email.</summary>
    public static bool ResemblesCredential(string text)
    {
        var masked = ParamMask.Replace(text, "_");
        foreach (var word in WhitespaceSplit.Split(masked))
        {
            if (word.Length < 12 || !HasDigit.IsMatch(word) || !HasAsciiLetter.IsMatch(word))
            {
                continue;
            }

            if (Email.IsMatch(word) || Money.IsMatch(word))
            {
                continue;
            }

            if (Quarter.IsMatch(word) || RecordId.IsMatch(word))
            {
                continue;
            }

            if (KnownToken.IsMatch(word) || SpecialCharacter.IsMatch(word))
            {
                return true;
            }

            if (!Upper.IsMatch(word) || !Lower.IsMatch(word))
            {
                continue;
            }

            if (WordThenAt.IsMatch(word) || (DigitAround.IsMatch(word) && WordOrDashWhole.IsMatch(word)))
            {
                return true;
            }
        }

        return false;
    }

    private static string WithoutExempt(string text, IReadOnlyList<string> exempt)
    {
        var rest = text;
        foreach (var value in exempt)
        {
            if (string.IsNullOrEmpty(value))
            {
                continue;
            }

            var literal = RegexSpecial.Replace(value, match => "\\" + match.Value);
            var pattern = $@"(?<![\p{{L}}\p{{N}}]){literal}(?![\p{{L}}\p{{N}}])";
            rest = Regex.Replace(
                rest,
                pattern,
                new string('_', value.Length),
                RegexOptions.CultureInvariant,
                PatternTimeout
            );
        }

        return rest;
    }

    private static CheckProblem? CheckProblem(JsonNode? node, ReadChecksOptions options)
    {
        if (node is not JsonObject value)
        {
            return new CheckProblem("must be a mapping");
        }

        foreach (var (key, field) in value)
        {
            if (!Fields.Contains(key))
            {
                return new CheckProblem("has an unknown field. A check takes " + string.Join(", ", Fields));
            }

            if (field is not JsonValue scalar || scalar.GetValueKind() != System.Text.Json.JsonValueKind.String)
            {
                return new CheckProblem("must be a quoted string", key);
            }

            var text = scalar.GetValue<string>();
            if (text.Length > MaxFieldChars)
            {
                return new CheckProblem("must be at most 240 characters", key);
            }

            var checkKind =
                value["check"] is JsonValue checkValue
                && checkValue.GetValueKind() == System.Text.Json.JsonValueKind.String
                    ? checkValue.GetValue<string>()
                    : null;
            var cleared = key == "expected" && checkKind == "value" && text == "";
            if (!cleared && text.Trim().Length == 0)
            {
                return new CheckProblem("must not be empty", key);
            }

            if (text.Contains("<secret:", StringComparison.Ordinal))
            {
                return new CheckProblem("must not hold a secret placeholder", key);
            }

            if (
                options.CheckCredentials
                && key is not ("testId" or "withinTestId")
                && ResemblesCredential(WithoutExempt(text, options.ExemptValues))
            )
            {
                return new CheckProblem("looks like a credential, which a recording cannot hold", key);
            }

            foreach (var character in text)
            {
                if (character < 32 || character == 127)
                {
                    return new CheckProblem("must not hold a tab, a line break or another control character", key);
                }
            }
        }

        if (value["withinLabel"] is not null && value["withinTestId"] is null)
        {
            return new CheckProblem("needs withinTestId", "withinLabel");
        }

        if (value["beforeLabel"] is not null && value["withinLabel"] is null)
        {
            return new CheckProblem("needs withinLabel", "beforeLabel");
        }

        string? Str(string name) =>
            value[name] is JsonValue scalar && scalar.GetValueKind() == System.Text.Json.JsonValueKind.String
                ? scalar.GetValue<string>()
                : null;

        var testId = Str("testId");
        var role = Str("role");
        var name = Str("name");
        var textField = Str("text");
        var check = Str("check");
        var expected = Str("expected");
        var expectedPresent = value["expected"] is not null;
        if (
            (!string.IsNullOrEmpty(testId) ? 1 : 0)
                + (!string.IsNullOrEmpty(role) ? 1 : 0)
                + (!string.IsNullOrEmpty(textField) ? 1 : 0)
            != 1
        )
        {
            return new CheckProblem("needs exactly one of testId, role or text");
        }

        if (name is not null && role is null)
        {
            return new CheckProblem("needs role", "name");
        }

        if (check is null || !ReplayPredicates.Contains(check, StringComparer.Ordinal))
        {
            return new CheckProblem("must be one of " + string.Join(", ", ReplayPredicates), "check");
        }

        if (check == "visible" && role is not null && name is null)
        {
            return new CheckProblem("needs name to check that a role is visible");
        }

        if (check == "pattern")
        {
            return expected is not null && NumericSlotOf(expected) is not null
                ? null
                : new CheckProblem("needs text around exactly one {positive} or {integer} slot", "expected");
        }

        if (check == "count")
        {
            return expected is not null && IsCanonicalCount(expected)
                ? null
                : new CheckProblem("must be a whole number in quotes", "expected");
        }

        var takesExpected = check is "exact" or "contains" or "value";
        if (takesExpected == expectedPresent)
        {
            return null;
        }

        return new CheckProblem(
            takesExpected
                ? "is required by exact, contains and value"
                : "is only used by exact, contains, pattern, value and count",
            "expected"
        );
    }

    // String(Number(expected)) === expected for a non-negative safe integer.
    private static bool IsCanonicalCount(string expected)
    {
        if (expected.Length == 0 || !expected.All(char.IsAsciiDigit))
        {
            return false;
        }

        if (!long.TryParse(expected, NumberStyles.None, CultureInfo.InvariantCulture, out var count))
        {
            return false;
        }

        return count >= 0 && count <= 9_007_199_254_740_991 && count.ToString(CultureInfo.InvariantCulture) == expected;
    }

    // The check a value reads as, or null with its broken rule reported at its place in the list.
    private static ReplayCheck? ReadCheck(JsonNode? value, int index, ReadChecksOptions options)
    {
        if (CheckProblem(value, options) is { } problem)
        {
            options.Invalid?.Invoke(
                string.Create(CultureInfo.InvariantCulture, $"[{index}]")
                    + (problem.Field is null ? "" : "." + problem.Field)
                    + ": "
                    + problem.Rule
            );
            return null;
        }

        string? Str(string name) => value![name]?.GetValue<string>();
        return new ReplayCheck
        {
            TestId = Str("testId"),
            Role = Str("role"),
            Name = Str("name"),
            Text = Str("text"),
            WithinTestId = Str("withinTestId"),
            WithinLabel = Str("withinLabel"),
            BeforeLabel = Str("beforeLabel"),
            Check = Str("check")!,
            Expected = Str("expected"),
        };
    }

    /// <summary>Upstream's <c>readChecks</c> over a parsed JSON value: the checks it reads as, or null for anything else.</summary>
    public static List<ReplayCheck>? ReadChecks(JsonNode? value, ReadChecksOptions? options = null)
    {
        if (value is not JsonArray array || array.Count == 0 || array.Count > MaxVerifyChecks)
        {
            options?.Invalid?.Invoke(
                string.Create(CultureInfo.InvariantCulture, $": must be a list of 1 to {MaxVerifyChecks} checks")
            );
            return null;
        }

        var read = new List<ReplayCheck>(array.Count);
        foreach (var item in array)
        {
            if (ReadCheck(item, read.Count, options ?? new ReadChecksOptions()) is not { } check)
            {
                return null;
            }

            read.Add(check);
        }

        return read;
    }

    /// <summary>Upstream's <c>readChecks</c> over typed checks: the same checks when every one is valid, else null.</summary>
    public static List<ReplayCheck>? ReadChecks(IEnumerable<ReplayCheck?>? value, ReadChecksOptions? options = null)
    {
        if (value is null)
        {
            options?.Invalid?.Invoke(
                string.Create(CultureInfo.InvariantCulture, $": must be a list of 1 to {MaxVerifyChecks} checks")
            );
            return null;
        }

        var checks = value.ToList();
        if (checks.Count == 0 || checks.Count > MaxVerifyChecks)
        {
            options?.Invalid?.Invoke(
                string.Create(CultureInfo.InvariantCulture, $": must be a list of 1 to {MaxVerifyChecks} checks")
            );
            return null;
        }

        var read = new List<ReplayCheck>(checks.Count);
        var effective = options ?? new ReadChecksOptions();
        foreach (var check in checks)
        {
            if (ReadCheck(check?.ToJson(), read.Count, effective) is null)
            {
                return null;
            }

            read.Add(check!);
        }

        return read;
    }

    /// <summary>Upstream's <c>bindRowChecks</c>: binds a check on a row the replay tapped to the row's prior label when the tap changed it.</summary>
    public static List<ReplayCheck>? BindRowChecks(
        IReadOnlyList<ReplayCheck> checks,
        IReadOnlyDictionary<string, RowTap> taps,
        string? path,
        IReadOnlyList<SemanticNode> after,
        Func<SemanticNode, SemanticNode>? redactRow = null
    )
    {
        var bound = new List<ReplayCheck>(checks.Count);
        foreach (var original in checks)
        {
            var check = original with { BeforeLabel = null };
            if (
                check.WithinTestId is { } withinTestId
                && taps.TryGetValue(withinTestId, out var tap)
                && tap.Path == path
                && check.Check is not ("hidden" or "count")
                && check.WithinLabel is not null
            )
            {
                var row = redactRow is null ? tap.Row : redactRow(tap.Row);
                var next = after.FirstOrDefault(node => node.TestId == withinTestId && node.States?.Hidden != true);
                var result = Candidates(check, after)?.FirstOrDefault();
                if (next is not null && result is not null && Candidates(check, [row]) is null)
                {
                    var locator = check with { WithinLabel = null };
                    var prior = Candidates(locator, [row]);
                    if (prior is null || prior.Count > 1)
                    {
                        return null;
                    }

                    var beforeLabel = ContainerLabel.ScopeBeforeTap(
                        row,
                        next,
                        tap.Id,
                        prior.FirstOrDefault()?.Ref.Id,
                        result.Ref.Id
                    );
                    if (beforeLabel is null)
                    {
                        return null;
                    }

                    bound.Add(check with { BeforeLabel = beforeLabel });
                    continue;
                }
            }

            bound.Add(check);
        }

        return bound;
    }

    private static List<SemanticNode>? Candidates(
        ReplayCheck check,
        IReadOnlyList<SemanticNode> nodes,
        bool before = false
    )
    {
        IReadOnlyList<SemanticNode> scope = nodes;
        SemanticNode? parent = null;
        var exhaustive = check.Check is "hidden" or "count";
        if (check.WithinTestId is not null)
        {
            var parents = nodes
                .Where(node => node.TestId == check.WithinTestId && node.States?.Hidden != true)
                .ToList();
            if (parents.Count == 0 && !exhaustive)
            {
                return [];
            }

            if (parents.Count != 1 || (exhaustive && (parents[0].ChildrenOutOfView ?? 0) > 0))
            {
                return null;
            }

            parent = parents[0];
            var descendants = new List<SemanticNode>(parent.Children ?? []);
            for (var index = 0; index < descendants.Count; index++)
            {
                if (descendants[index].Children is { } children)
                {
                    descendants.AddRange(children);
                }
            }

            scope = descendants;
        }

        if (exhaustive && scope.Any(node => (node.ChildrenOutOfView ?? 0) > 0))
        {
            return null;
        }

        var matches = scope
            .Where(node =>
            {
                if (node.States?.Hidden == true)
                {
                    return false;
                }

                if (check.TestId is not null)
                {
                    return node.TestId == check.TestId;
                }

                if (check.Text is not null)
                {
                    return string.Equals(
                        TextRules.Normalize(node.Text ?? ""),
                        TextRules.Normalize(check.Text),
                        StringComparison.Ordinal
                    );
                }

                return node.Role == check.Role
                    && (
                        check.Name is null
                        || string.Equals(
                            TextRules.Normalize(node.Name ?? ""),
                            TextRules.Normalize(check.Name),
                            StringComparison.Ordinal
                        )
                    );
            })
            .ToList();
        if (check.WithinLabel is not null)
        {
            if (parent is null)
            {
                return null;
            }

            var prior = before && parent.Role is "row" or "listitem" or "article" ? check.BeforeLabel : null;
            bool Same(string? label) => label is not null && (label == check.WithinLabel || label == prior);
            if (Same(ContainerLabel.ResultScopeLabel(parent, matches.FirstOrDefault()?.Ref.Id)))
            {
                return matches;
            }

            if (exhaustive || matches.Count > 0 || !Same(ContainerLabel.PriorScopeLabel(parent)))
            {
                return null;
            }
        }

        return matches;
    }

    /// <summary>Upstream's <c>resultText</c>: the text a result shows: its text, else its children's text, else its shown name.</summary>
    public static string ResultText(SemanticNode node)
    {
        if (node.States?.Hidden == true || node.States?.Secure == true)
        {
            return "";
        }

        if (node.Text is { } text && text.Trim().Length > 0)
        {
            return text;
        }

        var contents = string.Join(' ', (node.Children ?? []).Select(ResultText).Where(part => part.Length > 0));
        return contents.Length > 0 ? contents : ExpressionResolution.ShownText(node) ?? "";
    }

    private static bool IncompleteText(SemanticNode node)
    {
        if (
            node.States?.Hidden == true
            || node.States?.Secure == true
            || node.Text is { } text && text.Trim().Length > 0
        )
        {
            return false;
        }

        return (node.ChildrenOutOfView ?? 0) > 0 || (node.Children?.Any(IncompleteText) ?? false);
    }

    private static bool? Evaluate(
        ReplayCheck check,
        IReadOnlyList<SemanticNode> nodes,
        bool supporting = false,
        bool before = false
    )
    {
        var matches = Candidates(check, nodes, before);
        if (
            matches is null
            || matches.Any(node =>
                node.States?.Secure == true || (!string.IsNullOrEmpty(node.InputPurpose) && node.InputPurpose != "none")
            )
        )
        {
            return null;
        }

        if (check.Check == "hidden")
        {
            return matches.Count == 0;
        }

        if (check.Check == "count")
        {
            return matches.Count == int.Parse(check.Expected ?? "0", CultureInfo.InvariantCulture);
        }

        if (matches.Count > 1)
        {
            return null;
        }

        var node = matches.FirstOrDefault();
        if (node is null)
        {
            return false;
        }

        if (check.Check is not ("checked" or "unchecked" or "value") && IncompleteText(node))
        {
            return null;
        }

        switch (check.Check)
        {
            case "visible":
                if (check.TestId is not null)
                {
                    return supporting || (string.IsNullOrEmpty(ResultText(node)) && string.IsNullOrEmpty(node.Value));
                }

                if (check.Name is null)
                {
                    return true;
                }

                if (node.Text is { } visible && visible.Trim().Length > 0)
                {
                    return TextRules.Normalize(visible) == TextRules.Normalize(check.Name);
                }

                return TextRules
                    .Normalize(check.Name)
                    .Contains(TextRules.Normalize(ResultText(node)), StringComparison.Ordinal);
            case "checked":
                return node.States?.Checked == true;
            case "unchecked":
                return node.States?.Checked == false;
            case "value":
                return node.Value == check.Expected;
            case "pattern":
                return MatchesPattern(check.Expected ?? "", ResultText(node));
            case "exact":
            case "contains":
            {
                var actual = TextRules.Normalize(ResultText(node));
                var expected = TextRules.Normalize(check.Expected ?? "");
                return check.Check == "exact"
                    ? actual == expected
                    : actual.Contains(expected, StringComparison.Ordinal);
            }
            default:
                return null;
        }
    }

    private static bool IsInput(ReplayCheck check) => check.Check is "value" or "checked" or "unchecked";

    /// <summary>Upstream's <c>unprovenResult</c>: why the checks cannot prove the outcome after the recorded actions, or null when they can.</summary>
    public static string? UnprovenResult(IReadOnlyList<ReplayCheck> checks, IReadOnlyList<RecordedAction> actions)
    {
        if (actions.Count == 0)
        {
            return "there is no step to verify";
        }

        if (OutcomeChecks(checks).Count == 0)
        {
            return "needs a positive check such as exact, because contains, hidden, and a count that is zero or has no withinTestId cannot verify a step alone";
        }

        if (!checks.All(IsInput))
        {
            return null;
        }

        var last = actions.LastOrDefault(action => action.Kind != "callTool");
        if (last?.Kind is "fill" or "typeText" or "select")
        {
            return checks.Any(check => check.Check == "value")
                ? null
                : "needs a value check, because the last step fills a control";
        }

        if (
            last?.Kind is "check" or "uncheck"
            || (last?.Kind == "tap" && last.Role is "checkbox" or "radio" or "switch")
        )
        {
            return checks.Any(check => check.Check is "checked" or "unchecked")
                ? null
                : "needs a checked or unchecked check, because the last step toggles a control";
        }

        return "needs a positive check such as exact, because value, checked and unchecked alone only verify a last step that fills or toggles a control";
    }

    /// <summary>Upstream's <c>canVerify</c>: whether the checks can prove the outcome after the recorded actions.</summary>
    public static bool CanVerify(IReadOnlyList<ReplayCheck> checks, IReadOnlyList<RecordedAction> actions) =>
        UnprovenResult(checks, actions) is null;

    private static List<ReplayCheck> OutcomeChecks(IReadOnlyList<ReplayCheck> checks)
    {
        var outcomes = checks.Where(check => !IsInput(check)).ToList();
        if (outcomes.Count == 0)
        {
            return [.. checks];
        }

        var positive = outcomes
            .Where(check =>
                check.Check is not ("hidden" or "contains")
                && (check.Check != "count" || (check.WithinTestId is not null && check.Expected != "0"))
            )
            .ToList();
        var specific = positive.Where(check => check.Check != "visible" || check.TestId is null).ToList();
        return specific.Count > 0 ? specific : positive;
    }

    /// <summary>Upstream's <c>unrelatedHeading</c>: whether the checks only establish a heading the instruction never named.</summary>
    public static bool UnrelatedHeading(
        IReadOnlyList<ReplayCheck> checks,
        string instruction,
        JsonObject? parameters,
        IReadOnlyList<SemanticNode>? nodes = null
    )
    {
        var outcomes = OutcomeChecks(checks);
        return outcomes.Count > 0
            && outcomes.All(check =>
            {
                if (check.Check is not ("visible" or "exact"))
                {
                    return false;
                }

                var role = check.Role ?? (nodes is not null ? Candidates(check, nodes)?.FirstOrDefault()?.Role : null);
                var label = check.Expected ?? check.Name ?? check.Text;
                return role == "heading"
                    && !string.IsNullOrEmpty(label)
                    && !Derived.IsLiteral(label, instruction, parameters);
            });
    }

    /// <summary>Upstream's <c>checksHold</c>: whether every outcome check already holds before the replay acts.</summary>
    public static bool ChecksHold(IReadOnlyList<ReplayCheck> checks, IReadOnlyList<SemanticNode> nodes)
    {
        var outcomes = OutcomeChecks(checks);
        return outcomes.Count > 0 && outcomes.All(check => Evaluate(check, nodes, false, before: true) == true);
    }

    private static IEnumerable<SemanticNode> Alerts(IReadOnlyList<SemanticNode> nodes) =>
        nodes.Where(node => node.States?.Hidden != true && node.Role is "alert" or "alertdialog");

    /// <summary>Upstream's <c>maskVolatile</c>: timestamps, durations, dates, and clock times become <c>#</c>.</summary>
    internal static string MaskVolatile(string text)
    {
        var masked = VolatileTimestamp.Replace(text, "#");
        masked = VolatileDuration.Replace(masked, "#");
        masked = Dates.MonthDayDate.Replace(masked, "#");
        masked = Dates.DayMonthDate.Replace(masked, "#");
        masked = Dates.IsoDate.Replace(masked, "#");
        return VolatileClockTime.Replace(masked, "#");
    }

    private static string AlertKey(SemanticNode node, Func<string, string>? map = null)
    {
        var transform = map ?? (static text => text);
        var text = new[] { node.Name, ResultText(node), node.Value };
        var parts = new JsonArray(node.Role, node.TestId);
        foreach (var part in text)
        {
            parts.Add(string.IsNullOrEmpty(part) ? part : MaskVolatile(transform(part)));
        }

        return Ids.CanonicalJson(parts);
    }

    /// <summary>Upstream's <c>alertDigest</c>: a digest of the alerts on a screen, for recording and spotting unexpected ones.</summary>
    public static string? AlertDigest(IReadOnlyList<SemanticNode> nodes, Func<string, string>? map = null)
    {
        var keys = Alerts(nodes)
            .Select(node => AlertKey(node, map))
            .OrderBy(key => key, StringComparer.Ordinal)
            .ToList();
        if (keys.Count == 0)
        {
            return null;
        }

        var array = new JsonArray();
        foreach (var key in keys)
        {
            array.Add(key);
        }

        return Ids.CanonicalDigest(array);
    }

    /// <summary>Upstream's <c>unexpectedAlert</c>: whether the screen raised an alert the recording never explained.</summary>
    public static bool UnexpectedAlert(
        IReadOnlyList<ReplayCheck> checks,
        IReadOnlyList<SemanticNode> before,
        IReadOnlyList<SemanticNode> after,
        SemanticNode? targeted = null
    )
    {
        var remaining = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var node in Alerts(before))
        {
            var key = AlertKey(node);
            remaining[key] = remaining.GetValueOrDefault(key) + 1;
        }

        var expected = new HashSet<SemanticNode>(ReferenceEqualityComparer.Instance);
        foreach (var check in checks)
        {
            if (check.Check is not ("exact" or "pattern") && !(check.Check == "visible" && check.Text is not null))
            {
                continue;
            }

            if (Evaluate(check, after) != true)
            {
                continue;
            }

            if (Candidates(check, after)?.FirstOrDefault() is { } matched)
            {
                expected.Add(matched);
            }
        }

        return Alerts(after)
            .Any(node =>
            {
                var key = AlertKey(node);
                var count = remaining.GetValueOrDefault(key);
                remaining[key] = count - 1;
                return count <= 0 && (targeted is null || node.Ref.Id != targeted.Ref.Id) && !expected.Contains(node);
            });
    }

    /// <summary>Upstream's <c>assertionHolds</c>: whether every recorded assertion check holds on the screen.</summary>
    public static bool AssertionHolds(IReadOnlyList<ReplayCheck> checks, IReadOnlyList<SemanticNode> nodes) =>
        checks.Count > 0 && checks.All(check => Evaluate(check, nodes) == true);

    /// <summary>
    /// Upstream's <c>checkFailure</c>: why the checks do not prove the outcome, or null when they do. The fixed reasons are the recording's
    /// cache detail: <c>missing-checks</c>, <c>unexpected-alert</c>, <c>check N (kind) failed</c>, <c>ambiguous-baseline</c>,
    /// <c>missing-positive-result</c>, <c>already-showing</c>.
    /// </summary>
    public static string? CheckFailure(
        IReadOnlyList<ReplayCheck> checks,
        IReadOnlyList<SemanticNode> before,
        IReadOnlyList<SemanticNode> after,
        IReadOnlyList<SemanticNode>? beforeAction = null
    )
    {
        if (checks.Count == 0)
        {
            return "missing-checks";
        }

        if (UnexpectedAlert(checks, beforeAction ?? before, after))
        {
            return "unexpected-alert";
        }

        var outcomes = OutcomeChecks(checks);
        var fresh = false;
        for (var index = 0; index < checks.Count; index++)
        {
            var check = checks[index];
            var supporting = !outcomes.Any(outcome => ReferenceEquals(outcome, check));
            if (Evaluate(check, after, supporting) != true)
            {
                return $"check {index + 1} ({check.Check}) failed";
            }

            var prior = Evaluate(check, before, supporting, before: true);
            var exhaustive = check.Check is "hidden" or "count";
            if (prior is null && !exhaustive)
            {
                return "ambiguous-baseline";
            }

            if (prior == false && !supporting)
            {
                fresh = true;
            }
        }

        if (outcomes.Count == 0)
        {
            return "missing-positive-result";
        }

        return fresh ? null : "already-showing";
    }
}
