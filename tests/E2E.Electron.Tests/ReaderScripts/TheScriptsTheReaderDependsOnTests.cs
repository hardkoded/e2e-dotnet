// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Electron.Tests.Support;
using CdpConnection = E2E.Electron.Cdp.Connection;

namespace E2E.Electron.Tests.ReaderScripts;

/// <summary>Ported from <c>describe('the scripts the reader depends on')</c> in upstream's <c>packages/electron/tests/unit/reader-scripts.test.ts</c>.</summary>
public sealed class TheScriptsTheReaderDependsOnTests
{
    [Fact]
    public void Holds_each_new_window_before_its_first_document_runs_a_script()
    {
        var transport = new FakeTransport();
        var connection = new CdpConnection(transport);
        _ = DevTools.HoldNewWindowsAsync(connection.Root);
        var sent = Assert.Single(transport.Sent);
        Assert.True(
            JsonNode.DeepEquals(
                sent,
                JsonNode.Parse(
                    """{"id":1,"method":"Target.setAutoAttach","params":{"autoAttach":true,"waitForDebuggerOnStart":true,"flatten":true,"filter":[{"type":"page"}]}}"""
                )
            )
        );
    }

    [Fact]
    public void Are_registered_before_the_held_window_is_let_go_with_no_answer_waited_for_in_between()
    {
        var transport = new FakeTransport();
        var connection = new CdpConnection(transport);
        DevTools.StartWithReaderScripts(connection.Session("S1"));
        // No command was answered, and the release is out already: a held window answers nothing until it runs.
        var sources = E2E.Engine.DocumentScripts.ReaderInitScripts;
        Assert.Equal(
            [
                .. sources.Select(_ => ("S1", "Page.addScriptToEvaluateOnNewDocument")),
                ("S1", "Runtime.runIfWaitingForDebugger"),
            ],
            transport.Sent.Select(sent => (sent["sessionId"]!.GetValue<string>(), sent["method"]!.GetValue<string>()))
        );
        Assert.Equal(
            sources.Select(source => (source, true)),
            transport
                .Sent.Take(sources.Count)
                .Select(sent =>
                    (sent["params"]!["source"]!.GetValue<string>(), sent["params"]!["runImmediately"]!.GetValue<bool>())
                )
        );
    }
}
