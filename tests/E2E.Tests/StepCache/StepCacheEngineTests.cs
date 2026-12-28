// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Reports;
using E2E.Tests.AgentAct;
using static E2E.Tests.StepCache.StepCacheHarness;

namespace E2E.Tests.StepCache;

/// <summary>
/// Upstream's <c>rechecks the recorded constraints after a stale tap</c> and <c>describe('replay on an engine')</c> of
/// <c>step-cache.test.ts</c>, driven over a fake engine as upstream's <c>attemptFixtures</c> does.
/// </summary>
public sealed class StepCacheEngineTests
{
    private static ViewportSize SnapshotViewport => new() { Width = 1280, Height = 720 };

    // The port's session treats an engine's root as the screen wrapper, so the nodes sit under a stable root.
    private static EngineSnapshot Snapshot(params SemanticNode[] nodes) =>
        new(new SemanticNode(new NodeRef("root", ""), Role: "root", Children: nodes), SnapshotViewport);

    private static EngineSnapshot Snapshot(string location, params SemanticNode[] nodes)
    {
        var snapshot = Snapshot(nodes);
        return snapshot with { Location = location };
    }

    private sealed class FixedCache(CacheEntry entry) : IStepCache
    {
        public bool Writable => true;

        public CacheLookup Read(string key) => new() { Entry = entry };

        public int? Write(string key, CacheEntry written) => null;

        public void Delete(string key) { }
    }

    private static async Task<(E2ESession Session, List<string> Taps)> StartEngineSessionAsync(
        EngineSpec spec,
        CacheEntry entry,
        IStepExecutor executor,
        CacheMode mode = CacheMode.ReadOnly,
        bool strict = true
    )
    {
        var session = await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                EngineHandle = EngineManifest.DefineEngine(spec),
                Cache = new FixedCache(entry),
                CacheEnabled = true,
                CacheMode = mode,
                CacheStrict = strict,
                BaseUrl = "https://fixture.test",
                TestTitle = "step-cache > engine",
                AgentExecutor = executor,
                ActionTimeout = TimeSpan.FromMilliseconds(300),
                AssertionTimeout = TimeSpan.FromMilliseconds(300),
                ReplayTimeout = TimeSpan.FromSeconds(15),
                TestTimeout = TimeSpan.FromSeconds(10),
                StepTimeout = TimeSpan.FromSeconds(5),
            }
        );
        return (session, []);
    }

    [Theory]
    [InlineData("unchanged")]
    [InlineData("new message")]
    [InlineData("already saved")]
    [InlineData("new count")]
    [InlineData("different operation")]
    public async Task Rechecks_the_recorded_constraints_after_a_stale_tap(string state)
    {
        var counter = state == "new count" || state == "different operation";
        var taps = new List<string>();
        const string Location = "https://fixture.test/settings";
        var spec = new EngineSpec
        {
            AppIdentity = (_, _) => "fake",
            Name = "fake",
            Version = "1",
            Platform = "custom",
            Actions = EngineActionKinds.Locator,
            Observe = (_, _) =>
            {
                if (taps.Count == 2)
                {
                    return Task.FromResult(Snapshot(Location, SavedMarker));
                }

                if (counter)
                {
                    var label = state == "new count" ? "Checkout (5)" : "Refund (5)";
                    return Task.FromResult(
                        Snapshot(
                            Location,
                            new SemanticNode(
                                new NodeRef(taps.Count > 0 ? "new" : "old", ""),
                                Role: "button",
                                Name: taps.Count > 0 ? label : "Checkout (3)",
                                TestId: "checkout"
                            )
                        )
                    );
                }

                var text = taps.Count > 0 && state == "new message" ? "Share location" : "Record voice notes";
                var dialog = new SemanticNode(
                    new NodeRef("dialog", ""),
                    Role: "alert",
                    Name: "Permission",
                    Children:
                    [
                        new SemanticNode(new NodeRef("msg", ""), Role: "text", Text: text),
                        new SemanticNode(
                            new NodeRef(taps.Count > 0 ? "new" : "old", ""),
                            Role: "button",
                            Name: "Allow",
                            TestId: "allow"
                        ),
                    ]
                );
                SemanticNode[] nodes = taps.Count > 0 && state == "already saved" ? [dialog, SavedMarker] : [dialog];
                return Task.FromResult(Snapshot(Location, nodes));
            },
            Perform = (nodeRef, _, _) =>
            {
                taps.Add(nodeRef.Id);
                if (taps.Count == 1)
                {
                    throw new EngineException(EngineErrorCodes.NodeStale, "remounted", retryable: true);
                }

                return Task.CompletedTask;
            },
        };
        var target = counter
            ? new RecordedAction
            {
                Kind = "tap",
                Summary = "tap",
                Role = "button",
                TestId = "checkout",
                ActionLabelPattern = "Checkout ({integer})",
            }
            : new RecordedAction
            {
                Kind = "tap",
                Summary = "tap",
                Role = "button",
                TestId = "allow",
                AlertText = "Record voice notes",
            };
        var entry = new CacheEntry
        {
            Schema = FileStepCache.SchemaVersion,
            Summary = "opened the customers page",
            Route = "/settings",
            Verify = [SavedCheck],
            Actions = [target],
        };
        var executor = new TestExecutor("test", (_, _) => throw new InvalidOperationException("unexpected hand-off"));
        var (session, _) = await StartEngineSessionAsync(spec, entry, executor);
        await using (session)
        {
            var succeeds = state == "unchanged" || state == "new count";
            Exception? failure = null;
            try
            {
                await session.Agent.ActAsync(counter ? "check out" : "allow voice notes");
            }
            catch (Exception cause)
            {
                failure = cause;
            }

            if (succeeds)
            {
                Assert.Null(failure);
            }
            else
            {
                var error = Assert.IsType<AgentException>(failure);
                Assert.Equal("REPLAY_STALE", error.Code);
            }

            Assert.Equal(succeeds ? ["old", "new"] : ["old"], taps);
        }
    }

    private sealed record ReplayContext(bool VerifyOnly, ReplayedPrefix? ReplayedPrefix);

    private static async Task<(ActResult Result, List<ReplayContext> Contexts)> ReplayOnEngineAsync(
        IReadOnlyList<RecordedAction> actions,
        Func<SemanticNode[]> screen,
        Action<string, string> perform,
        Action? onAction = null
    )
    {
        const string Location = "https://fixture.test/checkout";
        var contexts = new List<ReplayContext>();
        var spec = new EngineSpec
        {
            AppIdentity = (_, _) => "fake",
            Name = "fake",
            Version = "1",
            Platform = "custom",
            Actions = EngineActionKinds.Locator,
            Observe = (_, _) => Task.FromResult(Snapshot(Location, screen())),
            Perform = (nodeRef, action, _) =>
            {
                perform(nodeRef.Id, EngineActionKinds.Of(action));
                return Task.CompletedTask;
            },
        };
        var entry = new CacheEntry
        {
            Schema = FileStepCache.SchemaVersion,
            Summary = "opened the customers page",
            Route = "/checkout",
            EndRoute = "/checkout",
            Verify = [SavedCheck],
            Actions = [.. actions],
        };
        var executor = new TestExecutor("test", (context, _) =>
        {
            contexts.Add(new ReplayContext(context.VerifyOnly, context.ReplayedPrefix));
            return Task.FromResult(new StepVerdict(StepVerdictStatus.Passed, "checked the screen"));
        });
        var (session, _) = await StartEngineSessionAsync(spec, entry, executor, CacheMode.ReadOnly, strict: false);
        await using (session)
        {
            var result = await session.Agent.ActAsync(
                "pay the order",
                new ActOptions
                {
                    OnAction = onAction is null
                        ? null
                        : _ =>
                        {
                            onAction();
                            return Task.CompletedTask;
                        },
                }
            );
            return (result, contexts);
        }
    }

    [Fact]
    public async Task Hands_over_for_verification_only_when_a_retried_first_tap_finds_a_new_alert()
    {
        var alert = new SemanticNode(new NodeRef("declined", ""), Role: "alert", Text: "Card declined");
        var pay = new SemanticNode(new NodeRef("Pay", ""), Role: "button", Name: "Pay");
        var taps = new List<string>();
        var (result, contexts) = await ReplayOnEngineAsync(
            [
                new RecordedAction
                {
                    Kind = "tap",
                    Summary = "tap Pay",
                    Role = "button",
                    Name = "Pay",
                },
            ],
            () => taps.Count > 0 ? [alert, pay] : [pay],
            (id, _) =>
            {
                taps.Add(id);
                throw new EngineException(EngineErrorCodes.NodeStale, "remounted", retryable: true);
            }
        );

        Assert.Equal(["Pay"], taps);
        var context = Assert.Single(contexts);
        Assert.True(context.VerifyOnly);
        Assert.NotNull(context.ReplayedPrefix);
        Assert.Empty(context.ReplayedPrefix!.ReplayedActions);
        Assert.Equal(1, context.ReplayedPrefix.TotalActions);
        Assert.Equal(ReplayHandOffReason.EndMismatch, context.ReplayedPrefix.StopReason);
        Assert.Equal("agent-concluded", result.Cache?.Mode);
        Assert.Equal("end-mismatch", result.Cache?.Reason);
        Assert.Contains("unexpected alert", result.Cache?.Detail, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("new")]
    [InlineData("recorded")]
    public async Task Handles_an_alert_that_shows_only_while_scrolling_to_a_text(string kind)
    {
        var swipes = 0;
        var taps = new List<string>();
        var alert = new SemanticNode(new NodeRef("declined", ""), Role: "alert", Text: "Card declined");
        SemanticNode Button(string name) => new(new NodeRef(name, ""), Role: "button", Name: name);
        var pay = new RecordedAction
        {
            Kind = "tap",
            Summary = "tap Pay",
            Role = "button",
            Name = "Pay",
            AlertDigest = kind == "recorded" ? Checks.AlertDigest([alert]) : null,
        };
        var (_, contexts) = await ReplayOnEngineAsync(
            [
                new RecordedAction
                {
                    Kind = "scrollUntil",
                    Summary = "scroll to Pay",
                    Text = "Pay",
                    Direction = "down",
                },
                pay,
            ],
            () =>
            {
                if (taps.Count > 0)
                {
                    return [SavedMarker];
                }

                var screens = new[]
                {
                    new[] { Button("Coupons") },
                    new[] { alert, Button("Shipping") },
                    new[] { Button("Pay") },
                };
                return screens[Math.Min(swipes, 2)];
            },
            (id, action) =>
            {
                if (action == "swipe")
                {
                    swipes += 1;
                }

                if (action == "tap")
                {
                    taps.Add(id);
                }
            }
        );

        if (kind == "new")
        {
            Assert.Equal((1, 0), (swipes, taps.Count));
            Assert.Equal([true], contexts.Select(context => context.VerifyOnly));
        }
        else
        {
            Assert.Equal((2, 1), (swipes, taps.Count));
            Assert.Equal(["Pay"], taps);
            Assert.Empty(contexts);
        }
    }

    [Theory]
    [InlineData("before the next action", 2)]
    [InlineData("at the end check", 1)]
    public async Task Stops_on_an_alert_that_only_the_onAction_look_saw(string stage, int actionCount)
    {
        var alert = new SemanticNode(new NodeRef("declined", ""), Role: "alert", Text: "Card declined");
        SemanticNode Button(string name) => new(new NodeRef(name, ""), Role: "button", Name: name);
        RecordedAction[] actions =
            actionCount == 2
                ? new[]
                {
                    new RecordedAction
                    {
                        Kind = "tap",
                        Summary = "tap Review",
                        Role = "button",
                        Name = "Review",
                    },
                    new RecordedAction
                    {
                        Kind = "tap",
                        Summary = "tap Pay",
                        Role = "button",
                        Name = "Pay",
                    },
                }
                :
                [
                    new RecordedAction
                    {
                        Kind = "tap",
                        Summary = "tap Review",
                        Role = "button",
                        Name = "Review",
                    },
                ];
        var taps = new List<string>();
        var dismissed = false;
        var (_, contexts) = await ReplayOnEngineAsync(
            actions,
            () =>
            {
                if (taps.Count == 0)
                {
                    return [Button("Review")];
                }

                var nodes = new List<SemanticNode>();
                if (!dismissed)
                {
                    nodes.Add(alert);
                }

                if (actionCount == 1 || taps.Count == 2)
                {
                    nodes.Add(SavedMarker);
                }
                else
                {
                    nodes.Add(Button("Pay"));
                }

                return [.. nodes];
            },
            (id, _) => taps.Add(id),
            () => dismissed = true
        );

        Assert.Equal(["Review"], taps);
        var context = Assert.Single(contexts);
        Assert.True(context.VerifyOnly);
        Assert.NotNull(context.ReplayedPrefix);
        Assert.Equal(["tap Review"], context.ReplayedPrefix!.ReplayedActions);
        Assert.Equal(ReplayHandOffReason.EndMismatch, context.ReplayedPrefix.StopReason);
        Assert.True(stage.Length > 0);
    }

    [Fact]
    public async Task Replays_when_the_onAction_look_still_saw_the_alert_that_the_last_action_answered()
    {
        var alert = new SemanticNode(new NodeRef("declined", ""), Role: "alert", Text: "Card declined");
        SemanticNode Button(string name) => new(new NodeRef(name, ""), Role: "button", Name: name);
        var taps = new List<string>();
        var gone = false;
        var (result, contexts) = await ReplayOnEngineAsync(
            [
                new RecordedAction
                {
                    Kind = "tap",
                    Summary = "tap Review",
                    Role = "button",
                    Name = "Review",
                },
                new RecordedAction
                {
                    Kind = "tap",
                    Summary = "tap Allow",
                    Role = "button",
                    Name = "Allow",
                    AlertDigest = Checks.AlertDigest([alert]),
                },
            ],
            () =>
            {
                if (taps.Count == 0)
                {
                    return [Button("Review")];
                }

                SemanticNode next = taps.Count == 1 ? Button("Allow") : SavedMarker;
                return gone ? [next] : [alert, next];
            },
            (id, _) => taps.Add(id),
            () => gone = taps.Count == 2
        );

        Assert.Equal(["Review", "Allow"], taps);
        Assert.Empty(contexts);
        Assert.Equal("self-finalized", result.Cache?.Mode);
    }
}
