// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;
using static E2E.Mobile.Tests.RawNodes;
using static E2E.Mobile.Tests.Screens;

namespace E2E.Mobile.Tests.EngineInput;

/// <summary>Upstream's <c>describe('a covered target')</c> of <c>packages/mobile/tests/unit/engine-input.test.ts</c>.</summary>
public sealed class CoveredTargetTests
{
    private const string TargetCovered = "target_covered";
    private const string KeyboardOccludes = "tap_keyboard_occludes_target";
    private const string AndroidAppPackage = "dev.e2e.examples.maui";

    private const string TargetCoveredText = "@e4 is covered by another visible element and cannot be tapped safely";

    private const string TargetCoveredHint =
        "Covered by Toolbar \"Back Next\". Dismiss or close that element, scroll the target clear of it, or inspect with snapshot/screenshot before retrying.";

    private const string KeyboardText = "@e4 is behind the visible keyboard and cannot be tapped safely";

    private const string KeyboardHint =
        "The visible keyboard covers this target, so the tap would land on a key instead of on it. End editing first: tap the app's own Done/Cancel/close control.";

    private static readonly LocatorExpression Search = LocatorExpression.For(
        "label",
        TextMatch.FromString("Search"),
        new TextMatchOptions(),
        "value"
    );

    private static readonly RawNode[] Rows =
    [
        N("@e1", index: 0, depth: 0, type: "application", label: "Settings", rect: R(0, 0, 390, 844)),
        N(
            "@e2",
            index: 1,
            parentIndex: 0,
            depth: 1,
            type: "cell",
            label: "Row A",
            identifier: "row-a",
            rect: R(0, 100, 390, 60)
        ),
        N("@e3", index: 2, parentIndex: 1, depth: 2, type: "button", label: "Delete", rect: R(300, 110, 80, 40)),
        N(
            "@e4",
            index: 3,
            parentIndex: 0,
            depth: 1,
            type: "cell",
            label: "Row B",
            identifier: "row-b",
            rect: R(0, 200, 390, 60)
        ),
        N("@e5", index: 4, parentIndex: 3, depth: 2, type: "button", label: "Delete", rect: R(300, 210, 80, 40)),
    ];

    private static OperationContext TestCall(
        int timeoutMs = 1_000,
        OperationOrigin origin = OperationOrigin.Test,
        CancellationToken signal = default,
        CancellationToken timeoutSignal = default
    ) =>
        new OperationContext(origin)
        {
            Timeout = TimeSpan.FromMilliseconds(timeoutMs),
            Signal = signal,
            TimeoutSignal = timeoutSignal,
        };

    private static Harness Transit(int transition = 0) =>
        Harness.Create(options => options with { TransitionMilliseconds = transition });

    private static Harness Android(int transition = 0) =>
        Harness.Create(
            options => options with { Platform = MobilePlatform.Android, TransitionMilliseconds = transition },
            app: app => app with { BundleId = AndroidAppPackage }
        );

    /// <summary>
    /// Drives time as upstream's fake timers do: every pause the engine waits for spends its time off the clock and off every budget.
    /// </summary>
    private static void Drive(Harness h) =>
        h.Waits.Wait = (span, _) =>
        {
            // The harness moves the clock before the hook runs; Spend moves it and every budget together, so undo its move.
            h.Clock.Spend(span);
            h.Clock.Advance(-span);
            return Task.CompletedTask;
        };

    private static string CoverText(string reason) => reason == TargetCovered ? TargetCoveredText : KeyboardText;

    private static string CoverHint(string reason) => reason == TargetCovered ? TargetCoveredHint : KeyboardHint;

    private static AgentDeviceError Covered(string reason = TargetCovered, string dispatched = "no") =>
        new(
            "COMMAND_FAILED",
            CoverText(reason),
            new Dictionary<string, object?>
            {
                ["reason"] = reason,
                ["hint"] = CoverHint(reason),
                ["dispatched"] = dispatched,
            }
        );

    private static void CoveredFor(Harness h, string method, int refusals, Func<AgentDeviceError>? refusal = null)
    {
        var generation = 0;
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
        {
            generation += 1;
            var snapshot = FakeDeviceClient.SettingsSnapshot();
            snapshot["refsGeneration"] = JsonValue.Create(generation);
            return snapshot;
        });
        var refused = 0;
        h.Fake.Respond(method, _ =>
        {
            if (refused >= refusals)
            {
                return new JsonObject();
            }

            refused += 1;
            throw refusal is null ? Covered() : refusal();
        });
    }

    private static LocatorExpression TestIdQuery(string testId) =>
        LocatorExpression.For("testid", TextMatch.FromString(testId), new TextMatchOptions(), nameof(testId));

    private static LocatorExpression About() => TestIdQuery("ABOUT");

    private static LocatorExpression Delete() =>
        LocatorExpression.ForRole("button", TextMatch.FromString("Delete"), new RoleOptions());

    private static LocatorExpression DeleteIn(string row) => Delete() with { Parent = TestIdQuery(row) };

    private static async Task<SemanticNode> Located(DeviceSession session, LocatorExpression expression)
    {
        var matches = await session.LocateAsync(expression, TimeSpan.FromSeconds(30), CancellationToken.None);
        return matches.Count > 0 ? matches[0] : throw new InvalidOperationException("the locator matched nothing");
    }

    private static int Presses(Harness h) =>
        h.Fake.Methods().Count(method => method == DeviceMethods.InteractionsPress);

    private static int Fills(Harness h) => h.Fake.Methods().Count(method => method == DeviceMethods.InteractionsFill);

    private static int Drags(Harness h) => h.Fake.Methods().Count(method => method == DeviceMethods.InteractionsDrag);

    private static Task Tap(DeviceSession session, SemanticNode node, OperationContext context) =>
        session.PerformAsync(node, new LocatorAction.Tap(), context, context.Signal);

    private static JsonObject AndroidIdSnapshot() =>
        FakeDeviceClient.SnapshotOf(AndroidIdNodes(), ("appName", "with-maui"), ("appBundleId", AndroidAppPackage));

    private static RawNode[] AndroidIdNodes() =>
        [
            N(
                "@e1",
                index: 0,
                depth: 0,
                type: "android.widget.FrameLayout",
                identifier: "android:id/content",
                rect: R(0, 0, 390, 844)
            ),
            N(
                "@e2",
                index: 1,
                parentIndex: 0,
                depth: 1,
                type: "android.view.ViewGroup",
                identifier: $"{AndroidAppPackage}:id/form",
                rect: R(0, 100, 390, 300)
            ),
            N(
                "@e3",
                index: 2,
                parentIndex: 1,
                depth: 2,
                type: "android.widget.EditText",
                identifier: $"{AndroidAppPackage}:id/name",
                label: "Ada Lovelace",
                hintShowing: true,
                rect: R(0, 120, 390, 44)
            ),
            N(
                "@e4",
                index: 3,
                parentIndex: 1,
                depth: 2,
                type: "android.widget.Button",
                identifier: $"{AndroidAppPackage}:id/greet",
                label: "Greet",
                rect: R(0, 180, 390, 44)
            ),
            N(
                "@e5",
                index: 4,
                parentIndex: 0,
                depth: 1,
                type: "android.widget.TextView",
                identifier: "com.example.other:id/banner",
                label: "Elsewhere",
                rect: R(0, 420, 390, 44)
            ),
            N(
                "@e6",
                index: 5,
                parentIndex: 0,
                depth: 1,
                type: "android.widget.TextView",
                identifier: "greeting",
                label: "Hello, Ada!",
                rect: R(0, 480, 390, 44)
            ),
        ];

    private static AgentDeviceError UnreadableAndroidApp() =>
        new(
            "COMMAND_FAILED",
            "Android snapshot helper returned insufficient foreground app content",
            new Dictionary<string, object?> { ["androidSnapshotHelperFailureReason"] = "content-poor-app-window" }
        );

    private static AgentDeviceError IncompleteAndroidCapture() =>
        new(
            "COMMAND_FAILED",
            "Android accessibility capture remained incomplete after 500 ms",
            new Dictionary<string, object?>
            {
                ["errorType"] =
                    "com.callstack.agentdevice.snapshothelper.AccessibilityCaptureStabilizer$IncompleteCaptureException",
            }
        );

    [Theory]
    [InlineData(TargetCovered)]
    [InlineData(KeyboardOccludes)]
    public async Task Fails_a_tap_that_stays_covered_with_NOT_ACTIONABLE_and_the_hint_once_its_budget_runs_out(
        string reason
    )
    {
        var h = Transit(0);
        Drive(h);
        var session = await OpenAttempt(h);
        CoveredFor(h, DeviceMethods.InteractionsPress, int.MaxValue, () => Covered(reason));
        var about = await Located(session, About());
        var startedAt = h.Clock.GetUtcNow();

        var failure = await Assert.ThrowsAsync<EngineException>(() => Tap(session, about, TestCall()));

        Assert.Equal("NOT_ACTIONABLE", failure.Code);
        Assert.False(failure.Retryable);
        Assert.Equal($"perform tap failed: {CoverText(reason)} Hint: {CoverHint(reason)}", failure.Message);
        var elapsed = h.Clock.GetUtcNow() - startedAt;
        Assert.True(elapsed >= TimeSpan.FromMilliseconds(900), $"elapsed {elapsed.TotalMilliseconds} ms");
        Assert.True(elapsed <= TimeSpan.FromMilliseconds(1_000), $"elapsed {elapsed.TotalMilliseconds} ms");
        Assert.True(Presses(h) > 1);
    }

    [Fact]
    public async Task Fails_with_the_cover_when_the_budget_runs_out_during_a_retrys_capture()
    {
        var h = Transit(0);
        Drive(h);
        var session = await OpenAttempt(h);
        CoveredFor(h, DeviceMethods.InteractionsPress, int.MaxValue);
        var about = await Located(session, About());
        h.Fake.RespondAsync(DeviceMethods.CaptureSnapshot, (_, _) =>
        {
            h.Clock.Spend(TimeSpan.FromMilliseconds(900));
            return Task.FromResult<JsonNode?>(FakeDeviceClient.SettingsSnapshot());
        });
        var before = h.Fake.Calls.Count;

        var failure = await Assert.ThrowsAsync<EngineException>(() => Tap(session, about, TestCall()));

        Assert.Equal("NOT_ACTIONABLE", failure.Code);
        Assert.Contains(TargetCoveredHint, failure.Message, StringComparison.Ordinal);
        Assert.Equal([DeviceMethods.InteractionsPress, DeviceMethods.CaptureSnapshot], h.Fake.Methods().Skip(before));
    }

    [Fact]
    public async Task Names_the_cover_in_the_error_when_a_retried_tap_goes_out_and_the_timeout_cuts_it()
    {
        var h = Transit(0);
        Drive(h);
        var session = await OpenAttempt(h);
        var about = await Located(session, About());
        var presses = 0;
        using var timeout = new CancellationTokenSource();
        h.Fake.RespondAsync(DeviceMethods.InteractionsPress, (_, _) =>
        {
            var count = Interlocked.Increment(ref presses);
            h.Clock.Spend(TimeSpan.FromMilliseconds(count < 4 ? 100 : 400));
            if (count < 4)
            {
                return Task.FromException<JsonNode?>(Covered());
            }

            timeout.Cancel();
            return new TaskCompletionSource<JsonNode?>().Task;
        });

        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            Tap(session, about, TestCall(1_000, OperationOrigin.Test, timeout.Token, timeout.Token))
        );

        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", failure.Code);
        Assert.Equal(
            $"tap timed out before the device answered; its input may have been dispatched. Earlier tries were refused: perform tap failed: {TargetCoveredText} Hint: {TargetCoveredHint}",
            failure.Message
        );
        Assert.Equal(4, presses);
    }

    public static TheoryData<string, int, int, int, int> SlowAndroidCaptures() =>
        new()
        {
            { "cannot read the app", 2, 325, 1_000, 0 },
            { "stays incomplete", 2, 325, 1_000, 1 },
            { "cannot read the app while the retry waits for the screen to stop moving", 3, 800, 1_800, 0 },
        };

    [Theory]
    [MemberData(nameof(SlowAndroidCaptures))]
    public async Task Keeps_retrying_a_covered_tap_through_a_slow_Android_capture_that(
        string capture,
        int failing,
        int delayMs,
        int timeoutMs,
        int incomplete
    )
    {
        var h = Android(0);
        Drive(h);
        var session = await OpenAttempt(h);
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => AndroidIdSnapshot());
        var greet = await Located(session, TestIdQuery("greet"));
        var captures = 0;
        var failedAt = DateTimeOffset.MaxValue;
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
        {
            captures += 1;
            if (captures != failing)
            {
                return AndroidIdSnapshot();
            }

            h.Clock.Spend(TimeSpan.FromMilliseconds(delayMs));
            failedAt = h.Clock.GetUtcNow();
            throw incomplete == 1 ? IncompleteAndroidCapture() : UnreadableAndroidApp();
        });
        List<DateTimeOffset> pressedAt = [];
        h.Fake.Respond(DeviceMethods.InteractionsPress, _ =>
        {
            pressedAt.Add(h.Clock.GetUtcNow());
            if (pressedAt.Count == 1)
            {
                throw Covered();
            }

            return new JsonObject();
        });

        await Tap(session, greet, TestCall(timeoutMs));

        Assert.Equal(2, pressedAt.Count);
        Assert.True(pressedAt[^1] > failedAt, $"{capture}: last press {pressedAt[^1]} was not after {failedAt}");
    }

    [Fact]
    public async Task Stops_retrying_a_covered_tap_when_another_try_as_slow_as_the_last_cannot_fit_its_budget()
    {
        var h = Transit(0);
        Drive(h);
        var session = await OpenAttempt(h);
        CoveredFor(h, DeviceMethods.InteractionsPress, int.MaxValue);
        var about = await Located(session, About());
        h.Fake.RespondAsync(DeviceMethods.CaptureSnapshot, (_, _) =>
        {
            h.Clock.Spend(TimeSpan.FromMilliseconds(400));
            return Task.FromResult<JsonNode?>(FakeDeviceClient.SettingsSnapshot());
        });
        var startedAt = h.Clock.GetUtcNow();

        var failure = await Assert.ThrowsAsync<EngineException>(() => Tap(session, about, TestCall()));

        Assert.Equal("NOT_ACTIONABLE", failure.Code);
        Assert.Equal($"perform tap failed: {TargetCoveredText} Hint: {TargetCoveredHint}", failure.Message);
        Assert.True(h.Clock.GetUtcNow() - startedAt < TimeSpan.FromMilliseconds(1_000));
        Assert.Equal(2, Presses(h));
    }

    [Theory]
    [InlineData("tap")]
    [InlineData("fill")]
    public async Task Retries_a_covered_tap_or_fill_right_after_another_action_when_the_first_try_spent_its_time_waiting_for_the_screen_to_settle(
        string kind
    )
    {
        var label = kind == "tap" ? "About" : "Search";
        var method = kind == "tap" ? DeviceMethods.InteractionsPress : DeviceMethods.InteractionsFill;
        var locator = kind == "tap" ? About() : Search;
        LocatorAction action = kind == "tap" ? new LocatorAction.Tap() : new LocatorAction.Fill("blue");
        var first = kind == "tap" ? """{"ref":"@e4~s3"}""" : """{"ref":"@e7~s3","text":"blue"}""";
        var second = kind == "tap" ? """{"ref":"@e4~s4"}""" : """{"ref":"@e7~s4","text":"blue"}""";

        var h = Transit(500);
        Drive(h);
        var session = await OpenAttempt(h);
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            FakeDeviceClient.SnapshotOf(SettingsNodes.Where(node => node.Label != label))
        );
        await Tap(session, await Observed(session, "Back"), TestCall());
        CoveredFor(h, method, 1);
        var control = await Located(session, locator);
        var before = h.Fake.Calls.Count;
        var startedAt = h.Clock.GetUtcNow();

        await session.PerformAsync(control, action, TestCall(), CancellationToken.None);

        Assert.True(h.Clock.GetUtcNow() - startedAt >= TimeSpan.FromMilliseconds(500));
        var recorded = h
            .Fake.Calls.Skip(before)
            .Where(call => call.Method == method)
            .Select(call => call.Args!)
            .ToList();
        Assert.Equal(2, recorded.Count);
        JsonAssert.Args(first, recorded[0]);
        JsonAssert.Args(second, recorded[1]);
    }

    [Fact]
    public async Task Fails_a_covered_paced_digit_fill_with_the_cover_when_the_retrys_capture_leaves_too_little_time_for_the_pace()
    {
        var h = Transit(0);
        Drive(h);
        var session = await OpenAttempt(h);
        CoveredFor(h, DeviceMethods.InteractionsFill, int.MaxValue);
        var search = await Located(session, Search);
        var captures = 0;
        h.Fake.RespondAsync(DeviceMethods.CaptureSnapshot, (_, _) =>
        {
            captures += 1;
            if (captures == 1)
            {
                return Task.FromResult<JsonNode?>(FakeDeviceClient.SettingsSnapshot());
            }

            h.Clock.Spend(TimeSpan.FromMilliseconds(300));
            return Task.FromResult<JsonNode?>(FakeDeviceClient.SettingsSnapshot());
        });
        var before = h.Fake.Calls.Count;

        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(
                search,
                new LocatorAction.Fill("0123456789", Sensitive: false),
                TestCall(),
                CancellationToken.None
            )
        );

        Assert.Equal("NOT_ACTIONABLE", failure.Code);
        Assert.Equal($"perform fill failed: {TargetCoveredText} Hint: {TargetCoveredHint}", failure.Message);
        Assert.Equal(
            [DeviceMethods.CaptureSnapshot, DeviceMethods.InteractionsFill, DeviceMethods.CaptureSnapshot],
            h.Fake.Methods().Skip(before)
        );
    }

    [Fact]
    public async Task Waits_out_the_transition_before_retrying_a_covered_tap_when_the_screen_changed_while_the_tap_waited_without_counting_the_wait_against_the_next_try()
    {
        var h = Transit(500);
        Drive(h);
        var session = await OpenAttempt(h);
        h.Clock.Advance(TimeSpan.FromMilliseconds(600));
        await Tap(session, await Observed(session, "Back"), TestCall());
        List<DateTimeOffset> pressedAt = [];
        h.Fake.Respond(DeviceMethods.InteractionsPress, _ =>
        {
            pressedAt.Add(h.Clock.GetUtcNow());
            if (pressedAt.Count <= 2)
            {
                throw Covered();
            }

            return new JsonObject();
        });
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            FakeDeviceClient.SnapshotOf(
                pressedAt.Count == 0 ? SettingsNodes : SettingsNodes.Where(node => node.Label != "Search")
            )
        );
        var about = await Located(session, About());
        var startedAt = h.Clock.GetUtcNow();

        await Tap(session, about, TestCall(700));

        Assert.Equal([100d, 500d, 600d], pressedAt.Select(at => (at - startedAt).TotalMilliseconds).ToArray());
    }

    [Theory]
    [InlineData("stops moving, without counting the wait against the next try", 0)]
    [InlineData("is still moving when the swipe's 2-second check ends", 1)]
    public async Task Retries_a_covered_tap_after_a_swipe_once_a_target_that_started_moving(string when, int caseKind)
    {
        var refusals = caseKind == 0 ? 2 : 1;
        var settlesAt = caseKind == 0 ? 150d : double.PositiveInfinity;
        var timeoutMs = caseKind == 0 ? 800 : 3_000;
        double[] presses = caseKind == 0 ? [500, 900, 1_100] : [500, 1_900];
        var h = Transit();
        Drive(h);
        var session = await OpenAttempt(h);
        await session.PerformAsync(
            await RootOf(session),
            new LocatorAction.Swipe(ScrollDirection.Down, 0.5, TimeSpan.FromMilliseconds(400)),
            TestCall(),
            CancellationToken.None
        );
        var swipedAt = h.Clock.GetUtcNow();
        h.Clock.Advance(TimeSpan.FromMilliseconds(400));
        List<double> pressedAt = [];
        h.Fake.Respond(DeviceMethods.InteractionsPress, _ =>
        {
            pressedAt.Add((h.Clock.GetUtcNow() - swipedAt).TotalMilliseconds);
            if (pressedAt.Count <= refusals)
            {
                throw Covered();
            }

            return new JsonObject();
        });
        var y = 120d;
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
        {
            if (pressedAt.Count > 0)
            {
                y = Math.Min(y + 10, settlesAt);
            }

            return AboutAt(y);
        });
        var about = await Located(session, About());

        await Tap(session, about, TestCall(timeoutMs));

        Assert.Equal(presses, pressedAt.ToArray());
        _ = when;
    }

    [Theory]
    [InlineData("starts moving while the retry waits out the transition", 0)]
    [InlineData("moves and stops while the retry waits for it to stop, before the transition ends", 1)]
    public async Task Retries_a_covered_tap_after_a_swipe_only_once_the_screen_settled(string when, int caseKind)
    {
        double[] presses = caseKind == 0 ? [200, 1_000] : [200, 800];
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
        var h = Transit(800);
        Drive(h);
        var session = await OpenAttempt(h);
        DateTimeOffset? swipedAt = null;
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
        {
            var y = swipedAt is { } at ? TopAt((h.Clock.GetUtcNow() - at).TotalMilliseconds) : 210;
            return AboutAt(y);
        });
        await session.PerformAsync(
            await RootOf(session),
            new LocatorAction.Swipe(ScrollDirection.Down, 0.5, TimeSpan.FromMilliseconds(400)),
            TestCall(2_000),
            CancellationToken.None
        );
        swipedAt = h.Clock.GetUtcNow();
        List<double> pressedAt = [];
        h.Fake.Respond(DeviceMethods.InteractionsPress, _ =>
        {
            pressedAt.Add((h.Clock.GetUtcNow() - swipedAt.Value).TotalMilliseconds);
            if (pressedAt.Count == 1)
            {
                throw Covered();
            }

            return new JsonObject();
        });
        var about = await Located(session, About());

        await Tap(session, about, TestCall(2_000));

        Assert.Equal(presses, pressedAt.ToArray());
        _ = when;
    }

    /// <summary>A Settings screen whose About cell sits at <paramref name="y"/>.</summary>
    private static JsonObject AboutAt(double y) =>
        FakeDeviceClient.SnapshotOf(
            SettingsNodes.Select(node => node.Label == "About" ? node with { Rect = new Rect(0, y, 390, 44) } : node)
        );

    [Fact]
    public async Task Does_not_count_a_covered_toggle_that_reached_the_wanted_state_while_it_waited_as_an_action()
    {
        var h = Transit(500);
        Drive(h);
        var session = await OpenAttempt(h);
        h.Clock.Advance(TimeSpan.FromMilliseconds(600));
        CoveredFor(h, DeviceMethods.InteractionsPress, 1);
        var captures = 0;
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
        {
            captures += 1;
            var withoutSearch = SettingsNodes.Where(node => node.Label != "Search").ToList();
            var turnedOn = withoutSearch
                .Select(node => node.Label == "Airplane Mode" ? node with { Value = "1" } : node)
                .ToList();
            var nodes = captures switch
            {
                1 => withoutSearch,
                2 => turnedOn,
                _ => SettingsNodes.ToList(),
            };
            return FakeDeviceClient.SnapshotOf(nodes, ("refsGeneration", (JsonNode?)JsonValue.Create(captures)));
        });
        var toggle = await Located(
            session,
            LocatorExpression.For("label", TextMatch.FromString("Airplane Mode"), new TextMatchOptions(), "value")
        );
        await session.PerformAsync(toggle, new LocatorAction.Check(), TestCall(), CancellationToken.None);
        var search = await Observed(session, "Search");
        var startedAt = h.Clock.GetUtcNow();

        await Tap(session, search, TestCall());

        Assert.Equal(startedAt, h.Clock.GetUtcNow());
        Assert.Equal(2, Presses(h));
    }

    [Theory]
    [InlineData("check", "Airplane Mode", "0", "1")]
    [InlineData("focus", "Search", null, null)]
    public async Task Does_not_check_or_focus_again_when_the_retrys_capture_shows_the_requested_state_with_too_little_time_left_for_another_press(
        string kind,
        string label,
        string? fromValue,
        string? toValue
    )
    {
        var h = Transit(0);
        Drive(h);
        var session = await OpenAttempt(h);
        JsonObject Screen(string? value, bool? focused) =>
            FakeDeviceClient.SnapshotOf(
                SettingsNodes.Select(node =>
                    node.Label == label
                        ? node with
                        {
                            Value = kind == "check" ? value : node.Value,
                            Focused = focused,
                        }
                        : node
                )
            );
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => Screen(fromValue, kind == "focus" ? false : null));
        var control = await Located(
            session,
            LocatorExpression.For("label", TextMatch.FromString(label), new TextMatchOptions(), "value")
        );
        h.Fake.RespondAsync(DeviceMethods.CaptureSnapshot, (_, _) =>
        {
            h.Clock.Spend(TimeSpan.FromMilliseconds(400));
            return Task.FromResult<JsonNode?>(Screen(toValue, kind == "focus" ? true : null));
        });
        h.Fake.RespondAsync(DeviceMethods.InteractionsPress, (_, _) =>
        {
            h.Clock.Spend(TimeSpan.FromMilliseconds(300));
            return Task.FromException<JsonNode?>(Covered());
        });

        await session.PerformAsync(
            control,
            kind == "check" ? new LocatorAction.Check() : new LocatorAction.Focus(),
            TestCall(),
            CancellationToken.None
        );

        Assert.Equal(1, Presses(h));
    }

    [Fact]
    public async Task Does_not_tap_again_after_a_covered_refusal_that_may_have_sent_input()
    {
        var h = Transit(0);
        Drive(h);
        var session = await OpenAttempt(h);
        CoveredFor(h, DeviceMethods.InteractionsPress, int.MaxValue, () => Covered(TargetCovered, "unknown"));
        var about = await Located(session, About());

        var failure = await Assert.ThrowsAsync<EngineException>(() => Tap(session, about, TestCall()));

        Assert.Equal("ENGINE_FAILURE", failure.Code);
        Assert.Equal(1, Presses(h));
    }

    [Fact]
    public async Task Fails_the_agents_own_tap_on_a_covered_control_its_locator_found_at_once()
    {
        var h = Transit(0);
        Drive(h);
        var session = await OpenAttempt(h);
        CoveredFor(h, DeviceMethods.InteractionsPress, int.MaxValue);
        var about = await Located(session, About());
        var startedAt = h.Clock.GetUtcNow();

        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            Tap(session, about, TestCall(origin: OperationOrigin.Agent))
        );

        Assert.Equal("NOT_ACTIONABLE", failure.Code);
        Assert.Equal($"perform tap failed: {TargetCoveredText} Hint: {TargetCoveredHint}", failure.Message);
        Assert.Equal(startedAt, h.Clock.GetUtcNow());
        Assert.Equal(1, Presses(h));
    }

    [Fact]
    public async Task Fails_a_covered_long_press_with_the_cover_when_the_time_left_after_the_retrys_capture_cannot_fit_both_the_hold_and_the_refused_send()
    {
        var h = Transit(0);
        Drive(h);
        var session = await OpenAttempt(h);
        var about = await Located(session, About());
        h.Fake.RespondAsync(DeviceMethods.CaptureSnapshot, (_, _) =>
        {
            h.Clock.Spend(TimeSpan.FromMilliseconds(100));
            return Task.FromResult<JsonNode?>(FakeDeviceClient.SettingsSnapshot());
        });
        h.Fake.RespondAsync(DeviceMethods.InteractionsLongPress, (_, _) =>
        {
            h.Clock.Spend(TimeSpan.FromMilliseconds(200));
            return Task.FromException<JsonNode?>(Covered());
        });
        var before = h.Fake.Calls.Count;

        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(
                about,
                new LocatorAction.LongPress(TimeSpan.FromMilliseconds(500)),
                TestCall(),
                CancellationToken.None
            )
        );

        Assert.Equal("NOT_ACTIONABLE", failure.Code);
        Assert.Equal($"perform longPress failed: {TargetCoveredText} Hint: {TargetCoveredHint}", failure.Message);
        Assert.Equal(
            [DeviceMethods.InteractionsLongPress, DeviceMethods.CaptureSnapshot],
            h.Fake.Methods().Skip(before)
        );
    }

    [Fact]
    public async Task Does_not_wait_out_the_transition_after_a_retried_tap_on_a_control_the_screen_showed_right_before_the_tap_landed()
    {
        var h = Transit(500);
        Drive(h);
        var session = await OpenAttempt(h);
        h.Clock.Advance(TimeSpan.FromMilliseconds(600));
        CoveredFor(h, DeviceMethods.InteractionsPress, 1);
        var captures = 0;
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
        {
            captures += 1;
            return FakeDeviceClient.SnapshotOf(
                captures == 1 ? SettingsNodes.Where(node => node.Label != "Search") : SettingsNodes,
                ("refsGeneration", (JsonNode?)JsonValue.Create(captures))
            );
        });
        await Tap(session, await Located(session, About()), TestCall());
        var search = await Observed(session, "Search");
        var startedAt = h.Clock.GetUtcNow();

        await Tap(session, search, TestCall());

        Assert.Equal(TimeSpan.FromMilliseconds(100), h.Clock.GetUtcNow() - startedAt);
    }

    [Fact]
    public async Task Sends_the_key_after_a_retried_focus_tap_went_out_even_when_the_tap_took_the_time_a_covered_retry_keeps_for_its_first_send()
    {
        var h = Transit(0);
        Drive(h);
        var session = await OpenAttempt(h);
        var search = await Located(session, Search);
        var presses = 0;
        h.Fake.RespondAsync(DeviceMethods.InteractionsPress, (_, _) =>
        {
            presses += 1;
            if (presses > 1)
            {
                h.Clock.Spend(TimeSpan.FromMilliseconds(350));
                return Task.FromResult<JsonNode?>(new JsonObject());
            }

            h.Clock.Spend(TimeSpan.FromMilliseconds(300));
            return Task.FromException<JsonNode?>(Covered());
        });

        await session.PerformAsync(search, new LocatorAction.Press("a"), TestCall(), CancellationToken.None);

        Assert.Equal(2, Presses(h));
        Assert.Equal(1, h.Fake.Methods().Count(method => method == DeviceMethods.InteractionsType));
    }

    private static Screen ScreenFor(DeviceSession session) =>
        new(
            new LocatorEngine(
                new LocatorEngineOptions
                {
                    Observe = session.ObserveAsync,
                    Locate = async (expression, timeout, token) =>
                        (await session.LocateAsync(expression, timeout, token)).ToArray(),
                    Perform = (node, action, operation, token) => session.PerformAsync(node, action, operation, token),
                    Cancellation = () => CancellationToken.None,
                    ActionTimeout = TimeSpan.FromSeconds(5),
                    AssertionTimeout = TimeSpan.FromSeconds(5),
                }
            ),
            () => { }
        );

    [Fact]
    public async Task Does_not_press_a_key_into_an_editable_combobox_that_became_a_picker_while_it_was_covered_when_the_locator_resolves_it_again()
    {
        var h = Android(0);
        var city = N(
            "@e3",
            index: 2,
            parentIndex: 0,
            depth: 1,
            type: "android.widget.Spinner",
            identifier: $"{AndroidAppPackage}:id/city",
            label: "City",
            editable: true,
            rect: R(0, 300, 390, 44)
        );
        var pressed = false;
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            FakeDeviceClient.SnapshotOf(
                [
                    AndroidIdNodes()[0],
                    N(
                        "@e2",
                        index: 1,
                        parentIndex: 0,
                        depth: 1,
                        type: "android.widget.EditText",
                        identifier: $"{AndroidAppPackage}:id/name",
                        label: "Name",
                        focused: true,
                        rect: R(0, 200, 390, 44)
                    ),
                    pressed ? city with { Editable = false } : city,
                ],
                ("appName", "with-maui"),
                ("appBundleId", AndroidAppPackage)
            )
        );
        h.Fake.Respond(DeviceMethods.InteractionsPress, _ =>
        {
            pressed = true;
            throw Covered();
        });
        var session = await OpenAttempt(h);
        var screen = ScreenFor(session);

        var failure = await Assert.ThrowsAsync<TestException>(() => screen.GetByTestId("city").PressAsync("x"));

        Assert.Equal("ACTION_FAILED", failure.Code);
        Assert.Contains(
            "stopped taking keys while it waited for its cover to go, so the key would reach whichever field has focus; nothing was sent",
            failure.Message,
            StringComparison.Ordinal
        );
        Assert.Equal(1, Presses(h));
        Assert.DoesNotContain(DeviceMethods.InteractionsType, h.Fake.Methods());
    }

    [Fact]
    public async Task Lets_the_locator_resolve_a_covered_tap_again_when_its_retry_was_refused_with_a_stale_ref()
    {
        var h = Transit(0);
        var presses = 0;
        h.Fake.RespondAsync(DeviceMethods.InteractionsPress, (_, _) =>
        {
            presses += 1;
            if (presses == 1)
            {
                return Task.FromException<JsonNode?>(Covered());
            }

            if (presses == 2)
            {
                return Task.FromException<JsonNode?>(
                    new AgentDeviceError(
                        "COMMAND_FAILED",
                        "Ref @e4 belongs to an expired ref frame — a device action since the snapshot invalidated it",
                        new Dictionary<string, object?> { ["reason"] = "ref_frame_expired", ["dispatched"] = "unknown" }
                    )
                );
            }

            return Task.FromResult<JsonNode?>(new JsonObject());
        });
        var session = await OpenAttempt(h);
        var screen = ScreenFor(session);

        await screen.GetByTestId("ABOUT").TapAsync();

        Assert.Equal(3, presses);
    }

    [Fact]
    public async Task Reports_a_covered_tap_cancelled_during_its_pause_as_CANCELLED()
    {
        var h = Transit(0);
        var session = await OpenAttempt(h);
        CoveredFor(h, DeviceMethods.InteractionsPress, int.MaxValue);
        var about = await Located(session, About());
        using var caller = new CancellationTokenSource();
        var paused = false;
        h.Waits.Wait = (span, token) =>
        {
            if (paused)
            {
                h.Clock.Spend(span);
                return Task.CompletedTask;
            }

            paused = true;
            h.Clock.Advance(-span);
            h.Clock.Advance(TimeSpan.FromMilliseconds(50));
            caller.Cancel();
            return Task.FromCanceled(token);
        };
        var startedAt = h.Clock.GetUtcNow();

        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            Tap(session, about, TestCall(1_000, OperationOrigin.Test, caller.Token))
        );

        Assert.Equal("CANCELLED", failure.Code);
        Assert.Equal(TimeSpan.FromMilliseconds(50), h.Clock.GetUtcNow() - startedAt);
        Assert.Equal(1, Presses(h));
    }

    [Fact]
    public async Task Keeps_a_covered_tap_in_flight_through_its_pauses_until_its_last_try_ends()
    {
        var h = Transit(0);
        var session = await OpenAttempt(h);
        CoveredFor(h, DeviceMethods.InteractionsPress, int.MaxValue);
        var about = await Located(session, About());
        var paused = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        var pauses = 0;
        h.Waits.Wait = (span, _) =>
        {
            h.Clock.Spend(span);
            if (Interlocked.Increment(ref pauses) == 1)
            {
                paused.SetResult();
                return release.Task;
            }

            return Task.CompletedTask;
        };
        var settled = new TaskCompletionSource<DateTimeOffset>();
        var ended = EndedAtAsync();
        await paused.Task.WaitAsync(TimeSpan.FromSeconds(30));
        session.Surface.WhenSettled(() => settled.TrySetResult(h.Clock.GetUtcNow()));
        release.SetResult();

        var endedAt = await ended;
        var settledAt = await settled.Task.WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Equal(endedAt, settledAt);
        async Task<DateTimeOffset> EndedAtAsync()
        {
            await Assert.ThrowsAsync<EngineException>(() => Tap(session, about, TestCall()));
            return h.Clock.GetUtcNow();
        }
    }

    [Fact]
    public async Task Fails_with_the_cover_when_the_call_times_out_during_the_pause_before_a_retry()
    {
        var h = Transit(0);
        var session = await OpenAttempt(h);
        CoveredFor(h, DeviceMethods.InteractionsPress, int.MaxValue);
        var about = await Located(session, About());
        using var timeout = new CancellationTokenSource();
        var paused = false;
        h.Waits.Wait = (span, token) =>
        {
            if (paused)
            {
                h.Clock.Spend(span);
                return Task.CompletedTask;
            }

            paused = true;
            h.Clock.Advance(-span);
            h.Clock.Advance(TimeSpan.FromMilliseconds(50));
            timeout.Cancel();
            return Task.FromCanceled(token);
        };
        var startedAt = h.Clock.GetUtcNow();

        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            Tap(session, about, TestCall(1_000, OperationOrigin.Test, timeout.Token, timeout.Token))
        );

        Assert.Equal("NOT_ACTIONABLE", failure.Code);
        Assert.Equal($"perform tap failed: {TargetCoveredText} Hint: {TargetCoveredHint}", failure.Message);
        Assert.Equal(TimeSpan.FromMilliseconds(50), h.Clock.GetUtcNow() - startedAt);
        Assert.Equal(1, Presses(h));
    }

    [Fact]
    public async Task Does_not_tap_a_look_alike_in_another_row_when_the_covered_row_goes_away()
    {
        var h = Transit(0);
        Drive(h);
        var session = await OpenAttempt(h);
        CoveredFor(h, DeviceMethods.InteractionsPress, 1);
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => FakeDeviceClient.SnapshotOf(Rows));
        var rowA = await Located(session, DeleteIn("row-a"));
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            FakeDeviceClient.SnapshotOf(Rows.Where(node => node.Ref is not "@e2" and not "@e3"))
        );

        var failure = await Assert.ThrowsAsync<EngineException>(() => Tap(session, rowA, TestCall()));

        Assert.Equal("NODE_STALE", failure.Code);
        Assert.True(failure.Retryable);
        Assert.Matches(@"^node \S+ changed while the action waited for its cover to go; re-resolve$", failure.Message);
        Assert.Equal(1, Presses(h));
    }

    [Fact]
    public async Task Does_not_fill_a_covered_field_that_became_secure_while_it_waited()
    {
        var h = Transit(0);
        Drive(h);
        var session = await OpenAttempt(h);
        CoveredFor(h, DeviceMethods.InteractionsFill, int.MaxValue);
        var search = await Located(session, Search);
        var captures = 0;
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
        {
            captures += 1;
            return FakeDeviceClient.SnapshotOf(
                SettingsNodes.Select(node =>
                    captures > 1 && node.Label == "Search" ? node with { Password = true } : node
                )
            );
        });

        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(
                search,
                new LocatorAction.Fill("blue", Sensitive: false),
                TestCall(),
                CancellationToken.None
            )
        );

        Assert.Equal("NODE_STALE", failure.Code);
        Assert.True(failure.Retryable);
        Assert.Equal(1, Fills(h));
    }

    [Fact]
    public async Task Does_not_tap_a_covered_button_again_after_its_test_id_moved_to_a_switch()
    {
        var h = Transit(0);
        Drive(h);
        var session = await OpenAttempt(h);
        CoveredFor(h, DeviceMethods.InteractionsPress, int.MaxValue);
        var back = await Located(session, TestIdQuery("BackButton"));
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            FakeDeviceClient.SnapshotOf(
                SettingsNodes.Select(node =>
                    node.Identifier == "BackButton" ? node with { Type = "switch", Value = "0" } : node
                )
            )
        );

        var failure = await Assert.ThrowsAsync<EngineException>(() => Tap(session, back, TestCall()));

        Assert.Equal("NODE_STALE", failure.Code);
        Assert.True(failure.Retryable);
        Assert.Equal(1, Presses(h));
    }

    [Fact]
    public async Task Fails_a_covered_node_from_an_observation_at_once_as_a_step_replayed_from_the_cache()
    {
        var h = Transit(0);
        Drive(h);
        var session = await OpenAttempt(h);
        CoveredFor(h, DeviceMethods.InteractionsPress, int.MaxValue);
        var about = await Observed(session, "About");
        var startedAt = h.Clock.GetUtcNow();

        var failure = await Assert.ThrowsAsync<EngineException>(() => Tap(session, about, TestCall()));

        Assert.Equal("NOT_ACTIONABLE", failure.Code);
        Assert.Equal($"perform tap failed: {TargetCoveredText} Hint: {TargetCoveredHint}", failure.Message);
        Assert.Equal(startedAt, h.Clock.GetUtcNow());
        Assert.Equal(1, Presses(h));
    }

    [Fact]
    public async Task Taps_the_first_of_several_look_alikes_again_by_its_locator_once_its_cover_is_gone_after_a_look_alike_took_its_place()
    {
        var h = Transit(0);
        Drive(h);
        var session = await OpenAttempt(h);
        CoveredFor(h, DeviceMethods.InteractionsPress, 1);
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => FakeDeviceClient.SnapshotOf(Rows));
        var deletes = Delete();
        var button = await Located(
            session,
            new LocatorExpression
            {
                Kind = "index",
                Source = deletes,
                Index = 0,
            }
        );
        var moved = new Dictionary<string, double>
        {
            ["@e2"] = 400,
            ["@e3"] = 410,
            ["@e4"] = 100,
            ["@e5"] = 110,
        };
        var swapped = Rows.Select(node =>
                moved.TryGetValue(node.Ref!, out var y) && node.Rect is { } rect
                    ? node with
                    {
                        Rect = rect with { Y = y },
                    }
                    : node
            )
            .ToArray();
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => FakeDeviceClient.SnapshotOf(swapped));

        await Tap(session, button, TestCall());

        var presses = h
            .Fake.Calls.Where(call => call.Method == DeviceMethods.InteractionsPress)
            .Select(call => call.Args!)
            .ToList();
        Assert.Equal(2, presses.Count);
        JsonAssert.Args("""{"ref":"@e3"}""", presses[0]);
        JsonAssert.Args("""{"ref":"@e3"}""", presses[1]);
    }

    [Fact]
    public async Task Fails_a_covered_tap_as_stale_when_its_locator_matches_more_than_one_node_after_the_cover()
    {
        var h = Transit(0);
        Drive(h);
        var session = await OpenAttempt(h);
        CoveredFor(h, DeviceMethods.InteractionsPress, int.MaxValue);
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            FakeDeviceClient.SnapshotOf(Rows.Where(node => node.Ref != "@e5"))
        );
        var button = await Located(session, Delete());
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => FakeDeviceClient.SnapshotOf(Rows));

        var failure = await Assert.ThrowsAsync<EngineException>(() => Tap(session, button, TestCall()));

        Assert.Equal("NODE_STALE", failure.Code);
        Assert.True(failure.Retryable);
        Assert.Equal(1, Presses(h));
    }

    [Theory]
    [InlineData("stop moving after a swipe", 0, 0)]
    [InlineData("finish its transition after a tap", 500, 1)]
    public async Task Fails_a_covered_tap_as_stale_when_its_locator_matches_more_than_one_node_while_it_waits_for_the_screen_to_settle(
        string when,
        int transition,
        int prepare
    )
    {
        var hiddenOnRetry = prepare == 0 ? new[] { "@e5" } : new[] { "@e4", "@e5" };
        var h = Transit(transition);
        Drive(h);
        var session = await OpenAttempt(h);
        var presses = 0;
        var retryCaptures = 0;
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
        {
            IReadOnlyCollection<string> hidden = ["@e5"];
            if (presses > 0)
            {
                retryCaptures += 1;
                hidden = retryCaptures < 2 ? hiddenOnRetry : [];
            }

            return FakeDeviceClient.SnapshotOf(Rows.Where(node => !hidden.Contains(node.Ref!)));
        });
        if (prepare == 0)
        {
            await session.PerformAsync(
                await RootOf(session),
                new LocatorAction.Swipe(ScrollDirection.Down, 0.5, TimeSpan.FromMilliseconds(400)),
                TestCall(),
                CancellationToken.None
            );
        }
        else
        {
            h.Clock.Advance(TimeSpan.FromMilliseconds(600));
            await Tap(session, await Observed(session, "Row A"), TestCall());
        }

        h.Fake.Respond(DeviceMethods.InteractionsPress, _ =>
        {
            presses += 1;
            if (presses == 1)
            {
                throw Covered();
            }

            return new JsonObject();
        });
        var button = await Located(session, Delete());

        var failure = await Assert.ThrowsAsync<EngineException>(() => Tap(session, button, TestCall()));

        Assert.Equal("NODE_STALE", failure.Code);
        Assert.True(failure.Retryable);
        Assert.Matches(@"^node \S+ changed while the action waited for its cover to go; re-resolve$", failure.Message);
        Assert.Equal(1, presses);
        _ = when;
    }

    [Fact]
    public async Task Reports_a_covered_drag_whose_drop_target_went_away_as_stale()
    {
        var h = Transit(0);
        Drive(h);
        var session = await OpenAttempt(h);
        CoveredFor(h, DeviceMethods.InteractionsDrag, int.MaxValue);
        var about = await Located(session, About());
        var back = await Located(session, TestIdQuery("BackButton"));
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            FakeDeviceClient.SnapshotOf(SettingsNodes.Where(node => node.Ref != "@e3"))
        );

        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(about, new LocatorAction.DragTo(back.Ref), TestCall(), CancellationToken.None)
        );

        Assert.Equal("NODE_STALE", failure.Code);
        Assert.True(failure.Retryable);
        Assert.Matches(@"^node \S+ changed while the action waited for its cover to go; re-resolve$", failure.Message);
        Assert.Equal(1, Drags(h));
    }

    [Fact]
    public async Task Drags_again_to_the_drop_target_where_the_retrys_capture_shows_it()
    {
        var h = Transit(0);
        Drive(h);
        var session = await OpenAttempt(h);
        CoveredFor(h, DeviceMethods.InteractionsDrag, 1);
        var about = await Located(session, About());
        var back = await Located(session, TestIdQuery("BackButton"));
        var moved = SettingsNodes
            .Select(node => node.Label == "Back" ? node with { Ref = "@e33", Rect = R(0, 600, 390, 44) } : node)
            .ToArray();
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            FakeDeviceClient.SnapshotOf(moved, ("refsGeneration", (JsonNode?)JsonValue.Create(9)))
        );

        await session.PerformAsync(about, new LocatorAction.DragTo(back.Ref), TestCall(), CancellationToken.None);

        var drags = h
            .Fake.Calls.Where(call => call.Method == DeviceMethods.InteractionsDrag)
            .Select(call => call.Args!)
            .ToList();
        Assert.Equal(2, drags.Count);
        JsonAssert.Args("""{"source":"@e4~s2","destination":"@e3~s2"}""", drags[0]);
        JsonAssert.Args("""{"source":"@e4~s9","destination":"@e33~s9"}""", drags[1]);
    }
}
