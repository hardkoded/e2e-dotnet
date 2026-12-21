// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using static E2E.NUnit.Tests.Helpers;

namespace E2E.NUnit.Tests.Keyboard;

/// <summary>
/// <c>test.describe('page keyboard')</c> of upstream's <c>apps/testbed/tests/keyboard.e2e.ts</c> (Playwright's <c>page-keyboard.spec.ts</c>).
/// <c>PressSequentiallyAsync</c> stands for <c>page.type(selector, text)</c>, and an element press of a key <c>Locator.PressAsync</c> does
/// not name (a code like <c>Digit5</c>) is a focus and a keyboard press. Not ported, as upstream: should expose keyIdentifier in webkit (WebKit only); should
/// dispatch insertText after context menu was opened (<c>mouse.down</c> presses only the primary button);
/// should type after context menu was opened (<c>mouse.down</c> presses only the primary button).
/// </summary>
public sealed class PageKeyboardTests : PlaywrightTest
{
    /// <summary>Records the last keydown in <c>window.lastEvent</c>, Playwright's <c>captureLastKeydown</c>.</summary>
    private const string CaptureLastKeydown = """
        () => {
          const lastEvent = { repeat: false, location: -1, code: '', key: '', metaKey: false, keyIdentifier: 'unsupported' };
          window.lastEvent = lastEvent;
          document.addEventListener('keydown', (e) => {
            lastEvent.repeat = e.repeat;
            lastEvent.location = e.location;
            lastEvent.key = e.key;
            lastEvent.code = e.code;
            lastEvent.metaKey = e.metaKey;
            lastEvent.keyIdentifier = 'keyIdentifier' in e && typeof e.keyIdentifier === 'string' && e.keyIdentifier;
          }, true);
        }
        """;

    private static readonly bool IsMac = OperatingSystem.IsMacOS();

    private async Task<string> TextareaValueAsync() =>
        (await WebContext.EvaluateAsync<string>("() => document.querySelector('textarea').value"))!;

    private async Task<string> ResultAsync() => (await WebContext.EvaluateAsync<string>("getResult()"))!;

    private static string Lines(params string[] lines) => string.Join('\n', lines);

    [Test]
    public async Task Should_type_into_a_textarea()
    {
        await WebContext.GotoAsync("/empty.html");
        await WebContext.EvaluateAsync<object>(
            "() => { const textarea = document.createElement('textarea'); document.body.appendChild(textarea); textarea.focus(); }"
        );
        const string text = "Hello world. I am the text that was typed!";
        await WebContext.Keyboard.TypeAsync(text);
        Assert.That(await TextareaValueAsync(), Is.EqualTo(text));
    }

    [Test]
    public async Task Should_move_with_the_arrow_keys()
    {
        await WebContext.GotoAsync("/input/textarea.html");
        await WebContext.Locator("textarea").PressSequentiallyAsync("Hello World!");
        Assert.That(await TextareaValueAsync(), Is.EqualTo("Hello World!"));
        for (var i = 0; i < "World!".Length; i++)
        {
            await WebContext.Keyboard.PressAsync("ArrowLeft");
        }

        await WebContext.Keyboard.TypeAsync("inserted ");
        Assert.That(await TextareaValueAsync(), Is.EqualTo("Hello inserted World!"));
        await WebContext.Keyboard.DownAsync("Shift");
        for (var i = 0; i < "inserted ".Length; i++)
        {
            await WebContext.Keyboard.PressAsync("ArrowLeft");
        }

        await WebContext.Keyboard.UpAsync("Shift");
        await WebContext.Keyboard.PressAsync("Backspace");
        Assert.That(await TextareaValueAsync(), Is.EqualTo("Hello World!"));
    }

    [Test]
    public async Task Should_send_a_character_with_ElementHandle_press()
    {
        await WebContext.GotoAsync("/input/textarea.html");
        var textarea = WebContext.Locator("textarea");
        await textarea.PressAsync("a");
        Assert.That(await TextareaValueAsync(), Is.EqualTo("a"));

        await WebContext.EvaluateAsync<object>(
            "() => window.addEventListener('keydown', (e) => e.preventDefault(), true)"
        );

        await textarea.PressAsync("b");
        Assert.That(await TextareaValueAsync(), Is.EqualTo("a"));
    }

    [Test]
    public async Task Should_send_a_character_with_insertText()
    {
        await WebContext.GotoAsync("/input/textarea.html");
        await WebContext.Locator("textarea").FocusAsync();
        var keyboard = (WebKeyboard)Screen.Keyboard;
        await keyboard.InsertTextAsync("嗨");
        Assert.That(await TextareaValueAsync(), Is.EqualTo("嗨"));
        await WebContext.EvaluateAsync<object>(
            "() => window.addEventListener('keydown', (e) => e.preventDefault(), true)"
        );
        await keyboard.InsertTextAsync("a");
        Assert.That(await TextareaValueAsync(), Is.EqualTo("嗨a"));
    }

    [Test]
    public async Task InsertText_should_only_emit_input_event()
    {
        await WebContext.GotoAsync("/input/textarea.html");
        await WebContext.Locator("textarea").FocusAsync();
        await WebContext.EvaluateAsync<object>(
            """
            () => {
              window.events = [];
              for (const type of ['keydown', 'keyup', 'keypress', 'input'])
                document.addEventListener(type, (e) => window.events.push(e.type));
            }
            """
        );
        await ((WebKeyboard)Screen.Keyboard).InsertTextAsync("hello world");
        Assert.That(await WebContext.EvaluateAsync<string[]>("events"), Is.EqualTo(new[] { "input" }));
    }

    [Test]
    public async Task Should_not_type_text_with_Alt_modifier()
    {
        await WebContext.GotoAsync(Content("<input><textarea></textarea><div contenteditable></div>"));
        foreach (
            var locator in new[]
            {
                WebContext.Locator("input"),
                WebContext.Locator("textarea"),
                WebContext.Locator("div"),
            }
        )
        {
            await locator.FocusAsync();
            await WebContext.Keyboard.PressAsync("Alt+KeyA");
            await WebContext.Keyboard.PressAsync("Alt+Digit1");
            await WebContext.Keyboard.PressAsync("Alt+Shift+KeyA");
            await WebContext.Keyboard.DownAsync("Alt");
            await WebContext.Keyboard.PressAsync("b");
            await WebContext.Keyboard.UpAsync("Alt");
            await locator.PressAsync("c");
        }

        await Expect.That(WebContext.Locator("input")).ToHaveValueAsync("c");
        await Expect.That(WebContext.Locator("textarea")).ToHaveValueAsync("c");
        await Expect.That(WebContext.Locator("div")).ToHaveTextAsync("c");
    }

    [Test]
    public async Task Should_emit_keydown_keypress_textInput_and_input_when_typing_a_character()
    {
        await WebContext.GotoAsync(Content("<input>"));
        await WebContext.EvaluateAsync<object>(
            """
            () => {
              window.events = [];
              for (const type of ['keydown', 'keypress', 'textInput', 'input', 'keyup'])
                document.querySelector('input').addEventListener(type, () => window.events.push(type));
            }
            """
        );
        await WebContext.Locator("input").FocusAsync();
        await WebContext.Keyboard.PressAsync("f");
        Assert.That(
            await WebContext.EvaluateAsync<string[]>("events"),
            Is.EqualTo(new[] { "keydown", "keypress", "textInput", "input", "keyup" })
        );
    }

    [Test]
    public async Task Should_dispatch_key_events_in_separate_tasks()
    {
        await WebContext.GotoAsync(Content("<input>"));
        await WebContext.EvaluateAsync<object>(
            """
            () => {
              window.log = [];
              const input = document.querySelector('input');
              for (const type of ['keydown', 'keypress'])
                input.addEventListener(type, () => { window.log.push(type); queueMicrotask(() => window.log.push('microtask-' + type)); });
              input.focus();
            }
            """
        );
        await WebContext.Keyboard.PressAsync("a");
        Assert.That(
            await WebContext.EvaluateAsync<string[]>("log"),
            Is.EqualTo(new[] { "keydown", "microtask-keydown", "keypress", "microtask-keypress" })
        );
    }

    [Test]
    public async Task Should_report_shiftKey()
    {
        await WebContext.GotoAsync("/input/keyboard.html");
        var keyboard = WebContext.Keyboard;
        foreach (var modifierKey in new[] { "Shift", "Alt", "Control" })
        {
            await keyboard.DownAsync(modifierKey);
            Assert.That(
                await ResultAsync(),
                Is.EqualTo("Keydown: " + modifierKey + " " + modifierKey + "Left LEFT [" + modifierKey + "]")
            );
            await keyboard.DownAsync("!");
            if (modifierKey == "Shift")
            {
                Assert.That(
                    await ResultAsync(),
                    Is.EqualTo(
                        "Keydown: ! Digit1 STANDARD ["
                            + modifierKey
                            + "]\nKeypress: ! Digit1 STANDARD 33 ["
                            + modifierKey
                            + "]"
                    )
                );
            }
            else
            {
                Assert.That(await ResultAsync(), Is.EqualTo("Keydown: ! Digit1 STANDARD [" + modifierKey + "]"));
            }

            await keyboard.UpAsync("!");
            Assert.That(await ResultAsync(), Is.EqualTo("Keyup: ! Digit1 STANDARD [" + modifierKey + "]"));
            await keyboard.UpAsync(modifierKey);
            Assert.That(await ResultAsync(), Is.EqualTo("Keyup: " + modifierKey + " " + modifierKey + "Left LEFT []"));
        }
    }

    [Test]
    public async Task Should_report_multiple_modifiers()
    {
        await WebContext.GotoAsync("/input/keyboard.html");
        var keyboard = WebContext.Keyboard;
        await keyboard.DownAsync("Control");
        Assert.That(await ResultAsync(), Is.EqualTo("Keydown: Control ControlLeft LEFT [Control]"));
        await keyboard.DownAsync("Alt");
        Assert.That(await ResultAsync(), Is.EqualTo("Keydown: Alt AltLeft LEFT [Alt Control]"));
        await keyboard.DownAsync(";");
        Assert.That(await ResultAsync(), Is.EqualTo("Keydown: ; Semicolon STANDARD [Alt Control]"));
        await keyboard.UpAsync(";");
        Assert.That(await ResultAsync(), Is.EqualTo("Keyup: ; Semicolon STANDARD [Alt Control]"));
        await keyboard.UpAsync("Control");
        Assert.That(await ResultAsync(), Is.EqualTo("Keyup: Control ControlLeft LEFT [Alt]"));
        await keyboard.UpAsync("Alt");
        Assert.That(await ResultAsync(), Is.EqualTo("Keyup: Alt AltLeft LEFT []"));
    }

    [Test]
    public async Task Should_send_proper_codes_while_typing()
    {
        await WebContext.GotoAsync("/input/keyboard.html");
        await WebContext.Keyboard.TypeAsync("!");
        Assert.That(
            await ResultAsync(),
            Is.EqualTo(
                Lines(
                    "Keydown: ! Digit1 STANDARD []",
                    "Keypress: ! Digit1 STANDARD 33 []",
                    "Keyup: ! Digit1 STANDARD []"
                )
            )
        );
        await WebContext.Keyboard.TypeAsync("^");
        Assert.That(
            await ResultAsync(),
            Is.EqualTo(
                Lines(
                    "Keydown: ^ Digit6 STANDARD []",
                    "Keypress: ^ Digit6 STANDARD 94 []",
                    "Keyup: ^ Digit6 STANDARD []"
                )
            )
        );
    }

    [Test]
    public async Task Should_send_proper_codes_while_typing_with_shift()
    {
        await WebContext.GotoAsync("/input/keyboard.html");
        var keyboard = WebContext.Keyboard;
        await keyboard.DownAsync("Shift");
        await WebContext.Keyboard.TypeAsync("~");
        Assert.That(
            await ResultAsync(),
            Is.EqualTo(
                Lines(
                    "Keydown: Shift ShiftLeft LEFT [Shift]",
                    "Keydown: ~ Backquote STANDARD [Shift]",
                    "Keypress: ~ Backquote STANDARD 126 [Shift]",
                    "Keyup: ~ Backquote STANDARD [Shift]"
                )
            )
        );
        await keyboard.UpAsync("Shift");
    }

    [Test]
    public async Task Should_not_type_canceled_events()
    {
        await WebContext.GotoAsync("/input/textarea.html");
        await WebContext.Locator("textarea").FocusAsync();
        await WebContext.EvaluateAsync<object>(
            """
            () => {
              window.addEventListener('keydown', (event) => {
                event.stopPropagation();
                event.stopImmediatePropagation();
                if (event.key === 'l')
                  event.preventDefault();
                if (event.key === 'o')
                  event.preventDefault();
              }, false);
            }
            """
        );
        await WebContext.Keyboard.TypeAsync("Hello World!");
        Assert.That(await TextareaValueAsync(), Is.EqualTo("He Wrd!"));
    }

    [Test]
    public async Task Should_press_plus()
    {
        await WebContext.GotoAsync("/input/keyboard.html");
        await WebContext.Keyboard.PressAsync("+");
        Assert.That(
            await ResultAsync(),
            Is.EqualTo(
                Lines("Keydown: + Equal STANDARD []", "Keypress: + Equal STANDARD 43 []", "Keyup: + Equal STANDARD []")
            )
        );
    }

    [Test]
    public async Task Should_press_shift_plus()
    {
        await WebContext.GotoAsync("/input/keyboard.html");
        await WebContext.Keyboard.PressAsync("Shift++");
        Assert.That(
            await ResultAsync(),
            Is.EqualTo(
                Lines(
                    "Keydown: Shift ShiftLeft LEFT [Shift]",
                    "Keydown: + Equal STANDARD [Shift]",
                    "Keypress: + Equal STANDARD 43 [Shift]",
                    "Keyup: + Equal STANDARD [Shift]",
                    "Keyup: Shift ShiftLeft LEFT []"
                )
            )
        );
    }

    [Test]
    public async Task Should_support_plus_separated_modifiers()
    {
        await WebContext.GotoAsync("/input/keyboard.html");
        await WebContext.Keyboard.PressAsync("Shift+~");
        Assert.That(
            await ResultAsync(),
            Is.EqualTo(
                Lines(
                    "Keydown: Shift ShiftLeft LEFT [Shift]",
                    "Keydown: ~ Backquote STANDARD [Shift]",
                    "Keypress: ~ Backquote STANDARD 126 [Shift]",
                    "Keyup: ~ Backquote STANDARD [Shift]",
                    "Keyup: Shift ShiftLeft LEFT []"
                )
            )
        );
    }

    [Test]
    public async Task Should_support_multiple_plus_separated_modifiers()
    {
        await WebContext.GotoAsync("/input/keyboard.html");
        await WebContext.Keyboard.PressAsync("Control+Shift+~");
        Assert.That(
            await ResultAsync(),
            Is.EqualTo(
                Lines(
                    "Keydown: Control ControlLeft LEFT [Control]",
                    "Keydown: Shift ShiftLeft LEFT [Control Shift]",
                    "Keydown: ~ Backquote STANDARD [Control Shift]",
                    "Keyup: ~ Backquote STANDARD [Control Shift]",
                    "Keyup: Shift ShiftLeft LEFT [Control]",
                    "Keyup: Control ControlLeft LEFT []"
                )
            )
        );
    }

    [Test]
    public async Task Should_shift_raw_codes()
    {
        await WebContext.GotoAsync("/input/keyboard.html");
        await WebContext.Keyboard.PressAsync("Shift+Digit3");
        Assert.That(
            await ResultAsync(),
            Is.EqualTo(
                Lines(
                    "Keydown: Shift ShiftLeft LEFT [Shift]",
                    "Keydown: # Digit3 STANDARD [Shift]",
                    "Keypress: # Digit3 STANDARD 35 [Shift]",
                    "Keyup: # Digit3 STANDARD [Shift]",
                    "Keyup: Shift ShiftLeft LEFT []"
                )
            )
        );
    }

    [Test]
    public async Task Should_specify_repeat_property()
    {
        await WebContext.GotoAsync("/input/textarea.html");
        await WebContext.Locator("textarea").FocusAsync();
        await WebContext.EvaluateAsync<object>(CaptureLastKeydown);
        await WebContext.Keyboard.DownAsync("a");
        Assert.That(await WebContext.EvaluateAsync<bool>("lastEvent.repeat"), Is.False);
        await WebContext.Keyboard.PressAsync("a");
        Assert.That(await WebContext.EvaluateAsync<bool>("lastEvent.repeat"), Is.True);

        await WebContext.Keyboard.DownAsync("b");
        Assert.That(await WebContext.EvaluateAsync<bool>("lastEvent.repeat"), Is.False);
        await WebContext.Keyboard.DownAsync("b");
        Assert.That(await WebContext.EvaluateAsync<bool>("lastEvent.repeat"), Is.True);

        await WebContext.Keyboard.UpAsync("a");
        await WebContext.Keyboard.DownAsync("a");
        Assert.That(await WebContext.EvaluateAsync<bool>("lastEvent.repeat"), Is.False);
    }

    [Test]
    public async Task Should_type_all_kinds_of_characters()
    {
        await WebContext.GotoAsync("/input/textarea.html");
        await WebContext.Locator("textarea").FocusAsync();
        const string text = "This text goes onto two lines.\nThis character is 嗨.";
        await WebContext.Keyboard.TypeAsync(text);
        Assert.That(await TextareaValueAsync(), Is.EqualTo(text));
    }

    /// <summary>Reads <c>lastEvent</c>'s location, key, and code and checks them together, Playwright's three <c>expect.soft</c> calls.</summary>
    private async Task ExpectLastKeydownAsync(int location, string key, string code)
    {
        var actualLocation = await WebContext.EvaluateAsync<int>("lastEvent.location");
        var actualKey = await WebContext.EvaluateAsync<string>("lastEvent.key");
        var actualCode = await WebContext.EvaluateAsync<string>("lastEvent.code");
        Assert.Multiple(() =>
        {
            Assert.That(actualLocation, Is.EqualTo(location));
            Assert.That(actualKey, Is.EqualTo(key));
            Assert.That(actualCode, Is.EqualTo(code));
        });
    }

    [Test]
    public async Task Should_specify_location()
    {
        await WebContext.GotoAsync("/input/textarea.html");
        await WebContext.EvaluateAsync<object>(CaptureLastKeydown);
        var textarea = WebContext.Locator("textarea");

        await textarea.FocusAsync();
        await WebContext.Keyboard.PressAsync("Digit5");
        await ExpectLastKeydownAsync(0, "5", "Digit5");

        await textarea.FocusAsync();
        await WebContext.Keyboard.PressAsync("ControlLeft");
        await ExpectLastKeydownAsync(1, "Control", "ControlLeft");

        await textarea.FocusAsync();
        await WebContext.Keyboard.PressAsync("ControlRight");
        await ExpectLastKeydownAsync(2, "Control", "ControlRight");

        await textarea.FocusAsync();
        await WebContext.Keyboard.PressAsync("NumpadSubtract");
        await ExpectLastKeydownAsync(3, "-", "NumpadSubtract");
    }

    [Test]
    public async Task Should_specify_numpad_location_on_keyup()
    {
        await WebContext.GotoAsync("/input/keyboard.html");
        await WebContext.Keyboard.PressAsync("NumpadSubtract");
        Assert.That(
            await ResultAsync(),
            Is.EqualTo(
                Lines(
                    "Keydown: - NumpadSubtract NUMPAD []",
                    "Keypress: - NumpadSubtract NUMPAD 45 []",
                    "Keyup: - NumpadSubtract NUMPAD []"
                )
            )
        );
    }

    [Test]
    public async Task Should_press_NumpadDecimal_as_Delete()
    {
        await WebContext.GotoAsync(Content("<textarea></textarea>"));
        await WebContext.EvaluateAsync<object>(CaptureLastKeydown);
        var textarea = WebContext.Locator("textarea");

        await textarea.FocusAsync();
        await WebContext.Keyboard.PressAsync("NumpadDecimal");
        Assert.That(await WebContext.EvaluateAsync<string>("lastEvent.key"), Is.EqualTo("Delete"));
        Assert.That(await WebContext.EvaluateAsync<string>("lastEvent.code"), Is.EqualTo("NumpadDecimal"));
        Assert.That(await WebContext.EvaluateAsync<int>("lastEvent.location"), Is.EqualTo(3));
        await Expect.That(textarea).ToHaveValueAsync("");
    }

    [Test]
    public async Task Should_type_numpad_digits_with_Shift()
    {
        await WebContext.GotoAsync(Content("<textarea></textarea>"));
        var textarea = WebContext.Locator("textarea");
        await textarea.FocusAsync();
        await WebContext.Keyboard.PressAsync("Shift+Numpad1");
        await WebContext.Keyboard.PressAsync("Shift+NumpadDecimal");
        await WebContext.Keyboard.PressAsync("Shift+Numpad9");
        await Expect.That(textarea).ToHaveValueAsync("1.9");
    }

    [Test]
    public async Task Should_press_Enter()
    {
        await WebContext.GotoAsync(Content("<textarea></textarea>"));
        await WebContext.Locator("textarea").FocusAsync();
        await WebContext.EvaluateAsync<object>(CaptureLastKeydown);
        foreach (
            var (key, expectedKey, expectedCode) in new[]
            {
                ("Enter", "Enter", "Enter"),
                ("NumpadEnter", "Enter", "NumpadEnter"),
                ("\n", "Enter", "Enter"),
                ("\r", "Enter", "Enter"),
            }
        )
        {
            await WebContext.Keyboard.PressAsync(key);
            Assert.That(await WebContext.EvaluateAsync<string>("lastEvent.key"), Is.EqualTo(expectedKey));
            Assert.That(await WebContext.EvaluateAsync<string>("lastEvent.code"), Is.EqualTo(expectedCode));
            Assert.That(await TextareaValueAsync(), Is.EqualTo("\n"));
            await WebContext.EvaluateAsync<object>("() => { document.querySelector('textarea').value = ''; }");
        }
    }

    [Test]
    public async Task Should_press_audio_and_media_control_keys()
    {
        await WebContext.GotoAsync(Content("<input autofocus>"));
        await WebContext.Locator("input").FocusAsync();
        await WebContext.EvaluateAsync<object>(CaptureLastKeydown);
        foreach (
            var mediaKey in new[]
            {
                "AudioVolumeMute",
                "AudioVolumeDown",
                "AudioVolumeUp",
                "MediaTrackNext",
                "MediaTrackPrevious",
                "MediaPlayPause",
            }
        )
        {
            await WebContext.Keyboard.PressAsync(mediaKey);
            await ExpectLastKeydownAsync(0, mediaKey, mediaKey);
        }
    }

    [Test]
    public async Task Should_throw_on_unknown_keys_and_press_a_character_no_US_key_types()
    {
        await WebContext.GotoAsync("/empty.html");
        var keyboard = (WebKeyboard)Screen.Keyboard;
        var error = await Assert.CatchAsync<E2EException>(() => keyboard.PressAsync("NotARealKey"));
        Assert.That(error!.Message, Does.Contain("Unknown key"));
        Assert.That(error.Message, Does.Not.Contain("NotARealKey"));
        Assert.That(error.Code, Is.EqualTo("INVALID_ARGUMENT"));

        await WebContext.GotoAsync("/input/textarea.html");
        await WebContext.Locator("textarea").TapAsync();
        await keyboard.PressAsync("ё");
        await keyboard.PressAsync("😊");
        Assert.That(await TextareaValueAsync(), Is.EqualTo("ё😊"));
    }

    [Test]
    public async Task Should_type_emoji()
    {
        await WebContext.GotoAsync("/input/textarea.html");
        await WebContext.Locator("textarea").PressSequentiallyAsync("👹 Tokyo street Japan 🇯🇵");
        Assert.That(await TextareaValueAsync(), Is.EqualTo("👹 Tokyo street Japan 🇯🇵"));
    }

    [Test]
    public async Task Should_type_emoji_into_an_iframe()
    {
        await WebContext.GotoAsync("/empty.html");
        await WebContext.EvaluateAsync<object>(
            """
            () => new Promise((resolve) => {
              const frame = document.createElement('iframe');
              frame.id = 'emoji-test';
              frame.src = '/input/textarea.html';
              frame.onload = () => resolve();
              document.body.appendChild(frame);
            })
            """
        );
        await WebContext
            .FrameLocator("#emoji-test")
            .Locator("textarea")
            .PressSequentiallyAsync("👹 Tokyo street Japan 🇯🇵");
        Assert.That(
            await WebContext.EvaluateAsync<string>(
                "() => document.querySelector('#emoji-test').contentDocument.querySelector('textarea').value"
            ),
            Is.EqualTo("👹 Tokyo street Japan 🇯🇵")
        );
    }

    [Test]
    public async Task Should_handle_selectAll()
    {
        await WebContext.GotoAsync("/input/textarea.html");
        await WebContext.Locator("textarea").PressSequentiallyAsync("some text");
        await WebContext.Keyboard.DownAsync("ControlOrMeta");
        await WebContext.Keyboard.PressAsync("a");
        await WebContext.Keyboard.UpAsync("ControlOrMeta");
        await WebContext.Keyboard.PressAsync("Backspace");
        Assert.That(await TextareaValueAsync(), Is.EqualTo(""));
    }

    [Test]
    public async Task Pressing_Meta_should_not_result_in_any_text_insertion_on_any_platform()
    {
        await WebContext.GotoAsync(Content("<input type=\"text\" value=\"hello world\">"));
        var input = WebContext.Locator("input");
        await Expect.That(input).ToHaveValueAsync("hello world");
        await input.FocusAsync();
        await WebContext.Keyboard.PressAsync("Meta");
        await Expect.That(input).ToHaveValueAsync("hello world");
    }

    [Test]
    public async Task Should_be_able_to_prevent_selectAll()
    {
        await WebContext.GotoAsync("/input/textarea.html");
        await WebContext.Locator("textarea").PressSequentiallyAsync("some text");
        await WebContext.EvaluateAsync<object>(
            """
            () => {
              document.querySelector('textarea').addEventListener('keydown', (event) => {
                if (event.key === 'a' && (event.metaKey || event.ctrlKey))
                  event.preventDefault();
              }, false);
            }
            """
        );
        await WebContext.Keyboard.DownAsync("ControlOrMeta");
        await WebContext.Keyboard.PressAsync("a");
        await WebContext.Keyboard.UpAsync("ControlOrMeta");
        await WebContext.Keyboard.PressAsync("Backspace");
        Assert.That(await TextareaValueAsync(), Is.EqualTo("some tex"));
    }

    [Test]
    public async Task Should_support_MacOS_shortcuts()
    {
        Assume.That(IsMac, Is.True, "macOS only");
        await WebContext.GotoAsync("/input/textarea.html");
        await WebContext.Locator("textarea").PressSequentiallyAsync("some text");
        await WebContext.Keyboard.PressAsync("Shift+Control+Alt+KeyB");
        await WebContext.Keyboard.PressAsync("Backspace");
        Assert.That(await TextareaValueAsync(), Is.EqualTo("some "));
    }

    [Test]
    public async Task Should_press_the_meta_key()
    {
        await WebContext.GotoAsync("/empty.html");
        await WebContext.EvaluateAsync<object>(CaptureLastKeydown);
        await WebContext.Keyboard.PressAsync("Meta");
        var last = (await WebContext.EvaluateAsync<LastKeydown>("lastEvent"))!;
        Assert.That(last.Key, Is.EqualTo("Meta"));
        Assert.That(last.Code, Is.EqualTo("MetaLeft"));
        Assert.That(last.MetaKey, Is.True);
    }

    [Test]
    public async Task Should_work_with_keyboard_events_with_empty_html()
    {
        await WebContext.GotoAsync("/empty.html");
        await WebContext.EvaluateAsync<object>(CaptureLastKeydown);
        await WebContext.Keyboard.PressAsync("a");
        Assert.That(await WebContext.EvaluateAsync<string>("lastEvent.key"), Is.EqualTo("a"));
    }

    [Test]
    public async Task Should_work_after_a_cross_origin_navigation()
    {
        await WebContext.GotoAsync("/empty.html");
        await WebContext.GotoAsync($"{CROSS}/empty.html");
        await WebContext.EvaluateAsync<object>(CaptureLastKeydown);
        await WebContext.Keyboard.PressAsync("a");
        Assert.That(await WebContext.EvaluateAsync<string>("lastEvent.key"), Is.EqualTo("a"));
    }

    [Test]
    public async Task Should_scroll_with_PageDown()
    {
        await WebContext.GotoAsync("/input/scrollable.html");
        await WebContext.Locator("body").TapAsync();
        await WebContext.Keyboard.PressAsync("PageDown");
        await Expect.Poll(() => WebContext.EvaluateAsync<bool>("scrollY > 0")).ToBeAsync(true);
    }

    [Test]
    public async Task Should_move_around_the_selection_in_a_contenteditable()
    {
        await WebContext.GotoAsync(Content("<div contenteditable></div>"));
        await WebContext.Locator("div").FocusAsync();
        var modifier = IsMac ? "Alt" : "Control";
        await WebContext.Keyboard.TypeAsync("Hello World");
        await WebContext.Keyboard.DownAsync(modifier);
        await WebContext.Keyboard.DownAsync("Shift");
        await WebContext.Keyboard.PressAsync("ArrowLeft");
        await WebContext.Keyboard.UpAsync("Shift");
        await WebContext.Keyboard.UpAsync(modifier);
        Assert.That(
            await WebContext.EvaluateAsync<string>("() => window.getSelection().toString()"),
            Is.EqualTo("World")
        );
    }

    [Test]
    public async Task Should_move_to_the_start_of_the_document()
    {
        Assume.That(IsMac, Is.True, "macOS only");
        await WebContext.GotoAsync(Content("<div contenteditable></div>"));
        await WebContext.Locator("div").FocusAsync();
        await WebContext.Keyboard.TypeAsync("1\n2\n3\n");
        await WebContext.Keyboard.PressAsync("Shift+Meta+ArrowUp");
        Assert.That(
            await WebContext.EvaluateAsync<string>("() => window.getSelection().toString()"),
            Is.EqualTo("1\n2\n3\n")
        );
    }

    [Test]
    public async Task Should_dispatch_a_click_event_on_a_button_when_Space_gets_pressed()
    {
        await WebContext.GotoAsync(Content("<button type=\"button\">a11y</button>"));
        await WebContext.EvaluateAsync<object>(
            "() => { window.actual = { clicked: false }; document.querySelector('button').addEventListener('click', () => (window.actual.clicked = true)); }"
        );
        await WebContext.Locator("button").FocusAsync();
        await WebContext.Keyboard.PressAsync("Space");
        Assert.That(await WebContext.EvaluateAsync<bool>("actual.clicked"), Is.True);
    }

    [Test]
    public async Task Should_dispatch_a_click_event_on_a_button_when_Enter_gets_pressed()
    {
        await WebContext.GotoAsync(Content("<button type=\"button\">a11y</button>"));
        await WebContext.EvaluateAsync<object>(
            "() => { window.actual = { clicked: false }; document.querySelector('button').addEventListener('click', () => (window.actual.clicked = true)); }"
        );
        await WebContext.Locator("button").FocusAsync();
        await WebContext.Keyboard.PressAsync("Enter");
        Assert.That(await WebContext.EvaluateAsync<bool>("actual.clicked"), Is.True);
    }

    [Test]
    public async Task Should_support_simple_copy_pasting()
    {
        await WebContext.GotoAsync(Content("<div contenteditable>123</div>"));
        await WebContext.Locator("div").FocusAsync();
        await WebContext.Keyboard.PressAsync("ControlOrMeta+KeyA");
        await WebContext.Keyboard.PressAsync("ControlOrMeta+KeyC");
        await WebContext.Keyboard.PressAsync("ControlOrMeta+KeyV");
        await WebContext.Keyboard.PressAsync("ControlOrMeta+KeyV");
        Assert.That(
            await WebContext.EvaluateAsync<string>("() => document.querySelector('div').textContent"),
            Is.EqualTo("123123")
        );
    }

    [Test]
    public async Task Should_support_simple_cut_pasting()
    {
        await WebContext.GotoAsync(Content("<div contenteditable>123</div>"));
        await WebContext.Locator("div").FocusAsync();
        await WebContext.Keyboard.PressAsync("ControlOrMeta+KeyA");
        await WebContext.Keyboard.PressAsync("ControlOrMeta+KeyX");
        await WebContext.Keyboard.PressAsync("ControlOrMeta+KeyV");
        await WebContext.Keyboard.PressAsync("ControlOrMeta+KeyV");
        Assert.That(
            await WebContext.EvaluateAsync<string>("() => document.querySelector('div').textContent"),
            Is.EqualTo("123123")
        );
    }

    [Test]
    public async Task Should_support_undo_redo()
    {
        await WebContext.GotoAsync(Content("<div contenteditable></div>"));
        var div = WebContext.Locator("div");
        await Expect.That(div).ToHaveTextAsync("");
        await div.PressSequentiallyAsync("123");
        await Expect.That(div).ToHaveTextAsync("123");
        await WebContext.Keyboard.PressAsync("ControlOrMeta+KeyZ");
        await Expect.That(div).ToHaveTextAsync("");
        await WebContext.Keyboard.PressAsync("Shift+ControlOrMeta+KeyZ");
        await Expect.That(div).ToHaveTextAsync("123");
    }

    /// <summary>A page with a <c>shadow-element</c> whose shadow root holds <paramref name="editors"/>, for the typing-in-shadow-dom tests.</summary>
    private static string ShadowElementPage(string editors) =>
        $$"""
            <html>
              <body>
                <shadow-element></shadow-element>
                <script>
                  customElements.define('shadow-element', class extends HTMLElement {
                    constructor() {
                      super();
                      this.attachShadow({ mode: 'open' });
                    }

                    connectedCallback() {
                      this.shadowRoot.innerHTML = `
                        <style>
                          .editor { padding: 1rem; margin: 1rem; border: 1px solid #ccc; }
                        </style>
                        {{editors}}
                      `;
                    }
                  });
                </script>
              </body>
            </html>
            """;

    [Test]
    public async Task Should_type_repeatedly_in_contenteditable_in_shadow_dom()
    {
        await WebContext.GotoAsync(
            Content(
                ShadowElementPage(
                    """
                    <div class=editor contenteditable id=foo></div>
                    <hr>
                    <section>
                      <div class=editor contenteditable id=bar></div>
                    </section>
                    """
                )
            )
        );

        var editor = WebContext.Locator("shadow-element > .editor").First();
        await editor.PressSequentiallyAsync("This is the first box.");

        var sectionEditor = WebContext.Locator("section .editor");
        await sectionEditor.PressSequentiallyAsync("This is the second box.");

        Assert.That(await editor.TextContentAsync(), Is.EqualTo("This is the first box."));
        Assert.That(await sectionEditor.TextContentAsync(), Is.EqualTo("This is the second box."));
    }

    [Test]
    public async Task Should_type_repeatedly_in_contenteditable_in_shadow_dom_with_nested_elements()
    {
        await WebContext.GotoAsync(
            Content(
                ShadowElementPage(
                    """
                    <div class=editor contenteditable id=foo><p>hello</p></div>
                    <hr>
                    <section>
                      <div class=editor contenteditable id=bar><p>world</p></div>
                    </section>
                    """
                )
            )
        );

        var editor = WebContext.Locator("shadow-element > .editor").First();
        await editor.PressSequentiallyAsync("This is the first box: ");

        var sectionEditor = WebContext.Locator("section .editor");
        await sectionEditor.PressSequentiallyAsync("This is the second box: ");

        Assert.That(await editor.TextContentAsync(), Is.EqualTo("This is the first box: hello"));
        Assert.That(await sectionEditor.TextContentAsync(), Is.EqualTo("This is the second box: world"));
    }

    [Test]
    public async Task Should_type_repeatedly_in_input_in_shadow_dom()
    {
        await WebContext.GotoAsync(
            Content(
                ShadowElementPage(
                    """
                    <input class=editor id=foo>
                    <hr>
                    <section>
                      <input class=editor id=bar>
                    </section>
                    """
                )
            )
        );

        var editor = WebContext.Locator("shadow-element > .editor").First();
        await editor.PressSequentiallyAsync("This is the first box.");

        var sectionEditor = WebContext.Locator("section .editor");
        await sectionEditor.PressSequentiallyAsync("This is the second box.");

        Assert.That(await editor.InputValueAsync(), Is.EqualTo("This is the first box."));
        Assert.That(await sectionEditor.InputValueAsync(), Is.EqualTo("This is the second box."));
    }

    [Test]
    public async Task Type_to_non_focusable_element_should_maintain_old_focus()
    {
        await WebContext.GotoAsync(
            Content(
                """
                <div id="focusable" tabindex="0">focusable div</div>
                <div id="non-focusable-and-non-editable">non-editable, non-focusable</div>
                """
            )
        );

        await WebContext.Locator("#focusable").FocusAsync();
        Assert.That(
            await WebContext.EvaluateAsync<string>("() => document.activeElement?.id"),
            Is.EqualTo("focusable")
        );
        await WebContext.Locator("#non-focusable-and-non-editable").PressSequentiallyAsync("foo");
        Assert.That(
            await WebContext.EvaluateAsync<string>("() => document.activeElement?.id"),
            Is.EqualTo("focusable")
        );
    }

    [Test]
    public async Task Should_have_correct_Keydown_Keyup_order_when_pressing_Escape_key()
    {
        await WebContext.GotoAsync("/input/keyboard.html");
        await WebContext.Keyboard.PressAsync("Escape");
        Assert.That(
            await ResultAsync(),
            Is.EqualTo(Lines("Keydown: Escape Escape STANDARD []", "Keyup: Escape Escape STANDARD []"))
        );
    }

    [Test]
    public async Task Should_close_dialog_on_Escape_key_press_in_contenteditable()
    {
        await WebContext.GotoAsync(
            Content(
                """
                <dialog>
                  <div contenteditable>Edit Me</div>
                </dialog>
                """
            )
        );
        var widget = WebContext.Locator("dialog [contenteditable]");
        await WebContext.EvaluateAsync<object>("() => document.querySelector('dialog').showModal()");
        await Expect
            .Poll(() => WebContext.EvaluateAsync<bool>("() => document.querySelector('dialog').open"))
            .ToBeAsync(true);
        await Expect.That(widget).ToBeVisibleAsync();

        await widget.PressAsync("Escape");
        await Expect
            .Poll(() => WebContext.EvaluateAsync<bool>("() => document.querySelector('dialog').open"))
            .ToBeAsync(false);
        await Expect.That(widget).Not.ToBeVisibleAsync();
    }

    private sealed record LastKeydown(string Key, string Code, bool MetaKey);
}
