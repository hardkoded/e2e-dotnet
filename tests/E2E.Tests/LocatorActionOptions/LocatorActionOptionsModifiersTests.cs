// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.LocatorActionOptions;

/// <summary>
/// The "modifiers" describe of <c>locator-action-options.test.ts</c>, over a screen whose engine declares
/// <see cref="EngineCapabilities.TapModifiers"/> or not. Not ported: the cases "quotes a modifier JSON cannot serialize" and the
/// non-array value of "rejects modifiers %j before any lookup", because a typed list cannot be either.
/// </summary>
public sealed class LocatorActionOptionsModifiersTests
{
    [Theory]
    [InlineData("tap")]
    [InlineData("click")]
    [InlineData("doubleTap")]
    [InlineData("dblclick")]
    [InlineData("secondaryTap")]
    public async Task Modifiers_hand_the_held_keys_to_an_engine_that_declares_tapModifiers(string verb)
    {
        var (screen, received) = LocatorActionOptionsTests.BoxScreen(tapModifiers: true);
        var options = new ClickOptions { Modifiers = [KeyModifier.Shift] };
        var locator = screen.GetByLabel("Agree");

        await (
            verb switch
            {
                "tap" => locator.TapAsync(options),
                "click" => locator.ClickAsync(options),
                "doubleTap" => locator.DoubleTapAsync(options),
                "dblclick" => locator.DblClickAsync(options),
                _ => locator.SecondaryTapAsync(options),
            }
        );

        var action = Assert.Single(received);
        var held = verb switch
        {
            "tap" or "click" => Assert.IsType<LocatorAction.Tap>(action).Modifiers,
            "doubleTap" or "dblclick" => Assert.IsType<LocatorAction.DoubleTap>(action).Modifiers,
            _ => Assert.IsType<LocatorAction.SecondaryTap>(action).Modifiers,
        };
        Assert.Equal([KeyModifier.Shift], held);
        TapPointer? pointer = verb switch
        {
            "tap" or "doubleTap" or "secondaryTap" => null,
            "click" or "dblclick" => TapPointer.Mouse,
            _ => null,
        };
        Assert.Equal(
            pointer,
            action switch
            {
                LocatorAction.Tap tap => tap.Pointer,
                LocatorAction.DoubleTap doubleTap => doubleTap.Pointer,
                _ => null,
            }
        );
    }

    [Fact]
    public async Task Hands_click_modifiers_only_to_an_engine_that_declares_tapModifiers_and_refuses_them_before_perform_otherwise()
    {
        var (declaring, performs) = LocatorActionOptionsTests.BoxScreen(tapModifiers: true);
        await declaring.GetByLabel("Agree").ClickAsync(new ClickOptions { Modifiers = [KeyModifier.Shift] });
        var clicked = Assert.IsType<LocatorAction.Tap>(Assert.Single(performs));
        Assert.Equal([KeyModifier.Shift], clicked.Modifiers);
        Assert.Equal(TapPointer.Mouse, clicked.Pointer);

        var (predating, refused) = LocatorActionOptionsTests.BoxScreen();
        var error = await Assert.ThrowsAsync<EngineException>(() =>
            predating.GetByLabel("Agree").ClickAsync(new ClickOptions { Modifiers = [KeyModifier.Shift] })
        );
        Assert.Equal(EngineErrorCodes.UnsupportedCapability, error.Code);
        Assert.Contains("modifiers on the \"tap\" action", error.Message, StringComparison.Ordinal);
        Assert.Empty(refused);
    }

    [Fact]
    public async Task Sets_pointer_mouse_on_click_and_dblclick_forms_while_tap_and_doubleTap_omit_it()
    {
        var (screen, received, at) = LocatorActionOptionsTests.PointerScreen();

        var locator = screen.GetByLabel("Agree");
        await locator.ClickAsync();
        await locator.DblClickAsync();
        await locator.ClickAsync(new TapOptions { Count = 2 });
        await locator.ClickAsync(new TapOptions { Count = 3 });
        await locator.TapAsync();
        await locator.DoubleTapAsync();
        await locator.TapAsync(new TapOptions { Count = 3 });

        Assert.Equal<LocatorAction>(
            [
                new LocatorAction.Tap(Pointer: TapPointer.Mouse),
                new LocatorAction.DoubleTap(Pointer: TapPointer.Mouse),
                new LocatorAction.DoubleTap(Pointer: TapPointer.Mouse),
                new LocatorAction.MultiTap(3, Pointer: TapPointer.Mouse),
                new LocatorAction.Tap(),
                new LocatorAction.DoubleTap(),
                new LocatorAction.MultiTap(3),
            ],
            received
        );

        await locator.TapAsync(new TapOptions { Position = new Point(1, 1) });
        await locator.ClickAsync(new TapOptions { Position = new Point(1, 1) });

        Assert.Equal<PointerAction>([new PointerAction.Tap(), new PointerAction.Tap(Pointer: TapPointer.Mouse)], at);
    }

    [Fact]
    public async Task Modifiers_leave_the_field_off_an_action_that_names_no_modifier_an_empty_list_included()
    {
        var (screen, received) = LocatorActionOptionsTests.BoxScreen();

        await screen.GetByLabel("Agree").TapAsync(new ClickOptions { Modifiers = [] });
        await screen.GetByLabel("Agree").DoubleTapAsync();

        Assert.Equal<LocatorAction>([new LocatorAction.Tap(), new LocatorAction.DoubleTap()], received);
    }

    [Fact]
    public async Task Modifiers_are_refused_on_an_engine_that_does_not_declare_tapModifiers_before_it_acts()
    {
        var (screen, received) = LocatorActionOptionsTests.BoxScreen();

        var error = await Assert.ThrowsAsync<EngineException>(() =>
            screen.GetByLabel("Agree").TapAsync(new ClickOptions { Modifiers = [KeyModifier.Shift] })
        );

        Assert.Equal(EngineErrorCodes.UnsupportedCapability, error.Code);
        Assert.Empty(received);
    }

    [Fact]
    public async Task Modifiers_are_refused_before_resolving_so_a_missing_node_is_not_NOT_FOUND()
    {
        var (screen, _) = LocatorActionOptionsTests.BoxScreen();
        var started = DateTime.UtcNow;

        var error = await Assert.ThrowsAsync<EngineException>(() =>
            screen.GetByLabel("Missing").SecondaryTapAsync(new ClickOptions { Modifiers = [KeyModifier.Alt] })
        );

        Assert.Equal(EngineErrorCodes.UnsupportedCapability, error.Code);
        Assert.True(DateTime.UtcNow - started < TimeSpan.FromMilliseconds(500));
    }

    [Theory]
    [InlineData(new[] { KeyModifier.Shift, KeyModifier.Shift }, "names a modifier twice")]
    [InlineData(new[] { (KeyModifier)99 }, "modifiers must be an array of")]
    public async Task Modifiers_are_rejected_before_any_lookup(KeyModifier[] modifiers, string message)
    {
        var (screen, received) = LocatorActionOptionsTests.BoxScreen(tapModifiers: true);

        var error = await Assert.ThrowsAsync<TestException>(() =>
            screen.GetByLabel("Agree").TapAsync(new ClickOptions { Modifiers = modifiers })
        );

        Assert.Equal("INVALID_ARGUMENT", error.Code);
        Assert.Contains(message, error.Message);
        Assert.Empty(received);
    }

    [Fact]
    public async Task Modifiers_are_refused_with_a_position_which_the_pointer_path_cannot_hold_yet()
    {
        var (screen, _) = LocatorActionOptionsTests.BoxScreen(tapModifiers: true);

        var error = await Assert.ThrowsAsync<TestException>(() =>
            screen
                .GetByLabel("Agree")
                .TapAsync(new TapOptions { Modifiers = [KeyModifier.Shift], Position = new Point(1, 1) })
        );

        Assert.Equal("INVALID_ARGUMENT", error.Code);
        Assert.Contains("modifiers with a position", error.Message, StringComparison.Ordinal);
    }
}
