// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;
using static E2E.Mobile.Tests.RawNodes;
using static E2E.Mobile.Tests.Screens;

namespace E2E.Mobile.Tests.EngineInput;

/// <summary>Upstream's <c>describe('input freshness')</c> of <c>packages/mobile/tests/unit/engine-input.test.ts</c>.</summary>
public sealed class InputFreshnessTests
{
    /// <summary>Upstream's <c>form(y, changes)</c>: the secure field <c>Account</c> and its neighbor, after a slow accessibility capture.</summary>
    private static JsonObject Account(
        double y = 237,
        Func<RawNode, RawNode>? change = null,
        params (string Key, JsonNode? Value)[] more
    )
    {
        var field = N(
            "@e20",
            index: 1,
            parentIndex: 0,
            depth: 1,
            type: "secure-text-field",
            label: "Account",
            identifier: "account",
            rect: R(40, y, 322, 49)
        );
        List<RawNode> nodes =
        [
            SettingsNodes[0],
            change?.Invoke(field) ?? field,
            N(
                "@e21",
                index: 2,
                parentIndex: 0,
                depth: 1,
                type: "text-field",
                label: "Username",
                identifier: "username",
                rect: R(40, 218, 322, 49)
            ),
        ];
        return FakeDeviceClient.SnapshotOf(nodes, more);
    }

    private static Harness WithTransition(int milliseconds) =>
        Harness.Create(options => options with { TransitionMilliseconds = milliseconds });

    private static int Snapshots(Harness h) => h.Fake.Methods().Count(method => method == "capture.snapshot");

    private static int Fills(Harness h) => h.Fake.Methods().Count(method => method == "interactions.fill");

    private static double Waited(Harness h, int since) => h.Delays.Skip(since).Sum(delay => delay.TotalMilliseconds);

    private static LocatorAction Typing(string kind, bool sensitive) =>
        kind == "fill" ? new LocatorAction.Fill("example", sensitive) : new LocatorAction.Clear();

    private static string Fill(string @ref, string text) => $$"""{"ref":"{{@ref}}","text":"{{text}}"}""";

    /// <summary>A uniquely identified field and its neighbor, as upstream's <c>form</c>, with the field's type and what it holds named.</summary>
    private static JsonObject Form(RawNode field, RawNode? inside = null)
    {
        var account = field with
        {
            Ref = "@e20",
            Index = 1,
            ParentIndex = 0,
            Depth = 1,
            Label = "Account",
            Identifier = "account",
            Rect = R(40, 237, 322, 49),
        };
        List<RawNode> nodes =
        [
            SettingsNodes[0],
            account,
            N(
                "@e21",
                index: 2,
                parentIndex: 0,
                depth: 1,
                type: "text-field",
                label: "Username",
                identifier: "username",
                rect: R(40, 218, 322, 49)
            ),
        ];
        if (inside is not null)
        {
            nodes.Add(inside);
        }

        return FakeDeviceClient.SnapshotOf(nodes);
    }

    // agent-device 0.21.33's simulator accessibility tree reads a Compose Multiplatform field as an unclassified
    // `Other`: an empty one over the placeholder it draws, a filled one with its text as the value.
    private static JsonObject Unclassified(string? value = null, RawNode? inside = null) =>
        Form(N(type: "Other", value: value), inside);

    private static RawNode Child(string type, string label) =>
        N("@e22", index: 3, parentIndex: 1, depth: 2, type: type, label: label, rect: R(52, 252, 101, 18));

    private static LocatorAction Act(string kind) =>
        kind == "fill" ? new LocatorAction.Fill("example") : new LocatorAction.Clear();

    public static TheoryData<OperationOrigin, string, string> Cases(params string[] names)
    {
        var data = new TheoryData<OperationOrigin, string, string>();
        foreach (var name in names)
        {
            foreach (var origin in new[] { OperationOrigin.Test, OperationOrigin.Agent })
            {
                foreach (var kind in new[] { "fill", "clear" })
                {
                    data.Add(origin, kind, name);
                }
            }
        }

        return data;
    }

    public static TheoryData<OperationOrigin, string, string> ActsCases() =>
        Cases("empty, over its placeholder", "filled");

    public static TheoryData<OperationOrigin, string, string> RejectsCases() =>
        Cases("childless and valueless, like a React Native Pressable", "holding a control");

    [Theory]
    [MemberData(nameof(ActsCases))]
    public async Task Acts_on_an_unclassified_iOS_field_for_origin_and_kind(
        OperationOrigin origin,
        string kind,
        string field
    )
    {
        var h = Harness.Create();
        var session = await OpenAttempt(h);
        var snapshot =
            field == "filled" ? Unclassified("Grace") : Unclassified(inside: Child("static-text", "Ada Lovelace"));
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => snapshot.DeepClone());
        var observed = await Observed(session, "Account");

        await session.PerformAsync(observed, Act(kind), new OperationContext(origin), CancellationToken.None);

        JsonAssert.Args(
            kind == "fill" ? """{"ref":"@e20","text":"example"}""" : """{"ref":"@e20","text":""}""",
            h.Fake.LastArgs("interactions.fill") is { } args ? Strip(args) : null
        );
    }

    [Theory]
    [InlineData("text-field", "abc\n", "UNSUPPORTED_CAPABILITY", null)]
    [InlineData("text-view", "line1\nline2", "filled", """{"ref":"@e20","text":"line1\nline2"}""")]
    public async Task Fills_a_line_break_into_an_iOS_field_only_when_it_holds_several_lines_as_typing_starts(
        string type,
        string value,
        string outcome,
        string? sent
    )
    {
        var h = Harness.Create();
        var session = await OpenAttempt(h);
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => Account(change: field => field with { Type = "text-view" }));
        var field = await Observed(session, "Account");
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => Account(change: held => held with { Type = type }));

        var result = "filled";
        try
        {
            await session.PerformAsync(
                field,
                new LocatorAction.Fill(value),
                OperationContext.Test,
                CancellationToken.None
            );
        }
        catch (EngineException cause)
        {
            result = cause.Code;
        }

        Assert.Equal(outcome, result);
        var args = h.Fake.LastArgs("interactions.fill");
        if (sent is null)
        {
            Assert.Null(args);
        }
        else
        {
            JsonAssert.Args(sent, Strip(args!));
        }
    }

    [Theory]
    [MemberData(nameof(RejectsCases))]
    public async Task Rejects_an_unclassified_iOS_element_for_origin_and_kind(
        OperationOrigin origin,
        string kind,
        string element
    )
    {
        var h = Harness.Create();
        var session = await OpenAttempt(h);
        var snapshot = element == "holding a control" ? Unclassified(inside: Child("button", "Clear")) : Unclassified();
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => snapshot.DeepClone());
        var observed = await Observed(session, "Account");

        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(observed, Act(kind), new OperationContext(origin), CancellationToken.None)
        );

        Assert.Equal("UNSUPPORTED_CAPABILITY", failure.Code);
        Assert.False(failure.Retryable);
        Assert.DoesNotContain("interactions.fill", h.Fake.Methods());
    }

    [Theory]
    [MemberData(nameof(GainedControlCases))]
    public async Task Rejects_an_unclassified_iOS_element_that_gained_a_control(
        string when,
        OperationOrigin origin,
        int refusals,
        bool swiped,
        int hiddenFor
    )
    {
        var h = Harness.Create(options => options with { TransitionMilliseconds = 0 });
        var session = await OpenAttempt(h);
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => Unclassified(inside: Child("static-text", "Loading")));
        if (swiped)
        {
            await session.PerformAsync(
                await RootOf(session),
                new LocatorAction.Swipe(ScrollDirection.Down, 0.5, TimeSpan.FromMilliseconds(400)),
                OperationContext.Test with
                {
                    Timeout = TimeSpan.FromSeconds(30),
                },
                CancellationToken.None
            );
        }

        var element = Assert.Single(
            await session.LocateAsync(
                LocatorExpression.For("testid", TextMatch.FromString("account"), new TextMatchOptions(), "value"),
                TimeSpan.FromSeconds(30),
                CancellationToken.None
            )
        );
        var refused = 0;
        var shown = 0;
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
        {
            var ready = refused >= refusals;
            if (ready)
            {
                shown += 1;
            }

            return Unclassified(inside: Child(ready && shown > hiddenFor ? "button" : "static-text", "Loading"));
        });
        h.Fake.Respond(DeviceMethods.InteractionsFill, _ =>
        {
            if (refused >= refusals)
            {
                return new JsonObject();
            }

            refused += 1;
            throw new AgentDeviceError(
                "COMMAND_FAILED",
                "@e20 is covered by another visible element and cannot be tapped safely",
                new Dictionary<string, object?> { ["reason"] = "target_covered", ["dispatched"] = "no" }
            );
        });

        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(
                element,
                new LocatorAction.Fill("example"),
                new OperationContext(origin) { Timeout = TimeSpan.FromSeconds(30) },
                CancellationToken.None
            )
        );

        Assert.Equal("UNSUPPORTED_CAPABILITY", failure.Code);
        Assert.False(failure.Retryable);
        Assert.Equal(refusals, Fills(h));
        _ = when;
    }

    public static TheoryData<string, OperationOrigin, int, bool, int> GainedControlCases() =>
        new()
        {
            { "before typing", OperationOrigin.Agent, 0, false, 0 },
            { "while a cover kept the fill from landing", OperationOrigin.Test, 1, false, 0 },
            {
                "while it waited for the screen to stop moving after a swipe and a cover kept the fill from landing",
                OperationOrigin.Test,
                1,
                true,
                1
            },
        };

    public static TheoryData<OperationOrigin, string> GainedCases()
    {
        var data = new TheoryData<OperationOrigin, string>();
        foreach (var origin in new[] { OperationOrigin.Test, OperationOrigin.Agent })
        {
            foreach (var kind in new[] { "fill", "clear" })
            {
                data.Add(origin, kind);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(GainedCases))]
    public async Task Uses_one_fresh_binding_after_a_slow_capture_for_origin_and_kind(
        OperationOrigin origin,
        string kind
    )
    {
        var h = Harness.Create();
        var session = await OpenAttempt(h);
        h.Fake.RespondAsync(DeviceMethods.CaptureSnapshot, (_, _) =>
        {
            h.Clock.Spend(TimeSpan.FromMilliseconds(600));
            return Task.FromResult<JsonNode?>(Account());
        });
        var old = await Observed(session, "Account");
        var captures = Snapshots(h);
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => Account(126, field => field with { Ref = "@e42" }));

        await session.PerformAsync(
            old,
            Typing(kind, sensitive: true),
            new OperationContext(origin),
            CancellationToken.None
        );

        JsonAssert.Args(Fill("@e42", kind == "fill" ? "example" : ""), Strip(h.Fake.LastArgs("interactions.fill")!));
        Assert.Equal(captures + 1, Snapshots(h));
        Assert.Equal(1, Fills(h));
    }

    [Theory]
    [MemberData(nameof(GainedCases))]
    public async Task Acts_on_a_sliding_input_with_one_capture_for_origin_and_kind(OperationOrigin origin, string kind)
    {
        var h = Harness.Create();
        var session = await OpenAttempt(h);
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => Account(2000));
        var sliding = await Observed(session, "Account");
        var captures = Snapshots(h);
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => Account(126, field => field with { Ref = "@e42" }));
        var delays = h.Delays.Count;

        await session.PerformAsync(
            sliding,
            Typing(kind, sensitive: false),
            new OperationContext(origin),
            CancellationToken.None
        );

        JsonAssert.Args(Fill("@e42", kind == "fill" ? "example" : ""), Strip(h.Fake.LastArgs("interactions.fill")!));
        Assert.Equal(captures + 1, Snapshots(h));
        if (origin == OperationOrigin.Test)
        {
            Assert.True(Waited(h, delays) >= 500);
        }
    }

    [Theory]
    [MemberData(nameof(GainedCases))]
    public async Task Rejects_an_originally_non_input_target_before_waiting_or_capturing_for_origin_and_kind(
        OperationOrigin origin,
        string kind
    )
    {
        var h = Harness.Create();
        var session = await OpenAttempt(h);
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => Account(237, field => field with { Type = "button" }));
        var button = await Observed(session, "Account");
        var captures = Snapshots(h);
        var delays = h.Delays.Count;

        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(
                button,
                Typing(kind, sensitive: false),
                new OperationContext(origin),
                CancellationToken.None
            )
        );

        Assert.Equal("UNSUPPORTED_CAPABILITY", failure.Code);
        Assert.False(failure.Retryable);
        Assert.Equal(delays, h.Delays.Count);
        Assert.Equal(captures, Snapshots(h));
        Assert.DoesNotContain("interactions.fill", h.Fake.Methods());
    }

    [Theory]
    [InlineData(OperationOrigin.Test)]
    [InlineData(OperationOrigin.Agent)]
    public async Task Paces_digits_in_one_targeted_iOS_fill_for_a_test_or_an_agent(OperationOrigin origin)
    {
        var h = WithTransition(0);
        var session = await OpenAttempt(h);
        RawNode Field(RawNode node) => node with { Type = "text-field", Value = "(555) 123-4567" };
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => Account(237, Field));
        var old = await Observed(session, "Account");
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => Account(237, node => Field(node) with { Ref = "@e42" }));
        var before = h.Fake.Calls.Count;

        await session.PerformAsync(
            old,
            new LocatorAction.Fill("9998887777", Sensitive: false),
            new OperationContext(origin),
            CancellationToken.None
        );

        Assert.Equal(["capture.snapshot", "interactions.fill"], h.Fake.Methods().Skip(before));
        JsonAssert.Args(
            origin == OperationOrigin.Agent
                ? """{"ref":"@e42","text":"9998887777","delayMs":80,"settle":true,"settleQuietMs":150}"""
                : """{"ref":"@e42","text":"9998887777","delayMs":80}""",
            h.Fake.LastArgs("interactions.fill")
        );
    }

    [Theory]
    [InlineData(MobilePlatform.Android, "Search", "123456", false)]
    [InlineData(MobilePlatform.Ios, "Search", "123456", true)]
    [InlineData(MobilePlatform.Ios, "Password", "123456", false)]
    [InlineData(MobilePlatform.Ios, "Search", "A123", false)]
    [InlineData(MobilePlatform.Ios, "Search", "1", false)]
    public async Task Keeps_the_default_pace_on_a_platform_for_a_field_filled_with_a_value(
        MobilePlatform platform,
        string name,
        string value,
        bool sensitive
    )
    {
        var h = Harness.Create(options => options with { Platform = platform, TransitionMilliseconds = 0 });
        var session = await OpenAttempt(h);
        var field = await Observed(session, name);

        await session.PerformAsync(
            field,
            new LocatorAction.Fill(value, sensitive),
            OperationContext.Test,
            CancellationToken.None
        );

        JsonAssert.Args(Fill(name == "Password" ? "@e8" : "@e7", value), h.Fake.LastArgs("interactions.fill"));
    }

    private static string[] KeyboardActions(Harness h) =>
        [
            .. h
                .Fake.Calls.Where(call => call.Method == "command.keyboard")
                .Select(call => (string)call.Args!["action"]!),
        ];

    private static void ScriptKeyboardStatus(Harness h, Func<JsonNode?> status) =>
        h.Fake.Respond(DeviceMethods.CommandKeyboard, args =>
            (string?)args?["action"] == "status" ? status() : new JsonObject()
        );

    private static AgentDeviceError RunnerFailure(string message, string runnerErrorCode, string? dispatched = null)
    {
        var details = new Dictionary<string, object?> { ["runnerErrorCode"] = runnerErrorCode };
        if (dispatched is not null)
        {
            details["dispatched"] = dispatched;
        }

        return new AgentDeviceError("COMMAND_FAILED", message, details);
    }

    [Theory]
    [InlineData("TEXT_INPUT_NOT_FOCUSED")]
    [InlineData("TEXT_INPUT_SYNTHESIS_UNAVAILABLE")]
    public async Task Falls_back_to_the_keyboard_command_for_Enter_when_typing_a_newline_returns(string runnerErrorCode)
    {
        var h = Harness.Create();
        var session = await OpenAttempt(h);
        ScriptKeyboardStatus(h, () => new JsonObject { ["visible"] = true });
        h.Fake.Respond(DeviceMethods.InteractionsType, _ =>
            throw RunnerFailure("Typing newline refused before dispatch", runnerErrorCode)
        );

        await session.PressAsync("Enter", CancellationToken.None);

        JsonAssert.Args("""{"text":"\n"}""", h.Fake.LastArgs("interactions.type"));
        JsonAssert.Args("""{"action":"enter"}""", h.Fake.LastArgs("command.keyboard"));
    }

    [Fact]
    public async Task Does_not_fall_back_to_the_keyboard_command_for_Enter_when_typing_fails_with_an_unknown_dispatch_or_after_cancellation()
    {
        var h = Harness.Create();
        var session = await OpenAttempt(h);
        ScriptKeyboardStatus(h, () => new JsonObject { ["visible"] = true });
        h.Fake.Respond(DeviceMethods.InteractionsType, _ =>
            throw RunnerFailure("Main thread timed out", "MAIN_THREAD_TIMEOUT", "unknown")
        );
        var failed = await Assert.ThrowsAsync<EngineException>(() =>
            session.PressAsync("Enter", CancellationToken.None)
        );
        Assert.Equal("ENGINE_FAILURE", failed.Code);
        Assert.Equal(["status"], KeyboardActions(h));

        using var cancel = new CancellationTokenSource();
        h.Fake.Respond(DeviceMethods.InteractionsType, _ =>
        {
            cancel.Cancel();
            throw RunnerFailure("No focused text input was available for typing", "TEXT_INPUT_NOT_FOCUSED");
        });
        var cancelled = await Assert.ThrowsAsync<EngineException>(() => session.PressAsync("Enter", cancel.Token));
        Assert.Equal("CANCELLED", cancelled.Code);
        Assert.Equal(["status", "status"], KeyboardActions(h));

        h.Fake.Respond(DeviceMethods.CommandKeyboard, _ => throw RunnerFailure("Runner wedged", "RUNNER_WEDGED"));
        var wedged = await Assert.ThrowsAsync<EngineException>(() =>
            session.PressAsync("Enter", CancellationToken.None)
        );
        Assert.Equal("ENGINE_FAILURE", wedged.Code);
        Assert.Equal(["status", "status", "status"], KeyboardActions(h));
    }

    [Theory]
    [InlineData("hidden")]
    [InlineData("unreadable")]
    public async Task Sends_Enter_through_the_keyboard_command_without_typing_a_newline_when_keyboard_status_is(
        string state
    )
    {
        var h = Harness.Create();
        var session = await OpenAttempt(h);
        ScriptKeyboardStatus(h, () =>
            state == "hidden"
                ? new JsonObject { ["visible"] = false }
                : throw RunnerFailure(
                    "Could not determine whether the software keyboard is visible",
                    "OBSERVATION_UNAVAILABLE",
                    "no"
                )
        );

        await session.PressAsync("Enter", CancellationToken.None);

        Assert.Equal(["status", "enter"], KeyboardActions(h));
        Assert.DoesNotContain("interactions.type", h.Fake.Methods());
    }

    [Fact]
    public async Task Reuses_a_fresh_snapshot_keyboard_reading_for_locator_Enter_and_re_checks_status_after_tapping_an_unfocused_field()
    {
        var h = WithTransition(0);
        var session = await OpenAttempt(h);
        void SearchWith(bool focused, bool shown) =>
            h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => FakeDeviceClient.SnapshotOf(
                    SettingsNodes.Select(node => node.Label == "Search" ? node with { Focused = focused } : node),
                    (
                        "keyboard",
                        shown
                            ? new JsonObject
                            {
                                ["kind"] = "visible",
                                ["frame"] = new JsonObject
                                {
                                    ["x"] = 0,
                                    ["y"] = 550,
                                    ["width"] = 390,
                                    ["height"] = 294,
                                },
                            }
                            : new JsonObject { ["kind"] = "absent" }
                    )
                ));
        async Task<List<RecordedCall>> PressEnterAsync()
        {
            var search = await Observed(session, "Search");
            var before = h.Fake.Calls.Count;
            await session.PerformAsync(
                search,
                new LocatorAction.Press("Enter"),
                OperationContext.Test,
                CancellationToken.None
            );
            return [.. h.Fake.Calls.Skip(before)];
        }

        SearchWith(focused: true, shown: false);
        JsonAssert.Calls(await PressEnterAsync(), 0, ("command.keyboard", """{"action":"enter"}"""));

        SearchWith(focused: true, shown: true);
        JsonAssert.Calls(await PressEnterAsync(), 0, ("interactions.type", """{"text":"\n"}"""));

        SearchWith(focused: false, shown: false);
        ScriptKeyboardStatus(h, () => new JsonObject { ["visible"] = true });
        JsonAssert.Calls(
            await PressEnterAsync(),
            0,
            ("interactions.press", """{"ref":"@e7"}"""),
            ("command.keyboard", """{"action":"status"}"""),
            ("interactions.type", """{"text":"\n"}""")
        );
    }

    [Theory]
    [InlineData("tagged")]
    [InlineData("daemon-only")]
    public async Task Sends_Enter_through_the_keyboard_command_on_an_iOS_device_a_lease_provides(string label)
    {
        var h = Harness.Create();
        var binding =
            label == "tagged"
                ? new SlotBinding
                {
                    LeaseId = "lease-1",
                    Client = new JsonObject { ["leaseProvider"] = "revyl" },
                }
                : new SlotBinding { LeaseId = "lease-1", Daemon = new DeviceDaemon("https://daemon.example") };
        var session = await h.Boot(binding: binding);
        await session.RestartAsync(CancellationToken.None);

        await session.PressAsync("Enter", CancellationToken.None);

        Assert.Equal(["enter"], KeyboardActions(h));
        Assert.DoesNotContain("interactions.type", h.Fake.Methods());
    }

    [Theory]
    [InlineData("browserstack")]
    [InlineData("testmu")]
    [InlineData("revyl")]
    public async Task Leaves_the_pace_to_a_provider_on_iOS(string leaseProvider)
    {
        var cloud = new LeasingProvider(leaseProvider);
        var h = Harness.Create(options =>
            options with
            {
                Provider = cloud,
                TargetName = "ios",
                TransitionMilliseconds = 0,
            }
        );
        var result = await h.Engine.PrepareAsync(h.PrepareInfo(1, "ios"), CancellationToken.None);
        var session = await h.Boot("ios", 0, Harness.BindingOf(result));
        await session.RestartAsync(CancellationToken.None);
        var field = await Observed(session, "Search");

        await session.PerformAsync(
            field,
            new LocatorAction.Fill("123456", Sensitive: false),
            OperationContext.Test,
            CancellationToken.None
        );

        JsonAssert.Args(Fill("@e7", "123456"), h.Fake.LastArgs("interactions.fill"));
    }

    [Fact]
    public async Task Leaves_the_prefilled_value_alone_when_the_digit_delays_would_exhaust_the_timeout()
    {
        var h = WithTransition(0);
        var session = await OpenAttempt(h);
        var field = await Observed(session, "Search");

        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(
                field,
                new LocatorAction.Fill("50000", Sensitive: false),
                OperationContext.Test with
                {
                    Timeout = TimeSpan.FromMilliseconds(320),
                },
                CancellationToken.None
            )
        );

        Assert.Equal("NOT_ACTIONABLE", failure.Code);
        Assert.Matches("fill needs more than 320 ms.*Raise the timeout", failure.Message);
        Assert.DoesNotContain("interactions.fill", h.Fake.Methods());
    }

    /// <summary>A provider whose lease names the agent-device lease provider that hosts the device.</summary>
    private sealed class LeasingProvider(string leaseProvider) : IDeviceProvider
    {
        public string Name => "cloud";

        public Task<DeviceLease> AcquireAsync(DeviceRequest request, CancellationToken cancellationToken) =>
            Task.FromResult(
                new DeviceLease
                {
                    Id = "l-0",
                    Client = new JsonObject { ["leaseProvider"] = leaseProvider, ["leaseBackend"] = "ios-instance" },
                }
            );

        public Task ReleaseAsync(
            DeviceLease lease,
            DeviceReleaseContext context,
            CancellationToken cancellationToken
        ) => Task.CompletedTask;
    }

    [Fact]
    public async Task Refreshes_an_unchanged_input_even_when_the_transition_shortcut_skips_the_wait()
    {
        var h = Harness.Create();
        var session = await OpenAttempt(h);
        await session.PerformAsync(
            await Observed(session, "Back"),
            new LocatorAction.Tap(),
            OperationContext.Test,
            CancellationToken.None
        );
        h.Clock.Advance(TimeSpan.FromMilliseconds(100));
        var search = await Observed(session, "Search");
        var captures = Snapshots(h);
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            FakeDeviceClient.SnapshotOf(
                SettingsNodes.Select(node => node.Label == "Search" ? node with { Ref = "@e42" } : node)
            )
        );
        var delays = h.Delays.Count;

        await session.PerformAsync(search, new LocatorAction.Clear(), OperationContext.Test, CancellationToken.None);

        Assert.Equal(delays, h.Delays.Count);
        JsonAssert.Args(Fill("@e42", ""), Strip(h.Fake.LastArgs("interactions.fill")!));
        Assert.Equal(captures + 1, Snapshots(h));
    }

    public static TheoryData<string> ChangedTargets() =>
        new(
            "missing",
            "renamed",
            "different identifier",
            "truncated",
            "non-editable",
            "no longer secure",
            "disabled",
            "hidden"
        );

    private static JsonObject Changed(string name) =>
        name switch
        {
            "missing" => FakeDeviceClient.SnapshotOf([SettingsNodes[0]]),
            "renamed" => Account(237, field => field with { Label = "Other account" }),
            "different identifier" => Account(237, field => field with { Identifier = "other" }),
            "truncated" => Account(237, null, ("truncated", true)),
            "non-editable" => Account(237, field => field with { Type = "button" }),
            "no longer secure" => Account(237, field => field with { Type = "text-field" }),
            "disabled" => Account(237, field => field with { Enabled = false }),
            _ => Account(237, field => field with { VisibleToUser = false }),
        };

    [Theory]
    [MemberData(nameof(ChangedTargets))]
    public async Task Rejects_a_target_without_dispatching_or_exposing_the_value(string name)
    {
        var h = WithTransition(0);
        var session = await OpenAttempt(h);
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => Account());
        var old = await Observed(session, "Account");
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => Changed(name));

        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(
                old,
                new LocatorAction.Fill("not-for-diagnostics", Sensitive: true),
                CancellationToken.None
            )
        );

        Assert.Equal("NODE_STALE", failure.Code);
        Assert.True(failure.Retryable);
        Assert.DoesNotContain("not-for-diagnostics", failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("interactions.fill", h.Fake.Methods());
    }

    public static TheoryData<string, int> OtpCases() =>
        new()
        {
            { "fill", 0 },
            { "fill", 1 },
            { "clear", 0 },
            { "clear", 1 },
        };

    [Theory]
    [MemberData(nameof(OtpCases))]
    public async Task Can_fill_or_clear_identical_OTP_input_with_the_existing_nearest_node_matching(
        string kind,
        int selected
    )
    {
        var h = Harness.Create();
        var session = await OpenAttempt(h);
        static JsonObject Digits(string[] refs, double shift) =>
            FakeDeviceClient.SnapshotOf([
                SettingsNodes[0],
                .. refs.Select(
                    (@ref, index) =>
                        N(
                            @ref,
                            index: index + 1,
                            parentIndex: 0,
                            depth: 1,
                            type: "text-field",
                            label: "Digit",
                            rect: R(40, 100 + (index * 100) + shift, 49, 49)
                        )
                ),
            ]);
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => Digits(["@e20", "@e21"], 0));
        var target = Walk(await RootOf(session)).Where(node => node.Name == "Digit").ElementAt(selected);
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => Digits(["@e41", "@e42"], 10));
        var captures = Snapshots(h);

        await session.PerformAsync(
            target,
            Typing(kind, sensitive: false),
            OperationContext.Test,
            CancellationToken.None
        );

        Assert.Equal(selected == 0 ? "@e41" : "@e42", h.Fake.LastArgs("interactions.fill")!["ref"]!.GetValue<string>());
        Assert.Equal(captures + 1, Snapshots(h));
    }

    [Fact]
    public async Task Recovers_from_a_truncated_capture_after_re_observation()
    {
        var h = WithTransition(0);
        var session = await OpenAttempt(h);
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => Account());
        var old = await Observed(session, "Account");
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => Account(237, null, ("truncated", true)));

        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(old, new LocatorAction.Clear(), CancellationToken.None)
        );

        Assert.Equal("NODE_STALE", failure.Code);
        Assert.True(failure.Retryable);
        Assert.DoesNotContain("interactions.fill", h.Fake.Methods());
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => Account());
        await session.PerformAsync(
            await Observed(session, "Account"),
            new LocatorAction.Clear(),
            CancellationToken.None
        );
        Assert.Equal(1, Fills(h));
    }

    [Fact]
    public async Task Uses_the_newest_backend_ref_for_an_unchanged_uniquely_identified_input_without_taking_pixels()
    {
        var h = WithTransition(0);
        var session = await OpenAttempt(h);
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => Account());
        var old = await Observed(session, "Account");
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            Account(237, field => field with { Ref = "@e42", Focused = true })
        );

        await session.PerformAsync(old, new LocatorAction.Fill("example", Sensitive: true), CancellationToken.None);

        JsonAssert.Args(Fill("@e42", "example"), Strip(h.Fake.LastArgs("interactions.fill")!));
        Assert.DoesNotContain("capture.screenshot", h.Fake.Methods());
        JsonAssert.Args("""{"interactiveOnly":false}""", h.Fake.LastArgs("capture.snapshot"));
    }

    [Fact]
    public async Task Does_not_silently_accept_changed_security_facts_during_a_transition()
    {
        var h = Harness.Create();
        var session = await OpenAttempt(h);
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => Account());
        var old = await Observed(session, "Account");
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => Account(126, field => field with { Enabled = false }));
        var captures = Snapshots(h);

        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(
                old,
                new LocatorAction.Fill("example", Sensitive: true),
                OperationContext.Test,
                CancellationToken.None
            )
        );

        Assert.Equal("NODE_STALE", failure.Code);
        Assert.DoesNotContain("interactions.fill", h.Fake.Methods());
        Assert.Equal(captures + 1, Snapshots(h));
    }

    [Fact]
    public async Task Does_not_send_input_if_the_preflight_consumed_the_input_budget()
    {
        var h = WithTransition(0);

        // The budget runs out when the test spends it; a real 500 ms wait also cuts off the setup's own observation on a loaded runner.
        h.Clock.ManualTimers = true;
        var session = await OpenAttempt(h, actionTimeout: TimeSpan.FromMilliseconds(500));
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => Account());
        var old = await Observed(session, "Account");
        h.Fake.RespondAsync(DeviceMethods.CaptureSnapshot, (_, _) =>
        {
            h.Clock.Spend(TimeSpan.FromMilliseconds(600));
            return Task.FromResult<JsonNode?>(Account());
        });

        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(old, new LocatorAction.Clear(), CancellationToken.None)
        );

        Assert.Equal("OPERATION_TIMEOUT", failure.Code);
        Assert.DoesNotContain("interactions.fill", h.Fake.Methods());
    }

    [Theory]
    [InlineData("fill")]
    [InlineData("clear")]
    public async Task Does_not_capture_or_send_after_its_transition_wait_is_cancelled(string kind)
    {
        var h = WithTransition(300);
        h.Waits.Wait = (_, token) => Task.Delay(Timeout.Infinite, token);
        var session = await OpenAttempt(h);
        var search = await Observed(session, "Search");
        var captures = Snapshots(h);
        using var controller = new CancellationTokenSource();
        controller.CancelAfter(TimeSpan.FromMilliseconds(20));

        var cancelled = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(search, Typing(kind, sensitive: false), OperationContext.Test, controller.Token)
        );

        Assert.Equal("CANCELLED", cancelled.Code);
        Assert.Equal(captures, Snapshots(h));
        Assert.DoesNotContain("interactions.fill", h.Fake.Methods());
    }

    [Fact]
    public async Task Does_not_dispatch_when_aborted_during_the_preflight_capture()
    {
        var h = WithTransition(0);
        var session = await OpenAttempt(h);
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => Account());
        var old = await Observed(session, "Account");
        using var controller = new CancellationTokenSource();
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
        {
            controller.Cancel();
            return Account();
        });

        var cancelled = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(old, new LocatorAction.Clear(), controller.Token)
        );

        Assert.Equal("CANCELLED", cancelled.Code);
        Assert.DoesNotContain("interactions.fill", h.Fake.Methods());
    }

    /// <summary>The ref and text of a fill call, the way upstream's <c>toMatchObject</c> reads them: settle options are not part of the assertion.</summary>
    private static JsonObject Strip(JsonObject args) =>
        new() { ["ref"] = args["ref"]?.DeepClone(), ["text"] = args["text"]?.DeepClone() };
}
