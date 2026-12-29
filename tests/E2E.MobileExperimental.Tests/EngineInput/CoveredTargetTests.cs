// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using E2E;
using E2E.Engine;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Tests.EnginePerform;
using E2E.MobileExperimental.Tests.Helpers;
using static E2E.MobileExperimental.Tests.EnginePerform.EnginePerformHelpers;
using Point = E2E.MobileExperimental.Core.Point;
using Rect = E2E.MobileExperimental.Core.Rect;

namespace E2E.MobileExperimental.Tests.EngineInput;

/// <summary>
/// Upstream's <c>describe('a covered target')</c> of
/// <c>packages/mobile-experimental/tests/unit/engine-input.test.ts</c>.
/// </summary>
public sealed class CoveredTargetTests : HarnessTestBase
{
    private static readonly Regex Cover = new(
        @"node \S+ is covered where a tap would land, or scrolled out of view\. Nothing was sent\.\z",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1)
    );

    private static readonly Regex OffScreen = new(
        @"is off screen",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1)
    );

    private static readonly Regex CoverMoved = new(
        @"\Anode \S+ changed while the action waited for its cover to go; re-resolve\z",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1)
    );

    private static readonly LocatorExpression SearchQuery = new()
    {
        Kind = "label",
        Value = TextMatch.FromString("Search"),
        Exact = true,
    };

    private static readonly IReadOnlyList<Node> Rows =
    [
        new("application")
        {
            Depth = 0,
            Label = "Settings",
            Rect = new Rect(0, 0, 390, 844),
        },
        new("cell")
        {
            Depth = 1,
            Label = "Row A",
            Identifier = "row-a",
            Rect = new Rect(0, 100, 390, 60),
        },
        new("button")
        {
            Depth = 2,
            Label = "Delete",
            Rect = new Rect(300, 110, 80, 40),
        },
        new("cell")
        {
            Depth = 1,
            Label = "Row B",
            Identifier = "row-b",
            Rect = new Rect(0, 200, 390, 60),
        },
        new("button")
        {
            Depth = 2,
            Label = "Delete",
            Rect = new Rect(300, 210, 80, 40),
        },
    ];

    private static EngineCall Test(
        int timeoutMs = 1_000,
        CancellationToken signal = default,
        CancellationToken timeoutSignal = default
    ) => new(signal, TimeSpan.FromMilliseconds(timeoutMs), OperationOrigin.Test) { TimeoutSignal = timeoutSignal };

    private static EngineCall Agent(
        int timeoutMs = 1_000,
        CancellationToken signal = default,
        CancellationToken timeoutSignal = default
    ) => new(signal, TimeSpan.FromMilliseconds(timeoutMs), OperationOrigin.Agent) { TimeoutSignal = timeoutSignal };

    private async Task<(Harness H, FakeClock Clock)> Open(HarnessOptions? options = null, bool pinned = true)
    {
        var clock = new FakeClock();
        var h = NewHarness((options ?? new HarnessOptions()) with { Time = clock }, pinned);
        await h.OpenHandleAsync();
        return (h, clock);
    }

    private static IReadOnlyList<Node> CoverNodes(string label, IReadOnlyList<Node>? nodes = null) =>
        [
            .. (nodes ?? ScreenHelpers.SettingsNodes).Select(node =>
                node.Label == label ? node with { Hittable = false } : node
            ),
        ];

    private static void CoveredFor(Harness h, string label, int reads, IReadOnlyList<Node>? nodes = null)
    {
        var taken = 0;
        var source = nodes ?? ScreenHelpers.SettingsNodes;
        h.Fake.Respond("snapshot", () =>
        {
            taken++;
            return Settings(taken <= reads ? CoverNodes(label, source) : source);
        });
    }

    private static async Task<SemanticNode> Located(Harness h, LocatorExpression expression)
    {
        var matches = await h.Handle.Locate!(expression, Harness.Operation());
        return matches.Count > 0 ? matches[0] : throw new InvalidOperationException("the locator matched nothing");
    }

    private static LocatorExpression About() => EngineHelpers.TestIdQuery("ABOUT");

    private static LocatorExpression LabelQuery(string label) =>
        new()
        {
            Kind = "label",
            Value = TextMatch.FromString(label),
            Exact = true,
        };

    private static LocatorExpression Delete(string? row = null) =>
        new()
        {
            Kind = "role",
            Role = "button",
            Value = TextMatch.FromString("Delete"),
            Exact = true,
            Parent = row is null ? null : EngineHelpers.TestIdQuery(row),
        };

    private static Task Tap(Harness h, SemanticNode node, EngineCall call) =>
        Perform(h, node, new LocatorAction.Tap(), call);

    private static int Taps(Harness h) => h.Fake.Of("tap").Count;

    private static string[] SentMethods(Harness h) =>
        [.. JsonNode.Parse(SentJson(h.Fake))!.AsArray().Select(node => node![0]!.GetValue<string>())];

    private static void AssertCovered(EngineException failure)
    {
        Assert.Equal("NOT_ACTIONABLE", failure.Code);
        Assert.False(failure.Retryable);
        Assert.Matches(Cover, failure.Message);
    }

    private static void AssertCoverMoved(EngineException failure)
    {
        Assert.Equal("NODE_STALE", failure.Code);
        Assert.True(failure.Retryable);
        Assert.Matches(CoverMoved, failure.Message);
    }

    private static void AbortLater(FakeClock clock, int ms, CancellationTokenSource source)
    {
        _ = AbortAsync();
        async Task AbortAsync()
        {
            await Task.Delay(TimeSpan.FromMilliseconds(ms), clock, CancellationToken.None);
            await source.CancelAsync();
        }
    }

    private static double NowMs(FakeClock clock) => clock.GetUtcNow().ToUnixTimeMilliseconds();

    private static ScreenFixture AboutAt(double y) =>
        Settings([
            .. ScreenHelpers.SettingsNodes.Select(node =>
                node.Label == "About" && node.Rect is { } rect ? node with { Rect = rect with { Y = y } } : node
            ),
        ]);

    private static ScreenFixture AndroidShown(bool covered) =>
        ScreenHelpers.AndroidIdSnapshot with
        {
            Nodes = covered ? CoverNodes("Greet", ScreenHelpers.AndroidIdNodes) : ScreenHelpers.AndroidIdNodes,
        };

    [Fact]
    public async Task Fails_a_tap_that_stays_covered_with_NOT_ACTIONABLE_once_its_budget_runs_out_and_sends_nothing()
    {
        var (h, clock) = await Open(new HarnessOptions { Transition = 0 });
        CoveredFor(h, "About", int.MaxValue);
        var about = await Located(h, About());
        var startedAt = NowMs(clock);
        var before = h.Fake.Calls.Count;

        var failure = await Assert.ThrowsAsync<EngineException>(() => clock.DriveAsync(Tap(h, about, Test())));

        AssertCovered(failure);
        var elapsed = NowMs(clock) - startedAt;
        Assert.True(elapsed >= 900, $"elapsed {elapsed} ms");
        Assert.True(elapsed <= 1_000, $"elapsed {elapsed} ms");
        Assert.NotEmpty(h.Fake.Methods(before));
        Assert.All(h.Fake.Methods(before), method => Assert.Equal("snapshot", method));
    }

    [Fact]
    public async Task Waits_for_a_target_that_an_animation_holds_off_screen_and_refuses_at_once_one_that_a_list_scrolled_away()
    {
        var (h, clock) = await Open(new HarnessOptions { Transition = 0 });
        var shownAt = double.PositiveInfinity;
        var list = new Rect(ScreenHelpers.Phone.Width, 0, ScreenHelpers.Phone.Width, ScreenHelpers.Phone.Height);
        h.Fake.Respond("snapshot", () =>
        {
            var shift = NowMs(clock) < shownAt ? 0 : -ScreenHelpers.Phone.Width;
            Rect At(Rect rect) => rect with { X = rect.X + shift };
            return Settings([
                ScreenHelpers.SettingsNodes[0],
                new("ScrollView")
                {
                    Depth = 1,
                    Scrollable = true,
                    Rect = At(list),
                },
                new("Cell")
                {
                    Depth = 2,
                    Label = "About",
                    Identifier = "ABOUT",
                    Rect = At(new Rect(ScreenHelpers.Phone.Width, 120, ScreenHelpers.Phone.Width, 44)),
                },
            ]);
        });
        var about = await Located(h, About());
        var startedAt = NowMs(clock);
        var failure = await Assert.ThrowsAsync<EngineException>(() => clock.DriveAsync(Tap(h, about, Test())));
        Assert.Equal("NOT_ACTIONABLE", failure.Code);
        Assert.False(failure.Retryable);
        Assert.Matches(OffScreen, failure.Message);
        Assert.True(NowMs(clock) - startedAt >= 900);

        shownAt = NowMs(clock) + 400;
        await clock.DriveAsync(Tap(h, await Located(h, About()), Test()));
        Assert.Equal(["About"], TapTargets(h));
        Assert.True(NowMs(clock) >= shownAt);

        shownAt = double.PositiveInfinity;
        list = new Rect(0, 0, ScreenHelpers.Phone.Width, ScreenHelpers.Phone.Height);
        clock.Advance(100);
        var scrolledAway = await Located(h, About());
        var refusedFrom = NowMs(clock);
        var refused = await Assert.ThrowsAsync<EngineException>(() => clock.DriveAsync(Tap(h, scrolledAway, Test())));
        Assert.Equal("NOT_ACTIONABLE", refused.Code);
        Assert.False(refused.Retryable);
        Assert.Matches(OffScreen, refused.Message);
        Assert.True(NowMs(clock) - refusedFrom < 100);
        Assert.Single(h.Fake.Of("tap"));
    }

    [Fact]
    public async Task Names_the_keyboard_when_it_is_what_covers_the_target()
    {
        var (h, clock) = await Open(new HarnessOptions { Transition = 0 });
        h.Fake.Respond("snapshot", () =>
            ScreenHelpers.SettingsSnapshot with
            {
                Nodes = CoverNodes("About"),
                Keyboard = new KeyboardInfo.Visible(new Rect(0, 0, 5_000, 5_000)),
            }
        );
        var about = await Located(h, About());
        var failure = await Assert.ThrowsAsync<EngineException>(() => clock.DriveAsync(Tap(h, about, Test())));
        Assert.Equal("NOT_ACTIONABLE", failure.Code);
        Assert.Matches(
            new Regex(
                @"under the soft keyboard; dismiss it first with screen\.keyboard\.dismiss\(\)\. Nothing was sent\.\z",
                RegexOptions.CultureInvariant,
                TimeSpan.FromSeconds(1)
            ),
            failure.Message
        );
    }

    [Theory]
    [InlineData("fills an Android field that is under the keyboard once it has the focus", "fill", true, 0, "fill")]
    [InlineData("does not fill an Android field that is under the keyboard without the focus", "fill", false, 0, "")]
    [InlineData("does not tap an Android field that is under the keyboard with the focus", "tap", true, 0, "")]
    [InlineData("does not fill an Android field that something else covers with the focus", "fill", true, 4_000, "")]
    public async Task Handles_an_Android_field_under_the_keyboard_or_covered_with_the_focus(
        string name,
        string kind,
        bool focused,
        double keyboardTop,
        string sent
    )
    {
        Assert.NotEmpty(name);
        var (h, clock) = await Open(new HarnessOptions { Platform = Platform.Android, Transition = 0 });
        h.Fake.Respond("snapshot", () =>
            ScreenHelpers.SettingsSnapshot with
            {
                Nodes =
                [
                    .. CoverNodes("Search")
                        .Select(node => node.Label == "Search" ? node with { Focused = focused } : node),
                ],
                Keyboard = new KeyboardInfo.Visible(new Rect(0, keyboardTop, 5_000, 5_000)),
            }
        );
        var search = await Located(h, SearchQuery);
        string outcome;
        try
        {
            await clock.DriveAsync(
                Perform(
                    h,
                    search,
                    kind == "fill" ? new LocatorAction.Fill("blue", Sensitive: false) : new LocatorAction.Tap(),
                    Test()
                )
            );
            outcome = "done";
        }
        catch (EngineException error)
        {
            outcome = error.Code;
        }

        Assert.Equal(sent.Length > 0 ? "done" : "NOT_ACTIONABLE", outcome);
        Assert.Equal(
            sent.Length > 0 ? new[] { sent } : [],
            h.Fake.Methods().Where(method => method == "fill" || method == "tap").ToArray()
        );
    }

    [Fact]
    public async Task Fails_with_the_cover_when_the_budget_runs_out_during_a_retrys_capture()
    {
        var (h, clock) = await Open(new HarnessOptions { Transition = 0 });
        CoveredFor(h, "About", int.MaxValue);
        var about = await Located(h, About());
        h.Fake.RespondAsync("snapshot", async _ =>
        {
            await Task.Delay(TimeSpan.FromMilliseconds(3_000), clock, CancellationToken.None);
            return ScreenHelpers.SettingsSnapshot;
        });
        var before = h.Fake.Calls.Count;
        var failure = await Assert.ThrowsAsync<EngineException>(() => clock.DriveAsync(Tap(h, about, Test())));
        AssertCovered(failure);
        Assert.Equal(["snapshot"], h.Fake.Steps(before));
    }

    [Fact]
    public async Task Names_the_cover_in_the_error_when_a_retried_tap_goes_out_and_the_timeout_cuts_it()
    {
        var (h, clock) = await Open(new HarnessOptions { Transition = 0 });
        CoveredFor(h, "About", 1);
        var about = await Located(h, About());
        h.Fake.RespondAsync("tap", async _ =>
        {
            await Task.Delay(TimeSpan.FromMilliseconds(2_000), clock, CancellationToken.None);
            throw new Refusal(DriverErrorCode.Timeout, "no answer", delivered: true);
        });
        using var controller = new CancellationTokenSource();
        AbortLater(clock, 1_000, controller);
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            clock.DriveAsync(Tap(h, about, Test(1_000, controller.Token, controller.Token)))
        );
        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", failure.Code);
        Assert.Matches(
            new Regex(
                @"^tap timed out before the device answered; its input may have been dispatched\. Earlier tries were refused: node \S+ is covered where a tap would land, or scrolled out of view\. Nothing was sent\.\z",
                RegexOptions.CultureInvariant,
                TimeSpan.FromSeconds(1)
            ),
            failure.Message
        );
        Assert.Single(h.Fake.Of("tap"));
    }

    [Theory]
    [InlineData("cannot read the app", 2, 325, 1_000)]
    [InlineData("cannot read the app while the retry waits for the screen to stop moving", 3, 800, 1_800)]
    public async Task Keeps_retrying_a_covered_tap_through_a_slow_Android_capture(
        string capture,
        int failing,
        int delayMs,
        int timeoutMs
    )
    {
        Assert.NotEmpty(capture);
        var (h, clock) = await Open(new HarnessOptions { Platform = Platform.Android, Transition = 0 });
        h.Fake.Respond("snapshot", () => AndroidShown(true));
        var greet = await Located(h, EngineHelpers.TestIdQuery("greet"));
        var captures = 0;
        var failedAt = double.PositiveInfinity;
        h.Fake.RespondAsync("snapshot", async _ =>
        {
            captures++;
            if (captures != failing)
            {
                return AndroidShown(captures == 1);
            }

            await Task.Delay(TimeSpan.FromMilliseconds(delayMs), clock, CancellationToken.None);
            failedAt = NowMs(clock);
            throw FakeDriver.Unreadable();
        });
        var tappedAt = 0d;
        h.Fake.Respond("tap", _ =>
        {
            tappedAt = NowMs(clock);
            return null;
        });

        await clock.DriveAsync(Tap(h, greet, Test(timeoutMs)));

        Assert.Single(h.Fake.Of("tap"));
        Assert.True(tappedAt > failedAt, $"tapped at {tappedAt}, failed at {failedAt}");
    }

    [Fact]
    public async Task Stops_retrying_a_covered_tap_when_another_try_as_slow_as_the_last_cannot_fit_its_budget()
    {
        var (h, clock) = await Open(new HarnessOptions { Transition = 0 });
        CoveredFor(h, "About", int.MaxValue);
        var about = await Located(h, About());
        h.Fake.RespondAsync("snapshot", async _ =>
        {
            await Task.Delay(TimeSpan.FromMilliseconds(400), clock, CancellationToken.None);
            return Settings(CoverNodes("About"));
        });
        var startedAt = NowMs(clock);
        var before = h.Fake.Calls.Count;
        var failure = await Assert.ThrowsAsync<EngineException>(() => clock.DriveAsync(Tap(h, about, Test())));
        AssertCovered(failure);
        Assert.Equal(500d, NowMs(clock) - startedAt);
        Assert.Equal(["snapshot"], h.Fake.Steps(before));
    }

    [Theory]
    [InlineData("tap", "About", "ABOUT")]
    [InlineData("fill", "Search", "Search")]
    public async Task Retries_a_covered_tap_or_fill_right_after_another_action_when_the_first_try_spent_its_time_waiting_for_the_screen_to_settle(
        string method,
        string label,
        string locatorKind
    )
    {
        var (h, clock) = await Open(new HarnessOptions { Transition = 500 });
        h.Fake.Respond("snapshot", () => Settings([.. ScreenHelpers.SettingsNodes.Where(node => node.Label != label)]));
        await clock.DriveAsync(Tap(h, await EngineHelpers.Observed(h, "Back"), Test()));
        CoveredFor(h, label, 3);
        var locator = locatorKind == "ABOUT" ? About() : SearchQuery;
        var control = await Located(h, locator);
        var before = h.Fake.Calls.Count;
        var startedAt = NowMs(clock);

        await clock.DriveAsync(
            Perform(
                h,
                control,
                method == "tap" ? new LocatorAction.Tap() : new LocatorAction.Fill("blue", Sensitive: false),
                Test()
            )
        );

        Assert.Equal(600d, NowMs(clock) - startedAt);
        Assert.Equal(["snapshot", "snapshot", "snapshot", method], h.Fake.Steps(before));
    }

    [Fact]
    public async Task Waits_out_the_transition_before_retrying_a_covered_tap_when_the_screen_changed_while_the_tap_waited_without_counting_the_wait_against_the_next_try()
    {
        var (h, clock) = await Open(new HarnessOptions { Transition = 500 });
        clock.Advance(600);
        await clock.DriveAsync(Tap(h, await EngineHelpers.Observed(h, "Back"), Test()));
        var startedAt = NowMs(clock);
        h.Fake.Respond("snapshot", () =>
        {
            var elapsed = NowMs(clock) - startedAt;
            IReadOnlyList<Node> nodes =
                elapsed <= 100
                    ? ScreenHelpers.SettingsNodes
                    : [.. ScreenHelpers.SettingsNodes.Where(node => node.Label != "Search")];
            return Settings(elapsed <= 500 ? CoverNodes("About", nodes) : nodes);
        });
        var about = await Located(h, About());

        await clock.DriveAsync(Tap(h, about, Test(700)));

        Assert.Equal(600d, NowMs(clock) - startedAt);
        Assert.Equal(["Back", "About"], TapTargets(h));
    }

    [Theory]
    [InlineData("stops moving, without counting the wait against the next try", 0)]
    [InlineData("is still moving when the swipe's 2-second check ends", 1)]
    public async Task Retries_a_covered_tap_after_a_swipe_once_a_target_that_started_moving(string when, int caseKind)
    {
        Assert.NotEmpty(when);
        var (coveredUntil, settlesAt, timeoutMs, tappedAt) =
            caseKind == 0 ? (900d, 150d, 800, 1_100d) : (500d, double.PositiveInfinity, 3_000, 1_900d);
        var (h, clock) = await Open();
        await clock.DriveAsync(
            Perform(
                h,
                await EngineHelpers.ScreenRootOf(h),
                new LocatorAction.Swipe(ScrollDirection.Down, 0.5, TimeSpan.FromMilliseconds(400)),
                Test()
            )
        );
        var swipedAt = NowMs(clock);
        clock.Advance(400);
        h.Fake.Respond("snapshot", () =>
        {
            var elapsed = NowMs(clock) - swipedAt;
            var y = Math.Min(120 + (Math.Max(0, elapsed - 500) / 10), settlesAt);
            IReadOnlyList<Node> nodes =
            [
                .. ScreenHelpers.SettingsNodes.Select(node =>
                    node.Label == "About" && node.Rect is { } rect ? node with { Rect = rect with { Y = y } } : node
                ),
            ];
            return Settings(elapsed <= coveredUntil ? CoverNodes("About", nodes) : nodes);
        });
        var about = await Located(h, About());

        await clock.DriveAsync(Tap(h, about, Test(timeoutMs)));

        Assert.Equal(tappedAt, NowMs(clock) - swipedAt);
        Assert.Equal(["About"], TapTargets(h));
    }

    [Theory]
    [InlineData("starts moving while the retry waits out the transition", 0)]
    [InlineData("moves and stops while the retry waits for it to stop, before the transition ends", 1)]
    public async Task Retries_a_covered_tap_after_a_swipe_only_once_the_screen_settled_when_the_target(
        string when,
        int caseKind
    )
    {
        Assert.NotEmpty(when);
        var tappedAt = caseKind == 0 ? 1_000d : 800d;
        double TopAt(double ms) =>
            caseKind == 0
                ? ms < 250
                    ? 210
                    : ms < 700
                        ? 230
                        : Math.Min(230 + (10 * Math.Floor((ms - 600) / 100)), 260)
                : ms < 350
                    ? 210
                    : 230;
        var (h, clock) = await Open(new HarnessOptions { Transition = 800 });
        double? swipedAt = null;
        h.Fake.Respond("snapshot", () =>
        {
            var elapsed = swipedAt is null ? 0 : NowMs(clock) - swipedAt.Value;
            IReadOnlyList<Node> nodes =
            [
                .. ScreenHelpers.SettingsNodes.Select(node =>
                    node.Label == "About" && node.Rect is { } rect
                        ? node with
                        {
                            Rect = rect with { Y = TopAt(elapsed) },
                        }
                        : node
                ),
            ];
            return Settings(elapsed <= 200 ? CoverNodes("About", nodes) : nodes);
        });
        await clock.DriveAsync(
            Perform(
                h,
                await EngineHelpers.ScreenRootOf(h),
                new LocatorAction.Swipe(ScrollDirection.Down, 0.5, TimeSpan.FromMilliseconds(400)),
                Test(2_000)
            )
        );
        swipedAt = NowMs(clock);
        var about = await Located(h, About());

        await clock.DriveAsync(Tap(h, about, Test(2_000)));

        Assert.Equal(tappedAt, NowMs(clock) - swipedAt);
        Assert.Equal(["About"], TapTargets(h));
    }

    [Fact]
    public async Task Does_not_count_a_covered_toggle_that_reached_the_wanted_state_while_it_waited_as_an_action()
    {
        var (h, clock) = await Open(new HarnessOptions { Transition = 500 });
        clock.Advance(600);
        var captures = 0;
        h.Fake.Respond("snapshot", () =>
        {
            captures++;
            var withoutSearch = ScreenHelpers.SettingsNodes.Where(node => node.Label != "Search").ToArray();
            var turnedOn = withoutSearch
                .Select(node => node.Label == "Airplane Mode" ? node with { Value = "1" } : node)
                .ToArray();
            IReadOnlyList<Node> nodes = captures switch
            {
                1 => CoverNodes("Airplane Mode", withoutSearch),
                2 => turnedOn,
                _ => ScreenHelpers.SettingsNodes,
            };
            return Settings(nodes);
        });
        var toggle = await Located(h, LabelQuery("Airplane Mode"));
        await clock.DriveAsync(Perform(h, toggle, new LocatorAction.Check(), Test()));
        var search = await EngineHelpers.Observed(h, "Search");
        var startedAt = clock.GetUtcNow();

        await clock.DriveAsync(Tap(h, search, Test()));

        Assert.Equal(startedAt, clock.GetUtcNow());
        Assert.Equal(["Search"], TapTargets(h));
    }

    [Theory]
    [InlineData("check", "Airplane Mode", "0", "1")]
    [InlineData("focus", "Search", null, null)]
    public async Task Sends_no_check_or_focus_when_a_covered_retrys_capture_shows_the_requested_state_with_too_little_time_left_for_a_press(
        string kind,
        string label,
        string? fromValue,
        string? toValue
    )
    {
        var (h, clock) = await Open(new HarnessOptions { Transition = 0 });
        IReadOnlyList<Node> Screen(string? value, bool? focused) =>
            [
                .. ScreenHelpers.SettingsNodes.Select(node =>
                    node.Label != label
                        ? node
                        : node with
                        {
                            Value = kind == "check" ? value : node.Value,
                            Focused = kind == "focus" ? focused ?? false : node.Focused,
                        }
                ),
            ];
        h.Fake.Respond("snapshot", () =>
            Settings(CoverNodes(label, Screen(fromValue, kind == "focus" ? false : null)))
        );
        var control = await Located(h, LabelQuery(label));
        h.Fake.RespondAsync("snapshot", async _ =>
        {
            await Task.Delay(TimeSpan.FromMilliseconds(850), clock, CancellationToken.None);
            return Settings(Screen(toValue, kind == "focus" ? true : null));
        });

        await clock.DriveAsync(
            Perform(h, control, kind == "check" ? new LocatorAction.Check() : new LocatorAction.Focus(), Test())
        );

        Assert.DoesNotContain("tap", h.Fake.Methods());
    }

    [Fact]
    public async Task Does_not_tap_again_when_a_covered_taps_retry_may_have_sent_input()
    {
        var (h, clock) = await Open(new HarnessOptions { Transition = 0 });
        CoveredFor(h, "About", 1);
        var about = await Located(h, About());
        h.Fake.Respond("tap", () =>
            throw new Refusal(DriverErrorCode.ElementNotActionable, "another element took the tap", delivered: true)
        );

        var failure = await Assert.ThrowsAsync<EngineException>(() => clock.DriveAsync(Tap(h, about, Test())));

        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", failure.Code);
        Assert.False(failure.Retryable);
        Assert.Single(h.Fake.Of("tap"));
    }

    [Fact]
    public async Task Fails_the_agents_own_tap_on_a_covered_control_its_locator_found_at_once()
    {
        var (h, clock) = await Open(new HarnessOptions { Transition = 0 });
        CoveredFor(h, "About", int.MaxValue);
        var about = await Located(h, About());
        var startedAt = clock.GetUtcNow();

        var failure = await Assert.ThrowsAsync<EngineException>(() => clock.DriveAsync(Tap(h, about, Agent())));

        AssertCovered(failure);
        Assert.Equal(startedAt, clock.GetUtcNow());
        Assert.DoesNotContain("tap", h.Fake.Methods());
    }

    [Fact]
    public async Task Sends_no_long_press_when_the_cover_went_away_too_late_for_its_hold_to_fit_the_timeout()
    {
        var (h, clock) = await Open(new HarnessOptions { Transition = 0 });
        CoveredFor(h, "About", int.MaxValue);
        var about = await Located(h, About());
        h.Fake.RespondAsync("snapshot", async _ =>
        {
            await Task.Delay(TimeSpan.FromMilliseconds(500), clock, CancellationToken.None);
            return ScreenHelpers.SettingsSnapshot;
        });
        var before = h.Fake.Calls.Count;

        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            clock.DriveAsync(Perform(h, about, new LocatorAction.LongPress(TimeSpan.FromMilliseconds(500)), Test()))
        );

        Assert.Equal("NOT_ACTIONABLE", failure.Code);
        Assert.Matches(
            new Regex(
                @"\AlongPress needs more than 500 ms, .*Raise the timeout\.\z",
                RegexOptions.CultureInvariant,
                TimeSpan.FromSeconds(1)
            ),
            failure.Message
        );
        Assert.Equal(["snapshot"], h.Fake.Steps(before));
    }

    [Fact]
    public async Task Does_not_wait_out_the_transition_after_a_retried_tap_on_a_control_the_screen_showed_right_before_the_tap_landed()
    {
        var (h, clock) = await Open(new HarnessOptions { Transition = 500 });
        clock.Advance(600);
        var captures = 0;
        h.Fake.Respond("snapshot", () =>
        {
            captures++;
            IReadOnlyList<Node> nodes =
                captures == 1
                    ? CoverNodes("About", [.. ScreenHelpers.SettingsNodes.Where(node => node.Label != "Search")])
                    : ScreenHelpers.SettingsNodes;
            return Settings(nodes);
        });
        await clock.DriveAsync(Tap(h, await Located(h, About()), Test()));
        var search = await EngineHelpers.Observed(h, "Search");
        var startedAt = clock.GetUtcNow();

        await clock.DriveAsync(Tap(h, search, Test()));

        Assert.Equal(TimeSpan.FromMilliseconds(100), clock.GetUtcNow() - startedAt);
    }

    [Fact]
    public async Task Sends_the_key_after_a_retried_focus_tap_went_out_even_when_the_tap_took_the_time_a_covered_retry_keeps_for_its_first_send()
    {
        var (h, clock) = await Open(new HarnessOptions { Transition = 0 });
        CoveredFor(h, "Search", 1);
        var search = await Located(h, SearchQuery);
        h.Fake.RespondAsync("tap", async _ =>
        {
            await Task.Delay(TimeSpan.FromMilliseconds(700), clock, CancellationToken.None);
            return null;
        });

        await clock.DriveAsync(Perform(h, search, new LocatorAction.Press("a"), Test()));

        Assert.Equal(["tap", "snapshot", "typeText"], h.Fake.Steps().TakeLast(3).ToArray());
    }

    /// <summary>
    /// Partial: upstream drives core's <c>screen.getByTestId('city').press('x')</c> and expects the core wrapper's
    /// <c>ACTION_FAILED</c> code. This project's harness drives the engine handle directly, so the same engine refusal arrives
    /// as <c>NOT_ACTIONABLE</c>; the refusal message and the sent calls are checked.
    /// </summary>
    [Fact]
    public async Task Partial_Does_not_press_a_key_into_an_editable_combobox_that_became_a_picker_while_it_was_covered_when_the_locator_resolves_it_again()
    {
        var clock = new FakeClock();
        var h = NewHarness(
            new HarnessOptions
            {
                Platform = Platform.Android,
                Transition = 0,
                BundleId = ScreenHelpers.AndroidAppPackage,
                Time = clock,
            }
        );
        var pressedAt = double.PositiveInfinity;
        var city = new Node("android.widget.Spinner")
        {
            Depth = 1,
            Role = "android.widget.Spinner",
            Identifier = $"{ScreenHelpers.AndroidAppPackage}:id/city",
            Label = "City",
            Editable = true,
            Rect = new Rect(0, 300, 390, 44),
        };
        h.Fake.Respond("snapshot", () => ScreenHelpers.AndroidIdSnapshot with { Nodes =
                [
                    ScreenHelpers.AndroidIdNodes[0],
                    new("android.widget.EditText")
                    {
                        Depth = 1,
                        Identifier = $"{ScreenHelpers.AndroidAppPackage}:id/name",
                        Label = "Name",
                        Focused = true,
                        Rect = new Rect(0, 200, 390, 44),
                    },
                    NowMs(clock) - pressedAt >= 150 ? city with { Editable = false } : city with { Hittable = false },
                ] });
        await h.OpenHandleAsync();

        pressedAt = NowMs(clock);
        var cityNode = await Located(h, EngineHelpers.TestIdQuery("city"));
        string? code = null;
        string? message = null;
        try
        {
            await clock.DriveAsync(Perform(h, cityNode, new LocatorAction.Press("x"), Test()));
        }
        catch (EngineException error)
        {
            code = error.Code;
            message = error.Message;
        }

        Assert.Equal("NOT_ACTIONABLE", code);
        Assert.NotNull(message);
        Assert.Contains(
            "stopped taking keys while it waited for its cover to go, so the key would reach whichever field has focus; nothing was sent",
            message,
            StringComparison.Ordinal
        );
        Assert.Equal(["openApp"], SentMethods(h));
    }

    /// <summary>
    /// Partial: upstream drives this through <c>context.screen.getByTestId</c>, where the public locator retries the
    /// same action after <c>NODE_STALE</c>. The port's engine test re-resolves through the handle and repeats the tap,
    /// leaving the public locator's recovery unexercised.
    /// </summary>
    [Fact]
    public async Task Partial_Lets_the_locator_resolve_a_covered_tap_again_when_its_retry_found_the_element_gone()
    {
        var (h, clock) = await Open(new HarnessOptions { Transition = 0 });
        var presses = 0;
        h.Fake.Respond("tap", () =>
        {
            presses++;
            if (presses == 1)
            {
                throw new Refusal(DriverErrorCode.ElementNotFound, "no element matches the target");
            }

            return null;
        });
        CoveredFor(h, "About", 1);

        var about = await Located(h, About());
        try
        {
            await clock.DriveAsync(Tap(h, about, Test()));
        }
        catch (EngineException error) when (error.Code == "NODE_STALE" && error.Retryable)
        {
            var again = await Located(h, About());
            await clock.DriveAsync(Tap(h, again, Test()));
        }

        Assert.Equal(2, presses);
    }

    [Fact]
    public async Task Reports_a_covered_tap_cancelled_during_its_pause_as_CANCELLED()
    {
        var (h, clock) = await Open(new HarnessOptions { Transition = 0 });
        CoveredFor(h, "About", int.MaxValue);
        var about = await Located(h, About());
        using var controller = new CancellationTokenSource();
        AbortLater(clock, 50, controller);
        var startedAt = clock.GetUtcNow();

        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            clock.DriveAsync(Tap(h, about, Test(1_000, controller.Token)))
        );

        Assert.Equal("CANCELLED", failure.Code);
        Assert.Equal(TimeSpan.FromMilliseconds(50), clock.GetUtcNow() - startedAt);
        Assert.DoesNotContain("tap", h.Fake.Methods());
    }

    [Fact]
    public async Task Keeps_a_covered_tap_in_flight_through_its_pauses_until_its_last_try_ends()
    {
        var (h, clock) = await Open(new HarnessOptions { Transition = 0 });
        CoveredFor(h, "About", int.MaxValue);
        var about = await Located(h, About());
        var settled = new TaskCompletionSource<DateTimeOffset>(TaskCreationOptions.RunContinuationsAsynchronously);
        var ended = Tap(h, about, Test())
            .ContinueWith(
                _ => clock.GetUtcNow(),
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default
            );
        clock.Advance(50);
        h.Surface.WhenSettled(() => settled.TrySetResult(clock.GetUtcNow()));

        var endedAt = await clock.DriveAsync(ended);
        var settledAt = await settled.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(endedAt, settledAt);
    }

    [Fact]
    public async Task Fails_with_the_cover_when_the_call_times_out_during_the_pause_before_a_retry()
    {
        var (h, clock) = await Open(new HarnessOptions { Transition = 0 });
        CoveredFor(h, "About", int.MaxValue);
        var about = await Located(h, About());
        using var controller = new CancellationTokenSource();
        AbortLater(clock, 50, controller);
        var startedAt = clock.GetUtcNow();

        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            clock.DriveAsync(Tap(h, about, Test(1_000, controller.Token, controller.Token)))
        );

        AssertCovered(failure);
        Assert.Equal(TimeSpan.FromMilliseconds(50), clock.GetUtcNow() - startedAt);
        Assert.DoesNotContain("tap", h.Fake.Methods());
    }

    [Fact]
    public async Task Does_not_tap_a_look_alike_in_another_row_when_the_covered_row_goes_away()
    {
        var (h, clock) = await Open(new HarnessOptions { Transition = 0 });
        CoveredFor(h, "Delete", int.MaxValue, Rows);
        var rowA = (await h.Handle.Locate!(Delete("row-a"), Harness.Operation()))[0];
        h.Fake.Respond("snapshot", () => Settings([.. Rows.Where((_, index) => index != 1 && index != 2)]));

        var failure = await Assert.ThrowsAsync<EngineException>(() => clock.DriveAsync(Tap(h, rowA, Test())));

        AssertCoverMoved(failure);
        Assert.DoesNotContain("tap", h.Fake.Methods());
    }

    [Fact]
    public async Task Does_not_fill_a_covered_field_that_became_secure_while_it_waited()
    {
        var (h, clock) = await Open(new HarnessOptions { Transition = 0 });
        var search = await Located(h, SearchQuery);
        var captures = 0;
        h.Fake.Respond("snapshot", () =>
        {
            captures++;
            return Settings([
                .. CoverNodes("Search")
                    .Select(node => captures > 1 && node.Label == "Search" ? node with { Secure = true } : node),
            ]);
        });

        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            clock.DriveAsync(Perform(h, search, new LocatorAction.Fill("blue", Sensitive: false), Test()))
        );

        Assert.Equal("NODE_STALE", failure.Code);
        Assert.True(failure.Retryable);
        Assert.DoesNotContain("fill", h.Fake.Methods());
    }

    [Fact]
    public async Task Does_not_tap_a_covered_button_again_after_its_test_id_moved_to_a_switch()
    {
        var (h, clock) = await Open(new HarnessOptions { Transition = 0 });
        CoveredFor(h, "Back", int.MaxValue);
        var back = await Located(h, EngineHelpers.TestIdQuery("BackButton"));
        h.Fake.Respond("snapshot", () =>
            Settings([
                .. ScreenHelpers.SettingsNodes.Select(node =>
                    node.Identifier == "BackButton" ? node with { Role = "switch", Value = "0" } : node
                ),
            ])
        );

        var failure = await Assert.ThrowsAsync<EngineException>(() => clock.DriveAsync(Tap(h, back, Test())));

        AssertCoverMoved(failure);
        Assert.DoesNotContain("tap", h.Fake.Methods());
    }

    [Fact]
    public async Task Fails_a_covered_node_from_an_observation_at_once_as_a_step_replayed_from_the_cache()
    {
        var (h, clock) = await Open(new HarnessOptions { Transition = 0 });
        CoveredFor(h, "About", int.MaxValue);
        var about = await EngineHelpers.Observed(h, "About");
        var startedAt = clock.GetUtcNow();

        var failure = await Assert.ThrowsAsync<EngineException>(() => clock.DriveAsync(Tap(h, about, Test())));

        AssertCovered(failure);
        Assert.Equal(startedAt, clock.GetUtcNow());
        Assert.DoesNotContain("tap", h.Fake.Methods());
    }

    [Fact]
    public async Task Taps_the_first_of_several_look_alikes_again_by_its_locator_once_its_cover_is_gone_after_a_look_alike_took_its_place()
    {
        var (h, clock) = await Open(new HarnessOptions { Transition = 0 });
        CoveredFor(h, "Delete", int.MaxValue, Rows);
        var deletes = new LocatorExpression
        {
            Kind = "role",
            Role = "button",
            Value = TextMatch.FromString("Delete"),
            Exact = true,
        };
        var button = await Located(
            h,
            new LocatorExpression
            {
                Kind = "index",
                Source = deletes,
                Index = 0,
            }
        );
        double[] tops = [0, 400, 410, 100, 110];
        var swapped = Rows.Select(
                (node, index) => node.Rect is { } rect ? node with { Rect = rect with { Y = tops[index] } } : node
            )
            .ToArray();
        h.Fake.Respond("snapshot", () => Settings(swapped));

        await clock.DriveAsync(Tap(h, button, Test()));

        var tap = Assert.IsType<TapParams>(h.Fake.Of("tap").Last()[0]);
        Assert.Equal(new Point(340, 430), tap.Point);
    }

    [Fact]
    public async Task Fails_a_covered_tap_as_stale_when_its_locator_matches_more_than_one_node_after_the_cover()
    {
        var (h, clock) = await Open(new HarnessOptions { Transition = 0 });
        CoveredFor(h, "About", int.MaxValue);
        CoveredFor(h, "Delete", int.MaxValue, [.. Rows.Take(4)]);
        var button = await Located(h, Delete());
        h.Fake.Respond("snapshot", () => Settings(Rows));

        var failure = await Assert.ThrowsAsync<EngineException>(() => clock.DriveAsync(Tap(h, button, Test())));

        AssertCoverMoved(failure);
        Assert.DoesNotContain("tap", h.Fake.Methods());
    }

    [Theory]
    [InlineData("stop moving after a swipe", 0, 0, 4)]
    [InlineData("finish its transition after a tap", 500, 1, 3)]
    public async Task Fails_a_covered_tap_as_stale_when_its_locator_matches_more_than_one_node_while_it_waits_for_the_screen_to_settle(
        string when,
        int transition,
        int prepare,
        int shownOnRetry
    )
    {
        Assert.NotEmpty(when);
        var (h, clock) = await Open(new HarnessOptions { Transition = transition });
        h.Fake.Respond("snapshot", () => Settings([.. Rows.Take(4)]));
        if (prepare == 0)
        {
            await clock.DriveAsync(
                Perform(
                    h,
                    await EngineHelpers.ScreenRootOf(h),
                    new LocatorAction.Swipe(ScrollDirection.Down, 0.5, TimeSpan.FromMilliseconds(400)),
                    Test()
                )
            );
        }
        else
        {
            clock.Advance(600);
            await clock.DriveAsync(Tap(h, await EngineHelpers.Observed(h, "Row A"), Test()));
        }

        var taps = Taps(h);
        var captures = 0;
        h.Fake.Respond("snapshot", () =>
        {
            captures++;
            if (captures <= 2)
            {
                return Settings(CoverNodes("Delete", [.. Rows.Take(4)]));
            }

            return Settings(captures == 3 ? [.. Rows.Take(shownOnRetry)] : Rows);
        });
        var button = await Located(h, Delete());

        var failure = await Assert.ThrowsAsync<EngineException>(() => clock.DriveAsync(Tap(h, button, Test())));

        AssertCoverMoved(failure);
        Assert.Equal(taps, Taps(h));
    }

    [Fact]
    public async Task Reports_a_covered_drag_whose_drop_target_went_away_as_stale()
    {
        var (h, clock) = await Open(new HarnessOptions { Transition = 0 });
        CoveredFor(h, "About", int.MaxValue);
        var about = await Located(h, About());
        var back = await Located(h, EngineHelpers.TestIdQuery("BackButton"));
        h.Fake.Respond("snapshot", () =>
            Settings([.. ScreenHelpers.SettingsNodes.Where(node => node.Label != "Back")])
        );

        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            clock.DriveAsync(Perform(h, about, new LocatorAction.DragTo(back.Ref), Test()))
        );

        AssertCoverMoved(failure);
        Assert.DoesNotContain("drag", h.Fake.Methods());
    }

    [Fact]
    public async Task Sends_no_drag_whose_hold_move_and_rest_before_the_drop_do_not_fit_the_timeout()
    {
        var (h, clock) = await Open(new HarnessOptions { Transition = 0 });
        var about = await Located(h, About());
        var back = await Located(h, EngineHelpers.TestIdQuery("BackButton"));

        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            clock.DriveAsync(Perform(h, about, new LocatorAction.DragTo(back.Ref), Test(1_240)))
        );

        Assert.Equal("NOT_ACTIONABLE", failure.Code);
        Assert.DoesNotContain("drag", h.Fake.Methods());
    }

    [Fact]
    public async Task Drags_to_the_drop_target_where_the_retrys_capture_shows_it()
    {
        var (h, clock) = await Open(new HarnessOptions { Transition = 0 });
        CoveredFor(h, "About", 2);
        var about = await Located(h, About());
        var back = await Located(h, EngineHelpers.TestIdQuery("BackButton"));
        var moved = ScreenHelpers
            .SettingsNodes.Select(node => node.Label == "Back" ? node with { Rect = new Rect(0, 600, 390, 44) } : node)
            .ToArray();
        h.Fake.Respond("snapshot", () => Settings(moved));

        await clock.DriveAsync(Perform(h, about, new LocatorAction.DragTo(back.Ref), Test(2_000)));

        var drag = Assert.IsType<DragParams>(h.Fake.Of("drag").Last()[0]);
        Assert.Equal(new Point(195, 142), drag.From);
        Assert.Equal(new Point(195, 622), drag.To);
    }
}
