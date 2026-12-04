// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace E2E.Electron;

/// <summary>
/// The fields of a Chromium <c>AXValue</c> the projection reads. Upstream's <c>AXValue</c>. <see cref="Value"/> is a string, a boolean, a
/// number, or null, as JSON gives it.
/// </summary>
internal sealed record AXValue
{
    /// <summary>Creates a value.</summary>
    public AXValue(object? value) => Value = value;

    /// <summary>The raw value.</summary>
    [JsonPropertyName("value")]
    [JsonConverter(typeof(AXScalarConverter))]
    public object? Value { get; init; }
}

/// <summary>
/// Reads an <see cref="AXValue"/>'s <c>value</c> as the primitive it is: a string, a boolean, a number, or null. .NET-only: JavaScript's
/// <c>unknown</c> has no counterpart, and a nested object or array, which the projection never reads, comes out null.
/// </summary>
internal sealed class AXScalarConverter : JsonConverter<object?>
{
    /// <inheritdoc />
    public override bool HandleNull => true;

    /// <inheritdoc />
    public override object? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.String:
                return reader.GetString();
            case JsonTokenType.True:
                return true;
            case JsonTokenType.False:
                return false;
            case JsonTokenType.Number:
                var number = reader.GetDouble();
                return number == Math.Floor(number) && Math.Abs(number) < 1e15 ? (long)number : number;
            case JsonTokenType.StartObject or JsonTokenType.StartArray:
                reader.Skip();
                return null;
            default:
                return null;
        }
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, object? value, JsonSerializerOptions options) =>
        JsonSerializer.Serialize(writer, value, options);
}

/// <summary>The reason Chromium left a node out of the accessibility tree. One entry of <c>ignoredReasons</c>.</summary>
internal sealed record AXIgnoredReason([property: JsonPropertyName("name")] string Name);

/// <summary>One property of an accessibility node: a name and its value.</summary>
internal sealed record AXProperty(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("value")] AXValue Value
);

/// <summary>One node of <c>Accessibility.getFullAXTree</c>, the fields the projection reads. Upstream's <c>AXNode</c>.</summary>
internal sealed record AXNode
{
    [JsonPropertyName("nodeId")]
    public required string NodeId { get; init; }

    [JsonPropertyName("ignored")]
    public required bool Ignored { get; init; }

    [JsonPropertyName("ignoredReasons")]
    public IReadOnlyList<AXIgnoredReason>? IgnoredReasons { get; init; }

    [JsonPropertyName("role")]
    public AXValue? Role { get; init; }

    [JsonPropertyName("name")]
    public AXValue? Name { get; init; }

    [JsonPropertyName("value")]
    public AXValue? Value { get; init; }

    [JsonPropertyName("properties")]
    public IReadOnlyList<AXProperty>? Properties { get; init; }

    [JsonPropertyName("parentId")]
    public string? ParentId { get; init; }

    [JsonPropertyName("childIds")]
    public IReadOnlyList<string>? ChildIds { get; init; }

    [JsonPropertyName("backendDOMNodeId")]
    public int? BackendDOMNodeId { get; init; }
}

/// <summary>
/// Where a model's observation and a locator's read differ, as data: an observation is bounded and shows what a model reads a control
/// by; a locator reads every attribute, whole fields, and each element's text with its descendants'. Upstream's <c>ProjectionPolicy</c>.
/// <see cref="int.MaxValue"/> stands for upstream's <c>Number.POSITIVE_INFINITY</c> in the limits.
/// </summary>
internal sealed record ProjectionPolicy
{
    public required int TextLimit { get; init; }

    public required int NameLimit { get; init; }

    /// <summary>The most nodes one projection keeps: a locator reads every node, or it would miss a match past the cap.</summary>
    public required int MaxNodes { get; init; }

    /// <summary>The attributes kept beside every <c>aria-*</c> one; null keeps all of them.</summary>
    public IReadOnlySet<string>? Attributes { get; init; }

    /// <summary>A link shows as origin and path, its query and fragment elided.</summary>
    public required bool RedactHref { get; init; }

    /// <summary>An editing host with no role reads as a text field. A role query does not find it as one, as the web's does not.</summary>
    public required bool EditingHostRole { get; init; }

    /// <summary>A checkbox or radio reports the token it submits.</summary>
    public required bool CheckableValue { get; init; }

    /// <summary>Reports <c>empty</c>, which only <c>toBeEmpty</c> reads.</summary>
    public required bool EmptyState { get; init; }

    /// <summary>An element's text includes its descendants', and several runs under one element stay nodes an exact text query finds.</summary>
    public required bool DescendantText { get; init; }

    /// <summary>An element with a test id that the accessibility tree leaves out still joins the tree.</summary>
    public required bool HiddenTestIds { get; init; }
}

/// <summary>The role an element reads as. Upstream's <c>Role</c> (renamed: a C# member cannot share its type's name).</summary>
/// <param name="Role">The contract role the element reads as.</param>
/// <param name="Silent">A container that says nothing on its own: it gives its place to its children unless something makes it addressable.</param>
internal readonly record struct FieldRole(string Role, bool Silent);

/// <summary>The fields of a contract node an element's own facts decide; its name, box, and text come from the tree around it. Upstream's <c>ElementFields</c>.</summary>
internal sealed record ElementFields
{
    /// <summary>The element's states by name (<c>hidden</c>, <c>checked</c>, ...), as upstream's <c>Record&lt;string, boolean&gt;</c>.</summary>
    public required Dictionary<string, bool> States { get; init; }

    public string? TestId { get; init; }

    public string? InputPurpose { get; init; }

    public int? Level { get; init; }

    /// <summary>Whole: the projection bounds it.</summary>
    public string? Value { get; init; }

    public Dictionary<string, string>? Attributes { get; init; }
}

/// <summary>Upstream's <c>FieldContext</c>.</summary>
internal sealed record FieldContext(ProjectionPolicy Policy, string TestIdAttribute, string? BaseUrl);

/// <summary>
/// What one element reads as: its role, states, level, value, and attributes, each a pure function of the element's accessibility node
/// (when Chromium gave it one) and its DOM facts. An element the accessibility tree leaves out reads by the same rules with no
/// accessibility node. Port of upstream's <c>fields.ts</c>. .NET-only holder name: C# has no free functions.
/// </summary>
internal static partial class Fields
{
    /// <summary>
    /// Chromium's own role names mapped to the roles of the engine contract's vocabulary, where an image is <c>image</c>
    /// (<c>getByRole('img')</c> is that role's alias, resolved before it reaches the tree). A role missing here and spelled with a capital is
    /// Chromium-internal and reads as a generic container.
    /// </summary>
    private static readonly Dictionary<string, string> ChromiumRoles = new()
    {
        ["image"] = "image",
        ["MenuListPopup"] = "listbox",
        ["MenuListOption"] = "option",
        ["Iframe"] = "iframe",
        ["IframePresentational"] = "iframe",
        ["DisclosureTriangle"] = "button",
        // Date, time, and color inputs, which the web reads as text fields.
        ["Date"] = "textbox",
        ["DateTime"] = "textbox",
        ["InputTime"] = "textbox",
        ["ColorWell"] = "textbox",
        ["Canvas"] = "image",
        ["Video"] = "generic",
        ["Audio"] = "generic",
    };

    /// <summary>Containers that say nothing on their own: kept only with a name, a test id, or for a locator's <c>selector</c>.</summary>
    private static readonly HashSet<string> GenericRoles =
    [
        "generic",
        "none",
        "presentation",
        "LabelText",
        "Section",
        "Pre",
        "Ruby",
        "Abbr",
        "Mark",
        "Legend",
        "Unknown",
    ];

    /// <summary>Reasons Chromium leaves a node out that also hide it from a person: its subtree never reaches the tree.</summary>
    private static readonly HashSet<string> HidingReasons =
    [
        "ariaHiddenElement",
        "ariaHiddenSubtree",
        "notRendered",
        "inertElement",
        "inertSubtree",
        "notVisible",
    ];

    /// <summary>Roles whose value is what a person typed or picked.</summary>
    private static readonly HashSet<string> ValueRoles = ["textbox", "searchbox", "combobox", "spinbutton", "slider"];

    /// <summary>ARIA range roles: an element's value is its <c>aria-valuetext</c>, else its <c>aria-valuenow</c>, as written, as the web reads it.</summary>
    private static readonly HashSet<string> RangeRoles = ["slider", "spinbutton", "progressbar", "meter", "scrollbar"];

    /// <summary>Roles whose read-only state is their <c>aria-readonly</c>, as the web reads it.</summary>
    private static readonly HashSet<string> AriaReadonlyRoles =
    [
        "checkbox",
        "combobox",
        "grid",
        "gridcell",
        "listbox",
        "radiogroup",
        "slider",
        "spinbutton",
        "textbox",
        "searchbox",
        "columnheader",
        "rowheader",
        "switch",
        "treegrid",
    ];

    /// <summary>Roles whose level is their <c>aria-level</c>, as the web reads it; a heading element's comes from its tag.</summary>
    private static readonly HashSet<string> LevelRoles = ["heading", "listitem", "row", "treeitem"];

    /// <summary>The states read straight from Chromium's properties.</summary>
    private static readonly HashSet<string> AxStates =
    [
        "checked",
        "pressed",
        "disabled",
        "expanded",
        "selected",
        "focused",
    ];

    /// <summary>
    /// The roles an <c>aria-checked</c> gives a checked state, read from the DOM for an element the tree leaves out. The same list as
    /// <c>CHECKED_ROLES</c> in <c>in-page/node-ops.ts</c> and in <c>@e2e-dev/core</c>'s <c>internal/roles.ts</c>, which
    /// <c>@e2e-dev/core/engine</c> does not export: a change belongs in all three.
    /// </summary>
    private static readonly HashSet<string> AriaCheckable =
    [
        "checkbox",
        "switch",
        "radio",
        "menuitemcheckbox",
        "menuitemradio",
        "option",
        "treeitem",
    ];

    /// <summary>The elements a <c>disabled</c> attribute disables.</summary>
    private static readonly HashSet<string> NativeControls =
    [
        "BUTTON",
        "INPUT",
        "SELECT",
        "TEXTAREA",
        "OPTION",
        "OPTGROUP",
        "FIELDSET",
    ];

    /// <summary>
    /// The roles an <c>aria-disabled</c> above an element reaches, as WAI-ARIA 1.2 and Playwright's <c>toBeDisabled</c> list them. The web
    /// engine's in-page copy is <c>ARIA_DISABLED_ROLES</c> in <c>packages/web/src/in-page/read-semantics.ts</c>.
    /// </summary>
    private static readonly HashSet<string> AriaDisabledRoles =
    [
        "application",
        "button",
        "composite",
        "gridcell",
        "group",
        "input",
        "link",
        "menuitem",
        "scrollbar",
        "separator",
        "tab",
        "checkbox",
        "columnheader",
        "combobox",
        "grid",
        "listbox",
        "menu",
        "menubar",
        "menuitemcheckbox",
        "menuitemradio",
        "option",
        "radio",
        "radiogroup",
        "row",
        "rowheader",
        "searchbox",
        "select",
        "slider",
        "spinbutton",
        "switch",
        "tablist",
        "textbox",
        "toolbar",
        "tree",
        "treegrid",
        "treeitem",
    ];

    /// <summary>
    /// The tags outside <c>NATIVE_CONTROLS</c> and table cells whose role, as the web engine's <c>tagRole</c> reads it, is one
    /// <see cref="AriaDisabledRoles"/> holds. A link needs an <c>href</c>.
    /// </summary>
    private static readonly Dictionary<string, string> TagWidgetRoles = new()
    {
        ["A"] = "link",
        ["TR"] = "row",
        ["HR"] = "separator",
        ["DETAILS"] = "group",
        ["ADDRESS"] = "group",
    };

    /// <summary>Upstream's <c>stringOf</c>: an <c>AXValue</c>'s value as text, as JavaScript's <c>String()</c> writes it.</summary>
    public static string? StringOf(AXValue? value) =>
        value?.Value switch
        {
            null => null,
            string text => text,
            bool flag => flag ? "true" : "false",
            long whole => whole.ToString(CultureInfo.InvariantCulture),
            double number => number.ToString("R", CultureInfo.InvariantCulture),
            var other => Convert.ToString(other, CultureInfo.InvariantCulture),
        };

    /// <summary>Whether the node hides from a person, and its subtree with it, as Chromium reports it. Upstream's <c>isHiddenSubtree</c>.</summary>
    public static bool IsHiddenSubtree(AXNode node) =>
        node.Ignored && node.IgnoredReasons?.Any(reason => HidingReasons.Contains(reason.Name)) == true;

    /// <summary>A focusable element with no role (a span with a tabindex) is a control of the app's own. Upstream's <c>isFocusable</c>.</summary>
    public static bool IsFocusable(AXNode node) => !node.Ignored && Property(node, "focusable") is true;

    /// <summary>An input or textarea: its value is the element's own, and its inner editor is not read as text. Upstream's <c>isTextField</c>.</summary>
    public static bool IsTextField(DomFacts? facts) => facts?.NodeName is "INPUT" or "TEXTAREA";

    /// <summary>An input drawn as a button: the value it shows is its text, as the web reads it. Upstream's <c>isButtonInput</c>.</summary>
    public static bool IsButtonInput(DomFacts? facts) =>
        facts?.NodeName == "INPUT" && InputType(facts) is "submit" or "button";

    /// <summary>Upstream's <c>isSecure</c>.</summary>
    public static bool IsSecure(DomFacts? facts) =>
        facts is not null && Snapshot.IsSecureField(facts.NodeName, facts.Attributes);

    /// <summary>Upstream's <c>isCheckable</c>.</summary>
    public static bool IsCheckable(DomFacts? facts) =>
        facts?.NodeName == "INPUT" && InputType(facts) is "checkbox" or "radio";

    /// <summary>Upstream's <c>roleOf</c>.</summary>
    public static FieldRole RoleOf(AXNode node, DomFacts? facts, ProjectionPolicy policy)
    {
        var chromium = StringOf(node.Role) ?? "";
        var mapped =
            ChromiumRoles.TryGetValue(chromium, out var known) ? known
            : chromium.Length > 0 && chromium[0] is >= 'A' and <= 'Z' ? "generic"
            : chromium;
        var generic = mapped == "generic" || GenericRoles.Contains(chromium);
        var role = policy.EditingHostRole && generic && IsEditingHost(facts) ? "textbox" : mapped;
        return new FieldRole(role, node.Ignored || (role != "textbox" && generic));
    }

    /// <summary>Reads an element's fields. <paramref name="node"/> is null for an element the accessibility tree leaves out. Upstream's <c>elementFields</c>.</summary>
    public static ElementFields ElementFields(AXNode? node, DomFacts? facts, string role, FieldContext context)
    {
        var testId = facts?.Attributes.GetValueOrDefault(context.TestIdAttribute.ToLowerInvariant());
        var inputPurpose = facts is null ? null : InputPurposeOf(facts);
        var level = LevelOf(role, facts);
        var value = ValueOf(node, facts, role, context.Policy);
        var attributes = facts is null ? [] : ShownAttributes(facts, context.Policy, context.BaseUrl);
        return new ElementFields
        {
            States = StatesOf(node, facts, role),
            TestId = testId,
            InputPurpose = inputPurpose,
            Level = level,
            Value = value,
            Attributes = attributes.Count == 0 ? null : attributes,
        };
    }

    private static object? Property(AXNode? node, string name) =>
        node?.Properties?.FirstOrDefault(entry => entry.Name == name)?.Value.Value;

    private static string InputType(DomFacts facts) =>
        facts.Attributes.GetValueOrDefault("type")?.ToLowerInvariant() ?? "";

    private static bool IsEditingHost(DomFacts? facts)
    {
        var editable = facts?.Attributes.GetValueOrDefault("contenteditable");
        return editable is not null && !string.Equals(editable, "false", StringComparison.OrdinalIgnoreCase);
    }

    private static string? InputPurposeOf(DomFacts facts)
    {
        var autocomplete = facts.Attributes.GetValueOrDefault("autocomplete")?.ToLowerInvariant();
        if (IsSecure(facts) || autocomplete is "current-password" or "new-password")
        {
            return "password";
        }

        return autocomplete is "username" or "one-time-code" ? autocomplete : null;
    }

    /// <summary>
    /// A heading element's level is its tag's, whatever its aria-level; an ARIA role's is its aria-level, as the web reads them (Chromium
    /// computes one for every treeitem, and a default for a role="heading" with none).
    /// </summary>
    private static int? LevelOf(string role, DomFacts? facts)
    {
        var name = facts?.NodeName ?? "";
        if (role == "heading" && name.Length == 2 && name[0] == 'H' && name[1] is >= '1' and <= '6')
        {
            return name[1] - '0';
        }

        var ariaLevel = ParseInt(facts?.Attributes.GetValueOrDefault("aria-level"));
        return LevelRoles.Contains(role) && ariaLevel >= 1 ? ariaLevel : null;
    }

    /// <summary>JavaScript's <c>Number.parseInt(text, 10)</c>: the leading integer, or null for none (<c>NaN</c>).</summary>
    private static int? ParseInt(string? text)
    {
        var match = LeadingInteger().Match(text ?? "");
        return
            match.Success
            && int.TryParse(
                match.Groups[1].Value,
                NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture,
                out var number
            )
            ? number
            : null;
    }

    [GeneratedRegex(
        @"^[\t\n\v\f\r \u00a0\u1680\u2000-\u200a\u2028\u2029\u202f\u205f\u3000\ufeff]*([+-]?[0-9]+)",
        RegexOptions.CultureInvariant,
        2000
    )]
    private static partial Regex LeadingInteger();

    /// <summary>
    /// Whether the element is read-only, as the web reads it: a native field by its <c>readonly</c> attribute, whatever Chromium reports for
    /// it (nothing for a select); then what Chromium reports; then a role that takes <c>aria-readonly</c> by that attribute. An editing
    /// host, and an element inside one, takes text: Chromium marks it <c>editable</c> and gives no read-only state. Null for anything else,
    /// which has no read-only state.
    /// </summary>
    private static bool? ReadOnlyOf(AXNode? node, DomFacts? facts, string role)
    {
        if (IsTextField(facts) || facts?.NodeName == "SELECT")
        {
            return facts!.Attributes.ContainsKey("readonly");
        }

        // What the element says of itself comes first: Chromium reports an editing host as not read-only whatever it says.
        var said = AriaReadonlyRoles.Contains(role)
            ? facts?.Attributes.GetValueOrDefault("aria-readonly")?.ToLowerInvariant()
            : null;
        if (said is not null)
        {
            return said == "true";
        }

        var reported = Property(node, "readonly");
        if (reported is not null)
        {
            return reported is true || reported is "true";
        }

        if (AriaReadonlyRoles.Contains(role))
        {
            return false;
        }

        return node?.Properties?.Any(entry => entry.Name == "editable") == true ? false : null;
    }

    /// <summary>
    /// A range widget's value as the web reads it. An ARIA value reads as written, since Chromium clamps aria-valuenow, drops
    /// aria-valuetext, and makes up a midpoint; a blank one is none. Without one, a native progress or meter element with a value attribute
    /// reads its <c>.value</c>, clamped to its range, which is what Chromium reports for it. A slider or spinbutton with no value reads as
    /// empty; any other range widget, an indeterminate progress element among them, has none.
    /// </summary>
    private static string? RangeValueOf(AXNode? node, DomFacts? facts, string role)
    {
        static string? Filled(string? value) => value is null || Snapshot.JsTrim(value) == "" ? null : value;
        var attributes = facts?.Attributes ?? new Dictionary<string, string>();
        var aria = Filled(attributes.GetValueOrDefault("aria-valuetext"))
            ?? Filled(attributes.GetValueOrDefault("aria-valuenow"));
        if (aria is not null)
        {
            return aria;
        }

        var native =
            facts?.NodeName is "PROGRESS" or "METER" && attributes.ContainsKey("value") ? StringOf(node?.Value) : null;
        return native ?? (role is "slider" or "spinbutton" ? "" : null);
    }

    /// <summary>
    /// The value of an editing host the tree leaves out, as the web reads it from <c>innerText</c>: a host with no box reads as its text
    /// content, one that is invisible as nothing. The zero-width no-break space an editor pads an empty line with is no text, and a lone
    /// newline is an empty editor.
    /// </summary>
    private static string HiddenEditorValue(DomFacts facts)
    {
        if (facts.Invisible)
        {
            return "";
        }

        var text = (facts.EditorText ?? "").Replace("\uFEFF", "", StringComparison.Ordinal);
        return text == "\n" ? "" : text;
    }

    private static string? ValueOf(AXNode? node, DomFacts? facts, string role, ProjectionPolicy policy)
    {
        // A select's value is what its chosen option submits, as `select.value` reads it; its options name the labels.
        if (facts?.NodeName == "SELECT")
        {
            return facts.SelectValue ?? "";
        }

        // A checkbox or radio submits its value attribute, `on` without one, whatever its state.
        if (IsCheckable(facts))
        {
            return policy.CheckableValue ? facts!.Attributes.GetValueOrDefault("value") ?? "on" : null;
        }

        if (IsSecure(facts))
        {
            return null;
        }

        // A field's value is the element's own, whatever role Chromium gives it (a date input is no textbox).
        if (IsTextField(facts))
        {
            return (facts!.NodeName == "INPUT" ? facts.InputValue : facts.TextValue) ?? "";
        }

        if (RangeRoles.Contains(role))
        {
            return RangeValueOf(node, facts, role);
        }

        // An option submits its value attribute, else its text, as option.value reads it.
        if (facts?.NodeName == "OPTION")
        {
            return facts.OptionValue ?? "";
        }

        // An editing host or an ARIA widget has no DOM value: its value is the one Chromium computes, for an editing host
        // with no role as for one with a textbox role. A combobox that only shows its choice (a div) has none, as on the
        // web; Chromium would echo its text.
        if (IsEditingHost(facts))
        {
            return node is null ? HiddenEditorValue(facts!) : StringOf(node.Value) ?? "";
        }

        if (ValueRoles.Contains(role) && role != "combobox")
        {
            return StringOf(node?.Value) ?? "";
        }

        return null;
    }

    /// <summary>
    /// A link as an observation shows it, as the web engine reduces it: origin and path, a query and a fragment only as <c>?…</c> and
    /// <c>#…</c> (they routinely carry tokens), and a scheme with no origin (<c>data:</c>, <c>javascript:</c>), whose path is a whole file
    /// or script, as <c>scheme:…</c>. A relative link resolves against the document's <c>&lt;base href&gt;</c>, else its URL. The web
    /// engine's own copy is <c>originAndPath</c> in <c>packages/web/src/in-page/read-semantics.ts</c>: a change to what either hides belongs
    /// in both. They differ in one place on purpose: this one shows a <c>file:</c> path, since an Electron app's own pages are local files.
    /// </summary>
    private static string OriginAndPath(string value, string? baseUrl)
    {
        static string Elided(bool query, bool fragment) => $"{(query ? "?…" : "")}{(fragment ? "#…" : "")}";
        var parsed = ParseUrl(value, baseUrl);
        if (parsed is { } url)
        {
            var rest = $"{url.Pathname}{Elided(url.HasSearch, url.HasHash)}";
            if (url.Protocol == "blob:")
            {
                var inner = ParseUrl(url.Pathname, null);
                return inner is not { Origin: not null } innerUrl
                    ? "blob:…"
                    : $"blob:{innerUrl.Origin}{innerUrl.Pathname}{Elided(url.HasSearch, url.HasHash)}";
            }

            if (url.Origin is not null)
            {
                return $"{url.Origin}{rest}";
            }

            // A local page's links are files beside it: the path says where one goes, as the web shows it.
            if (url.Protocol is "mailto:" or "tel:" or "file:")
            {
                return $"{url.Protocol}{(url.Protocol == "file:" ? "//" : "")}{rest}";
            }

            return $"{url.Protocol}…";
        }

        var beforeFragment = value.Split('#', 2);
        var path = beforeFragment[0].Split('?', 2);
        return $"{path[0]}{Elided(path.Length > 1 && path[1] != "", beforeFragment.Length > 1 && beforeFragment[1] != "")}";
    }

    /// <summary>The parts of a URL <see cref="OriginAndPath"/> reads, as the WHATWG <c>URL</c> gives them. .NET-only: <c>URL</c> has no counterpart in the BCL.</summary>
    private readonly record struct ParsedUrl(
        string Protocol,
        string? Origin,
        string Pathname,
        bool HasSearch,
        bool HasHash
    );

    /// <summary>
    /// Parses <paramref name="value"/> against <paramref name="baseUrl"/> as <c>new URL(value, base)</c> does, for the schemes a page links to;
    /// null where that throws. A scheme with no hierarchy (<c>mailto:</c>, <c>data:</c>, <c>javascript:</c>, <c>blob:</c>) keeps what follows
    /// it as the path. .NET-only.
    /// </summary>
    private static ParsedUrl? ParseUrl(string value, string? baseUrl)
    {
        // WHATWG's URL parser strips leading and trailing C0 controls and spaces, and removes every ASCII tab and line break, before it
        // reads the scheme.
        var text = value
            .Trim(Enumerable.Range(0, 0x21).Select(code => (char)code).ToArray())
            .Replace("\t", "", StringComparison.Ordinal)
            .Replace("\n", "", StringComparison.Ordinal)
            .Replace("\r", "", StringComparison.Ordinal);
        var scheme = SchemePrefix().Match(text);
        if (!scheme.Success)
        {
            // A relative reference resolves against a base that has a hierarchy only.
            if (
                baseUrl is null
                || !Uri.TryCreate(baseUrl, UriKind.Absolute, out var baseUri)
                || !IsSpecial(baseUri.Scheme)
                || !Uri.TryCreate(baseUri, text, out var resolved)
            )
            {
                return null;
            }

            return FromUri(resolved);
        }

        var name = scheme.Groups[1].Value.ToLowerInvariant();
        if (IsSpecial(name))
        {
            return Uri.TryCreate(text, UriKind.Absolute, out var absolute) ? FromUri(absolute) : null;
        }

        var after = text[(scheme.Length)..];
        var end = after.IndexOfAny(['?', '#']);
        var pathname = end < 0 ? after : after[..end];
        var tail = end < 0 ? "" : after[end..];
        var hash = tail.IndexOf('#', StringComparison.Ordinal);
        var search = hash < 0 ? tail : tail[..hash];
        return new ParsedUrl($"{name}:", null, pathname, search.Length > 1, hash >= 0 && tail.Length - hash > 1);
    }

    private static ParsedUrl? FromUri(Uri url)
    {
        var protocol = $"{url.Scheme}:";
        if (url.Scheme == "file")
        {
            return new ParsedUrl(protocol, null, url.AbsolutePath, url.Query.Length > 1, url.Fragment.Length > 1);
        }

        var host = url.IdnHost;
        if (url.HostNameType == UriHostNameType.IPv6 && !host.StartsWith('['))
        {
            host = $"[{host}]";
        }

        var origin =
            $"{url.Scheme}://{host}{(url.IsDefaultPort ? "" : $":{url.Port.ToString(CultureInfo.InvariantCulture)}")}";
        return new ParsedUrl(protocol, origin, url.AbsolutePath, url.Query.Length > 1, url.Fragment.Length > 1);
    }

    private static bool IsSpecial(string scheme) => scheme is "http" or "https" or "ws" or "wss" or "ftp" or "file";

    [GeneratedRegex(@"^([A-Za-z][A-Za-z0-9+.\-]*):", RegexOptions.CultureInvariant, 2000)]
    private static partial Regex SchemePrefix();

    /// <summary>
    /// The attributes a read shows. Whole, as the web engine keeps them: the harness redacts an attribute by whole values only, so a cut
    /// here could leave the start of a secret behind; it bounds what it renders after redaction.
    /// </summary>
    private static Dictionary<string, string> ShownAttributes(DomFacts facts, ProjectionPolicy policy, string? baseUrl)
    {
        var shown = new Dictionary<string, string>();
        var secure = IsSecure(facts);
        foreach (var (key, value) in facts.Attributes)
        {
            if (secure && key == "value")
            {
                continue;
            }

            if (
                policy.Attributes is not null
                && !policy.Attributes.Contains(key)
                && !key.StartsWith("aria-", StringComparison.Ordinal)
            )
            {
                continue;
            }

            shown[key] = policy.RedactHref && key == "href" ? OriginAndPath(value, baseUrl) : value;
        }

        return shown;
    }

    /// <summary>
    /// The role of an element the tree leaves out, as far as an inherited <c>aria-disabled</c> needs it: the first token of its <c>role</c>
    /// that names a WAI-ARIA role, else an editing host's textbox, else its tag's (a table cell's from its table). The tree's role for such
    /// an element is <c>generic</c>, which says nothing.
    /// </summary>
    private static string? DomRoleOf(DomFacts facts)
    {
        var explicitRole = Snapshot.ExplicitRoleOf(facts.Attributes);
        if (explicitRole is not null)
        {
            return explicitRole;
        }

        if (IsEditingHost(facts))
        {
            return "textbox";
        }

        if (facts.NodeName is "TD" or "TH")
        {
            return facts.CellRole?.Invoke();
        }

        if (facts.NodeName == "A" && !facts.Attributes.ContainsKey("href"))
        {
            return null;
        }

        return TagWidgetRoles.GetValueOrDefault(facts.NodeName);
    }

    private static Dictionary<string, bool> StatesOf(AXNode? node, DomFacts? facts, string role)
    {
        var states = new Dictionary<string, bool>();
        if (IsSecure(facts))
        {
            states["secure"] = true;
        }

        foreach (var entry in node?.Properties ?? [])
        {
            if (AxStates.Contains(entry.Name))
            {
                states[entry.Name] = entry.Value.Value is true || entry.Value.Value is "true";
            }
        }

        // An element the accessibility tree leaves out (a control with `hidden`) still has the state its own DOM gives it.
        if (node is null && facts is not null)
        {
            if (NativeControls.Contains(facts.NodeName))
            {
                states["disabled"] =
                    facts.Attributes.ContainsKey("disabled") || facts.InheritsDisabled || facts.AriaDisabled;
            }
            // Anything else has only the state aria-disabled gives it, as the web reads it: its own, whatever it is, and one
            // above it for a role it applies to (role="button", a link, a table row), not a heading or a plain container.
            else if (
                string.Equals(
                    facts.Attributes.GetValueOrDefault("aria-disabled"),
                    "true",
                    StringComparison.OrdinalIgnoreCase
                ) || (AriaDisabledRoles.Contains(DomRoleOf(facts) ?? "") && facts.AriaDisabled)
            )
            {
                states["disabled"] = true;
            }

            // A native option is selected by its own state, which the tree would have read had it kept the option.
            if (facts.NodeName == "OPTION")
            {
                states["selected"] = facts.Selected;
            }

            var checkedText = facts.Attributes.GetValueOrDefault("aria-checked")?.ToLowerInvariant();
            if (
                AriaCheckable.Contains(facts.Attributes.GetValueOrDefault("role")?.ToLowerInvariant() ?? "")
                && checkedText is not null
            )
            {
                states["checked"] = checkedText == "true";
            }
        }

        // A native checkbox or radio is checked by its own checked state, as check() and web() read it: Chromium's tree says
        // mixed for an indeterminate one, checked or not.
        if (facts is not null && IsCheckable(facts))
        {
            states["checked"] = facts.Checked;
        }

        var readOnly = ReadOnlyOf(node, facts, role);
        if (readOnly is not null)
        {
            states["readonly"] = readOnly.Value;
        }

        return states;
    }
}
