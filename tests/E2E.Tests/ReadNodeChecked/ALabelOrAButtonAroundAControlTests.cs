// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;

namespace E2E.Tests.ReadNodeChecked;

[Collection(BrowserCollection.Name)]
public sealed class ALabelOrAButtonAroundAControlTests(ChromiumPage chromium) : IClassFixture<ChromiumPage>
{
    private async Task<JsonElement> ReadAsync(string testId) =>
        await chromium
            .Page.GetByTestId(testId)
            .EvaluateAsync<JsonElement>(
                ReadSemantics.Function,
                new
                {
                    testIdAttribute = "data-testid",
                    secureFieldSelector = E2E.Engine.ReadNode.SecureFieldSelector,
                    mode = new { kind = "node" },
                }
            );

    private static void AssertNull(JsonElement node, string property)
    {
        Assert.Equal(JsonValueKind.Null, node.GetProperty(property).ValueKind);
    }

    private static void AssertBool(JsonElement node, string property, bool expected)
    {
        var actual = node.GetProperty(property).GetBoolean();
        Assert.True(actual.Equals(expected), $"{property} expected {expected} but was {actual}");
    }

    private static void AssertValue(JsonElement node, string property, string? expected)
    {
        var actual = node.GetProperty(property).GetString();
        Assert.Equal(expected, actual);
    }

    [Fact]
    public async Task Reads_a_nested_value_widget_before_its_enclosing_radio()
    {
        await chromium.Page.SetContentAsync(
            """
            <div role="radio" aria-checked="true" tabindex="0">
              Plan A <meter data-testid="usage" max="10" value="3"></meter>
              <span role="slider" aria-valuenow="5" data-testid="limit"></span>
              <span role="slider" aria-valuetext="" aria-valuenow="7" data-testid="blank-aria"></span>
              <span role="combobox" data-testid="country">Japan</span>
            </div>
            <button disabled><meter data-testid="capacity" max="10" value="6"></meter></button>
            """
        );
        foreach (
            var (testId, value) in new[] { ("usage", "3"), ("limit", "5"), ("blank-aria", "7"), ("country", "Japan") }
        )
        {
            var node = await ReadAsync(testId);
            Assert.True(node.GetProperty("checked").GetBoolean());
            AssertValue(node, "value", value);
        }

        var capacity = await ReadAsync("capacity");
        AssertBool(capacity, "disabled", true);
        AssertValue(capacity, "value", "6");
    }

    [Fact]
    public async Task Reads_the_value_and_states_of_the_control_it_stands_for_as_Playwrights_state_reads_retarget()
    {
        await chromium.Page.SetContentAsync(
            """
            <label data-testid="quantity">Quantity <input type="number" value="4" readonly></label>
            <label data-testid="gift"><input type="checkbox" checked disabled> Gift</label>
            <label data-testid="password">Password <input type="password" value="hunter2"></label>
            <button disabled><span data-testid="save">Save</span></button>
            <button role="checkbox"><span data-testid="flag">Flag question</span></button>
            <label>Plan <select><option>Any</option><option data-testid="sold-out" disabled>Sold out</option></select></label>
            <label><input type="checkbox" checked><span role="switch checkbox" aria-checked="false"><span data-testid="switch">Dark</span></span></label>
            <div role="switch" aria-checked="false" aria-disabled="true" tabindex="0"><span data-testid="bluetooth">Bluetooth</span></div>
            <label role="switch" aria-checked="true" data-testid="sms"><input type="checkbox" disabled hidden>SMS reminders</label>
            <label>Country <div role="combobox" tabindex="0" data-testid="country">Japan</div><input value="Other"></label>
            """
        );
        var quantity = await ReadAsync("quantity");
        AssertValue(quantity, "value", "4");
        AssertNull(quantity, "checked");
        AssertBool(quantity, "disabled", false);
        AssertBool(quantity, "readonly", true);
        Assert.False(await chromium.Page.GetByTestId("quantity").IsEditableAsync());
        var gift = await ReadAsync("gift");
        AssertValue(gift, "value", "on");
        Assert.True(gift.GetProperty("checked").GetBoolean());
        AssertBool(gift, "disabled", true);
        AssertBool(gift, "readonly", false);
        var password = await ReadAsync("password");
        AssertNull(password, "value");
        var save = await ReadAsync("save");
        AssertNull(save, "value");
        AssertNull(save, "checked");
        AssertBool(save, "disabled", true);
        AssertNull(save, "readonly");
        var flag = await ReadAsync("flag");
        AssertNull(flag, "value");
        Assert.False(flag.GetProperty("checked").GetBoolean());
        var soldOut = await ReadAsync("sold-out");
        AssertNull(soldOut, "value");
        AssertNull(soldOut, "checked");
        AssertBool(soldOut, "disabled", true);
        AssertNull(soldOut, "readonly");
        var bluetooth = await ReadAsync("bluetooth");
        AssertNull(bluetooth, "checked");
        AssertBool(bluetooth, "disabled", false);
        var sms = await ReadAsync("sms");
        AssertBool(sms, "checked", false);
        AssertBool(sms, "disabled", true);
        var switchNode = await ReadAsync("switch");
        Assert.True(switchNode.GetProperty("checked").GetBoolean());
        var country = await ReadAsync("country");
        AssertValue(country, "value", "Japan");

        // Playwright's state reads retarget to the control the element stands for.
        Assert.Equal("4", await chromium.Page.GetByTestId("quantity").InputValueAsync());
        Assert.True(await chromium.Page.GetByTestId("gift").IsCheckedAsync());
        Assert.True(await chromium.Page.GetByTestId("gift").IsDisabledAsync());
        Assert.True(await chromium.Page.GetByTestId("save").IsDisabledAsync());
        Assert.False(await chromium.Page.GetByTestId("flag").IsCheckedAsync());
        Assert.True(await chromium.Page.GetByTestId("sold-out").IsDisabledAsync());
        Assert.False(await chromium.Page.GetByTestId("sms").IsCheckedAsync());
        Assert.True(await chromium.Page.GetByTestId("sms").IsDisabledAsync());
    }

    [Fact]
    public async Task Reads_a_label_control_with_uppercase_password_attributes_as_secure()
    {
        await chromium.Page.SetContentAsync(
            """
            <label><span data-testid="upper-note">Note</span><input type="PASSWORD" value="hunter2"></label>
            <label><span data-testid="auto-note">Note</span><input value="hunter2" autocomplete="CURRENT-PASSWORD"></label>
            """
        );
        var upper = await ReadAsync("upper-note");
        AssertNull(upper, "value");
        var auto = await ReadAsync("auto-note");
        AssertNull(auto, "value");
    }
}
