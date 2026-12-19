// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Electron.Cdp;
using CdpConnection = E2E.Electron.Cdp.Connection;

namespace E2E.Electron.Tests.Support;

/// <summary>A protocol session whose other end the test plays. Port of upstream's <c>helpers/session.ts</c>.</summary>
internal static class AnsweringSession
{
    /// <summary>A session that answers each command at once with what <paramref name="answer"/> returns for its method, an empty result by default. Upstream's <c>answeringSession</c>.</summary>
    public static Session Create(Func<string, JsonNode?>? answer = null)
    {
        var receive = (Action<string>)(_ => { });
        var connection = new CdpConnection(
            new Transport(answer ?? (_ => new JsonObject()), handler => receive = handler, message => receive(message))
        );
        return connection.Session("S1");
    }

    private sealed class Transport(
        Func<string, JsonNode?> answer,
        Action<Action<string>> setHandler,
        Action<string> deliver
    ) : ITransport
    {
        public void Send(string message)
        {
            var sent = JsonNode.Parse(message)!.AsObject();
            var id = sent["id"]!.GetValue<long>();
            JsonObject response;
            try
            {
                var result = answer(sent["method"]!.GetValue<string>()) ?? new JsonObject();
                response = new JsonObject { ["id"] = id, ["result"] = result.DeepClone() };
            }
#pragma warning disable CA1031 // A throwing answer is a command the other end refuses.
            catch (Exception refused)
#pragma warning restore CA1031
            {
                response = new JsonObject
                {
                    ["id"] = id,
                    ["error"] = new JsonObject { ["code"] = -32000, ["message"] = refused.Message },
                };
            }

            _ = Task.Run(() => deliver(response.ToJsonString()));
        }

        public void OnMessage(Action<string> handler) => setHandler(handler);

        public void OnClose(Action handler) { }

        public void Close() { }
    }
}
