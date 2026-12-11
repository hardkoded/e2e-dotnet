// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Bidi.Protocol;

namespace E2E.Bidi.Tests.Support;

/// <summary>A transport the test answers by hand. .NET-only holder for upstream's <c>fakeTransport</c> helper of <c>connection.test.ts</c>.</summary>
internal sealed class FakeTransport : IBidiTransport
{
    private Action<string> _onMessage = _ => { };
    private Action<string?> _onClose = _ => { };

    public List<JsonObject> Sent { get; } = [];

    public void Send(string message) => Sent.Add(JsonNode.Parse(message)!.AsObject());

    public void OnMessage(Action<string> handler) => _onMessage = handler;

    public void OnClose(Action<string?> handler) => _onClose = handler;

    public void Close() => _onClose("closed by the client");

    public void Receive(string message) => _onMessage(message);

    public void Drop(string? reason = null) => _onClose(reason);
}
