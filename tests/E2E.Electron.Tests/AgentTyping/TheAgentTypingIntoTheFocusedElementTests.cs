// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Electron.Tests.IntegrationLaunch;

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
    public async Task Types_into_a_text_field_an_editing_host_a_listbox_a_checkbox_or_a_button_and_refuses_a_read_only_field()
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
        Assert.Contains(Typed, await app.TypeIntoAsync(typing, Focus("box"), "b"));
        Assert.Contains(Refused, await app.TypeIntoAsync(typing, Focus("read-only"), "x"));
        Assert.Contains(Typed, await app.TypeIntoAsync(typing, Focus("editor"), "c"));
        Assert.Contains(Typed, await app.TypeIntoAsync(typing, Focus("list"), "d"));
        Assert.Contains(Typed, await app.TypeIntoAsync(typing, Focus("button"), "e"));

        await Expect.That(app.Screen.GetByRole("textbox", "Text")).ToHaveValueAsync("a");
        await Expect.That(app.Screen.Members<ElectronScreenMembers>().Locator("#editor")).ToHaveTextAsync("c");
        await Expect.That(app.Screen.GetByRole("status")).ToHaveTextAsync("abcde");
    }

    [Fact]
    public async Task Types_into_a_canvas_a_widget_that_handles_its_own_key_input_a_link_or_a_select_and_refuses_the_page()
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
        Assert.Contains(Typed, await app.TypeIntoAsync(typing, Focus("link"), "c"));
        Assert.Contains(Typed, await app.TypeIntoAsync(typing, Focus("svg-link"), "d"));
        Assert.Contains(Typed, await app.TypeIntoAsync(typing, Focus("pick"), "e"));
        Assert.Contains(
            Refused,
            await app.TypeIntoAsync(typing, "() => document.querySelector(':focus')?.blur()", "x")
        );

        await Expect.That(app.Screen.GetByRole("status")).ToHaveTextAsync("abcde");
    }

    [Fact]
    public async Task Replaces_the_text_of_a_field_whose_app_takes_Ctrl_A_for_itself_of_an_editor_that_keeps_its_text_outside_the_focused_textarea_and_of_a_field_in_a_frame_and_clears_no_field_the_shortcut_moves_focus_to()
    {
        var typing = new TypingAgent();
        await using var app = await AgentTypingApp.OpenAsync(
            """
            <title>Page</title>
                  <input id="name" aria-label="Name" value="old">
                  <div id="editor"><textarea id="keys" aria-label="Editor keys"></textarea><pre id="model">old text</pre></div>
                  <iframe srcdoc="<input value=old>"></iframe>
                  <input id="search" aria-label="Search" value="query">
                  <input id="draft" aria-label="Draft" value="Keep this draft">
                  <script>
                    const all = (event) => (event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 'a';
                    document.addEventListener('keydown', (event) => { if (all(event)) event.preventDefault(); });
                    const keys = document.getElementById('keys');
                    const model = document.getElementById('model');
                    let selected = false;
                    keys.addEventListener('keydown', (event) => {
                      if (all(event)) selected = true;
                      else if (event.key === 'Delete' && selected) { model.textContent = ''; selected = false; }
                    });
                    keys.addEventListener('input', () => { model.textContent += keys.value; keys.value = ''; selected = false; });
                    document.getElementById('search').addEventListener('keydown', (event) => { if (all(event)) document.getElementById('draft').focus(); });
                  </script>
            """,
            typing.Model
        );
        const string framed = "() => document.querySelector('iframe')?.contentDocument?.querySelector('input')?.value";
        var members = app.Screen.Members<ElectronScreenMembers>();
        async Task<string?> FramedValueAsync()
        {
            var value = await members.EvaluateAsync(framed, null);
            return value?.ToString();
        }

        await DomReads.PollUntilAsync(() => FramedValueAsync(), value => value == "old");

        Assert.Contains(Typed, await app.TypeIntoAsync(typing, Focus("name"), "new", replace: true));
        Assert.Contains(Typed, await app.TypeIntoAsync(typing, Focus("keys"), "new", replace: true));
        Assert.Contains(
            Typed,
            await app.TypeIntoAsync(
                typing,
                "() => document.querySelector('iframe')?.contentDocument?.querySelector('input')?.focus()",
                "new",
                replace: true
            )
        );
        Assert.Contains("ACTION_FAILED", await app.TypeIntoAsync(typing, Focus("search"), "new", replace: true));

        await Expect.That(app.Screen.GetByRole("textbox", "Name")).ToHaveValueAsync("new");
        await Expect.That(members.Locator("#model")).ToHaveTextAsync("new");
        Assert.Equal("new", await FramedValueAsync());
        await Expect.That(app.Screen.GetByRole("textbox", "Draft")).ToHaveValueAsync("Keep this draft");
    }
}
