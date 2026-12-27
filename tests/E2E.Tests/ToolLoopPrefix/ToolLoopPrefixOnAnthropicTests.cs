// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Engine;
using E2E.Reports;
using E2E.Tests.AgentAct;
using static E2E.Tests.CoreTests;
using static E2E.Tests.ToolLoopPrefix.ToolLoopPrefixHelpers;

namespace E2E.Tests.ToolLoopPrefix;

/// <summary>
/// The request prefix an agent step sends turn after turn, as Anthropic reads it: it binds each thinking block to the system
/// prompt and every message before it, and rejects a replayed block whose prefix changed. The real <see cref="AnthropicModel"/>
/// runs over a recording handler that answers with signed thinking blocks, and the assertions read the wire format.
/// Not ported: "keeps the system prompt identical on every turn, the switch to auto included" (the port sends <c>auto</c> from
/// the first turn, so it has no switch), and "notices a tool result a custom executor edits in place, below the part" (a
/// <see cref="ModelMessage"/> is immutable, so an executor replaces a message and cannot edit it). Partial: "notices a message a custom executor edits in place" replaces the message, for the
/// same reason; "keeps every reasoning part when a custom executor clones the history each turn" has a text opening message
/// with no bytes, and does not read the turn notes. The test of a message an executor replaces on the first turn, and keeps the
/// thinking produced after it, and the one of the overflow shrink, are .NET-only.
/// </summary>
public sealed class ToolLoopPrefixOnAnthropicTests
{
    [Fact]
    public async Task Stops_replaying_the_thinking_from_a_message_an_elision_rewrote_and_keeps_the_thinking_produced_after_it()
    {
        // The opening screen, a whole new one on the first look, the same one on the second.
        var rows = new List<DocumentElement>();
        var big = new DocumentWorld().Map("/start", page =>
        {
            // A button, so the opening prompt looks once.
            page.Button("Peek");
            for (var i = 0; i < 600; i++)
            {
                rows.Add(page.Paragraph("v1 row " + i + " " + new string('x', 90)));
            }
        });
        var handler = new RecordingHandler(Answer(1, "observe", new { }))
            .Then(HttpStatusCode.OK, Answer(2, "observe", new { }))
            .Then(HttpStatusCode.OK, Done(3));
        handler.OnRequest = n =>
        {
            if (n == 1)
            {
                for (var i = 0; i < rows.Count; i++)
                {
                    rows[i].Text = "v2 row " + i + " " + new string('x', 90);
                }
            }
        };
        var (error, turns) = await ToolLoopPrefixHelpers.RunAsync(
            handler,
            world: big,
            instruction: "look around twice, then conclude"
        );

        Assert.Null(error);
        Assert.Equal(3, handler.Requests.Count);
        // The second request elided the opening screen at messages.0: the block produced under the whole screen is not sent again.
        Assert.Contains("[earlier screen elided", handler.Requests[1].Body, StringComparison.Ordinal);
        Assert.Empty(ReplayedThinking(handler.Requests[1]));
        // The third request leaves messages.0 as the second sent it, so the block produced under the elided screen is valid and goes
        // out; the first is still gone.
        Assert.Equal(["messages.3.content.0=sig-2"], ReplayedThinking(handler.Requests[2]));
        Assert.Contains(turns, turn =>
            turn.Outcome.Contains(
                "message 1 was rewritten, so the reasoning after it is not sent again",
                StringComparison.Ordinal
            )
        );
    }

    [Fact]
    public async Task Drops_signed_thinking_when_a_rejected_replay_check_leaves_only_observation_tools()
    {
        var handler = new RecordingHandler(
            Answer(
                1,
                "complete_step",
                new
                {
                    status = "passed",
                    summary = "done",
                    verify = new[] { new { node = "n1", check = "exact" } },
                }
            )
        ).Then(HttpStatusCode.OK, Done(2));
        using var http = new HttpClient(handler);
        using var model = new AnthropicModel(
            new AnthropicModelOptions { Model = "claude-opus-5.5", ApiKey = "k" },
            http
        );
        var correcting = false;
        var context = AgentStepContextFactory.Create(
            verbs: new HashSet<ExecutorVerb> { ExecutorVerb.Tap },
            observe: () =>
                new ExecutorObservation("#n1 button \"Pay\"")
                {
                    Revision = "1",
                    Viewport = new TraceViewport(800, 600),
                },
            recordChecks: _ =>
            {
                correcting = true;
                return ReplayCheckDecision.Reject("Payment not observed");
            },
            verifyOnly: () => correcting,
            model: model
        );

        var verdict = await DefaultAgent.CreateBuiltInAgent().RunStepAsync(context, CancellationToken.None);

        Assert.Equal(StepVerdictStatus.Passed, verdict.Status);
        Assert.Equal(2, handler.Requests.Count);
        Assert.Contains("tap", ToolNames(handler.Requests[0]));
        Assert.DoesNotContain("tap", ToolNames(handler.Requests[1]));
        Assert.Empty(ReplayedThinking(handler.Requests[1]));
    }

    [Fact]
    public async Task Leaves_out_earlier_thinking_when_the_model_call_budget_forces_a_conclusion()
    {
        var big = new DocumentWorld().Map("/start", page => page.Button("Peek"));
        var handler = new RecordingHandler(Answer(1, "observe", new { }))
            .Then(HttpStatusCode.OK, Answer(2, "observe", new { }))
            .Then(HttpStatusCode.OK, Done(3));

        var (error, turns) = await ToolLoopPrefixHelpers.RunAsync(
            handler,
            world: big,
            instruction: "look around twice, then conclude",
            maxModelCalls: 4
        );

        Assert.Null(error);
        Assert.Equal(3, handler.Requests.Count);
        Assert.Contains("complete_step", ToolNames(handler.Requests[1]));
        Assert.True(ToolNames(handler.Requests[1]).Count > 1);
        Assert.Equal(["messages.1.content.0=sig-1"], ReplayedThinking(handler.Requests[1]));
        Assert.Equal(["complete_step"], ToolNames(handler.Requests[2]));
        Assert.Empty(ReplayedThinking(handler.Requests[2]));
        Assert.Contains(turns, turn =>
            turn.Outcome.Contains(
                "only complete_step is offered, so the earlier reasoning is not sent again",
                StringComparison.Ordinal
            )
        );
    }

    [Fact]
    public async Task Keeps_the_forced_reply_thinking_on_a_repaired_conclusion()
    {
        var big = new DocumentWorld().Map("/start", page => page.Button("Peek"));
        var handler = new RecordingHandler(Answer(1, "observe", new { }))
            .Then(HttpStatusCode.OK, Answer(2, "observe", new { }))
            .Then(HttpStatusCode.OK, Answer(3, "complete_step", new { status = "blocked", summary = "could not tell" }))
            .Then(HttpStatusCode.OK, Done(4));

        var (error, _) = await ToolLoopPrefixHelpers.RunAsync(
            handler,
            world: big,
            instruction: "look around twice, then conclude",
            maxModelCalls: 4
        );

        Assert.Null(error);
        Assert.Equal(4, handler.Requests.Count);
        Assert.Equal(["complete_step"], ToolNames(handler.Requests[3]));
        Assert.Equal(["messages.5.content.0=sig-3"], ReplayedThinking(handler.Requests[3]));
    }

    [Fact]
    public async Task Stops_replaying_the_thinking_from_a_message_an_overflow_shrink_rewrote_NET_ONLY()
    {
        var big = new DocumentWorld().Map("/start", page =>
        {
            for (var i = 0; i < 600; i++)
            {
                page.Paragraph("row " + i + " " + new string('x', 40));
            }
        });
        var handler = new RecordingHandler(Answer(1, "tap", new { role = "button", name = "Peek" }))
            .Then(HttpStatusCode.BadRequest, Overflow)
            .Then(HttpStatusCode.OK, Done(2));
        using var http = new HttpClient(handler);
        using var model = new AnthropicModel(
            new AnthropicModelOptions { Model = "claude-opus-5.5", ApiKey = "k" },
            http
        );

        var attempt = await CoreTests.RunAsync(
            async ctx =>
            {
                await ctx.Screen.NavigateAsync("/start");
                await ctx.Agent.ActAsync("read the big output");
            },
            big,
            model
        );

        Assert.Null(attempt.Error);
        Assert.Equal(3, handler.Requests.Count);
        // The failed tap answers with the unchanged screen, a short result: nothing is elided before the second request goes out, so the
        // block produced under the whole screen is replayed.
        Assert.DoesNotContain("[earlier screen elided", handler.Requests[1].Body, StringComparison.Ordinal);
        Assert.Equal(["messages.1.content.0=sig-1"], ReplayedThinking(handler.Requests[1]));
        // The retried request carries the clipped newest screen, so the block produced under the whole screen is not sent again.
        Assert.Contains("more characters cut", handler.Requests[2].Body, StringComparison.Ordinal);
        Assert.Empty(ReplayedThinking(handler.Requests[2]));
    }

    [Fact]
    public async Task Stops_replaying_the_thinking_from_a_message_an_executor_replaced_and_keeps_the_thinking_produced_after_it()
    {
        var handler = new RecordingHandler(Look(1), Look(2), Done(3));
        var executor = Looking(
            (messages, turn) =>
            {
                // Before the second turn, the opening message is replaced by an edited one.
                var next = messages.ToList();
                if (turn.StepNumber == 1)
                {
                    next[0] = Copy(next[0], "Execute this test step: look twice, then conclude. [edited]");
                }

                return next;
            }
        );

        var (error, turns) = await RunAsync(handler, executor);

        Assert.Null(error);
        Assert.Equal(3, handler.Requests.Count);
        Assert.Contains(turns, turn =>
            turn.Outcome.Contains(
                "message 1 was rewritten, so the reasoning after it is not sent again",
                StringComparison.Ordinal
            )
        );
        Assert.Contains("[edited]", handler.Requests[1].Body, StringComparison.Ordinal);
        Assert.Empty(ReplayedThinking(handler.Requests[1]));
        // The third request leaves messages.0 as the second sent it: the block produced under the edited message is valid and goes out.
        Assert.Equal(["messages.3.content.0=sig-2"], ReplayedThinking(handler.Requests[2]));
    }

    [Fact]
    public async Task Notices_a_message_a_custom_executor_edits_in_place_not_only_one_it_replaces_PARTIAL()
    {
        var handler = new RecordingHandler(Look(1), Look(2), Done(3));
        var executor = Looking(
            (messages, turn) =>
            {
                var next = messages.ToList();
                if (turn.StepNumber == 2)
                {
                    next[0] = Copy(next[0], "Execute this test step: look twice, then conclude. [edited]");
                }

                return next;
            }
        );

        var (error, _) = await RunAsync(handler, executor);

        Assert.Null(error);
        Assert.Equal(["messages.1.content.0=sig-1"], ReplayedThinking(handler.Requests[1]));
        Assert.Contains("[edited]", handler.Requests[2].Body, StringComparison.Ordinal);
        Assert.Empty(ReplayedThinking(handler.Requests[2]));
    }

    [Fact]
    public async Task Keeps_every_reasoning_part_when_a_custom_executor_clones_the_history_each_turn_PARTIAL()
    {
        var handler = new RecordingHandler(Look(1), Look(2), Done(3));
        var executor = Looking((messages, _) => messages.Select(message => Copy(message)).ToList());

        var (error, turns) = await RunAsync(handler, executor);

        Assert.Null(error);
        Assert.Equal(3, handler.Requests.Count);
        Assert.DoesNotContain(turns, turn => turn.Outcome.Contains("was rewritten", StringComparison.Ordinal));
        // Equal content in new objects is no edit: nothing is dropped.
        Assert.Equal(
            ["messages.1.content.0=sig-1", "messages.3.content.0=sig-2"],
            ReplayedThinking(handler.Requests[2])
        );
    }
}
