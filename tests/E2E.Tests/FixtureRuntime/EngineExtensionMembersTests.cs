// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.FixtureRuntime;

/// <summary>
/// Upstream: packages/e2e/tests/unit/fixture-runtime.test.ts, <c>describe('engine extension members')</c>. Partial: the port's attempt does not build
/// its fixtures from <see cref="EngineSessionHandle.Extend"/> yet, so these run the helpers an <c>Extend</c> builds its members with
/// (<see cref="EngineExtend"/>) over a screen of <see cref="ScreenFixture"/>, with no recorded steps (<see cref="EngineStepFactory"/> has no core
/// implementation to run). The step, viewport and error-mapping cases (<c>snapshots only reportable viewport fields</c>, <c>keeps the step result
/// when its viewport callback throws</c>, <c>omits an invalid engine viewport</c>, <c>maps an EngineError a member step throws</c>) need that
/// recorder and are not ported here.
/// </summary>
public sealed class EngineExtensionMembersTests
{
    private sealed class Gadget
    {
        public Func<object> Accessor { get; } = () => new { Direct = true };
    }

    [Fact]
    public void Partial_Records_a_step_per_member_call_keeps_plain_members_as_they_are_and_verifies_an_expectable_assertion()
    {
        var built = 0;
        var gadget = new Gadget();
        var attached = EngineExtend.Expectable(gadget, () =>
        {
            built++;
            return new { ToBeReady = "surface" };
        });

        // The member itself comes back, as it was.
        Assert.Same(gadget, attached);
        Assert.Same(gadget.Accessor, attached.Accessor);
        // The surface is built on the first read, once.
        Assert.Equal(0, built);
        var first = EngineExtend.ExpectationOf(gadget);
        var second = EngineExtend.ExpectationOf(gadget);
        Assert.Equal(1, built);
        Assert.Same(first, second);
        Assert.Null(EngineExtend.ExpectationOf(new Gadget()));
    }

    [Fact]
    public void Partial_Builds_a_custom_locator_on_a_screen_e2e_made_and_refuses_anything_else_naming_the_api()
    {
        var screen = ScreenFixture.Create();
        var frame = WebLocators.FrameNode("#pay", screen.GetByRole("button").Query);

        var locator = EngineExtend.CustomLocator(screen, frame);

        Assert.Equal(frame, locator.Query);
        // A screen of the port is always one e2e made: the refusal upstream tests (`{}` as a screen) cannot be written.
    }

    [Fact]
    public void Partial_Builds_a_custom_locator_within_a_locator_of_the_same_session_and_refuses_one_from_another_session_or_attempt()
    {
        var screen = ScreenFixture.Create();
        var selector = WebLocators.SelectorNode("td");
        var row = screen.GetByRole("row");

        Assert.Equal(
            selector with
            {
                Parent = row.Query,
            },
            EngineExtend.CustomLocator(screen, selector, new CustomLocatorOptions { Within = row }).Query
        );
        // A locator of another attempt resolves through another engine session: refused, never bound to that session's engine.
        var other = ScreenFixture.Create().GetByRole("row");
        var refused = Assert.Throws<TestException>(() =>
            EngineExtend.CustomLocator(
                screen,
                selector,
                new CustomLocatorOptions { Within = other, Api = "screen.locator({ within })" }
            )
        );
        Assert.Equal("INVALID_LOCATOR", refused.Code);
        Assert.Contains(
            "screen.locator({ within }) requires a locator made by this screen",
            refused.Message,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public void Runs_a_custom_locator_through_the_scope_of_a_scoped_screen()
    {
        var screen = ScreenFixture.Create();
        var scoped = EngineExtend.ScopeScreen(screen, expression => WebLocators.FrameNode("#pay", expression));

        Assert.Equal(
            WebLocators.FrameNode("#pay", WebLocators.SelectorNode("td")),
            EngineExtend.CustomLocator(scoped, WebLocators.SelectorNode("td")).Query
        );
        // A scope of a scope wraps the outer one around the inner.
        var nested = EngineExtend.ScopeScreen(scoped, expression => WebLocators.FrameNode("#card", expression));
        Assert.Equal(
            WebLocators.FrameNode("#pay", WebLocators.FrameNode("#card", screen.GetByRole("button").Query)),
            nested.GetByRole("button").Query
        );
    }

    [Fact]
    public void Refuses_an_extension_whose_alias_is_not_a_deprecated_fixture()
    {
        var good = new EngineExtension { Aliases = new Dictionary<string, object> { ["browser"] = new object() } };
        Assert.Same(good, EngineResults.CheckExtension(good, "fake"));

        var unknown = Assert.Throws<EngineException>(() =>
            EngineResults.CheckExtension(
                new EngineExtension { Aliases = new Dictionary<string, object> { ["gadget"] = new object() } },
                "fake"
            )
        );
        Assert.Equal("ENGINE_FAILURE", unknown.Code);
        Assert.Contains("aliases.gadget is not a deprecated fixture", unknown.Message, StringComparison.Ordinal);
        Assert.Equal(
            "ENGINE_FAILURE",
            Assert.Throws<EngineException>(() => EngineResults.CheckExtension(null, "fake")).Code
        );
    }
}
