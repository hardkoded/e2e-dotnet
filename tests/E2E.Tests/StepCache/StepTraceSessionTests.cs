// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;
using E2E.Internal;
using E2E.Tests.TraceReplay;
using static E2E.Tests.StepCache.StepCacheHarness;

namespace E2E.Tests.StepCache;

/// <summary>
/// Upstream's <c>describe('StepTraceSession')</c> of <c>step-cache.test.ts</c>, driven at the session seam.
/// </summary>
public sealed class StepTraceSessionTests
{
    private static JsonNode Proposal(string json) => JsonNode.Parse(json)!;

    private static CacheContext ContextOf(CacheEntry entry) => FakeContext(() => new CacheLookup { Entry = entry });

    private static CacheEntry WithVerify(CacheEntry entry, params ReplayCheck[] verify)
    {
        var copy = entry.Copy();
        copy.Verify = [.. verify];
        return copy;
    }

    [SlopwatchSuppress(
        "SW003",
        "The recursive lookup throws for a subtree that lacks the node and the caller continues"
    )]
    private static SemanticNode FindNode(IReadOnlyList<SemanticNode> nodes, string id)
    {
        foreach (var node in nodes)
        {
            if (node.Ref.Id == id)
            {
                return node;
            }

            if (node.Children is { } children && children.Count > 0)
            {
                try
                {
                    return FindNode(children, id);
                }
                catch (InvalidOperationException)
                {
                    // keep looking in the next sibling
                }
            }
        }

        throw new InvalidOperationException("node " + id + " not found");
    }

    private static SemanticNode N(
        string id,
        string? role = null,
        string? name = null,
        string? text = null,
        string? testId = null,
        IReadOnlyList<SemanticNode>? children = null,
        SemanticNodeStates? states = null,
        string revision = "r1"
    ) =>
        new SemanticNode(
            new NodeRef(id, revision),
            Role: role,
            Name: name,
            Children: children,
            States: states,
            Text: text,
            TestId: testId
        );

    [Fact]
    public async Task Does_not_replay_stage_or_evict_after_an_observation_loses_semantic_evidence()
    {
        var context = EntryContext();
        var captures = 0;
        var actions = 0;
        var host = MakeHost(["/pricing"]);
        host.Capture = _ =>
        {
            captures++;
            host.TraceEligible = false;
            return new Observation { Route = "/pricing", Roots = [] };
        };
        host.OnTap = () => actions++;
        var session = MakeSession(context, host);

        Assert.Null(await session.BeginAsync());

        Assert.Equal("missed", session.CacheInfo?.Mode);
        Assert.Equal(0, actions);
        Assert.Equal(1, captures);
        session.Record(Navigate("/customers"));
        await session.ConcludeAsync(StepOutcome.Passed, "read screenshot", null, [SavedCheck]);
        Settle(context, session, verified: true);
        Assert.Equal(CacheWrite.Kept, session.Pending.Decided);
        Assert.Empty(context.Deleted);
    }

    [Fact]
    public async Task Keeps_a_recording_when_the_tree_is_cut_short_while_waiting_for_the_first_target()
    {
        var context = EntryContext(startPath: "/form", actions: [Tap("button", "Save")]);
        var looks = 0;
        var host = MakeHost(["/form", "/form", "/form", "/form"]);
        host.Capture = _ =>
        {
            looks++;
            host.TraceEligible = looks < 2;
            return new Observation { Route = "/form", Roots = [] };
        };
        host.Remaining = 5_000;
        var session = MakeSession(context, host);

        Assert.Null(await session.BeginAsync());
        session.Record(Navigate("/customers"));
        await session.ConcludeAsync(StepOutcome.Passed, "saved", null, [SavedCheck]);

        Assert.Equal(2, looks);
        Assert.Empty(context.Deleted);
    }

    [Fact]
    public async Task Never_saves_incomplete_observations_and_lets_the_agent_finish_after_a_truncated_intermediate_screen()
    {
        var missCache = FakeContext(() => new CacheLookup { Reason = "no-entry" });
        var liveHost = MakeHost(["/start", "/end"]);
        var liveSession = MakeSession(missCache, liveHost);
        await liveSession.BeginAsync();
        liveSession.Record(Navigate("/end"));
        liveHost.TraceEligible = false;
        await liveSession.ConcludeAsync(StepOutcome.Passed, "finished from pixels", null, [SavedCheck]);
        Assert.Null(liveSession.Pending.Entry);
        Settle(missCache, liveSession, verified: true);
        Assert.Empty(missCache.Written);
        Assert.Contains("complete accessibility tree", liveSession.CacheInfo?.Detail, StringComparison.Ordinal);

        var replayCache = EntryContext(
            actions:
            [
                new RecordedAction
                {
                    Kind = "navigate",
                    Url = "/first",
                    Summary = "opened first",
                },
                new RecordedAction
                {
                    Kind = "navigate",
                    Url = "/second",
                    Summary = "opened second",
                },
            ]
        );
        var visited = new List<string>();
        var host = MakeHost(["/start", "/first"], [], [SavedMarker]);
        var replaySession = MakeSession(replayCache, host);
        host.OnNavigate = url => visited.Add(url);
        host.BeforeObserve = () =>
        {
            if (visited.Count > 0)
            {
                host.TraceEligible = false;
            }
        };

        Assert.Null(await replaySession.BeginAsync());
        Assert.Equal(["/first"], visited);
        Assert.Equal(["opened first"], replaySession.ReplayedPrefix?.ReplayedActions);
        Assert.False(replaySession.VerifyOnly);
        Assert.False(replaySession.Recording);
        await replaySession.ConcludeAsync(StepOutcome.Passed, "finished from pixels", null, [SavedCheck]);
        Assert.Null(replaySession.Pending.Entry);
        Assert.Empty(replayCache.Written);
    }

    [Fact]
    public async Task Degrades_rejecting_store_reads_and_malformed_hits_to_invalid_entry_misses_instead_of_failing_the_step()
    {
        var outage = MakeSession(
            FakeContext(() => throw new InvalidOperationException("redis connection refused")),
            MakeHost(["/"])
        );
        Assert.Null(await outage.BeginAsync());
        Assert.Equal(
            ("missed", "invalid-entry", 0, 0, Key),
            (
                outage.CacheInfo?.Mode,
                outage.CacheInfo?.Reason,
                outage.CacheInfo?.ReplayedActions,
                outage.CacheInfo?.TotalActions,
                outage.CacheInfo?.Entry
            )
        );
        Assert.Null(outage.ReplayedPrefix);

        var malformed = new CacheEntry { Schema = 1, Actions = [] };
        var badHit = MakeSession(ContextOf(malformed), MakeHost(["/"]));
        Assert.Null(await badHit.BeginAsync());
        Assert.Equal(
            ("missed", "invalid-entry", 0, 0, Key),
            (
                badHit.CacheInfo?.Mode,
                badHit.CacheInfo?.Reason,
                badHit.CacheInfo?.ReplayedActions,
                badHit.CacheInfo?.TotalActions,
                badHit.CacheInfo?.Entry
            )
        );
        Assert.Contains("the store returned a malformed recording", badHit.CacheInfo?.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Misses_retry_attempts_without_reading_the_store_and_misses_truncated_entries_without_replaying()
    {
        var reads = 0;
        var retry = MakeSession(
            FakeContext(() =>
                {
                    reads++;
                    return new CacheLookup { Reason = "no-entry" };
                })
                .Retry(),
            MakeHost(["/"])
        );
        Assert.Null(await retry.BeginAsync());
        Assert.Equal(0, reads);
        Assert.Equal(
            ("missed", "retry", 0, 0, Key),
            (
                retry.CacheInfo?.Mode,
                retry.CacheInfo?.Reason,
                retry.CacheInfo?.ReplayedActions,
                retry.CacheInfo?.TotalActions,
                retry.CacheInfo?.Entry
            )
        );
        Assert.Null(retry.ReplayedPrefix);

        var tapUpgrade = Tap("button", "Upgrade");
        var truncated = EntryContext(
            actions: [.. Enumerable.Range(0, 50).Select(_ => tapUpgrade)],
            startPath: "/pricing",
            truncated: true
        );
        var taps = 0;
        var host = MakeHost(["/pricing"]);
        host.OnTap = () => taps++;
        var truncatedSession = MakeSession(truncated, host);
        Assert.Null(await truncatedSession.BeginAsync());
        Assert.Equal(0, taps);
        Assert.Null(truncatedSession.ReplayedPrefix);
        Assert.Equal(
            ("missed", "truncated", 0, 50, Key),
            (
                truncatedSession.CacheInfo?.Mode,
                truncatedSession.CacheInfo?.Reason,
                truncatedSession.CacheInfo?.ReplayedActions,
                truncatedSession.CacheInfo?.TotalActions,
                truncatedSession.CacheInfo?.Entry
            )
        );
    }

    [Fact]
    public async Task Never_stages_a_trace_with_no_start_anchor_unless_it_opens_with_navigate()
    {
        var unanchored = NoEntry();
        var withheld = MakeSession(unanchored, MakeHost([], [], [SavedMarker]));
        await withheld.BeginAsync();
        var upgrade = N("n1", role: "button", name: "Upgrade");
        withheld.Record(TapOf(upgrade), upgrade);
        await withheld.ConcludeAsync(StepOutcome.Passed, "passed", null, [SavedCheck]);
        Assert.Null(withheld.Pending.Entry);
        Settle(unanchored, withheld, verified: true);
        Assert.Empty(unanchored.Written);

        var anchored = NoEntry();
        var staged = MakeSession(anchored, MakeHost([], [], [SavedMarker]));
        await staged.BeginAsync();
        staged.Record(Navigate("/billing"));
        await staged.ConcludeAsync(StepOutcome.Passed, "passed", null, [SavedCheck]);
        Assert.NotNull(staged.Pending.Entry);
        Assert.True(string.IsNullOrEmpty(staged.Pending.Entry!.Route));
        Settle(anchored, staged, verified: true);
        Assert.Single(anchored.Written);
    }

    [Fact]
    public async Task Recognizes_an_unchanged_alert_when_a_newly_registered_secret_masks_its_content()
    {
        var context = NoEntry();
        var ledger = new E2E.Internal.SecretLedger();
        var status = N("s", role: "alert", name: "Code token-2718-value");
        var button = N("b", role: "button", name: "Save marker");
        var host = MakeHost(["/storage", "/storage"], [status, button], [status, button, SavedMarker]);
        host.RedactSource = () => ledger.Current;
        var session = MakeSession(context, host);
        await session.BeginAsync();
        ledger.Add([Secret.Create("token", "token-2718-value")]);
        session.Record(TapOf(button), button);
        await session.ConcludeAsync(StepOutcome.Passed, "saved the marker", null, [SavedCheck]);

        Assert.Equal([SavedCheck], session.Pending.Entry!.Verify!);
    }

    [Fact]
    public async Task Compares_intermediate_replay_alerts_after_a_tool_registers_a_secret()
    {
        var ledger = new E2E.Internal.SecretLedger();
        var alert = N("a", role: "alert", name: "Code token-2718-value");
        var paths = new List<string> { "/home", "/cart", "/done" };
        var host = MakeHost([]);
        host.RedactSource = () => ledger.Current;
        host.Capture = _ =>
        {
            var path = paths.Count > 1 ? paths[0] : paths[0];
            if (paths.Count > 1)
            {
                paths.RemoveAt(0);
            }

            return new Observation { Route = path, Roots = path == "/done" ? [SavedMarker] : [alert] };
        };
        host.OnNavigate = _ => ledger.Add([Secret.Create("token", "token-2718-value")]);
        var context = EntryContext(
            actions:
            [
                new RecordedAction
                {
                    Kind = "navigate",
                    Url = "/cart",
                    Summary = "open cart",
                    AlertDigest = Checks.AlertDigest([alert]),
                },
                new RecordedAction
                {
                    Kind = "navigate",
                    Url = "/done",
                    Summary = "confirm",
                },
            ]
        );
        var session = MakeSession(context, host);

        var verdict = await session.BeginAsync();

        Assert.Equal(StepVerdictStatus.Passed, verdict?.Status);
    }

    [Fact]
    public async Task Stages_validated_checks_on_the_same_route_across_navigation_and_after_removal()
    {
        var heading = N("h", role: "heading", name: "Storage");
        var button = N("b", role: "button", name: "Save marker");
        var samePage = NoEntry();
        var samePageSession = MakeSession(
            samePage,
            MakeHost(
                ["/storage", "/storage"],
                [heading, button],
                [
                    N("h2", role: "heading", name: "Storage", revision: "r2"),
                    N("b2", role: "button", name: "Save marker", revision: "r2"),
                    SavedMarker,
                ]
            )
        );
        await samePageSession.BeginAsync();
        var buttonR2 = N("b", role: "button", name: "Save marker", revision: "r2");
        samePageSession.Record(TapOf(buttonR2), buttonR2);
        await samePageSession.ConcludeAsync(StepOutcome.Passed, "saved the marker", null, [SavedCheck]);
        Assert.Equal([SavedCheck], samePageSession.Pending.Entry!.Verify!);
        Assert.Equal("/storage", samePageSession.Pending.Entry.EndRoute);

        var moved = NoEntry();
        var movedSession = MakeSession(moved, MakeHost(["/pricing", "/customers?ref=nav"], [], [SavedMarker]));
        await movedSession.BeginAsync();
        movedSession.Record(Navigate("/customers"));
        await movedSession.ConcludeAsync(StepOutcome.Passed, "opened customers", null, [SavedCheck]);
        Assert.Equal([SavedCheck], movedSession.Pending.Entry!.Verify!);
        Assert.Equal("/customers?ref=nav", movedSession.Pending.Entry.EndRoute);

        var item = N("i", role: "listitem", name: "Item A");
        var del = N("d", role: "button", name: "Delete");
        var list = N("list", testId: "items");
        var beforeScreen = new SemanticNode(list.Ref, Children: [item], TestId: "items");
        var removed = NoEntry();
        var removedSession = MakeSession(
            removed,
            MakeHost(["/items", "/items"], [beforeScreen, item, del], [list, del, SavedMarker])
        );
        await removedSession.BeginAsync();
        removedSession.Record(TapOf(del), del);
        var hidden = new ReplayCheck
        {
            WithinTestId = "items",
            Role = "listitem",
            Name = "Item A",
            Check = "hidden",
        };
        await removedSession.ConcludeAsync(StepOutcome.Passed, "deleted", null, [hidden, SavedCheck]);
        Assert.Equal([hidden, SavedCheck], removedSession.Pending.Entry!.Verify!);
    }

    [Fact]
    public async Task Does_not_reuse_the_original_path_for_two_navigations_chosen_from_the_same_screen()
    {
        var cache = NoEntry();
        var home = global::E2E.Tests.TraceReplay.TestHost.Prepare(
            new Observation { Route = "/home", Roots = [] },
            Redactor.None
        );
        var host = MakeHost(["/home", "/checkout"], [], [SavedMarker]);
        host.Latest = home;
        var session = MakeSession(cache, host);
        await session.BeginAsync();
        foreach (var url in new[] { "/cart", "/checkout" })
        {
            session.BeforeDispatch();
            session.Record(Navigate(url));
        }

        await session.ConcludeAsync(StepOutcome.Passed, "checked out", null, [SavedCheck]);
        var replay = MakeSession(
            ContextOf(session.Pending.Entry!),
            MakeHost(["/home", "/cart", "/checkout"], [], [], [SavedMarker])
        );
        Assert.Equal(StepVerdictStatus.Passed, (await replay.BeginAsync())?.Status);
    }

    [Fact]
    public async Task Stops_before_Pay_when_an_intermediate_link_opens_a_different_order()
    {
        var pay = N("pay", role: "button", name: "Pay", revision: "r2");
        var cache = NoEntry();
        var host = MakeHost(["/orders", "/orders/1001", "/receipt"], [], [pay], [SavedMarker]);
        var session = MakeSession(cache, host);
        await session.BeginAsync();
        session.Record(Navigate("/orders/1001"));
        var latest = await host.ObserveAsync(SettleMode.Raw);
        host.Latest = latest;
        session.BeforeDispatch();
        session.Record(TapOf(pay), pay);
        await session.ConcludeAsync(StepOutcome.Passed, "paid", null, [SavedCheck]);

        var taps = 0;
        var replayHost = MakeHost(["/orders", "/orders/1002", "/receipt"], [], [pay], [SavedMarker]);
        replayHost.OnTap = () => taps++;
        var replay = MakeSession(ContextOf(session.Pending.Entry!), replayHost);
        Assert.Null(await replay.BeginAsync());
        Assert.Equal(0, taps);
        Assert.Equal("target-not-found", replay.CacheInfo?.Reason);
        Assert.Equal(1, replay.CacheInfo?.ReplayedActions);
        Assert.False(replay.VerifyOnly);
    }

    [Fact]
    public async Task Acts_only_on_the_order_the_replay_started_on_even_when_both_share_a_route()
    {
        var pay = N("pay", role: "button", name: "Pay");
        async Task<(StepVerdict? Verdict, int Taps, StepTraceSession Session)> Replay(
            string[] paths,
            SemanticNode[][] screens
        )
        {
            var clock = new AutoAdvanceClock();
            var tapCount = 0;
            var pathList = paths.ToList();
            var screenList = screens.ToList();
            var host = MakeHost(clock, []);
            host.Capture = _ =>
            {
                var path = pathList.Count > 1 ? pathList[0] : pathList[0];
                if (pathList.Count > 1)
                {
                    pathList.RemoveAt(0);
                }

                var nodes = screenList.Count > 1 ? screenList[0] : screenList[0];
                if (screenList.Count > 1)
                {
                    screenList.RemoveAt(0);
                }

                return new Observation { Route = path, Roots = [.. nodes] };
            };
            host.Remaining = 60_000;
            host.OnTap = () => tapCount++;
            var session = MakeSession(
                EntryContext(startPath: "/orders/1001", endPath: "/orders/1001", actions: [Tap("button", "Pay")]),
                host
            );
            var verdict = await session.BeginAsync();
            return (verdict, tapCount, session);
        }

        var passed = await Replay(
            ["/orders/41"],
            [
                [],
                [pay],
                [SavedMarker],
            ]
        );
        Assert.Equal(StepVerdictStatus.Passed, passed.Verdict?.Status);
        Assert.Equal(1, passed.Taps);

        var switched = await Replay(
            ["/orders/41", "/orders/42"],
            [
                [],
                [pay],
            ]
        );
        Assert.Null(switched.Verdict);
        Assert.Equal(0, switched.Taps);
        Assert.Equal("target-not-found", switched.Session.CacheInfo?.Reason);
        Assert.Equal(0, switched.Session.CacheInfo?.ReplayedActions);

        var landedElsewhere = await Replay(
            ["/orders/41", "/orders/42"],
            [
                [pay],
                [SavedMarker],
            ]
        );
        Assert.Null(landedElsewhere.Verdict);
        Assert.Equal(1, landedElsewhere.Taps);
        Assert.Equal("end-mismatch", landedElsewhere.Session.CacheInfo?.Reason);
        Assert.Equal(1, landedElsewhere.Session.CacheInfo?.ReplayedActions);
    }

    [Fact]
    public async Task Stops_before_the_first_action_on_an_opening_alert_the_recording_never_saw()
    {
        var pay = N("pay", role: "button", name: "Pay");
        SemanticNode Alert(string text) => N("alert", role: "alert", text: text);

        async Task<CacheEntry> Record(SemanticNode[] opening)
        {
            var cache = NoEntry();
            var host = MakeHost(["/cart", "/cart", "/cart"], opening, [pay], [SavedMarker]);
            var session = MakeSession(cache, host);
            await session.BeginAsync();
            host.Latest = await host.ObserveAsync(SettleMode.Raw);
            session.BeforeDispatch();
            session.Record(TapOf(pay), pay);
            host.Latest = null;
            await session.ConcludeAsync(StepOutcome.Passed, "paid", null, [SavedCheck]);
            return session.Pending.Entry!;
        }

        async Task<(StepVerdict? Verdict, int Taps, string? Detail)> Replay(CacheEntry trace, SemanticNode[] opening)
        {
            var taps = 0;
            var host = MakeHost(
                ["/cart", "/cart"],
                opening,
                [.. opening.Where(node => node.Role == "alert"), SavedMarker]
            );
            host.OnTap = () => taps++;
            var session = MakeSession(ContextOf(trace), host);
            var verdict = await session.BeginAsync();
            return (verdict, taps, session.CacheInfo?.Detail);
        }

        var clean = await Record([pay]);
        var blocked = await Replay(clean, [pay, Alert("Card declined")]);
        Assert.Null(blocked.Verdict);
        Assert.Equal(0, blocked.Taps);
        Assert.Contains("unexpected alert on the opening screen", blocked.Detail, StringComparison.Ordinal);

        var fadedToast = await Record([pay, Alert("Added to cart")]);
        Assert.Equal(
            StepVerdictStatus.Passed,
            (await Replay(fadedToast, [pay, Alert("Added to cart")])).Verdict?.Status
        );
        var different = await Replay(fadedToast, [pay, Alert("Card declined")]);
        Assert.Null(different.Verdict);
        Assert.Equal(0, different.Taps);

        var toast = Alert("Added to cart");
        var toastTrace = WithVerify(
            clean,
            new ReplayCheck
            {
                Role = "alert",
                Check = "exact",
                Expected = "Added to cart",
            }
        );
        var shared = ContextOf(toastTrace);
        IReadOnlyList<SemanticNode>? settled = null;
        var step1Host = MakeHost(["/cart", "/cart"], [pay], [toast]);
        var step1 = MakeSession(shared, step1Host, setSettledAlerts: alerts => settled = alerts);
        Assert.Equal(StepVerdictStatus.Passed, (await step1.BeginAsync())?.Status);
        await step1.ConcludeAsync(StepOutcome.Passed, "added");

        var step2Cache = ContextOf(clean);
        var step2Taps = 0;
        var step2Host = MakeHost(["/cart", "/cart"], [pay, toast], [toast, SavedMarker]);
        step2Host.OnTap = () => step2Taps++;
        var step2 = MakeSession(step2Cache, step2Host, getSettledAlerts: () => settled);
        Assert.Equal(StepVerdictStatus.Passed, (await step2.BeginAsync())?.Status);
        Assert.Equal(1, step2Taps);

        var step3Taps = 0;
        var step3Host = MakeHost(
            ["/cart", "/cart"],
            [pay, Alert("Card declined")],
            [Alert("Card declined"), SavedMarker]
        );
        step3Host.OnTap = () => step3Taps++;
        var step3 = MakeSession(step2Cache, step3Host, getSettledAlerts: () => settled);
        Assert.Null(await step3.BeginAsync());
        Assert.Equal(0, step3Taps);
    }

    [Theory]
    [InlineData("another action")]
    [InlineData("a scroll")]
    public async Task Does_not_save_a_result_that_already_showed_on_the_way_through(string source)
    {
        SemanticNode Button(string name) => N(name, role: "button", name: name);
        var unsaved = SavedMarker with { Text = "unsaved" };
        var cache = NoEntry();
        var host = MakeHost(
            [.. Enumerable.Repeat("/settings", 5)],
            [],
            [Button("Edit"), SavedMarker],
            [Button("Save"), unsaved],
            [SavedMarker]
        );
        var session = MakeSession(cache, host);
        await session.BeginAsync();
        session.Record(new RecordedAction { Kind = "pressKey", Key = "Enter" });
        host.Latest = await host.ObserveAsync(SettleMode.Raw);
        if (source == "a scroll")
        {
            session.ObservedInAction();
            session.Record(
                new RecordedAction
                {
                    Kind = "scrollUntil",
                    Text = "Save",
                    Direction = "down",
                    Screens = 1,
                }
            );
        }
        else
        {
            session.BeforeDispatch();
            var edit = Button("Edit");
            session.Record(TapOf(edit), edit);
        }

        host.Latest = await host.ObserveAsync(SettleMode.Raw);
        session.BeforeDispatch();
        var save = Button("Save");
        session.Record(TapOf(save), save);
        host.Latest = await host.ObserveAsync(SettleMode.Raw);

        var decision = session.RecordChecks(Proposal("""[{"node":"m1","check":"exact","expected":"saved"}]"""));
        Assert.Equal("already-showing", decision.Rejection);
        await session.ConcludeAsync(StepOutcome.Passed, "saved", null, [SavedCheck]);
        Assert.Null(session.Pending.Entry);
        Settle(cache, session, verified: true);
        Assert.Empty(cache.Written);
    }

    [Fact]
    public async Task Names_the_check_it_rejects_with_a_reason_of_its_own_for_each_cause()
    {
        SemanticNode Twin(string id) => N(id, role: "button", name: "Set up", testId: "setup");
        var cell = N("cell", role: "cell", text: "Paid");
        SemanticNode[] screen =
        [
            SavedMarker,
            N("password", role: "textbox", name: "Password") with
            {
                InputPurpose = "password",
            },
            Twin("t1"),
            Twin("t2"),
            N("row", role: "row", children: [cell]),
            cell,
            N("order", text: "Order #15086 confirmed"),
        ];
        var host = MakeHost(["/settings", "/settings"], [], screen);
        var session = MakeSession(NoEntry(), host);
        await session.BeginAsync();
        session.Record(new RecordedAction { Kind = "pressKey", Key = "Enter" });
        host.Latest = await host.ObserveAsync(SettleMode.Raw);
        const string saved = """{ "node": "m1", "check": "exact", "expected": "saved" }""";
        string[] bad =
        [
            """{ "node": "m1", "check": "exact", "expected": "saved", "testId": "marker" }""",
            """{ "node": "m1", "check": "hidden" }""",
            """{ "node": "gone", "check": "visible" }""",
            """{ "node": "password", "check": "visible" }""",
            """{ "node": "t1", "check": "visible" }""",
            """{ "node": "cell", "check": "exact", "expected": "Paid" }""",
            """{ "node": "order", "check": "pattern", "expected": "Order #{integer} confirmed" }""",
            """{ "role": "status", "name": "Marker", "check": "exact" }""",
        ];

        var rejections = bad.Select(item => session.RecordChecks(Proposal($"[{saved}, {item}]")).Rejection).ToList();

        foreach (var rejection in rejections.SkipLast(1))
        {
            Assert.StartsWith("verify[1] ", rejection, StringComparison.Ordinal);
        }

        Assert.StartsWith("verify[1].expected: ", rejections[^1], StringComparison.Ordinal);
        Assert.Equal(rejections.Count, rejections.Distinct(StringComparer.Ordinal).Count());
    }

    [Theory]
    [InlineData("/home")]
    [InlineData("/billing")]
    public async Task Does_not_save_a_result_already_showing_before_the_final_action_from(string start)
    {
        var cache = NoEntry();
        var host = MakeHost([start, "/billing", "/billing"], [], [SavedMarker], [SavedMarker]);
        var session = MakeSession(cache, host);
        await session.BeginAsync();
        session.Record(
            start == "/billing" ? new RecordedAction { Kind = "pressKey", Key = "Enter" } : Navigate("/billing")
        );
        host.Latest = await host.ObserveAsync(SettleMode.Raw);
        session.BeforeDispatch();
        var save = N("b", role: "button", name: "Save", revision: "r2");
        session.Record(TapOf(save), save);
        await session.ConcludeAsync(StepOutcome.Passed, "saved", null, [SavedCheck]);
        Assert.Null(session.Pending.Entry);
        Assert.Contains("already-showing", session.CacheInfo?.Detail, StringComparison.Ordinal);
        Settle(cache, session, verified: true);
        Assert.Empty(cache.Written);
    }

    [Theory]
    [InlineData("heading", "Payment", null, "visible", null)]
    [InlineData("heading", null, null, "exact", "Payment")]
    [InlineData(null, null, "title", "exact", "Payment")]
    public async Task Does_not_accept_a_payment_page_heading_as_proof_of_payment(
        string? role,
        string? name,
        string? testId,
        string checkKind,
        string? expected
    )
    {
        var cache = NoEntry();
        var heading = N("h", role: "heading", name: "Payment", testId: "title");
        var session = MakeSession(
            cache,
            MakeHost(["/cart", "/receipt"], [], [heading, SavedMarker]),
            instruction: "Pay the invoice"
        );
        await session.BeginAsync();
        var pay = N("p", role: "button", name: "Pay");
        session.Record(TapOf(pay), pay);
        var check = new ReplayCheck
        {
            Role = role,
            Name = name,
            TestId = testId,
            Check = checkKind,
            Expected = expected,
        };
        await session.ConcludeAsync(StepOutcome.Passed, "paid", null, [check]);
        Assert.Null(session.Pending.Entry);
        Assert.Contains("heading", session.CacheInfo?.Detail, StringComparison.Ordinal);
        Settle(cache, session, verified: true);
        Assert.Empty(cache.Written);
    }

    [Fact]
    public async Task Does_not_record_a_submit_that_the_agent_verified_only_by_the_value_it_typed()
    {
        var email = new SemanticNode(new NodeRef("email", "r1"), Role: "textbox", Name: "Email", Value: "a@b.c");
        var cache = NoEntry();
        var session = MakeSession(cache, MakeHost(["/form", "/form"], [], [email]));
        await session.BeginAsync();
        session.Record(
            new RecordedAction
            {
                Kind = "typeText",
                Value = "a@b.c",
                Replace = false,
            }
        );
        var go = N("go", role: "button", name: "Subscribe", revision: "r2");
        session.Record(TapOf(go), go);
        await session.ConcludeAsync(
            StepOutcome.Passed,
            "subscribed",
            null,
            [
                new ReplayCheck
                {
                    Role = "textbox",
                    Name = "Email",
                    Check = "value",
                    Expected = "a@b.c",
                },
            ]
        );
        Assert.Null(session.Pending.Entry);
        Assert.Contains("cannot verify the final action", session.CacheInfo?.Detail, StringComparison.Ordinal);
        Settle(cache, session, verified: true);
        Assert.Empty(cache.Written);
    }

    [Fact]
    public async Task Withholds_a_recording_when_an_unexplained_alert_disappeared_before_settlement()
    {
        var alert = N("err", role: "alert", text: "Save failed");
        var cache = NoEntry();
        var host = MakeHost(["/home", "/form", "/form"], [], [alert, SavedMarker], [SavedMarker]);
        var session = MakeSession(cache, host);
        await session.BeginAsync();
        session.Record(Navigate("/form"));
        host.Latest = await host.ObserveAsync(SettleMode.Raw);
        await session.ConcludeAsync(StepOutcome.Passed, "saved", null, [SavedCheck]);
        Assert.Null(session.Pending.Entry);
        Assert.Contains("unexpected-alert", session.CacheInfo?.Detail, StringComparison.Ordinal);
        Settle(cache, session, verified: true);
        Assert.Empty(cache.Written);
    }

    public static TheoryData<string, string, string> TapChanges =>
        new()
        {
            { "Receipt", "button", "direct" },
            { "Receipt", "row", "direct" },
            { "removed", "button", "direct" },
            { "Following", "button", "direct" },
            { "Receipt", "button", "dialog" },
            { "Receipt", "row", "modal" },
        };

    [Theory]
    [MemberData(nameof(TapChanges))]
    public async Task Accepts_a_tap_changing_to_and_keeps_the_title(string change, string titleRole, string flow)
    {
        var toggle = change == "Following";
        var initial = toggle ? "Follow" : "Pay";
        SemanticNode[] Row(string title, bool done, bool? paidArg = null)
        {
            var paid = paidArg ?? done;
            NodeRef Ref(string id) => new(id, done ? "r2" : "r1");
            var button = new SemanticNode(Ref("action"), Role: "button", Name: done ? change : initial);
            var children = new List<SemanticNode>();
            if (titleRole == "button")
            {
                children.Add(new SemanticNode(Ref("label"), Role: "text", Text: "Active"));
                children.Add(new SemanticNode(Ref("title"), Role: "button", Name: title));
            }

            if (titleRole == "row")
            {
                children.Add(new SemanticNode(Ref("details"), Role: "button", Name: "Details"));
            }

            if (!toggle)
            {
                children.Add(
                    new SemanticNode(Ref("status"), Role: "status", TestId: "payment", Text: paid ? "Paid" : "Pending")
                );
            }

            if (!done || change != "removed")
            {
                children.Add(button);
            }

            var row = new SemanticNode(
                Ref("row"),
                Role: "row",
                Name: titleRole == "row" ? title : null,
                Children: children,
                TestId: "item"
            );
            return [row, .. children];
        }

        var before = Row("Budget", false);
        var after = Row("Budget", true);
        var cache = NoEntry();
        var dialog = new SemanticNode(new NodeRef("confirm", "r2"), Role: "button", Name: "Confirm");
        var background = flow == "modal" ? Array.Empty<SemanticNode>() : before;
        var middle =
            flow == "direct"
                ? Array.Empty<SemanticNode[]>()
                : new[]
                {
                    (SemanticNode[])
                        [
                            .. background,
                            new SemanticNode(new NodeRef("modal", "r2"), Role: "dialog", Children: [dialog]),
                            dialog,
                        ],
                };
        var screens = new List<SemanticNode[]> { before, before };
        screens.AddRange(middle);
        screens.Add(Row("Forecast", true));
        screens.Add(after);
        var host = MakeHost([.. Enumerable.Repeat("/list", 6)], [.. screens]);
        var session = MakeSession(cache, host);
        await session.BeginAsync();
        host.Latest = await host.ObserveAsync(SettleMode.Raw);
        session.BeforeDispatch();
        var actionNode = FindNode(before, "action");
        session.Record(TapOf(actionNode), actionNode);
        if (flow != "direct")
        {
            host.Latest = await host.ObserveAsync(SettleMode.Raw);
            session.BeforeDispatch();
            session.Record(TapOf(dialog), dialog);
        }

        var proposal = Proposal(
            $$"""[{"node":"{{(toggle ? "action" : "status")}}","check":"exact","expected":"{{(toggle ? change : "Paid")}}"}]"""
        );
        host.Latest = await host.ObserveAsync(SettleMode.Raw);
        var first = session.RecordChecks(proposal);
        Assert.Equal("ambiguous-baseline", first.Rejection);
        host.Latest = await host.ObserveAsync(SettleMode.Raw);
        var decision = session.RecordChecks(proposal);
        Assert.Null(decision.Rejection);
        var checks = decision.Checks!;
        await session.ConcludeAsync(StepOutcome.Passed, "updated", null, checks);
        var trace = session.Pending.Entry!;
        Assert.Equal(checks, trace.Verify!);

        if (toggle)
        {
            return;
        }

        var stale = Row("Budget", false, paidArg: true);
        var taps = 0;
        var replayHost = MakeHost(["/list"], stale);
        replayHost.OnTap = () => taps++;
        var replay = MakeSession(ContextOf(trace), replayHost);
        await replay.BeginAsync();
        Assert.Equal(0, taps);
        Assert.Equal("end-mismatch", replay.CacheInfo?.Reason);
        Assert.Equal(0, replay.CacheInfo?.ReplayedActions);
    }

    [Fact]
    public async Task Requires_generated_checks_that_uniquely_identify_the_result_within_the_requested_section()
    {
        var other = new SemanticNode(new NodeRef("other", "r1"), Role: "status", Name: "Marker", Text: "saved");
        var section = new SemanticNode(
            new NodeRef("r", "r1"),
            Role: "region",
            TestId: "billing",
            Children: [SavedMarker]
        );
        var scoped = SavedCheck with { WithinTestId = "billing" };
        async Task<CacheEntry?> Record(IReadOnlyList<ReplayCheck>? verify)
        {
            var context = FakeContext(() => new CacheLookup { Reason = "no-entry" });
            var session = MakeSession(context, MakeHost(["/start", "/settings"], [], [section, SavedMarker, other]));
            await session.BeginAsync();
            session.Record(Navigate("/settings"));
            await session.ConcludeAsync(StepOutcome.Passed, "opened settings", null, verify);
            return session.Pending.Entry;
        }

        Assert.Null(await Record(null));
        Assert.Null(await Record([SavedCheck]));
        Assert.Null(await Record([scoped with { Expected = "draft" }]));
        var staged = await Record([scoped]);
        Assert.NotNull(staged);
        Assert.Equal([scoped], staged!.Verify!);
    }

    [Fact]
    public async Task Records_nothing_when_a_unique_value_is_spelled_by_another_param_and_says_so_in_the_step_detail()
    {
        var context = NoEntry();
        var session = MakeSession(
            context,
            MakeHost(["/reminders", "/reminders/7"], [], [SavedMarker]),
            new Dictionary<string, object?> { ["title"] = Values.Unique("Daily"), ["frequency"] = "Daily" }
        );
        await session.BeginAsync();
        session.Record(Navigate("/reminders/new?title=Daily&frequency=Daily"));
        await session.ConcludeAsync(StepOutcome.Passed, "created the Daily reminder", null, [SavedCheck]);
        Assert.Null(session.Pending.Entry);
        Assert.Equal(("missed", "param-collision"), (session.CacheInfo?.Mode, session.CacheInfo?.NotRecorded));
        Settle(context, session, verified: true);
        Assert.Empty(context.Written);
    }

    [Fact]
    public async Task Accepts_the_settled_destination_after_a_redirect_between_generated_urls()
    {
        var clock = new AutoAdvanceClock();
        var host = MakeHost(
            clock,
            ["/pricing", "/projects/0c1d2e3f4a5b", "/projects/ab12cd34ef56"],
            [],
            [],
            [SavedMarker]
        );
        host.Remaining = 5_000;
        var redirected = MakeSession(EntryContext(endPath: "/projects/95488a620f65", verify: [SavedCheck]), host);
        Assert.Equal(StepVerdictStatus.Passed, (await redirected.BeginAsync())?.Status);
    }

    [Fact]
    public async Task Self_finalizes_on_a_minted_id_route_match_and_refuses_non_matching_end_routes_even_when_checks_pass()
    {
        var minted = MakeSession(
            EntryContext(endPath: "/projects/95488a620f65", verify: [SavedCheck]),
            MakeHost(["/pricing", "/projects/0c1d2e3f4a5b"], [], [SavedMarker])
        );
        Assert.Equal(StepVerdictStatus.Passed, (await minted.BeginAsync())?.Status);
        Assert.Equal("self-finalized", minted.CacheInfo?.Mode);

        foreach (
            var (endPath, livePath) in new[]
            {
                ("/projects/95488a620f65", "/customers"),
                ("/products/summer-sneaker", "/products/winter-boot"),
                ("/task?mode=safe", "/task?mode=unsafe"),
            }
        )
        {
            var mismatched = MakeSession(
                EntryContext(endPath: endPath, verify: [SavedCheck]),
                MakeHost(["/pricing", livePath], [], [SavedMarker])
            );
            Assert.Null(await mismatched.BeginAsync());
            Assert.Equal(ReplayHandOffReason.EndMismatch, mismatched.ReplayedPrefix?.StopReason);
            Assert.Equal("agent-concluded", mismatched.CacheInfo?.Mode);
        }
    }

    [Fact]
    public async Task Refuses_to_self_finalize_on_missing_checks_or_unexpected_alerts_and_identifies_the_cause()
    {
        var announcer = new ReplayCheck
        {
            Role = "alert",
            Name = "Acme Notes",
            Check = "visible",
        };
        var declined = N("d1", role: "alert", name: "Card declined");

        // A faked clock ends the end-state wait exactly at its deadline. A real timer can fire early, and the extra look, with no
        // scripted path left, would replace the failed check with "destination unavailable".
        var missing = MakeSession(
            EntryContext(endPath: "/customers", verify: [announcer, SavedCheck]),
            MakeHost(new AutoAdvanceClock(), ["/pricing", "/customers"], [], [SavedMarker])
        );
        Assert.Null(await missing.BeginAsync());
        Assert.Equal(ReplayHandOffReason.EndMismatch, missing.ReplayedPrefix?.StopReason);
        Assert.Equal(["navigate to \"/customers\""], missing.ReplayedPrefix?.ReplayedActions);
        var info = missing.CacheInfo!;
        Assert.Equal(
            ("agent-concluded", "end-mismatch", 1, 1, Key),
            (info.Mode, info.Reason, info.ReplayedActions, info.TotalActions, info.Entry)
        );
        Assert.Contains("check 1", info.Detail, StringComparison.Ordinal);

        foreach (var alertPath in new[] { "/pricing", "/customers" })
        {
            var clock = new AutoAdvanceClock();
            var host = MakeHost(clock, ["/pricing", alertPath, "/customers"], [], [declined], [SavedMarker]);
            host.Remaining = 30_000;
            var raised = MakeSession(EntryContext(endPath: "/customers", verify: [SavedCheck]), host);
            Assert.Null(await raised.BeginAsync());
            Assert.Equal("end-mismatch", raised.CacheInfo?.Reason);
            Assert.Contains("unexpected-alert", raised.CacheInfo?.Detail, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Stops_before_dispatch_when_the_outcome_already_holds_but_replays_a_change_to_the_same_status()
    {
        var navigate = 0;
        var host = MakeHost(["/customers"], [SavedMarker]);
        host.OnNavigate = _ => navigate++;
        var already = MakeSession(
            EntryContext(
                endPath: "/customers",
                verify:
                [
                    SavedCheck,
                    new ReplayCheck
                    {
                        TestId = "amount",
                        Check = "value",
                        Expected = "25",
                    },
                ]
            ),
            host
        );
        Assert.Null(await already.BeginAsync());
        Assert.Equal("end-mismatch", already.CacheInfo?.Reason);
        Assert.Equal(0, already.CacheInfo?.ReplayedActions);
        Assert.Equal(0, navigate);

        SemanticNode[] Panel(string name, SemanticNode status) =>
            [
                new SemanticNode(
                    new NodeRef("g", "r1"),
                    Role: "group",
                    Name: name,
                    TestId: "panel",
                    Children: [status]
                ),
                status,
            ];
        var draft = new SemanticNode(new NodeRef("d", "r1"), Role: "status", Name: "Marker", Text: "draft");
        var switched = MakeSession(
            EntryContext(
                startPath: "/form",
                endPath: "/form",
                verify: [SavedCheck with { WithinTestId = "panel", WithinLabel = "Billing" }],
                actions:
                [
                    new RecordedAction
                    {
                        Kind = "tap",
                        Summary = "select billing",
                        Role = "button",
                        Name = "Billing",
                    },
                    new RecordedAction
                    {
                        Kind = "tap",
                        Summary = "save",
                        Role = "button",
                        Name = "Save",
                    },
                ]
            ),
            MakeHost(
                ["/form", "/form", "/form"],
                [
                    .. Panel("Shipping", SavedMarker),
                    new SemanticNode(new NodeRef("b", "r1"), Role: "button", Name: "Billing"),
                ],
                [.. Panel("Billing", draft), new SemanticNode(new NodeRef("s", "r2"), Role: "button", Name: "Save")],
                Panel("Billing", SavedMarker)
            )
        );
        Assert.Equal(StepVerdictStatus.Passed, (await switched.BeginAsync())?.Status);

        var submit = new SemanticNode(new NodeRef("s", "r1"), Role: "button", Name: "Submit");
        var producedHost = MakeHost(["/form", "/form"], [submit, draft], [submit, SavedMarker]);
        var produced = MakeSession(
            EntryContext(
                actions:
                [
                    new RecordedAction
                    {
                        Kind = "tap",
                        Summary = "tap button \"Submit\"",
                        Role = "button",
                        Name = "Submit",
                    },
                ],
                startPath: "/form",
                endPath: "/form",
                verify: [SavedCheck]
            ),
            producedHost
        );
        Assert.Equal(StepVerdictStatus.Passed, (await produced.BeginAsync())?.Status);
        Assert.Equal("self-finalized", produced.CacheInfo?.Mode);
    }

    [Fact]
    public async Task Updates_stale_checks_when_the_executor_settled_an_end_mismatch_without_acting_or_only_called_a_read_only_tool()
    {
        var stale = SavedCheckOf("stored");
        var noAction = EntryContext(endPath: "/customers", verify: [stale]);
        var settled = MakeSession(noAction, MakeHost(["/pricing", "/customers", "/customers"], [], [SavedMarker]));
        await settled.BeginAsync();
        Assert.Equal(ReplayHandOffReason.EndMismatch, settled.ReplayedPrefix?.StopReason);
        await settled.ConcludeAsync(StepOutcome.Passed, "the customers page is open", null, [SavedCheck]);
        Assert.Equal([SavedCheck], settled.Pending.Entry!.Verify!);
        Assert.Equal(["navigate"], settled.Pending.Entry.Actions.Select(action => action.Kind));

        foreach (
            var (recorded, completed) in new (string, E2E.Cache.CompletedToolCall?)[]
            {
                ("tool", null),
                (
                    "callTool",
                    new E2E.Cache.CompletedToolCall(
                        "read_status",
                        new JsonObject(),
                        new JsonObject { ["saved"] = true }
                    )
                ),
            }
        )
        {
            var withTool = EntryContext(endPath: "/customers", verify: [stale]);
            var host = MakeHost(["/pricing", "/customers", "/customers"], [], [SavedMarker]);
            var session = MakeSession(withTool, host);
            await session.BeginAsync();
            Assert.Equal(ReplayHandOffReason.EndMismatch, session.ReplayedPrefix?.StopReason);
            host.Recorder.RecordToolCall("read_status", completed);
            await session.ConcludeAsync(StepOutcome.Passed, "the customers page is open", null, [SavedCheck]);
            Assert.Equal(["navigate", recorded], session.Pending.Entry!.Actions.Select(action => action.Kind));
        }
    }

    [Fact]
    public async Task Awaits_eviction_when_a_read_only_handoff_cannot_validate_a_replacement_check()
    {
        var context = EntryContext(endPath: "/customers", verify: [SavedCheck]);
        var session = MakeSession(context, MakeHost(["/pricing", "/customers", "/customers"]));
        await session.BeginAsync();
        Assert.Equal(ReplayHandOffReason.EndMismatch, session.ReplayedPrefix?.StopReason);
        await session.ConcludeAsync(StepOutcome.Passed, "saved after all", null, [SavedCheck]);
        Assert.Null(session.Pending.Entry);
        Assert.Equal([Key], context.Deleted);
        Assert.Empty(context.Written);
    }

    [Theory]
    [InlineData("failed", true, true)]
    [InlineData("no-verdict", true, false)]
    [InlineData("failed", false, false)]
    [InlineData("failed", true, false)]
    public async Task Evicts_a_consumed_entry_on_step_failure_never_on_no_verdict_unconsumed_miss_or_read_only_mode(
        string outcomeName,
        bool consumed,
        bool readOnly
    )
    {
        var outcome = outcomeName == "failed" ? StepOutcome.Failed : StepOutcome.NoVerdict;
        var context = consumed
            ? EntryContext(endPath: "/customers", verify: [SavedCheck])
            : FakeContext(() => new CacheLookup { Reason = "no-entry" });
        if (readOnly)
        {
            context = context.ReadOnly();
        }

        var session = MakeSession(context, MakeHost(["/pricing", "/customers"]));
        await session.BeginAsync();
        await session.ConcludeAsync(outcome);
        var expected = consumed && !readOnly && outcomeName == "failed" ? new[] { Key } : [];
        Assert.Equal(expected, context.Deleted);
        Assert.Null(session.Pending.Entry);
    }

    [Fact]
    public async Task Does_not_stage_an_eviction_outcome_when_deleting_a_consumed_entry_rejects()
    {
        var context = EntryContext(endPath: "/customers", verify: [SavedCheck]);
        ((StubCache)context.Store).DeleteFails = true;
        var session = MakeSession(context, MakeHost(["/pricing", "/customers"]), stepIndex: 2);
        await session.BeginAsync();
        Assert.Equal(ReplayHandOffReason.EndMismatch, session.ReplayedPrefix?.StopReason);
        await session.ConcludeAsync(StepOutcome.Failed);
        Assert.Null(session.Pending.Decided);
        Assert.Empty(Settle(context, session, verified: false));
    }

    [Fact]
    public async Task Accepts_a_recorded_intermediate_toast_and_stops_before_checkout_when_the_message_changes()
    {
        SemanticNode Toast(string text) => N("a", role: "alert", text: text, revision: "1");
        var added = Toast("Added to cart");
        var cache = NoEntry();
        var host = MakeHost(["/cart", "/cart", "/receipt"], [], [added], [SavedMarker]);
        var session = MakeSession(cache, host);
        await session.BeginAsync();
        session.Record(new RecordedAction { Kind = "pressKey", Key = "Enter" });
        host.Latest = await host.ObserveAsync(SettleMode.Raw);
        session.BeforeDispatch();
        session.Record(new RecordedAction { Kind = "pressKey", Key = "Enter" });
        host.Latest = null;
        await session.ConcludeAsync(StepOutcome.Passed, "checked out", null, [SavedCheck]);
        var trace = session.Pending.Entry!;

        var presses = 0;
        var withRetry = trace.Copy();
        withRetry.Actions = [.. trace.Actions, trace.Actions[0]];
        var lingeringHost = MakeHost(["/cart", "/cart", "/cart", "/receipt"], [], [added], [added], [SavedMarker]);
        lingeringHost.OnPressKey = _ => presses++;
        var lingering = MakeSession(ContextOf(withRetry), lingeringHost);
        Assert.Null(await lingering.BeginAsync());
        Assert.Equal(2, presses);
        Assert.Contains("unexpected alert", lingering.CacheInfo?.Detail, StringComparison.Ordinal);

        foreach (var alert in new[] { added, Toast("Out of stock") })
        {
            presses = 0;
            var replayHost = MakeHost(["/cart", "/cart", "/receipt"], [], [alert], [SavedMarker]);
            replayHost.OnPressKey = _ => presses++;
            var replay = MakeSession(ContextOf(trace), replayHost);
            var verdict = await replay.BeginAsync();
            Assert.Equal(alert == added ? 2 : 1, presses);
            if (alert == added)
            {
                Assert.Equal(StepVerdictStatus.Passed, verdict?.Status);
            }
            else
            {
                Assert.Null(verdict);
            }
        }

        const string Missed = "every recorded action ran, but the recorded end state did not show on /receipt: ";
        foreach (
            var (path, last, detail) in new (string, SemanticNode[], string?)[]
            {
                ("/receipt", [SavedMarker], null),
                ("/receipt", [added, SavedMarker], $"{Missed}unexpected-alert"),
                ("/cart", [SavedMarker], $"{Missed}destination unavailable"),
            }
        )
        {
            var fadingHost = MakeHost(
                new AutoAdvanceClock(),
                ["/cart", "/cart", "/receipt"],
                [],
                [added],
                [added, SavedMarker],
                last
            );
            fadingHost.BeforeObserve = () => fadingHost.PushPathWhenEmpty(path);
            fadingHost.Remaining = 30_000;
            var fading = MakeSession(ContextOf(trace), fadingHost);
            var verdict = await fading.BeginAsync();
            Assert.Equal(detail is null ? StepVerdictStatus.Passed : (StepVerdictStatus?)null, verdict?.Status);
            Assert.Equal(detail, fading.CacheInfo?.Detail);
        }
    }

    [Fact]
    public async Task Stages_nothing_when_a_step_changes_nothing_and_keeps_a_recording_preflight_did_not_exercise()
    {
        var button = N("b", role: "button", name: "Copy link");
        var missCtx = NoEntry();
        var missSession = MakeSession(missCtx, MakeHost(["/share", "/share"], [button]));
        await missSession.BeginAsync();
        var buttonNode = FindNode([button], "b");
        missSession.Record(TapOf(buttonNode), buttonNode);
        await missSession.ConcludeAsync(
            StepOutcome.Passed,
            "copied",
            null,
            [
                new ReplayCheck
                {
                    Role = "button",
                    Name = "Copy link",
                    Check = "visible",
                },
            ]
        );
        Assert.Null(missSession.Pending.Entry);
        Settle(missCtx, missSession, verified: true);
        Assert.Empty(missCtx.Written);

        var baseContext = EntryContext(
            actions:
            [
                new RecordedAction
                {
                    Kind = "tap",
                    Summary = "tap button \"Save\"",
                    Role = "button",
                    Name = "Save",
                },
            ],
            startPath: "/form",
            verify: [SavedCheck]
        );
        var save = N("b", role: "button", name: "Save");
        var hitHost = MakeHost(["/form", "/form", "/form"], [save, SavedMarker]);
        var hitSession = MakeSession(baseContext, hitHost);
        Assert.Null(await hitSession.BeginAsync());
        Assert.False(hitSession.VerifyOnly);
        Assert.True(hitSession.Recording);
        await hitSession.ConcludeAsync(StepOutcome.Passed, "already saved", null, [SavedCheck]);
        Assert.Null(hitSession.Pending.Entry);
        Assert.Equal(CacheWrite.Kept, hitSession.Pending.Decided);
        Assert.Empty(baseContext.Deleted);
        Settle(baseContext, hitSession, verified: true);
        Assert.Empty(baseContext.Written);
    }

    [Fact]
    public async Task Degrades_observation_errors_at_baseline_or_passing_screen_to_no_stage_and_propagates_runtime_hard_stops()
    {
        var blindCtx = FakeContext(() => new CacheLookup { Reason = "no-entry" });
        var blindHost = MakeHost(["/", "/billing"]);
        blindHost.Capture = _ => throw new InvalidOperationException("no surface");
        var blind = MakeSession(blindCtx, blindHost);
        Assert.Null(await blind.BeginAsync());
        blind.Record(Navigate("/billing"));
        await blind.ConcludeAsync(StepOutcome.Passed, "done", null, [SavedCheck]);
        Assert.Null(blind.Pending.Entry);
        Settle(blindCtx, blind, verified: true);
        Assert.Empty(blindCtx.Written);

        var lateErrorCtx = FakeContext(() => new CacheLookup { Reason = "no-entry" });
        var looks = 0;
        var lateHost = MakeHost(["/", "/billing"]);
        lateHost.Capture = _ =>
        {
            looks++;
            if (looks > 1)
            {
                throw new InvalidOperationException("surface went away");
            }

            return new Observation { Route = "/", Roots = [] };
        };
        var lateError = MakeSession(lateErrorCtx, lateHost);
        await lateError.BeginAsync();
        lateError.Record(Navigate("/billing"));
        await lateError.ConcludeAsync(StepOutcome.Passed, "done", null, [SavedCheck]);
        Assert.Null(lateError.Pending.Entry);
        Settle(lateErrorCtx, lateError, verified: true);
        Assert.Empty(lateErrorCtx.Written);

        foreach (var when in new[] { "baseline", "passing screen" })
        {
            var count = 0;
            var hardHost = MakeHost(["/", "/billing"]);
            hardHost.Capture = _ =>
            {
                count++;
                if (when == "baseline" || count > 1)
                {
                    throw new AgentException("CANCELLED", "the attempt was cancelled");
                }

                return new Observation { Route = "/", Roots = [] };
            };
            var session = MakeSession(FakeContext(() => new CacheLookup { Reason = "no-entry" }), hardHost);
            if (when != "baseline")
            {
                await session.BeginAsync();
                session.Record(Navigate("/billing"));
            }

            var error =
                when == "baseline"
                    ? await Assert.ThrowsAsync<AgentException>(session.BeginAsync)
                    : await Assert.ThrowsAsync<AgentException>(() =>
                        session.ConcludeAsync(StepOutcome.Passed, "done", null, [SavedCheck])
                    );
            Assert.Equal("CANCELLED", error.Code);
        }
    }

    [Fact]
    public async Task Does_not_count_a_folded_scroll_stopped_between_repeats_as_a_completed_action()
    {
        var list = N("list", role: "list", name: "Orders");
        var declined = N("d", role: "alert", text: "Card declined");
        var scrolls = 0;
        var host = MakeHost(["/orders", "/orders"], [list], [list, declined]);
        host.OnScroll = (_, _, _) => scrolls++;
        var session = MakeSession(
            EntryContext(
                startPath: "/orders",
                actions:
                [
                    new RecordedAction
                    {
                        Kind = "scroll",
                        Summary = "scroll down x2",
                        Direction = "down",
                        Times = 2,
                        Role = "list",
                        Name = "Orders",
                    },
                ]
            ),
            host
        );

        Assert.Null(await session.BeginAsync());
        Assert.Equal(1, scrolls);
        Assert.Empty(session.ReplayedPrefix!.ReplayedActions);
        Assert.Equal(1, session.ReplayedPrefix.TotalActions);
        Assert.Equal(ReplayHandOffReason.EndMismatch, session.ReplayedPrefix.StopReason);
        Assert.Equal("agent-concluded", session.CacheInfo?.Mode);
        Assert.Equal(0, session.CacheInfo?.ReplayedActions);
        Assert.Equal(1, session.CacheInfo?.TotalActions);
        Assert.True(session.VerifyOnly);
    }

    public static TheoryData<string, string> AlertScopes =>
        new()
        {
            { "withinTestId", "mic" },
            { "within", "Enable microphone?" },
            { "alertText", "Record voice notes" },
        };

    [Theory]
    [MemberData(nameof(AlertScopes))]
    public async Task Accepts_only_the_targeted_alert_with_scope(string scope, string value)
    {
        var allow = N("allow", role: "button", testId: "allow");
        var message = N("purpose", role: "text", name: "Record voice notes");
        var dialog = N("prompt", role: "alert", name: "Enable microphone?", testId: "mic", children: [allow, message]);
        var tap = new RecordedAction
        {
            Kind = "tap",
            Summary = "grant microphone access",
            Role = "button",
            TestId = "allow",
            WithinTestId = scope == "withinTestId" ? value : null,
            Within = scope == "within" ? value : null,
            AlertText = scope == "alertText" ? value : null,
        };
        var trace = EntryContext(
            endPath: "/settings",
            verify: [SavedCheck],
            actions:
            [
                new RecordedAction
                {
                    Kind = "navigate",
                    Summary = "navigate to \"/settings\"",
                    Url = "/settings",
                },
                tap,
            ]
        );
        var taps = new List<string>();
        Task<StepVerdict?> Run(SemanticNode[] screen)
        {
            var host = MakeHost(["/home", "/settings", "/settings"], [], screen, [SavedMarker]);
            host.OnTapTarget = target => taps.Add(target.Id);
            var session = MakeSession(trace, host);
            return session.BeginAsync();
        }

        Assert.Equal(StepVerdictStatus.Passed, (await Run([dialog, allow, message]))?.Status);
        var body = new SemanticNode(
            new NodeRef("body", "r1"),
            Role: "group",
            Children: [message with { Role = "paragraph" }]
        );
        Assert.Equal(
            StepVerdictStatus.Passed,
            (await Run([dialog with { Children = [allow, body] }, allow, body]))?.Status
        );
        var excluded = new[]
        {
            body with
            {
                States = new SemanticNodeStates(Hidden: true),
            },
            body with
            {
                Role = "button",
            },
            body with
            {
                Role = "dialog",
            },
        };
        if (scope == "alertText")
        {
            foreach (var child in excluded)
            {
                Assert.Null(await Run([dialog with { Children = [allow, child] }, allow, child]));
            }
        }

        var warning = N("other", role: "alert", name: "Account locked");
        Assert.Null(await Run([dialog, allow, warning]));
        Assert.Equal(["allow", "allow"], taps);
    }

    [Theory]
    [InlineData("scroll", "down")]
    [InlineData("scrollUntil", "down")]
    public async Task Stops_before_scroll_can_move_a_completed_payment_out_of_view(string kind, string direction)
    {
        var screens = new[] { Array.Empty<SemanticNode>(), new[] { SavedMarker }, Array.Empty<SemanticNode>() };
        var host = MakeHost(["/cart", "/cart", "/cart"], screens);
        var submits = 0;
        var moves = 0;
        host.OnPressKey = _ => submits++;
        void Move(ExecutorTarget? list, ScrollDirection dir, int times)
        {
            moves++;
            host.ShiftScreen();
        }

        host.OnScroll = (list, _, _) => Move(list, ScrollDirection.Down, 1);
        host.OnScrollUntil = (_, _) => Move(null, ScrollDirection.Down, 1);
        var scrollAction =
            kind == "scroll"
                ? new RecordedAction
                {
                    Kind = "scroll",
                    Summary = "scroll down",
                    Direction = direction,
                }
                : new RecordedAction
                {
                    Kind = "scrollUntil",
                    Summary = "scroll to Pay",
                    Direction = direction,
                    Text = "Pay",
                };
        var session = MakeSession(
            EntryContext(
                startPath: "/cart",
                actions:
                [
                    new RecordedAction
                    {
                        Kind = "pressKey",
                        Key = "Enter",
                        Summary = "submit",
                    },
                    scrollAction,
                    new RecordedAction
                    {
                        Kind = "pressKey",
                        Key = "Enter",
                        Summary = "confirm",
                    },
                ],
                verify: [SavedCheck]
            ),
            host
        );

        Assert.Null(await session.BeginAsync());
        Assert.Equal(1, submits);
        Assert.Equal(0, moves);
        Assert.True(session.VerifyOnly);
    }

    [Fact]
    public async Task Measures_evidence_from_the_page_a_recorded_navigate_opened_for_both_targeted_and_free_follow_up_actions()
    {
        var home = N("h", role: "heading", name: "Home");
        var off = N("s", role: "switch", name: "Email alerts");
        var on = off with { States = new SemanticNodeStates(Checked: true) };
        var targetedTrace = EntryContext(
            endPath: "/settings",
            verify:
            [
                new ReplayCheck
                {
                    Role = "switch",
                    Name = "Email alerts",
                    Check = "checked",
                },
            ],
            actions:
            [
                new RecordedAction
                {
                    Kind = "navigate",
                    Summary = "navigate to \"/settings\"",
                    Url = "/settings",
                },
                new RecordedAction
                {
                    Kind = "tap",
                    Summary = "tap switch \"Email alerts\"",
                    Role = "switch",
                    Name = "Email alerts",
                },
            ]
        );
        StepTraceSession ReplayTargeted(params SemanticNode[][] screens)
        {
            var host = MakeHost(["/home", .. Enumerable.Repeat("/settings", 8)], [.. screens]);
            return MakeSession(targetedTrace, host);
        }

        Assert.Equal(StepVerdictStatus.Passed, (await ReplayTargeted([home], [off], [on]).BeginAsync())?.Status);
        Assert.Equal(StepVerdictStatus.Passed, (await ReplayTargeted([home, on], [off], [on]).BeginAsync())?.Status);
        var alreadyOn = ReplayTargeted([home], [on]);
        Assert.Null(await alreadyOn.BeginAsync());
        Assert.Equal("agent-concluded", alreadyOn.CacheInfo?.Mode);
        Assert.Equal("end-mismatch", alreadyOn.CacheInfo?.Reason);
        Assert.Equal(1, alreadyOn.CacheInfo?.ReplayedActions);
        Assert.True(alreadyOn.VerifyOnly);
        var alert = N("error", role: "alert", text: "Account locked");
        var locked = ReplayTargeted([home], [off, alert], [on]);
        Assert.Null(await locked.BeginAsync());
        Assert.Equal("end-mismatch", locked.CacheInfo?.Reason);
        Assert.Equal(1, locked.CacheInfo?.ReplayedActions);
        Assert.True(locked.VerifyOnly);

        var field = N("f", role: "textbox", name: "Email");
        var subscribed = N("ok", role: "status", text: "You're subscribed");
        var freeTrace = EntryContext(
            endPath: "/newsletter",
            verify:
            [
                new ReplayCheck
                {
                    Role = "status",
                    Check = "exact",
                    Expected = "You're subscribed",
                },
            ],
            actions:
            [
                new RecordedAction
                {
                    Kind = "navigate",
                    Summary = "navigate to \"/newsletter\"",
                    Url = "/newsletter",
                },
                new RecordedAction
                {
                    Kind = "typeText",
                    Summary = "type \"a@b.c\"",
                    Value = "a@b.c",
                    Replace = false,
                },
                new RecordedAction
                {
                    Kind = "pressKey",
                    Summary = "press \"Enter\"",
                    Key = "Enter",
                },
            ]
        );
        StepTraceSession ReplayFree(params SemanticNode[][] screens)
        {
            var host = MakeHost(["/home", .. Enumerable.Repeat("/newsletter", 8)], [.. screens]);
            return MakeSession(freeTrace, host);
        }

        Assert.Equal(
            StepVerdictStatus.Passed,
            (await ReplayFree([home], [field], [field], [field, subscribed]).BeginAsync())?.Status
        );
        var alreadySubscribed = ReplayFree([home], [field], [field, subscribed]);
        Assert.Null(await alreadySubscribed.BeginAsync());
        Assert.Equal("agent-concluded", alreadySubscribed.CacheInfo?.Mode);
        Assert.Equal("end-mismatch", alreadySubscribed.CacheInfo?.Reason);
        Assert.Equal(2, alreadySubscribed.CacheInfo?.ReplayedActions);
    }

    [Fact]
    public async Task Takes_no_look_of_the_end_wait_as_the_end_state_once_the_screen_moved_off_the_recorded_route()
    {
        var clock = new AutoAdvanceClock();
        var started = clock.GetUtcNow();
        var context = EntryContext(endPath: "/customers", verify: [SavedCheck]);
        var host = MakeHost(
            clock,
            ["/pricing", "/customers", .. Enumerable.Repeat("/elsewhere", 60)],
            [],
            [],
            [SavedMarker]
        );
        host.Remaining = 60_000;
        var session = MakeSession(context, host, assertionTimeout: TimeSpan.FromSeconds(30));

        Assert.Null(await session.BeginAsync());
        Assert.Equal("end-mismatch", session.CacheInfo?.Reason);
        Assert.True(clock.GetUtcNow() - started >= TimeSpan.FromSeconds(30));
    }

    [Fact]
    public async Task Stages_the_entry_it_replayed_whole_to_keep_reuses_the_start_capture_for_the_first_relocation_and_reports_the_recorded_verdict()
    {
        var context = EntryContext(endPath: "/customers");
        var host = MakeHost(["/pricing", "/customers#top"], [], [SavedMarker]);
        var session = MakeSession(context, host);
        var verdict = await session.BeginAsync();
        Assert.Equal(StepVerdictStatus.Passed, verdict?.Status);
        Assert.Contains("recorded verdict: opened the customers page", verdict?.Summary, StringComparison.Ordinal);
        session.Record(Navigate("/customers"));
        await session.ConcludeAsync(StepOutcome.Passed, verdict?.Summary);
        Assert.True(session.Pending.ReplayedWhole);
        Assert.Equal(2, host.Looks.Count);
        Assert.NotNull(session.Pending.Entry);

        var upgrade = N("u", role: "button", name: "Upgrade");
        var tapHost = MakeHost(["/pricing", "/pricing"], [upgrade], [upgrade, SavedMarker]);
        var tapSession = MakeSession(
            EntryContext(
                actions:
                [
                    new RecordedAction
                    {
                        Kind = "tap",
                        Summary = "tap button \"Upgrade\"",
                        Role = "button",
                        Name = "Upgrade",
                    },
                ],
                startPath: "/pricing",
                endPath: "/pricing",
                verify: [SavedCheck]
            ),
            tapHost
        );
        Assert.Equal(StepVerdictStatus.Passed, (await tapSession.BeginAsync())?.Status);
        Assert.Equal([SettleMode.HeldStill, SettleMode.Raw], tapHost.Looks);
    }

    [Fact]
    public async Task Leaves_the_entry_file_untouched_across_replays_rewrites_after_a_healed_hand_off_and_evicts_when_unconfirmed()
    {
        var directory = CoreTests.TempCache();
        var store = new FileStepCache(directory);
        string File() => Assert.Single(Directory.GetFiles(directory, RecordingFiles.Pattern));
        (string Bytes, DateTime Written) Snapshot() =>
            (System.IO.File.ReadAllText(File()), System.IO.File.GetLastWriteTimeUtc(File()));

        async Task<StepTraceSession> Run(
            string[] paths,
            SemanticNode[][] screens,
            string expected = "saved",
            bool passed = true
        )
        {
            var host = MakeHost(paths, screens);
            var session = MakeSession(new CacheContext(store), host);
            var verdict = await session.BeginAsync();
            if (session.CacheInfo?.Mode == "missed")
            {
                session.Record(Navigate("/customers"));
            }

            await session.ConcludeAsync(
                StepOutcome.Passed,
                verdict?.Summary ?? "opened the customers page",
                null,
                [SavedCheckOf(expected)]
            );
            Settle(new CacheContext(store), session, verified: passed);
            return session;
        }

        var recorded = await Run(
            ["/pricing", "/customers"],
            [
                [],
                [SavedMarker],
            ]
        );
        Assert.Equal("missed", recorded.CacheInfo?.Mode);
        var written = Snapshot();
        Assert.Equal([SavedCheck], store.Read(Key).Entry!.Verify!);

        await Task.Delay(20);
        var replayed = await Run(
            ["/pricing", "/customers"],
            [
                [],
                [SavedMarker],
            ]
        );
        Assert.Equal("self-finalized", replayed.CacheInfo?.Mode);
        Assert.Equal(written, Snapshot());

        var renamed = Node("m1", "status", "Marker", "stored");
        var healed = await Run(
            ["/pricing", "/customers", "/customers"],
            [
                [],
                [],
                [renamed],
            ],
            expected: "stored"
        );
        Assert.Equal(ReplayHandOffReason.EndMismatch, healed.ReplayedPrefix?.StopReason);
        var rewritten = Snapshot();
        Assert.NotEqual(written.Bytes, rewritten.Bytes);
        Assert.Equal([SavedCheckOf("stored")], store.Read(Key).Entry!.Verify!);

        var unconfirmed = await Run(
            ["/pricing", "/customers"],
            [
                [],
                [renamed],
            ],
            expected: "stored",
            passed: false
        );
        Assert.Equal("self-finalized", unconfirmed.CacheInfo?.Mode);
        Assert.Empty(Directory.GetFiles(directory, RecordingFiles.Pattern));
    }

    [Fact]
    public async Task Takes_the_step_for_live_progress_on_a_hit_and_hands_it_over_only_when_the_model_must_finish_it()
    {
        var log = new List<string>();
        async Task<(StepTraceSession Session, StepVerdict? Verdict)> Begin(
            CacheContext context,
            string start,
            string destination = ""
        )
        {
            destination = destination == "" ? start : destination;
            log.Clear();
            var path = start;
            var clock = new AutoAdvanceClock();
            var host = MakeHost(clock, []);
            host.Capture = _ =>
            {
                if (log.Count == 0 || log[^1] != path)
                {
                    log.Add(path);
                }

                return new Observation { Route = path, Roots = path == "/customers" ? [SavedMarker] : [] };
            };
            host.Remaining = 1_000;
            host.OnNavigate = _ => path = destination;
            var session = MakeSession(context, host, replaying: active => log.Add(active ? "cache" : "model"));
            var verdict = await session.BeginAsync();
            return (session, verdict);
        }

        Assert.Equal(
            StepVerdictStatus.Passed,
            (await Begin(EntryContext(endPath: "/customers"), "/pricing", "/customers")).Verdict?.Status
        );
        Assert.Equal(["cache", "/pricing", "/customers"], log);

        var truncated = await Begin(EntryContext(truncated: true), "/pricing");
        Assert.Equal("missed", truncated.Session.CacheInfo?.Mode);
        Assert.Equal("truncated", truncated.Session.CacheInfo?.Reason);
        Assert.Equal(["cache", "/pricing", "model"], log);

        var diverged = await Begin(EntryContext(endPath: "/customers"), "/pricing", "/moved-away");
        Assert.Equal(ReplayHandOffReason.EndMismatch, diverged.Session.ReplayedPrefix?.StopReason);
        Assert.Equal(["cache", "/pricing", "/moved-away", "model"], log);

        await Begin(NoEntry(), "/pricing");
        Assert.Equal(["/pricing"], log);
    }

    private static (string?, string?, int?, int?) Info(StepTraceSession session) =>
        (
            session.CacheInfo?.Mode,
            session.CacheInfo?.Reason,
            session.CacheInfo?.ReplayedActions,
            session.CacheInfo?.TotalActions
        );
}
