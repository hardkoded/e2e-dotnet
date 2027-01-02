// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Electron.Tests.Support;

namespace E2E.Electron.Tests.ReaderScripts;

/// <summary>Ported from <c>describe('the scripts the reader depends on')</c> in upstream's <c>packages/electron/tests/unit/reader-scripts.test.ts</c>.</summary>
public sealed class TheScriptsTheReaderDependsOnTests
{
    [Fact]
    public void Holds_each_new_window_before_its_first_document_runs_a_script()
    {
        var transport = new FakeTransport();
        var connection = new E2E.Engine.Cdp.Connection(transport);
        _ = DevTools.HoldNewWindowsAsync(connection.Root, null);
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
        var connection = new E2E.Engine.Cdp.Connection(transport);
        _ = DevTools.StartWindow(connection.Session("S1"));
        // No command was answered, and the release is out already: a held window answers nothing until it runs.
        var window = transport.Sent.Where(sent => sent["sessionId"]?.GetValue<string>() == "S1").ToList();
        var released = window.FindIndex(sent => Method(sent) == "Runtime.runIfWaitingForDebugger");
        Assert.True(released > 0);
        var setup = window.Take(released).ToList();
        Assert.Superset(
            new HashSet<string> { "Page.enable", "Runtime.enable", "Log.enable" },
            setup.Select(Method).ToHashSet()
        );
        Assert.Equal(
            E2E.Engine.DocumentScripts.ReaderInitScripts.Select(source => (source, true)),
            setup
                .Where(sent => Method(sent) == "Page.addScriptToEvaluateOnNewDocument")
                .Select(sent =>
                    (sent["params"]!["source"]!.GetValue<string>(), sent["params"]!["runImmediately"]!.GetValue<bool>())
                )
        );
    }

    private static string Method(JsonObject sent) => sent["method"]!.GetValue<string>();
}
