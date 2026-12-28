// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.MobileExperimental.Tests.Helpers;
using static E2E.MobileExperimental.Tests.Helpers.ScreenHelpers;
using ViewportSize = E2E.MobileExperimental.Core.ViewportSize;

namespace E2E.MobileExperimental.Tests.NodeAttributes;

/// <summary><c>describe('device node attributes')</c> of <c>packages/mobile-experimental/tests/unit/node-attributes.test.ts</c>.</summary>
public sealed class DeviceNodeAttributesTests
{
    private static Node Field(string role) =>
        new(role)
        {
            Label = "Name field",
            Identifier = "name-input",
            Placeholder = "Type your name",
            Editable = true,
        };

    [Fact]
    public void Reads_label_resource_id_class_and_placeholder_on_iOS() =>
        Expect(
            Field("TextField") with
            {
                Value = "Ada Lovelace",
            },
            ("label", "Name field"),
            ("resource-id", "name-input"),
            ("class", "TextField"),
            ("placeholder", "Type your name")
        );

    [Fact]
    public void Reads_the_content_description_as_label_and_content_desc_on_Android() =>
        Expect(
            Field("android.widget.EditText") with
            {
                Label = "Ada Lovelace",
                ContentDescription = "Name field",
            },
            ("label", "Name field"),
            ("resource-id", "name-input"),
            ("class", "android.widget.EditText"),
            ("content-desc", "Name field"),
            ("placeholder", "Type your name")
        );

    [Fact]
    public void Reads_a_text_as_the_label_on_Android_and_never_a_placeholder_or_an_empty_name()
    {
        Expect(
            new("android.widget.TextView") { Label = "Log in" },
            ("label", "Log in"),
            ("class", "android.widget.TextView")
        );
        Expect(
            new("android.widget.EditText") { Label = "Type your name", HintShowing = true },
            ("class", "android.widget.EditText")
        );
        var email = Attributes(
            new("android.widget.EditText")
            {
                Label = "",
                ContentDescription = "Email address",
                HintShowing = true,
            }
        )!;
        Assert.Equal("Email address", email["label"]);
        Assert.Equal("Email address", email["content-desc"]);
    }

    [Fact]
    public void Leaves_out_what_the_platform_did_not_report()
    {
        Expect(new("Other"), ("class", "Other"));
        Assert.Null(Attributes(new("")));
    }

    [Fact]
    public void Reads_content_desc_only_on_Android()
    {
        Expect(
            new("android.view.View") { ContentDescription = "Close" },
            ("label", "Close"),
            ("class", "android.view.View"),
            ("content-desc", "Close")
        );
        Expect(new("Button") { Label = "Done", ContentDescription = "Close" }, ("label", "Done"), ("class", "Button"));
    }

    private static IReadOnlyDictionary<string, string>? Attributes(Node node) =>
        Project([node], new ViewportSize(400, 800)).Roots[0].Attributes;

    private static void Expect(Node node, params (string Name, string Value)[] expected) =>
        Assert.Equal(
            expected.OrderBy(pair => pair.Name, StringComparer.Ordinal),
            Attributes(node)!
                .Select(pair => (Name: pair.Key, pair.Value))
                .OrderBy(pair => pair.Name, StringComparer.Ordinal)
        );
}
