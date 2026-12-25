// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E;
using E2E.Engine;

namespace E2E.Tests.Keyboard;

/// <summary>Held keyboard input through the actual browser fixture and native DOM events.</summary>
[Collection(BrowserCollection.Name)]
public sealed class HeldKeyboardInputTests
{
    private const string Page = """
        <!doctype html><html><body><h1 id="events"></h1>
        <script>
          for (const type of ['keydown', 'keyup']) document.addEventListener(type, event => {
            document.querySelector('#events').textContent += `${event.type}|${event.key}|${event.shiftKey}|${event.repeat};`;
          });
        </script></body></html>
        """;

    [Fact]
    public async Task Keeps_a_modifier_held_across_another_key_and_releases_it_for_later_input()
    {
        await AttemptAsync(async session =>
        {
            await session.Web().Keyboard.DownAsync("Shift");
            await session.Web().Keyboard.PressAsync("KeyB");
            await session.Web().Keyboard.UpAsync("Shift");
            await session.Web().Keyboard.PressAsync("KeyB");
            var events = await EventsAsync(session);
            Assert.Contains("keydown|B|true|false;", events, StringComparison.Ordinal);
            Assert.Contains("keyup|Shift|false|false;", events, StringComparison.Ordinal);
            Assert.Contains("keydown|b|false|false;", events, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task Marks_a_second_down_as_repeat_and_a_later_release_ends_the_held_sequence()
    {
        await AttemptAsync(async session =>
        {
            await session.Web().Keyboard.DownAsync("a");
            await session.Web().Keyboard.DownAsync("a");
            await session.Web().Keyboard.UpAsync("a");
            await session.Web().Keyboard.DownAsync("a");
            await session.Web().Keyboard.UpAsync("a");
            Assert.Equal(
                "keydown|a|false|false;keydown|a|false|true;keyup|a|false|false;keydown|a|false|false;keyup|a|false|false;",
                await EventsAsync(session)
            );
        });
    }

    [Fact]
    public async Task Releases_a_held_ordinary_key_named_in_a_chord_as_Playwright_does()
    {
        await AttemptAsync(async session =>
        {
            await session.Web().Keyboard.DownAsync("KeyA");
            await session.Web().Keyboard.PressAsync("KeyA+KeyB");
            await session.Web().Keyboard.DownAsync("KeyA");
            await session.Web().Keyboard.UpAsync("KeyA");
            Assert.Equal(
                "keydown|a|false|false;keydown|a|false|true;keydown|b|false|false;keyup|b|false|false;"
                    + "keyup|a|false|false;keydown|a|false|false;keyup|a|false|false;",
                await EventsAsync(session)
            );
        });
    }

    [Fact]
    public async Task Presses_ordinary_keys_together_and_releases_them_in_reverse_order()
    {
        await AttemptAsync(async session =>
        {
            await session.Web().Keyboard.PressAsync("ArrowUp+ArrowRight");
            await session.Web().Keyboard.PressAsync("KeyA+KeyB");
            Assert.Equal(
                "keydown|ArrowUp|false|false;keydown|ArrowRight|false|false;keyup|ArrowRight|false|false;keyup|ArrowUp|false|false;"
                    + "keydown|a|false|false;keydown|b|false|false;keyup|b|false|false;keyup|a|false|false;",
                await EventsAsync(session)
            );
        });
    }

    /// <summary>Partial: Playwright presses Shift before it refuses the unknown key, so upstream's empty event log is left out.</summary>
    [Fact]
    public async Task Partial_Rejects_an_unknown_key_before_sending_any_part_of_a_chord()
    {
        await AttemptAsync(async session =>
        {
            var error = await Assert.ThrowsAnyAsync<E2EException>(() =>
                session.Screen.Keyboard.PressAsync("Shift+UnknownKey")
            );
            Assert.Equal("INVALID_ARGUMENT", error.Code);
        });
    }

    /// <summary>
    /// .NET-only: <see cref="WebContext.Keyboard"/> is the port's browser fixture keyboard, which upstream exposes only as
    /// <c>screen.keyboard</c>; an unknown key is refused as upstream's <c>WebKeyboard</c> does, without echoing it.
    /// </summary>
    [Fact]
    public async Task Rejects_an_unknown_key_through_the_web_context_keyboard()
    {
        await AttemptAsync(async session =>
        {
            foreach (
                var call in new Func<Task>[]
                {
                    () => session.Web().Keyboard.PressAsync("Shift+UnknownKey"),
                    () => session.Web().Keyboard.DownAsync("UnknownKey"),
                    () => session.Web().Keyboard.UpAsync("UnknownKey"),
                }
            )
            {
                var error = await Assert.ThrowsAnyAsync<E2EException>(call);
                Assert.Equal("INVALID_ARGUMENT", error.Code);
                Assert.DoesNotContain("UnknownKey", error.Message, StringComparison.Ordinal);
                Assert.Null(error.InnerException);
            }
        });
    }

    private static async Task<string> EventsAsync(E2ESession session) =>
        await session.Web().EvaluateAsync<string>("() => document.querySelector('#events')?.textContent ?? ''")
        ?? string.Empty;

    private static async Task AttemptAsync(Func<E2ESession, Task> body)
    {
        using var site = await TinySite.StartAsync(Page);
        var session = await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                EngineHandle = E2E.Engine.EngineHandleAdapter.ToHandle(
                    new WebEngineAdapter(new WebEngineOptions { Headless = true })
                ),
                BaseUrl = site.Url,
                TestTitle = "web > held keyboard input",
                AssertionTimeout = TimeSpan.FromSeconds(5),
                ActionTimeout = TimeSpan.FromSeconds(10),
                StepTimeout = TimeSpan.FromSeconds(20),
                TestTimeout = TimeSpan.FromSeconds(30),
            }
        );
        await using (session)
        {
            Exception? error = null;
            try
            {
                await session.Screen.NavigateAsync("/");
                await body(session);
            }
            catch (Exception ex)
            {
                error = ex;
            }

            session.Complete(error);
            Assert.Null(error);
        }
    }
}
