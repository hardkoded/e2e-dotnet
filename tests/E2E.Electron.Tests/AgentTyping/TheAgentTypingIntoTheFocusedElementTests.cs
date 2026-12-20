// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Electron.Tests.AgentTyping;

/// <summary>
/// Upstream's <c>describe('the agent typing into the focused element')</c> of <c>integration/agent-typing.test.ts</c>: where the agent's type
/// tool sends text when it names no field, into whatever holds keyboard focus, when that takes text. A scripted model calls the tool, and the
/// page shows which keys arrived.
/// </summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class TheAgentTypingIntoTheFocusedElementTests
{
    private const string Typed = "Typed into the focused field.";

    private const string Refused = "nothing that takes text has keyboard focus; tap the field first";

    private static string Focus(string id) => $"() => document.getElementById('{id}')?.focus()";

    [Fact]
    public async Task Types_into_a_field_focused_inside_an_open_or_a_closed_shadow_root()
    {
        var typing = new TypingAgent();
        await using var app = await AgentTypingApp.OpenAsync(
            AgentTypingApp.Showing(
                """
                <div id="open"></div><div id="closed"></div><script>
                      document.getElementById('open').attachShadow({ mode: 'open' }).innerHTML = '<input aria-label="Open">';
                      const closed = document.getElementById('closed').attachShadow({ mode: 'closed' });
                      closed.innerHTML = '<input aria-label="Closed">';
                      document.getElementById('closed').addEventListener('focus-field', () => closed.querySelector('input').focus());
                    </script>
                """
            ),
            typing.Model
        );

        Assert.Contains(
            Typed,
            await app.TypeIntoAsync(
                typing,
                "() => document.getElementById('open')?.shadowRoot?.querySelector('input')?.focus()",
                "a"
            )
        );
        Assert.Contains(
            Typed,
            await app.TypeIntoAsync(
                typing,
                "() => document.getElementById('closed')?.dispatchEvent(new Event('focus-field'))",
                "b"
            )
        );

        await Expect.That(app.Screen.GetByRole("textbox", "Open")).ToHaveValueAsync("a");
        await Expect.That(app.Screen.GetByRole("textbox", "Closed")).ToHaveValueAsync("b");
        await Expect.That(app.Screen.GetByRole("status")).ToHaveTextAsync("ab");
    }

    [Fact]
    public async Task Types_into_a_text_field_an_editing_host_or_a_listbox_and_refuses_a_checkbox_a_read_only_field_or_a_button()
    {
        var typing = new TypingAgent();
        await using var app = await AgentTypingApp.OpenAsync(
            AgentTypingApp.Showing(
                """

                      <input id="text" aria-label="Text">
                      <input id="box" type="checkbox" aria-label="Box">
                      <textarea id="read-only" readonly aria-label="Read-only"></textarea>
                      <div id="editor" contenteditable="true"></div>
                      <ul id="list" role="listbox" tabindex="0" aria-label="List"></ul>
                      <button id="button">Button</button>
                """
            ),
            typing.Model
        );

        Assert.Contains(Typed, await app.TypeIntoAsync(typing, Focus("text"), "a"));
        Assert.Contains(Refused, await app.TypeIntoAsync(typing, Focus("box"), "x"));
        Assert.Contains(Refused, await app.TypeIntoAsync(typing, Focus("read-only"), "x"));
        Assert.Contains(Typed, await app.TypeIntoAsync(typing, Focus("editor"), "b"));
        Assert.Contains(Typed, await app.TypeIntoAsync(typing, Focus("list"), "c"));
        Assert.Contains(Refused, await app.TypeIntoAsync(typing, Focus("button"), "x"));

        await Expect.That(app.Screen.GetByRole("textbox", "Text")).ToHaveValueAsync("a");
        await Expect.That(app.Screen.Members<ElectronScreenMembers>().Locator("#editor")).ToHaveTextAsync("b");
        await Expect.That(app.Screen.GetByRole("status")).ToHaveTextAsync("abc");
    }

    [Fact]
    public async Task Types_into_a_canvas_or_a_widget_that_handles_its_own_key_input_and_refuses_a_link_a_select_or_the_page()
    {
        var typing = new TypingAgent();
        await using var app = await AgentTypingApp.OpenAsync(
            AgentTypingApp.Showing(
                """

                      <canvas id="canvas" tabindex="0"></canvas>
                      <div id="widget" tabindex="0">Widget</div>
                      <a id="link" href="#x">Link</a>
                      <svg><a id="svg-link" href="#y"><text y="10">SVG link</text></a></svg>
                      <select id="pick"><option>A</option></select>
                """
            ),
            typing.Model
        );

        Assert.Contains(Typed, await app.TypeIntoAsync(typing, Focus("canvas"), "a"));
        Assert.Contains(Typed, await app.TypeIntoAsync(typing, Focus("widget"), "b"));
        Assert.Contains(Refused, await app.TypeIntoAsync(typing, Focus("link"), "x"));
        Assert.Contains(Refused, await app.TypeIntoAsync(typing, Focus("svg-link"), "x"));
        Assert.Contains(Refused, await app.TypeIntoAsync(typing, Focus("pick"), "x"));
        Assert.Contains(
            Refused,
            await app.TypeIntoAsync(typing, "() => document.querySelector(':focus')?.blur()", "x")
        );

        await Expect.That(app.Screen.GetByRole("status")).ToHaveTextAsync("ab");
    }
}
