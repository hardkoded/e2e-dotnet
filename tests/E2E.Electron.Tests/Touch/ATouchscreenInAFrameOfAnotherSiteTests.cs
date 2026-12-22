// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Electron.Cdp;
using E2E.Electron.Tests.Support;
using E2E.Engine;
using CdpConnection = E2E.Electron.Cdp.Connection;
using ElectronActions = E2E.Electron.Actions;

namespace E2E.Electron.Tests.Touch;

/// <summary>Ported from <c>describe('a touchscreen in a frame of another site')</c> in upstream's <c>packages/electron/tests/unit/touch.test.ts</c>.</summary>
public sealed class ATouchscreenInAFrameOfAnotherSiteTests
{
    private static readonly JsonObject AttachedFrame = JsonNode
        .Parse(
            """
            {
              "method": "Target.attachedToTarget",
              "sessionId": "P1",
              "params": {
                "sessionId": "F1",
                "targetInfo": { "targetId": "T1", "type": "iframe", "title": "", "url": "https://other.test/", "attached": true, "canAccessOpener": false },
                "waitingForDebugger": true
              }
            }
            """
        )!
        .AsObject();

    private static JsonObject TargetInfoChanged(string type) =>
        new JsonObject
        {
            ["method"] = "Target.targetInfoChanged",
            ["sessionId"] = "P1",
            ["params"] = new JsonObject { ["targetInfo"] = new JsonObject { ["type"] = type } },
        };

    private static JsonObject FrameNavigated(string frameId) =>
        new JsonObject
        {
            ["method"] = "Page.frameNavigated",
            ["sessionId"] = "F1",
            ["params"] = new JsonObject { ["frame"] = new JsonObject { ["id"] = frameId } },
        };

    private static JsonObject FrameNavigatedWithinDocument(string frameId) =>
        new JsonObject
        {
            ["method"] = "Page.navigatedWithinDocument",
            ["sessionId"] = "F1",
            ["params"] = new JsonObject { ["frameId"] = frameId },
        };

    private static FramePlay Open(bool touchscreen)
    {
        var transport = new FrameTransport();
        var connection = new CdpConnection(transport);
        var failures = new List<Exception>();
        var scopes = new List<TouchEmulationScope>();
        var page = new PageTarget("T1", connection.Session("P1"), "about:blank");
        DevTools.FollowOtherRenderers(page, connection.Session("P1"), connection, touchscreen, (cause, scope) =>
        {
            failures.Add(cause);
            scopes.Add(scope);
        });
        return new FramePlay(transport, failures, scopes, page);
    }

    [Fact]
    public async Task Holds_the_frame_until_it_reads_as_a_touchscreen_then_lets_it_run()
    {
        var host = Open(true);
        Subset.AssertMatches(
            host.Sent[0],
            """{"method":"Target.setAutoAttach","sessionId":"P1","params":{"waitForDebuggerOnStart":true}}"""
        );
        host.Receive(AttachedFrame);
        Assert.Equal(["Target.setAutoAttach", "Page.enable", "Emulation.setTouchEmulationEnabled"], host.FrameSent());
        var emulation = host.Sent.First(command =>
            command["method"]?.GetValue<string>() == "Emulation.setTouchEmulationEnabled"
        );
        host.Receive(new JsonObject { ["id"] = emulation["id"]!.DeepClone(), ["result"] = new JsonObject() });
        await TouchSupport.WaitUntilAsync(
            () => Task.FromResult<IReadOnlyList<string>>(host.FrameSent()),
            sent =>
                sent.SequenceEqual([
                    "Target.setAutoAttach",
                    "Page.enable",
                    "Emulation.setTouchEmulationEnabled",
                    "Runtime.runIfWaitingForDebugger",
                ])
        );
        Assert.Equal(
            [
                "Target.setAutoAttach",
                "Page.enable",
                "Emulation.setTouchEmulationEnabled",
                "Runtime.runIfWaitingForDebugger",
            ],
            host.FrameSent()
        );
    }

    [Fact]
    public async Task Lets_a_frame_that_closed_run_and_reports_nothing()
    {
        var host = Open(true);
        host.Receive(AttachedFrame);
        var emulation = host.Sent.First(command =>
            command["method"]?.GetValue<string>() == "Emulation.setTouchEmulationEnabled"
        );
        host.Receive(
            new JsonObject
            {
                ["id"] = emulation["id"]!.DeepClone(),
                ["error"] = new JsonObject { ["code"] = -32000, ["message"] = "Target closed" },
            }
        );
        await TouchSupport.WaitUntilAsync(
            () => Task.FromResult<IReadOnlyList<string>>(host.FrameSent()),
            sent => sent.Contains("Runtime.runIfWaitingForDebugger")
        );
        Assert.Contains("Runtime.runIfWaitingForDebugger", host.FrameSent());
        Assert.Empty(host.Failures);
    }

    [Fact]
    public async Task Lets_the_frame_run_when_it_fails_to_read_as_a_touchscreen_and_reports_the_failure()
    {
        var host = Open(true);
        host.Receive(AttachedFrame);
        var emulation = host.Sent.First(command =>
            command["method"]?.GetValue<string>() == "Emulation.setTouchEmulationEnabled"
        );
        host.Receive(
            new JsonObject
            {
                ["id"] = emulation["id"]!.DeepClone(),
                ["error"] = new JsonObject { ["code"] = -32601, ["message"] = "Method not found" },
            }
        );
        await TouchSupport.WaitUntilAsync(
            () => Task.FromResult<IReadOnlyList<string>>(host.FrameSent()),
            sent => sent.Contains("Runtime.runIfWaitingForDebugger")
        );
        Assert.Contains("Runtime.runIfWaitingForDebugger", host.FrameSent());
        var failure = Assert.Single(host.Failures);
        Assert.Contains(
            "Emulation.setTouchEmulationEnabled: Method not found",
            failure.Message,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Reports_a_live_frame_that_fails_to_run_once_it_reads_as_a_touchscreen()
    {
        var host = Open(true);
        host.Receive(AttachedFrame);
        var emulation = host.Sent.First(command =>
            command["method"]?.GetValue<string>() == "Emulation.setTouchEmulationEnabled"
        );
        host.Receive(new JsonObject { ["id"] = emulation["id"]!.DeepClone(), ["result"] = new JsonObject() });
        await TouchSupport.WaitUntilAsync(
            () => Task.FromResult<IReadOnlyList<string>>(host.FrameSent()),
            sent => sent.Contains("Runtime.runIfWaitingForDebugger")
        );
        var run = host.Sent.First(command =>
            command["method"]?.GetValue<string>() == "Runtime.runIfWaitingForDebugger"
        );
        host.Receive(
            new JsonObject
            {
                ["id"] = run["id"]!.DeepClone(),
                ["error"] = new JsonObject { ["code"] = -32000, ["message"] = "Internal error" },
            }
        );
        await TouchSupport.WaitUntilAsync(
            () => Task.FromResult<IReadOnlyList<string>>(host.Failures.Select(each => each.Message).ToArray()),
            sent => sent.Count > 0
        );
        var failure = Assert.Single(host.Failures);
        Assert.Contains("Runtime.runIfWaitingForDebugger: Internal error", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Reports_a_frame_that_fails_to_follow_the_frames_of_other_sites_inside_it_and_tags_a_page_auto_attach_failure_as_window_scope()
    {
        var host = Open(true);
        var pageFollow = host.Sent.First(command =>
            command["sessionId"]?.GetValue<string>() == "P1"
            && command["method"]?.GetValue<string>() == "Target.setAutoAttach"
        );
        host.Receive(
            new JsonObject
            {
                ["id"] = pageFollow["id"]!.DeepClone(),
                ["sessionId"] = "P1",
                ["error"] = new JsonObject { ["code"] = -32601, ["message"] = "Method not found" },
            }
        );
        await TouchSupport.WaitUntilAsync(
            () => Task.FromResult<IReadOnlyList<string>>([.. host.Scopes.Select(scope => scope.ToString())]),
            scopes => scopes.Count > 0
        );
        Assert.Equal([TouchEmulationScope.Window], host.Scopes);
        host.Receive(AttachedFrame);
        var follow = host.Sent.First(command =>
            command["sessionId"]?.GetValue<string>() == "F1"
            && command["method"]?.GetValue<string>() == "Target.setAutoAttach"
        );
        host.Receive(
            new JsonObject
            {
                ["id"] = follow["id"]!.DeepClone(),
                ["sessionId"] = "F1",
                ["error"] = new JsonObject { ["code"] = -32601, ["message"] = "Method not found" },
            }
        );
        await TouchSupport.WaitUntilAsync(
            () => Task.FromResult<IReadOnlyList<string>>([.. host.Failures.Select(each => each.Message)]),
            failures => failures.Count >= 2
        );
        Assert.Equal(2, host.Failures.Count);
        Assert.Equal([TouchEmulationScope.Window, TouchEmulationScope.Frame], host.Scopes);
    }

    [Fact]
    public void Holds_no_frame_when_the_target_emulates_no_touchscreen()
    {
        var host = Open(false);
        Subset.AssertMatches(
            host.Sent[0],
            """{"method":"Target.setAutoAttach","params":{"waitForDebuggerOnStart":false}}"""
        );
        var noWait = AttachedFrame.DeepClone().AsObject();
        noWait["params"]!["waitingForDebugger"] = false;
        host.Receive(noWait);
        Assert.Equal(["Target.setAutoAttach", "Page.enable"], host.FrameSent());
    }

    [Fact]
    public void Does_not_count_a_target_info_that_is_not_an_iframe()
    {
        var host = Open(false);
        host.Receive(TargetInfoChanged("frame"));
        Assert.Equal(0, host.Page.ChildFrameNavigations);
    }

    [Fact]
    public void Counts_a_cross_site_frame_when_target_info_changed_reports_it_as_an_iframe()
    {
        var host = Open(false);
        host.Receive(TargetInfoChanged("iframe"));
        Assert.Equal(1, host.Page.ChildFrameNavigations);
    }

    [Fact]
    public void Ignores_the_attached_frame_own_navigations_and_counts_nested_frame_navigations()
    {
        var host = Open(false);
        host.Receive(AttachedFrame);
        host.Receive(FrameNavigated("T1"));
        Assert.Equal(0, host.Page.ChildFrameNavigations);
        host.Receive(FrameNavigated("T2"));
        Assert.Equal(1, host.Page.ChildFrameNavigations);
    }

    [Fact]
    public void Ignores_the_attached_frame_own_within_document_navigations_and_counts_nested_frame_within_document_navigations()
    {
        var host = Open(false);
        host.Receive(AttachedFrame);
        host.Receive(FrameNavigatedWithinDocument("T1"));
        Assert.Equal(0, host.Page.ChildFrameNavigations);
        host.Receive(FrameNavigatedWithinDocument("T2"));
        Assert.Equal(1, host.Page.ChildFrameNavigations);
    }

    private sealed record FramePlay(
        FrameTransport Transport,
        List<Exception> Failures,
        List<TouchEmulationScope> Scopes,
        PageTarget Page
    )
    {
        public IReadOnlyList<JsonObject> Sent => Transport.Sent;

        public IReadOnlyList<string> FrameSent() =>
            [
                .. Transport
                    .Sent.Where(command => command["sessionId"]?.GetValue<string>() == "F1")
                    .Select(command => command["method"]!.GetValue<string>()),
            ];

        public void Receive(JsonObject message) => Transport.Receive(message.ToJsonString());
    }

    private sealed class FrameTransport : ITransport
    {
        private readonly List<JsonObject> _sent = [];
        private Action<string> _onMessage = _ => { };

        public IReadOnlyList<JsonObject> Sent
        {
            get
            {
                lock (_sent)
                {
                    return [.. _sent];
                }
            }
        }

        public void Send(string message)
        {
            lock (_sent)
            {
                _sent.Add(JsonNode.Parse(message)!.AsObject());
            }
        }

        public void Receive(string message) => _onMessage(message);

        public void OnMessage(Action<string> handler) => _onMessage = handler;

        public void OnClose(Action handler) { }

        public void Close() { }
    }
}
