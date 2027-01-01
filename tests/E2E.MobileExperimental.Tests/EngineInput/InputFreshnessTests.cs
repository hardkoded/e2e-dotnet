// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E;
using E2E.Engine;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Tests.Helpers;
using static E2E.MobileExperimental.Tests.EngineInput.EngineInputHelpers;
using Rect = E2E.MobileExperimental.Core.Rect;

namespace E2E.MobileExperimental.Tests.EngineInput;

/// <summary>
/// Upstream's <c>describe('input freshness')</c> of
/// <c>packages/mobile-experimental/tests/unit/engine-input.test.ts</c>.
/// </summary>
public sealed class InputFreshnessTests : EngineInputTestBase
{
    private static EngineCall Call(string origin) => origin == "test" ? TestCall() : Operation();

    [Theory]
    [InlineData("test")]
    [InlineData("agent")]
    public async Task Acts_on_a_sliding_input_with_one_capture_where_the_newest_read_shows_it_for_origin(string origin)
    {
        var h = NewAuto();
        await OpenHandle(h);
        h.Fake.Respond("snapshot", () => Form(2000));
        var sliding = await Observed(h, "Account");
        var captures = h.Fake.Of("snapshot").Count;
        h.Fake.Respond("snapshot", () => Form(126, focused: true));
        var startedAt = Now(h);
        await Perform(h, sliding, new LocatorAction.Fill("example", Sensitive: true), Call(origin));

        var fill = Args<FillParams>(h, "fill");
        Assert.Equal(new E2E.MobileExperimental.Core.Point(201, 150.5), fill.Point);
        Assert.True(fill.Target!.Secure);
        Assert.Equal("example", fill.Text);
        Assert.True(fill.Sensitive);
        Assert.Equal(captures + 1, h.Fake.Of("snapshot").Count);
        Assert.False(Args<SnapshotParams>(h, "snapshot").InteractiveOnly);
        Assert.DoesNotContain("screenshot", h.Fake.Methods());
        Assert.True(MsSince(h, startedAt) >= (origin == "test" ? 500 : 0));
    }

    [Theory]
    [InlineData("text-field", "abc\n", "UNSUPPORTED_CAPABILITY", null)]
    [InlineData("text-view", "line1\nline2", "filled", "line1\nline2")]
    public async Task Fills_a_line_break_into_an_iOS_field_only_when_it_holds_several_lines_as_typing_starts(
        string type,
        string value,
        string outcome,
        string? sent
    )
    {
        var h = NewAuto();
        await OpenHandle(h);
        h.Fake.Respond("snapshot", () => Form(237, role: "text-view"));
        var field = await Observed(h, "Account");
        h.Fake.Respond("snapshot", () => Form(237, role: type));
        if (outcome == "UNSUPPORTED_CAPABILITY")
        {
            var error = await Assert.ThrowsAnyAsync<E2EException>(() =>
                Perform(h, field, new LocatorAction.Fill(value), TestCall())
            );
            Assert.Equal("UNSUPPORTED_CAPABILITY", error.Code);
            Assert.Empty(h.Fake.Of("fill"));
        }
        else
        {
            await Perform(h, field, new LocatorAction.Fill(value), TestCall());
            var fill = Args<FillParams>(h, "fill");
            Assert.Equal(sent, fill.Text);
        }
    }

    [Fact]
    public async Task Fills_an_Android_field_that_is_only_named_like_a_password_field()
    {
        var h = NewAuto(new HarnessOptions { Platform = Platform.Android, Transition = 0 });
        await OpenHandle(h);
        h.Fake.Respond("snapshot", () => Form(237, role: "com.example.SecureTextField", editable: true));
        await Perform(h, await Observed(h, "Account"), new LocatorAction.Fill("Ada"), Operation());
        Assert.Single(h.Fake.Of("fill"));
        Assert.False(Args<FillParams>(h, "fill").Target!.Secure);
    }

    [Fact]
    public async Task Rejects_an_originally_non_input_target_before_waiting_or_capturing()
    {
        var h = NewAuto();
        await OpenHandle(h);
        h.Fake.Respond("snapshot", () => Form(237, role: "button"));
        var button = await Observed(h, "Account");
        var captures = h.Fake.Of("snapshot").Count;
        var startedAt = Now(h);
        var error = await Assert.ThrowsAnyAsync<E2EException>(() =>
            Perform(h, button, new LocatorAction.Fill("example"), TestCall())
        );
        Assert.Equal("UNSUPPORTED_CAPABILITY", error.Code);
        Assert.False(Assert.IsType<EngineException>(error).Retryable);
        Assert.Equal(startedAt, Now(h));
        Assert.Equal(captures, h.Fake.Of("snapshot").Count);
        Assert.DoesNotContain("fill", h.Fake.Methods());
    }

    private static ScreenFixture UnclassifiedWithControl(string role, string label) =>
        Unclassified(inside: Child(role, label));

    [Theory]
    [InlineData("empty, over its placeholder")]
    [InlineData("filled")]
    public async Task Acts_on_an_unclassified_iOS_field(string name)
    {
        var h = NewAuto();
        await OpenHandle(h);
        var snapshot =
            name == "filled" ? Unclassified(value: "Grace") : Unclassified(inside: Child("StaticText", "Ada Lovelace"));
        h.Fake.Respond("snapshot", () => snapshot);
        var field = await Observed(h, "Account");
        await Perform(h, field, new LocatorAction.Fill("example"), TestCall());
        var fill = Args<FillParams>(h, "fill");
        Assert.Equal("account", fill.Target!.Identifier);
        Assert.Equal("example", fill.Text);
    }

    [Theory]
    [InlineData("childless and valueless, like a React Native Pressable")]
    [InlineData("holding a control")]
    public async Task Rejects_an_unclassified_iOS_element(string name)
    {
        var h = NewAuto();
        await OpenHandle(h);
        var snapshot = name == "holding a control" ? UnclassifiedWithControl("Button", "Clear") : Unclassified();
        h.Fake.Respond("snapshot", () => snapshot);
        var element = await Observed(h, "Account");
        var error = await Assert.ThrowsAnyAsync<E2EException>(() =>
            Perform(h, element, new LocatorAction.Clear(), TestCall())
        );
        Assert.Equal("UNSUPPORTED_CAPABILITY", error.Code);
        Assert.False(Assert.IsType<EngineException>(error).Retryable);
        Assert.DoesNotContain("fill", h.Fake.Methods());
    }

    [Theory]
    [InlineData("before typing", "agent", 0, false, 0)]
    [InlineData("while a cover kept the fill from landing", "test", 1, false, 1)]
    [InlineData(
        "while it waited for the screen to stop moving after a swipe and a cover kept the fill from landing",
        "test",
        2,
        true,
        3
    )]
    public async Task Rejects_an_unclassified_iOS_element_that_gained_a_control(
        string when,
        string origin,
        int coveredReads,
        bool swiped,
        int hiddenFor
    )
    {
        var h = NewAuto(new HarnessOptions { Transition = 0 });
        await OpenHandle(h);
        h.Fake.Respond("snapshot", () => Unclassified(inside: Child("StaticText", "Loading")));
        if (swiped)
        {
            await Perform(
                h,
                await RootOf(h),
                new LocatorAction.Swipe(ScrollDirection.Down, 0.5, TimeSpan.FromMilliseconds(400)),
                TestCall()
            );
        }

        var element = Assert.Single(await Locate(h, EngineHelpers.TestIdQuery("account"), Operation()));
        var reads = 0;
        h.Fake.Respond("snapshot", () =>
        {
            reads += 1;
            var isCovered = reads <= coveredReads;
            return Unclassified(
                inside: Child(reads > hiddenFor ? "Button" : "StaticText", "Loading", !isCovered),
                hittable: !isCovered
            );
        });
        var error = await Assert.ThrowsAnyAsync<E2EException>(() =>
            Perform(h, element, new LocatorAction.Fill("example"), Call(origin))
        );
        Assert.Equal("UNSUPPORTED_CAPABILITY", error.Code);
        Assert.False(Assert.IsType<EngineException>(error).Retryable);
        Assert.DoesNotContain("fill", h.Fake.Methods());
        _ = when;
    }

    [Theory]
    [InlineData("test")]
    [InlineData("agent")]
    public async Task Paces_digits_in_one_targeted_iOS_fill_for_origin(string origin)
    {
        var h = NewAuto(new HarnessOptions { Transition = 0 });
        await OpenHandle(h);
        h.Fake.Respond("snapshot", () => Form(237, role: "text-field", value: "(555) 123-4567"));
        var old = await Observed(h, "Account");
        h.Fake.Respond("snapshot", () => Form(300, role: "text-field", value: "(555) 123-4567"));
        var before = h.Fake.Calls.Count;
        await Perform(h, old, new LocatorAction.Fill("9998887777"), Call(origin));

        Assert.Equal(origin == "agent" ? ["snapshot", "fill", "settle"] : ["snapshot", "fill"], h.Fake.Methods(before));
        var fill = Args<FillParams>(h, "fill");
        Assert.Equal(new E2E.MobileExperimental.Core.Point(201, 324.5), fill.Point);
        Assert.Equal("9998887777", fill.Text);
        Assert.Equal(80u, fill.KeyDelayMs);
    }

    [Theory]
    [InlineData("android", "Search", "123456", false)]
    [InlineData("ios", "Search", "123456", true)]
    [InlineData("ios", "Password", "123456", false)]
    [InlineData("ios", "Search", "A123", false)]
    [InlineData("ios", "Search", "1", false)]
    public async Task Keeps_the_default_pace_on_platform_for_name_filled_with_value_sensitive(
        string platform,
        string name,
        string value,
        bool sensitive
    )
    {
        var h = NewAuto(
            new HarnessOptions { Platform = platform == "android" ? Platform.Android : Platform.Ios, Transition = 0 }
        );
        await OpenHandle(h);
        var field = await Observed(h, name);
        await Perform(h, field, new LocatorAction.Fill(value, sensitive), TestCall());
        var fill = Args<FillParams>(h, "fill");
        Assert.Null(fill.KeyDelayMs);
        Assert.Equal(name, fill.Target!.Label);
        Assert.Equal(value, fill.Text);
        Assert.Equal(sensitive || name == "Password", fill.Sensitive);
    }

    [Fact]
    public async Task Leaves_the_prefilled_value_alone_when_the_digit_delays_would_exhaust_the_timeout()
    {
        var h = NewAuto(new HarnessOptions { Transition = 0 });
        await OpenHandle(h);
        var field = await Observed(h, "Search");
        var error = await Assert.ThrowsAnyAsync<E2EException>(() =>
            Perform(h, field, new LocatorAction.Fill("50000"), TestCall(timeoutMs: 320))
        );
        Assert.Equal("NOT_ACTIONABLE", error.Code);
        Assert.Matches(new Regex("fill needs more than 320 ms.*Raise the timeout"), error.Message);
        Assert.DoesNotContain("fill", h.Fake.Methods());
    }

    [Fact]
    public async Task Refreshes_an_unchanged_input_even_when_the_transition_shortcut_skips_the_wait()
    {
        var h = NewAuto();
        await OpenHandle(h);
        await Perform(h, await Observed(h, "Back"), new LocatorAction.Tap(), TestCall());
        await Sleep(h, 100);
        var search = await Observed(h, "Search");
        var captures = h.Fake.Of("snapshot").Count;
        h.Fake.Respond("snapshot", () =>
            ScreenHelpers.SettingsSnapshot with
            {
                Nodes =
                [
                    .. ScreenHelpers.SettingsNodes.Select(node =>
                        node.Label == "Search" ? node with { Value = "wifi 2" } : node
                    ),
                ],
            }
        );
        var startedAt = Now(h);
        await Perform(h, search, new LocatorAction.Clear(), TestCall());
        Assert.Equal(startedAt, Now(h));
        var fill = Args<FillParams>(h, "fill");
        Assert.Equal("Search", fill.Target!.Label);
        Assert.Equal("", fill.Text);
        Assert.Equal(captures + 1, h.Fake.Of("snapshot").Count);
    }

    private static ScreenFixture Variant(string name) =>
        name switch
        {
            "missing" => Form() with { Nodes = [ScreenHelpers.SettingsNodes[0]] },
            "different identifier" => Form(237, identifier: "other"),
            "truncated" => Form() with { Truncated = true },
            "non-editable" => Form(237, role: "button"),
            "no longer secure" => Form(237, role: "text-field"),
            "disabled" => Form(237, enabled: false),
            "hidden" => Form(237, invisible: true),
            _ => throw new ArgumentOutOfRangeException(nameof(name), name, "unknown variant"),
        };

    [Theory]
    [InlineData("missing")]
    [InlineData("different identifier")]
    [InlineData("truncated")]
    [InlineData("non-editable")]
    [InlineData("no longer secure")]
    [InlineData("disabled")]
    [InlineData("hidden")]
    public async Task Rejects_a_target_without_dispatching_or_exposing_the_value(string name)
    {
        var h = NewAuto(new HarnessOptions { Transition = 0 });
        await OpenHandle(h);
        h.Fake.Respond("snapshot", () => Form());
        var old = await Observed(h, "Account");
        h.Fake.Respond("snapshot", () => Variant(name));
        var failure = Perform(h, old, new LocatorAction.Fill("not-for-diagnostics", Sensitive: true), Operation());
        var error = await Assert.ThrowsAnyAsync<E2EException>(() => failure);
        Assert.Equal("NODE_STALE", error.Code);
        Assert.True(Assert.IsType<EngineException>(error).Retryable);
        Assert.DoesNotContain("not-for-diagnostics", error.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("fill", h.Fake.Methods());
    }

    [Fact]
    public async Task Does_not_send_input_if_the_preflight_consumed_the_input_budget()
    {
        var h = NewAuto(new HarnessOptions { Transition = 0 });
        await OpenHandle(h);
        h.Fake.Respond("snapshot", () => Form());
        var old = await Observed(h, "Account");
        h.Fake.RespondAsync("snapshot", async () =>
        {
            await Delay(h, 600);
            return Form();
        });
        var error = await Assert.ThrowsAnyAsync<E2EException>(() =>
            Perform(h, old, new LocatorAction.Clear(), TestCall(timeoutMs: 500))
        );
        Assert.Equal("OPERATION_TIMEOUT", error.Code);
        Assert.DoesNotContain("fill", h.Fake.Methods());
    }

    [Fact]
    public async Task Does_not_capture_or_send_a_fill_after_its_transition_wait_is_cancelled()
    {
        var h = NewAuto(new HarnessOptions { Transition = 300 });
        await OpenHandle(h);
        var search = await Observed(h, "Search");
        var captures = h.Fake.Of("snapshot").Count;
        using var controller = new CancellationTokenSource();
        using var cancel = CancelAfter(h, 20, controller);
        var pending = Perform(h, search, new LocatorAction.Fill("example"), TestCallWith(controller.Token));
        var error = await Assert.ThrowsAnyAsync<E2EException>(() => pending);
        Assert.Equal("CANCELLED", error.Code);
        Assert.Equal(captures, h.Fake.Of("snapshot").Count);
        Assert.DoesNotContain("fill", h.Fake.Methods());
    }

    [Fact]
    public async Task Does_not_dispatch_when_aborted_during_the_preflight_capture()
    {
        var h = NewAuto(new HarnessOptions { Transition = 0 });
        await OpenHandle(h);
        h.Fake.Respond("snapshot", () => Form());
        var old = await Observed(h, "Account");
        using var controller = new CancellationTokenSource();
        h.Fake.RespondAsync("snapshot", () =>
        {
            controller.Cancel();
            return Task.FromResult<object?>(Form());
        });
        var error = await Assert.ThrowsAnyAsync<E2EException>(() =>
            Perform(h, old, new LocatorAction.Clear(), OperationWith(controller.Token))
        );
        Assert.Equal("CANCELLED", error.Code);
        Assert.DoesNotContain("fill", h.Fake.Methods());
    }

    private static EngineCall TestCallWith(CancellationToken signal) => Harness.TestCall(signal);

    private static EngineCall OperationWith(CancellationToken signal) => Harness.Operation(signal);
}
