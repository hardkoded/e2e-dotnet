// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using E2E.Engine;

namespace E2E.Tests.Expression;

/// <summary>
/// The port builds expressions through the locator API and describes them in its own format: a quoted value,
/// the kind "testid", and first() as nth(0).
/// "hints only a string test id, never a pattern source read as an id" is not ported: the port has no expression hints.
/// A fractional nth index cannot be written against the port's int parameter.
/// </summary>
public sealed class LocatorExpressionsTests
{
    private readonly Screen _screen = ScreenFixture.Create();

    [Fact]
    public void Builds_role_queries_with_name_and_states()
    {
        var query = _screen.GetByRole("button", "Save", new RoleOptions { Checked = true }).Query;
        Assert.Equal(
            ("role", "button", "\"Save\"", true, true),
            (query.Kind, query.Role, query.Value?.ToString(), query.Exact, query.Checked)
        );
        Assert.Null(query.Disabled);
    }

    [Fact]
    public void Rewrites_the_img_alias_to_the_image_role_before_the_expression_is_built()
    {
        Assert.Equal(
            _screen.GetByRole("image", "Logo").Query.Describe(),
            _screen.GetByRole("img", "Logo").Query.Describe()
        );
        Assert.Equal("image", _screen.GetByRole("img").Query.Role);
        Assert.Equal(_screen.GetByRole("image").Query.Describe(), _screen.GetByRole("img").Query.Describe());
    }

    [Fact]
    public void Carries_visible_true_on_every_query_kind_and_drops_the_default()
    {
        Assert.True(_screen.GetByRole("button", new RoleOptions { Visible = true }).Query.Visible);
        Assert.True(_screen.GetByText("Pro", new TextMatchOptions { Visible = true }).Query.Visible);
        Assert.True(_screen.GetByTestId("card", new TextMatchOptions { Visible = true }).Query.Visible);
        Assert.False(_screen.GetByRole("button", new RoleOptions { Visible = false }).Query.Visible);
        Assert.False(_screen.GetByLabel("Email").Query.Visible);
        Assert.False(_screen.GetByTestId("card").Query.Visible);
    }

    [Fact]
    public void Describes_a_visible_query_so_an_ambiguity_message_shows_the_predicate()
    {
        Assert.Equal(
            "getByText(\"Pro\", visible: true)",
            _screen.GetByText("Pro", new TextMatchOptions { Visible = true }).Query.Describe()
        );
        Assert.Equal(
            "getByRole(\"button\", \"Save\", visible: true)",
            _screen.GetByRole("button", "Save", new RoleOptions { Visible = true }).Query.Describe()
        );
    }

    [Fact]
    public void Describes_a_scoped_custom_node_after_its_scope()
    {
        var scope = _screen.GetByRole("row", "Ada").Query;
        Assert.Equal(
            "getByRole(\"row\", \"Ada\") >> custom(\"css\", \"td.price\")",
            new LocatorExpression
            {
                Kind = "custom",
                Type = "css",
                CustomValue = "td.price",
                Parent = scope,
            }.Describe()
        );
    }

    [Fact]
    public void Describes_a_browser_engines_selector_and_frame_nodes_as_the_calls_that_made_them()
    {
        var scope = _screen.GetByRole("row", "Ada").Query;
        Assert.Equal(
            "getByRole(\"row\", \"Ada\") >> locator(\"#save\")",
            WebLocators.SelectorNode("#save", scope).Describe()
        );
        var inner = _screen.GetByRole("button", "Pay").Query;
        Assert.Equal(
            "frameLocator(\"iframe#checkout\") >> getByRole(\"button\", \"Pay\")",
            WebLocators.FrameNode("iframe#checkout", inner).Describe()
        );
        // A value of another shape stays a custom node.
        Assert.Equal(
            "custom(\"selector\", {\"css\":\"a\"})",
            new LocatorExpression
            {
                Kind = "custom",
                Type = "selector",
                CustomValue = new CustomLocatorValue(new JsonObject { ["css"] = "a" }),
            }.Describe()
        );
    }

    [Fact]
    public void Redacts_each_string_of_a_custom_value_before_json_escapes_it()
    {
        string[] secrets = ["pa\"ss\\word-1234", "line\nbreak-secret-5678", "tab\tsecret\u0001-9012"];
        using var installed = ErrorRedaction.Install(text =>
            secrets.Aggregate(text, (redacted, secret) =>
                redacted.Replace(secret, "[REDACTED]", StringComparison.Ordinal)
            )
        );
        var shown = new LocatorExpression
        {
            Kind = "custom",
            Type = "selector",
            CustomValue = new CustomLocatorValue(
                new JsonObject
                {
                    ["css"] = secrets[0],
                    ["nested"] = new JsonArray(secrets[1], new JsonObject { [secrets[2]] = 1 }),
                }
            ),
        }.Describe();

        Assert.Equal(
            "custom(\"selector\", {\"css\":\"[REDACTED]\",\"nested\":[\"[REDACTED]\",{\"[REDACTED]\":1}]})",
            shown
        );
        // A string value escapes too: `locator()` shows it redacted.
        Assert.Equal(
            "locator(\"#[REDACTED]\")",
            new LocatorExpression
            {
                Kind = "custom",
                Type = "selector",
                CustomValue = "#" + secrets[0],
            }.Describe()
        );
    }

    /// <summary>
    /// Partial: upstream's test also shows a cycle, a BigInt, and a <c>toJSON</c> that throws or returns a fresh object each time, none of
    /// which a <see cref="JsonNode"/> can hold. The port keeps the depth part.
    /// </summary>
    [Fact]
    public void Partial_Shows_a_custom_value_json_cannot_hold_without_throwing()
    {
        JsonNode deep = System.Text.Json.Nodes.JsonValue.Create("bottom");
        for (var level = 0; level < 10_000; level++)
        {
            deep = new JsonArray(deep);
        }

        var shown = new LocatorExpression
        {
            Kind = "custom",
            Type = "thing",
            CustomValue = new CustomLocatorValue(deep),
        }.Describe();

        Assert.Contains("\"[Nested]\"", shown, StringComparison.Ordinal);
    }

    [Fact]
    public void Redacts_a_custom_value_before_it_cuts_it_short_so_no_part_of_a_secret_shows()
    {
        var secret = "tok_" + new string('s', 40);
        using var installed = ErrorRedaction.Install(text =>
            text.Replace(secret, "[REDACTED:token]", StringComparison.Ordinal)
        );
        // The secret straddles the cut: cut first, its head would no longer match the redactor.
        var value = new string('a', 180) + secret + new string('b', 100);
        var shown = new LocatorExpression
        {
            Kind = "custom",
            Type = "selector",
            CustomValue = value,
        }.Describe();

        Assert.Contains("[REDACTED:token]", shown, StringComparison.Ordinal);
        Assert.DoesNotContain("tok_", shown, StringComparison.Ordinal);
    }

    /// <summary>The port prints a role's name unprefixed and its states and level inside braces, so the expected strings use its own format.</summary>
    [Fact]
    public void Partial_Renders_level_states_and_exact_false_so_locators_that_differ_by_one_option_read_apart()
    {
        Assert.Equal(
            "getByRole(\"heading\", { level: 2 })",
            _screen.GetByRole("heading", new RoleOptions { Level = 2 }).Query.Describe()
        );
        Assert.Equal(
            "getByRole(\"checkbox\", \"Agree\", { checked: false })",
            _screen.GetByRole("checkbox", "Agree", new RoleOptions { Checked = false }).Query.Describe()
        );
        Assert.Equal(
            "getByRole(\"button\", \"Save\", exact: false, { disabled: false, pressed: true })",
            _screen
                .GetByRole(
                    "button",
                    "Save",
                    new RoleOptions
                    {
                        Exact = false,
                        Pressed = true,
                        Disabled = false,
                    }
                )
                .Query.Describe()
        );
        Assert.Equal(
            "getByText(\"Pro\", exact: false)",
            _screen.GetByText("Pro", new TextMatchOptions { Exact = false }).Query.Describe()
        );
        Assert.Equal(
            "getByText(/pro/i)",
            _screen
                .GetByText(new Regex("pro", RegexOptions.IgnoreCase), new TextMatchOptions { Exact = false })
                .Query.Describe()
        );
        Assert.Equal("getByRole(\"button\", \"Save\")", _screen.GetByRole("button", "Save").Query.Describe());
    }

    [Fact]
    public void Scopes_queries_under_a_parent_expression()
    {
        var scope = _screen.GetByTestId("card");
        var query = scope.GetByText("Pro").Query;
        Assert.Equal("text", query.Kind);
        Assert.Equal(scope.Query.Describe(), query.Parent?.Describe());
    }

    /// <summary>Partial: a fractional index cannot be written against the port's int parameter, and the error is an <see cref="ArgumentOutOfRangeException"/> with no message about a nonnegative integer asserted.</summary>
    [Fact]
    public void Rejects_a_negative_nth_index()
    {
        var source = _screen.GetByTestId("card");
        Assert.Throws<ArgumentOutOfRangeException>(() => source.Nth(-1));
        var first = source.Nth(0).Query;
        Assert.Equal(("index", 0), (first.Kind, first.Index));
    }

    [Fact]
    public void Regexp_text_queries_serialize_source_and_flags()
    {
        var value = _screen.GetByText(new Regex("pro", RegexOptions.IgnoreCase)).Query.Value;
        Assert.Equal("/pro/i", value?.ToString());
    }

    [Fact]
    public void Builds_a_test_id_query_from_a_string_or_a_regexp()
    {
        var card = _screen.GetByTestId("card").Query;
        Assert.Equal(("testid", "\"card\"", true), (card.Kind, card.Value?.ToString(), card.Exact));
        var total = _screen.GetByTestId(new Regex("^total-", RegexOptions.IgnoreCase)).Query;
        Assert.Equal(("testid", "/^total-/i"), (total.Kind, total.Value?.ToString()));
        Assert.Equal("getByTestId(/^total-/i)", total.Describe());
    }

    [Fact]
    public void DescribeExpression_renders_a_readable_chain()
    {
        Assert.Equal(
            "getByRole(\"listitem\").filter(hasText: \"Pro\").nth(0)",
            _screen.GetByRole("listitem").Filter("Pro").First().Query.Describe()
        );
    }

    [Fact]
    public void DescribeExpression_renders_a_has_filter_with_the_inner_locator_after_hasText_when_both_are_set()
    {
        var inner = _screen.GetByRole("button", "Remove");
        var source = _screen.GetByRole("listitem");
        Assert.Equal(
            "getByRole(\"listitem\").filter(has: getByRole(\"button\", \"Remove\"))",
            source.Filter(inner).Query.Describe()
        );
        Assert.Equal(
            "getByRole(\"listitem\").filter(hasText: \"Pro\", has: getByRole(\"button\", \"Remove\"))",
            source.Filter(hasText: "Pro", has: inner).Query.Describe()
        );
    }

    [Fact]
    public void DescribeExpression_renders_a_hasNot_filter_with_the_inner_locator_after_has_when_both_are_set()
    {
        var inner = _screen.GetByRole("button", "Remove");
        var source = _screen.GetByRole("listitem");
        Assert.Equal(
            "getByRole(\"listitem\").filter(hasNot: getByRole(\"button\", \"Remove\"))",
            source.Filter(hasNot: inner).Query.Describe()
        );
        Assert.Equal(
            "getByRole(\"listitem\").filter(hasText: \"Pro\", has: getByRole(\"button\", \"Remove\"), hasNot: getByRole(\"button\", \"Remove\"))",
            source.Filter(hasText: "Pro", has: inner, hasNot: inner).Query.Describe()
        );
    }

    [Fact]
    public void Rejects_empty_filters()
    {
        var source = _screen.GetByTestId("card");

        var error = Assert.Throws<TestException>(() => source.Filter());

        Assert.Equal("INVALID_LOCATOR", error.Code);
        Assert.Contains("hasText, hasNotText, has, and/or hasNot", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Lists_every_prefix_of_a_filtered_chain_innermost_first()
    {
        var baseQuery = _screen.GetByRole("listitem").Query;
        var first = new Locator(_screen, baseQuery).Filter("Order").Query;
        var second = new Locator(_screen, first).Filter(has: _screen.GetByRole("button")).Query;

        Assert.Equal([baseQuery, first, second], second.FilterSpine());
    }

    [Fact]
    public void Follows_an_index_step_between_filters()
    {
        var baseQuery = _screen.GetByRole("listitem").Query;
        var filtered = new Locator(_screen, baseQuery).Filter("Order").Query;
        var indexed = new Locator(_screen, filtered).First().Query;
        var chained = new Locator(_screen, indexed).Filter("1042").Query;

        Assert.Equal([baseQuery, filtered, indexed, chained], chained.FilterSpine());
    }

    [Fact]
    public void Filter_spine_is_empty_without_a_filter_step()
    {
        var baseLocator = _screen.GetByRole("listitem");

        Assert.Empty(baseLocator.Query.FilterSpine());
        Assert.Empty(baseLocator.Nth(0).Query.FilterSpine());
        Assert.Empty(_screen.GetByText("Pro").Query.FilterSpine());
    }

    [Fact]
    public void Filter_spine_is_empty_for_a_union_of_chains()
    {
        var baseLocator = _screen.GetByRole("listitem");
        var union = baseLocator.Filter("Order").Or(baseLocator);

        Assert.Empty(union.Query.FilterSpine());
    }

    [Fact]
    public void Treats_a_union_as_a_single_base_to_count_once_never_descending_into_its_sides()
    {
        var union = _screen.GetByRole("listitem").Or(_screen.GetByRole("button"));
        var filtered = union.Filter("Order").Query;

        Assert.Equal([union.Query, filtered], filtered.FilterSpine());
    }
}
