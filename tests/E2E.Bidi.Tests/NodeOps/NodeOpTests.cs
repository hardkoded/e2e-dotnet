// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using Jint.Runtime;

namespace E2E.Bidi.Tests.NodeOps;

/// <summary>Ported from <c>describe('nodeOp')</c> in upstream's <c>packages/bidi/tests/unit/node-ops.test.ts</c>.</summary>
public sealed class NodeOpTests
{
    [Fact]
    public void Reads_aria_checked_on_the_first_token_of_a_role_list_in_any_case()
    {
        using var page = FakeDom.Open();
        page.Run(
            """
            globalThis.toggle = new FakeHTMLElement('DIV', doc);
            toggle.attributes.set('role', ' Switch checkbox');
            toggle.attributes.set('aria-checked', 'TRUE');
            """
        );
        Assert.Equal("true", page.Json("nodeOp(toggle, 'readChecked', [])"));
    }

    [Fact]
    public void Selects_the_option_there_after_a_focus_handler_reordered_them()
    {
        using var page = FakeDom.Open();
        page.Run(
            """
            globalThis.select = new FakeSelect(doc);
            select.options = [new FakeOption('A'), new FakeOption('B')];
            select.onFocus = () => {
              select.options = [new FakeOption('B'), new FakeOption('A')];
            };
            """
        );
        Assert.Equal("""{"ok":true}""", page.Json("nodeOp(select, 'selectOption', [{ label: 'B' }])"));
        Assert.Equal("0", page.Json("select.selectedIndex"));
    }

    [Fact]
    public void Selects_nothing_in_a_select_its_focus_handler_replaced()
    {
        using var page = FakeDom.Open();
        page.Run(
            """
            globalThis.select = new FakeSelect(doc);
            select.options = [new FakeOption('A')];
            select.onFocus = () => {
              select.isConnected = false;
            };
            """
        );
        var error = Assert.Throws<JavaScriptException>(() =>
            page.Run("nodeOp(select, 'selectOption', [{ label: 'A' }])")
        );
        Assert.Contains("detached", error.Message, StringComparison.Ordinal);
        Assert.Equal("-1", page.Json("select.selectedIndex"));
    }

    [Fact]
    public void Sets_no_value_on_an_input_its_focus_handler_replaced()
    {
        using var page = FakeDom.Open();
        page.Run(
            """
            globalThis.input = new FakeInput(doc);
            input.type = 'date';
            input.onFocus = () => {
              input.isConnected = false;
            };
            """
        );
        var error = Assert.Throws<JavaScriptException>(() => page.Run("nodeOp(input, 'setValue', ['2024-01-02'])"));
        Assert.Contains("detached", error.Message, StringComparison.Ordinal);
        Assert.Equal("\"\"", page.Json("input.value"));
    }

    [Fact]
    public void Focuses_the_editing_host_for_an_element_inside_it_and_selects_the_element_there()
    {
        using var page = FakeDom.Open();
        page.Run(
            """
            globalThis.host = new FakeHTMLElement('DIV', doc);
            host.isContentEditable = true;
            globalThis.span = new FakeHTMLElement('SPAN', doc);
            span.isContentEditable = true;
            span.focusable = false;
            span.parentElement = host;
            doc.selected = [host];
            """
        );
        Assert.Equal("true", page.Json("nodeOp(span, 'selectContents', [])"));
        Assert.Equal("true", page.Json("doc.activeElement === host"));
        Assert.Equal("true", page.Json("doc.selected.length === 1 && doc.selected[0] === span"));
    }
}
