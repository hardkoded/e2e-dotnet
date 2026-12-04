// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Electron.Cdp;

namespace E2E.Electron.Tests.Support;

/// <summary>
/// A transport whose other end is a function: it answers each command with the JSON result the function returns for it, or never when the
/// function returns null (a renderer that is busy). .NET-only: C# cannot swap a method of a sealed class the way the upstream tests swap a
/// method of an object, so these tests script the protocol under a real <c>PageTarget</c>.
/// </summary>
internal sealed class ScriptedTransport(Func<string, JsonNode?, string?> answer) : ITransport
{
    private Action<string> _onMessage = _ => { };

    public List<JsonObject> Sent { get; } = [];

    public void Send(string message)
    {
        var sent = JsonNode.Parse(message)!.AsObject();
        Sent.Add(sent);
        var result = answer(sent["method"]!.GetValue<string>(), sent["params"]);
        if (result is not null)
        {
            _onMessage($"{{\"id\":{sent["id"]!.GetValue<long>()},\"result\":{result}}}");
        }
    }

    public void OnMessage(Action<string> handler) => _onMessage = handler;

    public void OnClose(Action handler) { }

    public void Close() { }
}
