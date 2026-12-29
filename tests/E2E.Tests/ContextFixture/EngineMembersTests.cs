// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.ScreenPinning;

namespace E2E.Tests.ContextFixture;

/// <summary>Upstream's <c>describe('engine members')</c> of <c>context-fixture.test.ts</c> (e2e-inc/e2e#2689).</summary>
public sealed class EngineMembersTests
{
    [Fact]
    public async Task Adds_the_context_members_to_the_context_and_the_screen_members_to_each_screen_over_its_own_id()
    {
        await using var windowed = await Windowed.StartAsync(new FakeEngineBehavior { Members = true });
        var (fake, context) = (windowed.Fake, windowed.Context);
        var id = windowed.Windows.Add("Popup");

        Assert.Equal("pong", await context.Members<FakeContextMembers>().PingAsync());
        var screens = await context.ScreensAsync();
        var (first, popup) = (screens[0], screens[1]);
        Assert.Equal("screen-1", await first.Members<FakeScreenMembers>().WhoAmIAsync());
        Assert.Equal(id, await popup.Members<FakeScreenMembers>().WhoAmIAsync());

        Assert.Equal(["ping", "whoami:screen-1", $"whoami:{id}"], fake.ExtensionCalls);
        Assert.Equal(["context.ping:passed", "screen.whoami:passed", "screen.whoami:passed"], windowed.Apis());
        // The core members are still there beside them.
        Assert.Equal("Popup", await popup.TitleAsync());
    }

    [Fact]
    public async Task Bounds_an_open_even_if_the_handle_ignores_its_signal()
    {
        var engine = EngineManifest.DefineEngine(
            new EngineSpec
            {
                AppIdentity = (_, _) => "test-app",
                Name = "reader",
                Version = "1.0.0",
                Platform = "reader",
                Observe = (_, _) =>
                    Task.FromResult(EngineHandleWrap.SnapshotOf(new Observation { Route = "/", Roots = [] })),
                Session = new EngineSessionSpec { OpenApp = (_, _) => new TaskCompletionSource().Task },
            }
        );
        await using var session = await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                EngineHandle = engine,
                TestTitle = "engine members",
                CacheEnabled = false,
            }
        );

        var error = await Assert.ThrowsAsync<TestException>(() =>
            session.App.OpenAsync(new AppOpenOptions { Timeout = TimeSpan.FromMilliseconds(25) })
        );

        Assert.Equal("ACTION_FAILED", error.Code);
        session.Complete();
    }

    [Fact]
    public async Task Gives_the_screen_fixture_its_window_and_engine_members_without_the_context_being_read()
    {
        await using var windowed = await Windowed.StartAsync(new FakeEngineBehavior { Members = true });
        var screen = (WindowScreen)windowed.Session.Screen;

        Assert.Equal(OperationContext.FirstScreen, await screen.Members<FakeScreenMembers>().WhoAmIAsync());
        Assert.False(await screen.IsClosedAsync());
        Assert.Equal([$"whoami:{OperationContext.FirstScreen}"], windowed.Fake.ExtensionCalls);
    }

    [Fact]
    public async Task Gives_each_screen_the_keyboard_the_engine_builds_from_cores_over_that_screens_id()
    {
        await using var windowed = await Windowed.StartAsync(
            new FakeEngineBehavior { KeyboardExtension = true, Keyboard = true }
        );
        var (fake, context) = (windowed.Fake, windowed.Context);
        var id = windowed.Windows.Add("Popup");

        var screens = await context.ScreensAsync();
        var (first, popup) = (screens[0], screens[1]);
        await ((FakeDownKeyboard)first.Keyboard).DownAsync("Shift");
        await ((FakeDownKeyboard)popup.Keyboard).DownAsync("Alt");
        await popup.Keyboard.PressAsync("Enter");
        Assert.Same(first.Keyboard, first.Keyboard);
        Assert.Equal(["down:Shift:screen-1", $"down:Alt:{id}"], fake.ExtensionCalls);
        Assert.Equal(
            ["screen.keyboard.down:passed", "screen.keyboard.down:passed", "keyboard.press:passed"],
            windowed.Apis()
        );
    }

    // Partial: upstream also returns an unknown hook (`typo: true`) and expects ENGINE_FAILURE ("typo is no hook"); a C# EngineExtension
    // is a record whose hooks are typed properties, so an unknown hook cannot be written. Only the keyboard hook that returns no keyboard remains.
    [Fact]
    public async Task Partial_Refuses_malformed_or_unknown_extension_hooks()
    {
        await using var windowed = await Windowed.StartAsync(
            new FakeEngineBehavior { Extend = _ => new EngineExtension { Keyboard = (_, _, _) => null! } }
        );

        var refused = Assert.Throws<ConfigurationException>(() => windowed.Session.Screen.Keyboard);

        Assert.Equal("INVALID_CONFIG", refused.Code);
        Assert.Contains("Extend().Keyboard must return a keyboard", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Checks_window_titles_without_requiring_a_URL_and_keeps_custom_messages()
    {
        await using var windowed = await Windowed.StartAsync();
        var assertion = Expect.That(windowed.Session.Screen, "checkout");
        // Upstream checks that the surface has no toHaveURL on a screen without one; the typed API refuses it at run time instead.
        var refused = await Assert.ThrowsAsync<ConfigurationException>(() =>
            assertion.ToHaveURLAsync("https://example.test/")
        );
        Assert.Equal("UNSUPPORTED_CAPABILITY", refused.Code);
        await assertion.ToHaveTitleAsync("Main");
        var failed = await Assert.ThrowsAsync<TestException>(() =>
            assertion.ToHaveTitleAsync("Settings", TimeSpan.FromMilliseconds(25))
        );
        Assert.Equal("ASSERTION_FAILED", failed.Code);
        Assert.StartsWith("checkout: expect.toHaveTitle failed", failed.Message, StringComparison.Ordinal);
        var negated = await Assert.ThrowsAsync<TestException>(() =>
            assertion.Not.ToHaveTitleAsync("Main", TimeSpan.FromMilliseconds(25))
        );
        Assert.Equal("ASSERTION_FAILED", negated.Code);
        Assert.StartsWith("checkout: expect.not.toHaveTitle failed", negated.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Refuses_even_a_negated_class_check_without_DOM_class_support()
    {
        await using var windowed = await Windowed.StartAsync();
        var locator = windowed.Session.Screen.GetByText("Next");

        var refused = await Assert.ThrowsAsync<ConfigurationException>(() =>
            Expect.That(locator).Not.ToHaveClassAsync("active")
        );

        Assert.Equal("UNSUPPORTED_CAPABILITY", refused.Code);
    }

    [Fact]
    public async Task Does_not_expose_a_secure_field_through_its_class_assertion()
    {
        await using var windowed = await Windowed.StartAsync(
            new FakeEngineBehavior
            {
                DomClasses = true,
                Locate = _ =>
                    [
                        new SemanticNode(
                            new NodeRef("pin", "r1"),
                            Role: "textbox",
                            States: new SemanticNodeStates(Secure: true),
                            Attributes: new Dictionary<string, string> { ["class"] = "valid" }
                        ),
                    ],
            }
        );
        var locator = windowed.Session.Screen.GetByLabel("PIN");

        var refused = await Assert.ThrowsAsync<TestException>(() => Expect.That(locator).ToHaveClassAsync("valid"));

        Assert.Equal("POLICY_DENIED", refused.Code);
    }

    [Fact]
    public async Task Fails_a_matching_class_assertion_if_a_dialog_interrupted_the_read()
    {
        FakeScreensEngine? fake = null;
        fake = new FakeScreensEngine(
            new FakeEngineBehavior
            {
                Screens = true,
                DomClasses = true,
                BeforeLocate = _ =>
                    fake!.Emit(0, new EngineEvent.Failure(new TestException("ACTION_FAILED", "unhandled dialog"))),
                Locate = _ =>
                    [
                        new SemanticNode(
                            new NodeRef("badge", "r1"),
                            Role: "generic",
                            Attributes: new Dictionary<string, string> { ["class"] = "active" }
                        ),
                    ],
            }
        );
        await using var session = await ScreenPinningSession.StartAsync(fake.Engine);
        var locator = ((WindowContext)session.Context.Context!).Screen.GetByTestId("badge");

        var error = await Assert.ThrowsAnyAsync<E2EException>(() => Expect.That(locator).ToHaveClassAsync("active"));

        Assert.Contains("unhandled dialog", error.Message, StringComparison.Ordinal);
    }
}
