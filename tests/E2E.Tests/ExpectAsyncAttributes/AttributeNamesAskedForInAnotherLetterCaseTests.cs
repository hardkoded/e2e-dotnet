// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.ExpectAsyncValue;

namespace E2E.Tests.ExpectAsyncAttributes;

public sealed class AttributeNamesAskedForInAnotherLetterCaseTests
{
    [Fact]
    public async Task Finds_an_attribute_the_engine_reports_in_lower_case_as_getAttribute_in_a_page_does()
    {
        var screen = ScreenFixture.Create(
            new SemanticNode(
                new NodeRef("node-1", ""),
                Role: "textbox",
                Attributes: new Dictionary<string, string>
                {
                    ["tabindex"] = "3",
                    ["readonly"] = "",
                    ["aria-label"] = "Coupon",
                }
            )
        );
        var locator = screen.GetByRole("textbox");

        Assert.Equal("3", await locator.GetAttributeAsync("tabIndex"));
        Assert.Equal("", await locator.GetAttributeAsync("readOnly"));
        await Expect.That(locator).ToHaveAttributeAsync("tabIndex", "3");
        await Expect.That(locator).ToHaveAttributeAsync("ARIA-LABEL", "Coupon");
        var error = await ToHaveValueTests.Fails("ASSERTION_FAILED", () =>
            Expect.That(locator).Not.ToHaveAttributeAsync("readOnly", TimeSpan.FromMilliseconds(50))
        );
        Assert.Contains("observed: attribute \"readOnly\" \"\"", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Keeps_a_name_the_engine_reports_in_mixed_case_to_that_spelling()
    {
        var screen = ScreenFixture.Create(
            new SemanticNode(
                new NodeRef("node-1", ""),
                Role: "image",
                Attributes: new Dictionary<string, string> { ["viewBox"] = "0 0 24 24" }
            )
        );
        var locator = screen.GetByRole("image");

        Assert.Equal("0 0 24 24", await locator.GetAttributeAsync("viewBox"));
        Assert.Null(await locator.GetAttributeAsync("viewbox"));
        await Expect.That(locator).Not.ToHaveAttributeAsync("VIEWBOX");
    }
}
