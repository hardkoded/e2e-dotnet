// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Electron.InPage;
using E2E.Electron.Tests.Support;

namespace E2E.Electron.Tests.FileInputOps;

/// <summary>
/// The page side of <c>setFiles</c> and <c>clearFiles</c>, run as source text the way <c>DevTools</c> sends it, against a scripted file input:
/// an input the test named must still be in the document. Shared by the two classes of upstream's <c>file-input-ops.test.ts</c>.
/// </summary>
internal static class FileInputOpsPage
{
    private const string Fakes = """
        class FakeNode extends EventTarget {
          constructor(isConnected) { super(); this.connected = isConnected; }
          get isConnected() { return this.connected; }
        }
        class FakeElement extends FakeNode {}
        class FakeInput extends FakeElement {
          constructor(isConnected) { super(isConnected); this.type = 'file'; this.files = null; this.value = ''; }
        }
        class FakeDataTransfer {
          constructor() { this.files = []; this.items = { add: (file) => this.files.push(file) }; }
        }
        const run = new Function('Node', 'Element', 'HTMLInputElement', 'DataTransfer', 'return (' + SOURCE + ')')(FakeNode, FakeElement, FakeInput, FakeDataTransfer);
        """;

    /// <summary>Runs <paramref name="scenario"/> (JavaScript with <c>input</c>, <c>run</c> and <c>fired</c> in scope) and answers what it returns, as JSON.</summary>
    public static JsonNode? Run(string scenario) =>
        NodeRun.Call(
            "() => {"
                + $"const SOURCE = {JsonSerializer.Serialize(NodeOps.NodeOp)};"
                + Fakes
                + "const input = new FakeInput(false); const fired = []; input.addEventListener('change', (event) => fired.push(event.type));"
                + scenario
                + "}",
            "undefined"
        );
}
