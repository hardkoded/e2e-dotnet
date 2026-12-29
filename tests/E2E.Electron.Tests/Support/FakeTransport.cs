// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Electron.Cdp;

namespace E2E.Electron.Tests.Support;

/// <summary>
/// A transport whose other end the test plays: what was sent, and a way to answer. .NET-only holder for upstream's <c>fakeTransport</c>
/// helper of <c>cdp-connection.test.ts</c>.
/// </summary>
internal sealed class FakeTransport : ITransport
{
    private Action<string> _onMessage = _ => { };
    private Action _onClose = () => { };

    public List<JsonObject> Sent { get; } = [];

    /// <summary>Answers each command with an empty result as soon as it is sent.</summary>
    public bool AutoAnswer { get; init; }

    public void Send(string message)
    {
        var sent = JsonNode.Parse(message)!.AsObject();
        Sent.Add(sent);
        if (AutoAnswer)
        {
            Receive($"{{\"id\":{sent["id"]!.GetValue<long>()},\"result\":{{}}}}");
        }
    }

    public void OnMessage(Action<string> handler) => _onMessage = handler;

    public void OnClose(Action handler) => _onClose = handler;

    public void Close() { }

    public void Receive(string message) => _onMessage(message);

    public void Drop() => _onClose();
}
