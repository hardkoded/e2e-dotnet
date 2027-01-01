// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Electron.Tests.Support;
using E2E.Engine;
using ElectronActions = E2E.Electron.Actions;
using ElectronBudget = E2E.Electron.Budget;

namespace E2E.Electron.Tests.Actions;

/// <summary>Ported from <c>describe('setInputFilePayloads')</c> in upstream's <c>packages/electron/tests/unit/actions.test.ts</c>.</summary>
public sealed class SetInputFilePayloadsTests
{
    /// <summary>
    /// The page-side calls setInputFilePayloads makes on node 1, a file input that takes every check, with the arguments of each
    /// <c>setFiles</c> or <c>clearFiles</c> call.
    /// </summary>
    private static async Task<List<List<JsonNode?>>> AttachCalls(int files)
    {
        List<List<JsonNode?>> calls = [];
        var answers = new Dictionary<string, string>
        {
            ["fileInputState"] = """{"kind":"ready"}""",
            ["checkFileInput"] = """{"ok":true}""",
            ["fileInputKind"] = """{"directory":false,"multiple":false}""",
        };
        var transport = new ScriptedTransport(
            (method, parameters) =>
                method switch
                {
                    "Page.getFrameTree" => """{"frameTree":{"frame":{"id":"F"}}}""",
                    "Page.createIsolatedWorld" => """{"executionContextId":1}""",
                    "DOM.resolveNode" => """{"object":{"objectId":"O"}}""",
                    "Accessibility.getPartialAXTree" => """{"nodes":[]}""",
                    "Runtime.evaluate" => """{"result":{"type":"function","objectId":"S"}}""",
                    "Runtime.callFunctionOn" => Call(parameters!, calls, answers),
                    _ => "{}",
                }
        );
        var page = new PageTarget("target", new E2E.Engine.Cdp.Connection(transport).Root, "file:///app/index.html");
        var window = new AppWindow(page, 1);
        var budget = new ElectronBudget(
            new OperationContext(OperationOrigin.Test) { Timeout = TimeSpan.FromSeconds(1) },
            "setInputFiles"
        );
        var payloads = Enumerable
            .Range(0, files)
            .Select(at => new FilePayload($"f{at}.txt", "text/plain", "x"u8.ToArray()))
            .ToArray();
        await ElectronActions.PerformOnNodeAsync(
            new ActionContext(new DevTools(), null!, "/"),
            window,
            1,
            new LocatorAction.SetInputFilePayloads(payloads),
            budget
        );
        return calls;
    }

    private static string Call(JsonNode parameters, List<List<JsonNode?>> calls, Dictionary<string, string> answers)
    {
        var arguments = parameters["arguments"]!.AsArray();
        var op = arguments[1]!["value"]!.GetValue<string>();
        var args = arguments[2]!["value"]!.AsArray();
        if (op is "setFiles" or "clearFiles")
        {
            // The files of setFiles are the first argument; what the test looks at is the rest.
            calls.Add([JsonValue.Create(op), .. args.Skip(op == "setFiles" ? 1 : 0).Select(each => each?.DeepClone())]);
        }

        return answers.TryGetValue(op, out var answer)
            ? $"{{\"result\":{{\"type\":\"object\",\"value\":{answer}}}}}"
            : """{"result":{"type":"undefined"}}""";
    }

    [Fact]
    public async Task Asks_the_input_the_test_named_to_still_be_in_the_document_when_it_sets_or_clears_its_files()
    {
        Assert.Equal("""[["setFiles",true]]""", Serialize(await AttachCalls(1)));
        Assert.Equal("""[["clearFiles",true]]""", Serialize(await AttachCalls(0)));
    }

    private static string Serialize(List<List<JsonNode?>> calls) =>
        new JsonArray([.. calls.Select(call => (JsonNode)new JsonArray([.. call]))]).ToJsonString();
}
